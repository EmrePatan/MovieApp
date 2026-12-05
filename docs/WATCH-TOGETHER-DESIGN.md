# Birlikte Seç: "Bu akşam ne izleyelim" çok kişilik eşleşme (v1 tasarımı)

Durum: **onaylandı ve uygulandı** (dal `feat/watch-together-rooms`). Production'a alınmadı. Uygulama sırasında değişen noktalar ilgili bölümlere işlendi.

## 1. Kapsam

- Bir oda, 2–4 kişi, tek tur, yalnız film.
- Odayı giriş yapmış kullanıcı açar. Davetliler hesapsız katılabilir.
- Herkes aynı sırayla aynı en fazla 20 filmi sağa (beğendim) veya sola (geç) kaydırır.
- Odadaki **herkesin** beğendiği film eşleşmedir.
- v1'de yok: ikinci tur, dizi, sohbet, push bildirimi, oyu geri alma, WebSocket.

## 2. Akış

1. Ev sahibi Pick Something ekranından "Birlikte seç"e basar. Oda `Lobby` durumunda açılır. Bölge, ev sahibinin bölge ayarıdır.
2. Ev sahibi `https://moviecaveapp.com/watch/{token}` linkini gönderir.
3. Davetli adını yazar ve platformlarını işaretler. Giriş yapmış uygulama kullanıcısında Platformlarım hazır gelir. Platform seçmek isteğe bağlıdır.
4. En az 2 kişi olunca ev sahibi "Başlat"a basar. Aday destesi o anda üretilir ve **donar**. Başladıktan sonra katılım kapanır.
5. Herkes oy verir. İstemci durumu 3 saniyede bir sorar. Uygulama arka plandayken ve sekme gizliyken sormaz.
6. Eşleşmeler yalnız herkes desteyi bitirince gösterilir. Oylama sürerken sunucu eşleşme göndermez.
7. Herkes desteyi bitirince oda `Completed` görünür. Eşleşme yoksa, en az 2 beğeni alan filmler "en yakınlar" olarak gösterilir. İsim gösterilmez. 2 kişilik odada bu liste her zaman boştur.
8. Uygulamadaki "Sonucu paylaş" kartı ve metni, odadakilerin adlarını ve eşleşen filmleri içerir. Paylaşmayı odadaki kişi kendisi başlatır. Oylar paylaşılmaz.

Ev sahibi lobiyi beklemek istemezse bile deste, katılanlar belli olmadan üretilmez. Adaylar katılanların platformlarına göre süzülmek zorundadır.

## 3. Aday destesi

Var olan `IAdvancedDiscoverService` kullanılır:

- `MediaType = Movie`, `WatchRegion = oda bölgesi`, `WatchMonetizationTypes = Stream`, `RequiresPoster = true`, oy sayısı alt sınırı, popülerlik sırası.
- `WatchProviderIds` = katılanların platformlarının **birleşimi**. Aynı evde izlerken bir kişinin aboneliği yeter. Kesişim çoğu odada boş kalır.
- Discover sınırı 20 sağlayıcıdır (`MaximumWatchProviders`). Birleşim 20'yi geçerse sıra: ev sahibi, sonra katılım sırası.
- Kimse platform seçmediyse sağlayıcı süzgeci uygulanmaz. Yalnız "bu bölgede abonelikle izlenebilir" süzgeci kalır. Lobi bunu açıkça yazar.

Pick Something altyapısından kullanılanlar, yalnız hesaplı katılımcılar için:

- `IRecommendationRepository.GetUserRecommendationContextAsync`: herhangi bir katılımcının izlediği veya "ilgilenmiyorum" dediği filmler desteden çıkar. İzleme listesindekiler çıkmaz.
- Bağlam **etkileşim eşiği olmadan** yüklenir. Eşik verilirse yükleyici, az verisi olan kullanıcıda dışlama listelerini de boş döndürür; uçtan uca denemede izlenen filmler bu yüzden destede kalmıştı.
- `PersonalizedRecommendationEngine.BuildGenrePreferences`: her kişinin tür zevki hesaplanır. Aday, herkesin tür uyumunun ortalamasına göre sıralanır. Herhangi birinin izleme listesinde olan film öne alınır.
- Hesapsız oda üyeleri sıralamayı etkilemez. Hiç zevk verisi yoksa popülerlik sırası kalır.

