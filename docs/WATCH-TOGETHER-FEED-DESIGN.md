# Birlikte Seç: sonucu akışta paylaşma (tasarım)

Durum: **onaylandı ve uygulandı** (dal `feat/watch-together-rooms`, commit edilmedi). Production'a alınmadı. Temel oda tasarımı: `WATCH-TOGETHER-DESIGN.md`.

## 1. Koddan doğrulananlar

| Konu | Bulgu |
|---|---|
| Ana akış | `SocialFeedService.GetFeedCoreAsync`, Takip, Keşfet ve Mixed için yalnız yazılı incelemeleri döndürüyor. Mobil de aynı süzgeci ayrıca uyguluyor (`social-feed-visibility.ts`). İki tarafta da istisna gerekiyor. |
| `SocialActivity` | Tek aktör, tek içerik. Benzersiz anahtar `(ActorId, ActivityType, SourceEntityId)`. "Bir odadan tek gönderi" için bu yetmez. |
| Gizlilik kuralı | Üç yerde tekrarlanıyor. Yeni tip eklenmezse akış sorgusu, gizlilik kaydı olan kullanıcının gönderisini gizler; diğer iki yer ise `ShowReviews` ayarına bağlar. Üçü de değişmeli. |
| **Profil** | Mobilde bugün **profilde aktivite listesi yok**. `useSocialUserActivities` tanımlı ama hiçbir ekran kullanmıyor. "Profilde görünür" yeni bir bölüm demek. |
| Oda ömrü | 24 saat sonra siliniyor. Gönderi odaya yabancı anahtarla bağlanamaz. |
| Film kimliği | Destedeki `MovieId`, kalıcı `movies` satırıdır. Gönderi kimliği saklar; başlık ve poster akıştaki gibi okuyanın diline göre çözülür. |
| Hesap silme | Kalıcı silme (`Users.Remove`). Cascade çalışır. |
| Katılma metni | `privacy` ve `privacyAccount` metinleri adın oda dışında paylaşılabildiğini söylemiyor. Oysa var olan görsel ve metin paylaşımı bütün adları içeriyor. |
| Eski sürümler | Ana akışta yeni tip istemci süzgecine takılır, görünmez. Bildirimde genel metin çıkar. Gönderi detayında ilk film görünür; bunun için `TargetContentId` ilk eşleşen film olacak. |
| SyntheticSocial | Planlayıcı yalnız inceleme tiplerini seçiyor. Botlar yeni gönderiye dokunmaz. Kodu değişmez. |

## 2. Kurallar

Önerilen beş kural korunuyor. Aşağıdakiler netleştirme veya ektir; **kalın** olanlar ürün kararıdır.

1. Otomatik paylaşım yok. Düğme yalnız şu durumda görünür: oda `Completed`, en az bir eşleşme var, bakan kişi hesaplı katılımcı. Sunucu aynı koşulları yeniden kontrol eder. Filmler ve adlar istemciden alınmaz, sunucu odadan üretir.
2. "Adım gönderide görünsün" sonuç ekranındadır, varsayılan kapalıdır. Paylaşanın adı her zaman görünür. **Onay oda yaşadığı sürece canlıdır:** biri gönderiden sonra açarsa adı eklenir, kapatırsa kalkar. Aksi halde ilk basan kişi, diğerleri kutuyu görmeden gönderiyi isimsiz dondurur.
3. Görünürlük yalnız paylaşanın "gizli hesap" ayarına ve engellemelere bağlıdır. İzlediklerim, puanlar, favoriler ve yorumlar ayarları bu gönderiyi etkilemez, çünkü gönderi her seferinde elle paylaşılır.
   - Bakan ile adı geçen arasında engel varsa o ad "arkadaş" sayısına katılır.
   - Paylaşan ile adı geçen arasında engel oluşursa ad herkese karşı gizlenir.
   - Gizli hesabı olan biri onay verdiyse adı görünür. Profili yine kapalıdır.