Zevk karşılaştırma ekranındaki eşleşme yüzdesi odada **gösterilmez**. O ekranın profil görünürlük kuralı var (`CanViewReviewsAsync`). Link sahibi herkese açık odada bu kural sağlanamaz.

Deste, başlatan ev sahibinin dilinde hazırlanır (var olan `ISummaryLocalizationOverlayService`) ve herkes aynı metni görür. Web sayfasının kendi yazıları ziyaretçinin dilindedir (tr/en).

TMDB hata verirse başlatma 503 döner ve oda lobide kalır. Aday sayısı 5'ten azsa başlatma 409 döner ve "platform ekleyin" mesajı gösterilir.

## 4. Veri modeli

Dört yeni tablo, tek migration. Var olan tablolar değişmez.

| Tablo | Alanlar | Kısıtlar |
|---|---|---|
| `watch_rooms` | `Id`, `HostUserId`, `InviteTokenHash`, `Region`, `Status` (Lobby, Voting), `CreatedAtUtc`, `StartedAtUtc`, `ExpiresAtUtc` | `InviteTokenHash` benzersiz. `HostUserId` silinince oda silinir. |
| `watch_room_participants` | `Id`, `RoomId`, `Slot` (0–3), `UserId` (boş olabilir), `KeyHash`, `DisplayName`, `ProviderIds`, `JoinedAtUtc` | `(RoomId, Slot)`, `(RoomId, KeyHash)` benzersiz. Doluysa `(RoomId, UserId)` benzersiz. `Slot` için 0–3 check kısıtı. |
| `watch_room_candidates` | `RoomId`, `Position`, `MovieId`, `Title`, `Year`, `PosterUrl`, `VoteAverage`, `Overview` | Anahtar `(RoomId, Position)`. Film bilgisi anlık kopyadır. |
| `watch_room_votes` | `ParticipantId`, `Position`, `Liked`, `CreatedAtUtc` | Anahtar `(ParticipantId, Position)`. |

Eşleşme ve `Completed` durumu ayrı saklanmaz, oylardan hesaplanır. Böylece "son iki oy aynı anda" yarışı oluşmaz ve biri hesabını silerse oda takılmaz.

Token ve anahtar:

- Davet token'ı 32 rastgele bayttır. Var olan `PasswordResetTokenGenerator` ve `PasswordResetTokenHasher` kullanılır, izleme listesi paylaşımındaki gibi. Veritabanında yalnız özet durur. Ham token yalnız oda açılınca bir kez döner; uygulama saklar.
- Katılımcı anahtarını **istemci** üretir (32 rastgele bayt) ve `X-Watch-Participant` başlığıyla gönderir. Sunucu özetini saklar. Katılma yanıtı kaybolursa aynı istek yeni slot açmaz.
- Web sayfası anahtarı `localStorage`'da tutar. Çerez yoktur, bu yüzden CSRF yüzeyi de yoktur.
- Aynı hesap ikinci cihazdan katılırsa aynı slotu alır ve anahtar yenisiyle değişir.

## 5. Eşzamanlılık ve yarıda kesilme

- Katılma, ayrılma, başlatma ve oy işlemleri oda satırını `FOR UPDATE` ile kilitleyen tek transaction'da çalışır. Böylece 5. kişi giremez ve katılma ile başlatma yarışmaz.
- Başlatmada TMDB çağrısı kilit **dışında** yapılır. Sonra kilit alınır, durum ve katılımcı listesi yeniden kontrol edilir. Liste değiştiyse 409 döner. Aday kayıtları ve durum değişikliği birlikte commit edilir. Yarım deste oluşmaz.
- İkinci "Başlat" isteği var olan durumu döner.
- Aynı oy iki kez gelirse ilk oy geçerlidir ve istek başarılı sayılır.
- Sunucu işlem sırasında kapanırsa transaction geri alınır. İstemci aynı isteği güvenle tekrarlar.

## 6. API

Giriş gerekli (ev sahibi):

- `POST /api/watch-rooms` → oda, davet linki
- `GET /api/watch-rooms` → ev sahibinin açık odaları (3 oda sınırında kapatabilmek için)
- `POST /api/watch-rooms/{id}/start`
- `DELETE /api/watch-rooms/{id}`
- `DELETE /api/watch-rooms/{id}/participants/{participantId}` (yalnız lobide çıkarma)

Davet token'ı ile (hesapsız da olur; giriş token'ı varsa hesaba bağlanır):