4. Bir odadan tek gönderi. Aynı kişi tekrar basarsa var olan gönderi döner. İkinci kişi basarsa "zaten paylaşıldı" görür. **Silinen gönderi aynı odadan yeniden paylaşılamaz.**
5. Takip akışında paylaşanı takip edenler ve paylaşanın kendisi görür. Keşfet'te görünmez. Profilde yalnız **paylaşanın** profilinde görünür, adı geçenin profilinde görünmez.
6. **Ek:** adı görünen kişi gönderiyi her zaman açabilir (engel yoksa), paylaşanı takip etmese de. Aksi halde adını kaldıracak yere ulaşamayabilir.
7. **Ek:** paylaşma anında adı gönderiye giren kişiye uygulama içi bildirim ve push gider: "paylaşımında adını gösterdi". Var olan bildirim tercihi geçerlidir. Onayı gönderiden sonra kendisi açana bildirim gitmez.
8. Adını kaldıran kişi geri ekleyemez (oda yaşıyorsa sonuç ekranındaki kutu bunun istisnasıdır).

Bilinen sınır: eşleşme, odadaki herkesin o filmi beğendiği anlamına gelir. 2 kişilik odada paylaşanı tanıyan biri, adı gizli arkadaşın kim olduğunu tahmin edebilir. Adı gizli kişi gönderinin paylaşılmasını engelleyemez. Katılma metni bunu söyleyecek.

## 3. Veri modeli (tek yeni migration)

`social_activities`: yeni tip `PickedTogether`. `SourceEntityId` = oda kimliği, `TargetContentId` = ilk eşleşen film, `TargetContentType` = `Movie`. Beğeni, yorum, bildirim ve şikâyet olduğu gibi çalışır.

| Tablo | Alanlar | Kısıtlar |
|---|---|---|
| `watch_together_posts` | `ActivityId`, `RoomId`, `ParticipantCount` | `ActivityId` anahtar, cascade. `RoomId` benzersiz, yabancı anahtar yok. |
| `watch_together_post_films` | `ActivityId`, `Position`, `MovieId` | Anahtar `(ActivityId, Position)`. Bütün eşleşmeler saklanır. |
| `watch_together_post_members` | `ActivityId`, `UserId`, `Slot` | Anahtar `(ActivityId, UserId)`. `UserId` cascade. |
| `watch_room_participants` | yeni sütun `ShowNameInPost` | varsayılan `false` |

- Üye tablosunda yalnız **onay vermiş** hesaplar bulunur. Onaysızlar ve misafirler için hiçbir kimlik yazılmaz; yalnız `ParticipantCount` tutulur. İsimsiz arkadaş sayısı = `ParticipantCount - 1 - görünen ad sayısı`. Misafirin odada yazdığı ad gönderiye geçmez.
- Adı geçen hesabını silerse satırı gider ve "arkadaş" sayılır. Paylaşan silerse gönderi beğeni ve yorumlarıyla birlikte gider.
- Gönderiyi silmek: aktivite `IsDeleted` olur, üye satırları silinir. `RoomId` satırı kalır, bu yüzden yeniden paylaşılamaz.

**Eşzamanlılık:** paylaşma ve onay değiştirme, var olan `LockRoomAsync` ile oda satırını kilitleyen tek transaction'da çalışır. İki kişi aynı anda basarsa tek gönderi oluşur. Onay ile paylaşma yarışmaz. İşlem yarıda kalırsa hiçbir satır yazılmaz. Push, commit'ten sonra gider.

## 4. API

| Uç | Kim |
|---|---|
| `PUT /api/public/watch-rooms/{token}/post-consent` `{ showName }` | giriş + o hesabın katılımcı anahtarı |
| `POST /api/public/watch-rooms/{token}/post` → `{ activityId }` | aynı |
| `DELETE /api/social/watch-together-posts/{activityId}` | paylaşan |
| `DELETE /api/social/watch-together-posts/{activityId}/my-name` | adı geçen |
| `GET /api/social/profiles/{userId}/watch-together-posts` | profil bölümü, var olan profil görünürlük kuralıyla |

- Oda görünümüne, yalnız hesaplı katılımcı için `post: { showMyName, canShare, isShared, activityId, namedOthers }` eklenir. `namedOthers`, onay sayfasının önizlemesi içindir.
- Akış öğesine `watchTogether: { participantCount, members[], films[], filmCount, isMeNamed }` eklenir. Cümleyi istemci 7 dilde kurar.
- Silme uçları tekrarlanabilir. İki yeni public uç, katılma ile aynı oran sınırını kullanır.
- Kategori görünürlüğü üç kopyada da `PickedTogether` için "yalnız gizli hesap ve engel" olur. Üç kopyayı birleştiren genel bir yeniden yapılandırma bu işte yok.

## 5. Mobil