- `GET /api/public/watch-rooms/{token}` → durum, isimler, ilerleme, anahtar geçerliyse deste ve kendi oyları, eşleşmeler
- `POST /api/public/watch-rooms/{token}/join`
- `POST /api/public/watch-rooms/{token}/votes`
- `POST /api/public/watch-rooms/{token}/leave` (yalnız lobide)
- `GET /api/public/watch-rooms/{token}/providers` → bölgenin platform listesi (var olan `DiscoveryWatchProvidersService`)

Bulunmayan, silinen ve süresi dolan oda aynı 404'ü döner.

## 7. Oda ömrü

| Olay | Sonuç |
|---|---|
| Oda açılır | `ExpiresAtUtc` = açılış + 24 saat. Uzamaz. |
| Süre dolar | Tüm uçlar hemen 404 döner. |
| Saatlik Hangfire işi | Süresi dolan odaları dört tablodan kalıcı siler. |
| Ev sahibi siler veya hesabını siler | Oda hemen silinir (cascade). |
| Davetli hesabını siler | Katılımcı kaydı ve oyları silinir. |

Bir hesabın aynı anda en fazla 3 aktif odası olur. Aynı cihaz anahtarıyla tekrarlanan "oda aç" isteği (çift dokunma, kaybolan yanıt) yeni oda açmaz; lobideki odaya yeni link üretir ve eski link geçersiz olur.

## 8. Web oy sayfası

- Adres `/watch/{token}`. Var olan sayfalar gibi API üretir (tr/en, aynı stil). Küçük, bağımlılıksız bir script içerir: ad ve platform formu, kaydırma ve iki düğme, sonuç ekranı.
- Üstte ve sonuç ekranında mağaza linki vardır: var olan `/app` sayfası (iOS ve Android'i kendisi yönlendirir). "Uygulamada aç" düğmesi yalnız §11'deki app link ayarı açıkken görünür; eski sürümler oda ekranını bilmez. İndirmeden oy vermek tam olarak çalışır.
- Başlıklar: `no-store`, `noindex`, `Referrer-Policy: no-referrer`, nonce'lu `Content-Security-Policy`. Link önizlemesinde (Open Graph) oda içeriği veya isim bulunmaz.
- Bütün kullanıcı metni `textContent` ile yazılır.

**Cloudflare worker değişmeli.** Bugün yalnız `GET` ve `HEAD` geçiriyor. Eklenecekler: `/watch/*` sayfası ve `/watch-api/{token}/...` → `/api/public/watch-rooms/{token}/...`. `POST` yalnız `/watch-api/` altında açılır, gövde sınırı 4 KB, yalnız `Content-Type`, `Accept-Language` ve `X-Watch-Participant` iletilir. Diğer yollar bugünkü gibi kalır. Tarayıcı aynı kökene istek attığı için CORS gerekmez. `wrangler.toml` rotaları ve onu doğrulayan script de güncellenir.

## 9. Kötüye kullanım ve oran sınırı

Web istekleri worker üzerinden geldiği için API çoğunlukla Cloudflare'in adresini görür. Koddan okuduğum davranış bu; production'da ölçmedim. Bu yüzden yalnız IP'ye bağlı bir sınır bütün web davetlilerini tek kovaya koyar. Bölüm anahtarı **IP + oda token'ı** olacak. Var olan `DistributedRateLimitPolicyFactory` kullanılır.

| İşlem | Sınır (başlangıç değeri, ayarlanabilir) | Anahtar |
|---|---|---|
| Oda açma | 10 / saat, ayrıca 3 aktif oda | hesap |
| Başlatma | 10 / 10 dk | hesap |
| Durum okuma ve platform listesi | 240 / dk | IP + token |
| Katılma ve ayrılma | 20 / 10 dk | IP + token |
| Oy | 200 / dk | IP + token |

Diğer korumalar:

- Token 256 bittir, tahmin edilemez. Biçimi bozuk token veritabanına gitmeden 404 olur.
- İstek gövdesi 4 KB. Ad 1–20 karakter; kontrol ve yön değiştirme karakterleri atılır. En fazla 20 sağlayıcı kimliği. `Position` destenin içinde olmalı.
- Oda 4 kişiyle dolar. Lobide ev sahibi istemediği kişiyi çıkarır.

Bilinen açıklar:

- Linki alan herkes katılabilir. Link yayılırsa yabancı biri boş yer kapabilir. Koruma: lobide çıkarma veya odayı silip yenisini açma.
- Biri tarayıcı verisini silip yeniden katılırsa yeni slot alır.
- Rastgele token'larla istek yağdıran biri her token için ayrı sayaç açtırır. Bunu IP + token sınırı engellemez. Ağ düzeyindeki koruma Cloudflare'dedir.

## 10. Gizlilik

- Odadakiler birbirinin **adını, ilerleme sayısını** (örnek: 12/20) ve **eşleşmeleri** görür.
- Bireysel oylar, platform seçimleri, hesap kimliği, e-posta ve izleme geçmişi gösterilmez.
- 2 kişilik odada eşleşme, diğer kişinin o filmi beğendiğini doğal olarak gösterir.
- Hesaplı bir kişinin izlediği film destede çıkmaz. Hangi kişinin yüzünden çıkmadığı bilinmez. Yine de 2 kişilik odada dolaylı bir ipucu sayılabilir. Katılma ekranında "önerilerde izleme geçmişin kullanılır, kimseye gösterilmez" yazar.
- Hesapsız davetli için yalnız ad, platform seçimi ve oylar tutulur. IP odaya yazılmaz.
- Hepsi en geç 24 saat sonra erişilmez olur ve saatlik iş siler. Veritabanı yedekleri kendi saklama süresine tabidir.
- Davet token'ı URL yolunda olduğu için loglarda `***` ile maskelenir. İstek özeti satırını maskelemek yetmez: ASP.NET, istek boyunca yazılan her olaya `RequestPath` özelliğini ekler ve JSON biçimli logda token görünür. Bunu `RequestPathRedactionEnricher` kapatır. Oran sınırı anahtarında token'ın özeti kullanılır. Cloudflare'in kendi erişim kayıtları bu maskelemenin dışındadır.
- `docs/STORE-DATA-INVENTORY.md` ve gizlilik metni güncellenmeli. Bu sürümde yalnız envanteri güncellerim; yayınlanan gizlilik metnine dokunmam.

## 11. Mobil

- Giriş: Pick Something ekranında "Birlikte seç" düğmesi.
- `watch-together` ekranı (oda açma, giriş gerekli) ve `watch/[token]` oda ekranı (hesapsız da açılır; var olan anonim paylaşım rotası desenine eklenir).
- Kaydırma, projede zaten olan `react-native-gesture-handler` ve `react-native-reanimated` ile yapılır. Erişilebilirlik için iki düğme de vardır. Katılımcı anahtarı, `expo` ile gelen `expo-modules-core` içindeki `uuid.v4()` çağrısının iki sonucundan üretilir (yerel `UUID()` / `UUID.randomUUID()`). Yeni bağımlılık yoktur.
- Çeviriler var olan i18n dosyalarına eklenir.

**Derin link ve eski sürümler:** Android'de yeni `pathPrefix: '/watch/'` yeni bir native build ister (OTA yetmez). iOS'ta yol listesi sunucudaki association dosyasından gelir. `/watch/*` erken eklenirse eski uygulama sürümü linki açar ve ekranı bulamaz. Bu yüzden `CatalogShare:WatchRoomAppLinksEnabled` ayarı eklenir, varsayılanı kapalıdır. Yeni sürüm mağazada yayılınca açılır. Kapalıyken herkes web sayfasında oy verir.

## 12. Yayın sırası (bu işte yapılmayacak)

1. Migration ve backend. 2. Worker. 3. Yeni uygulama sürümü. 4. App link ayarını açmak.

## 13. Test ve doğrulama planı

- Birim: eşleşme hesabı, sağlayıcı birleşimi ve 20 sınırı, sıralama, ad doğrulama, worker yönlendirme.
- Entegrasyon (ayrı PostgreSQL veritabanı): aynı anda 5 katılma, çift başlatma, katılma ile başlatma yarışı, aynı oyun iki kez gelmesi, son oyların aynı anda gelmesi, süre dolması, silme işi, hesap silme cascade'i, yarım kalan başlatma.
- Jest: derin link çözümleme, anonim rota, oda ekranı durumları.
- Uçtan uca: yerel API, yerel PostgreSQL ve gerçek TMDB ile; tarayıcıda yerel worker üzerinden iki ayrı web davetlisi ve API'den ev sahibi. Sonuçlar veritabanından kontrol edilir. Mobil ekranın cihazda denenmesi için neyin gerektiğini raporda ayrıca yazarım.