**Sonuç ekranı:** var olan "Sonucu paylaş" düğmesinin üstünde "Akışta paylaş" ve altında "Adım gönderide görünsün" anahtarı. Paylaşmadan önce onay sayfası gönderinin önizlemesini ve görünecek adları gösterir. Paylaşıldıysa düğme "Gönderiyi gör" olur. Misafir bunları görmez.

**Gönderi kartı** (`PickedTogetherCard`): altın çerçeveli, ilk filmin bulanık posteri arka planda. Paylaşım kartıyla aynı görsel dil (`authTypography.wordmarkSemibold`, `colors.accentStrong`, `LinearGradient`).

```text
┌───────────────────────────────────────┐
│ (E)(B)  Emre · 2 sa               ··· │
│                                       │
│        ── BİRLİKTE SEÇTİLER ──        │
│  Emre ve Büşra birlikte izlemek için  │
│             3 film seçti              │
│                                       │
│      ╱ poster ╲ ┌poster┐ ╱ poster ╲   │  yelpaze: ortadaki büyük ve önde
│                                  +2   │  3'ten fazlaysa
│                                       │
│  [ ✦ Sen de birlikte seç ]            │
│  ♡ 12      💬 3                       │
└───────────────────────────────────────┘
```

- Üst köşede yalnız adı görünen kişilerin avatarları üst üste durur.
- Başlık örnekleri: "Emre ve Büşra …", "Emre ve 1 arkadaşı …", "Emre, Büşra ve 2 arkadaşı …".
- Posterlere dokunmak film detayını açar. Ada dokunmak profili açar.
- "Sen de birlikte seç", var olan `watch-together` ekranını açar; yeni oda bakanındır.
- Gönderi detayında aynı kart yorumların üstünde durur.
- `···` menüsü: paylaşan "Gönderiyi sil", adı geçen "Adımı kaldır", diğerleri "Şikâyet et". Silme ve ad kaldırma onay ister.
- **Profil:** "Birlikte seçtikleri" bölümü; başkasının profilinde ve kendi Profil sekmesinde. Gönderi yoksa bölüm görünmez.

**Metinler:** `privacy` ve `privacyAccount` (7 dil) ile web oy sayfasına (tr/en) eklenecek cümle: "Odadakiler sonucu paylaşabilir. Görsel ve metin paylaşımında adın yer alır. Akış gönderisinde adın yalnız sen izin verirsen görünür; aksi halde 'arkadaş' olarak sayılırsın." `docs/STORE-DATA-INVENTORY.md` güncellenir. Yayınlanan gizlilik metnine dokunulmaz.

## 6. Kapsam dışı

- JustWatch atfı.
- SyntheticSocial değişikliği.
- `fix/pick-something-watched-exclusions` ve `fix/redact-share-tokens-in-logs` birleştirmesi. İkisi de kendi worktree'sinde commit edilmemiş durumda. İkincisi, oda dalındaki `RequestPathRedaction*.cs` dosyalarıyla aynı yolları ve `ApplicationBootstrap.cs` dosyasını değiştiriyor; birleştirirken elle uzlaştırmak gerekecek.
- Commit, push, deploy, production migration.

## 7. Test ve doğrulama

- Entegrasyon (ayrı yerel PostgreSQL): iki kişi aynı anda paylaşır; aynı istek iki kez; onay ile paylaşma yarışı; bitmemiş veya eşleşmesiz odada ret; misafir ve yabancı ret; gizli hesap, engel (üç yön), hesap silme; Takip'te görünür, Keşfet'te görünmez; oda silindikten sonra gönderi durur; silinen gönderi yeniden paylaşılamaz; yorum ve çeviri uçlarında görünürlük.
- Jest: başlık kurma (7 dil, 1–4 kişi), akış süzgeci, kart, menü rolleri, sonuç ekranı durumları.
- Uçtan uca: yerel API, yerel PostgreSQL, gerçek TMDB, iki hesap ve bir web misafiri. Sonuçlar veritabanından kontrol edilir.

## 8. Yayın notları

- Sıra: migration ve backend, sonra uygulama sürümü.
- `ActivityType` metin olarak saklanır. **Backend yalnız kod olarak geri alınırsa** eski kod `PickedTogether` satırlarını okuyamaz ve o satıra rastlayan akış hata verir. Geri almadan önce bu satırlar silinmeli veya migration `Down` çalıştırılmalı (`Down` onları siler).
- Adını kaldıran kişi, gizli hesaplı paylaşanı takip etmiyorsa gönderiye erişimini de kaybeder. Mobil, tek gönderi ekranından geri döner.
