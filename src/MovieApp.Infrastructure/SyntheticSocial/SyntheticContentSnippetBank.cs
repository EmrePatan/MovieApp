namespace MovieApp.Infrastructure.SyntheticSocial;

internal static class SyntheticContentSnippetBank
{
    private static readonly Dictionary<string, string[]> ShortComments = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tr-TR"] =
        [
            "iyi",
            "baya oturmuş final",
            "finaldeki gerilim bayaa oturmuş sende de mi öyle",
            "efekt süper konu biraz dağınık yarısında sıkıldım açıkcası",
            "Görsel şölen yüksek, derinlik orta. Son biraz acele bitmiş.",
            "insanlar nasıl bu kadar beğeniyor anlamıyorum temposu bana ağır geldi",
            "pek bana göre değildi",
            "tekrar izlerim",
        ],
        ["en-US"] =
        [
            "that hallway shot tho. thrid act goes crazy",
            "solid middle stretch, ending lands",
            "visually huge, story a bit thin for me",
            "rewatchable",
            "not for me tbh",
            "same feeling honestly",
        ],
        ["de-DE"] =
        [
            "Der Schnitt hält Distanz, ohne kalt zu wirken.",
            "Visuell stark, inhaltlich mittel.",
            "Letzte Einstellung bleibt hängen.",
            "mir zu lang",
        ],
        ["ar-SA"] =
        [
            "نفس الإحساس، النهاية تستاهل",
            "إيقاع بطيء بس النهاية قوية",
            "مو لي الصراحة",
        ],
        ["sv-SE"] =
        [
            "sista akten räddar den nästan",
            "snygg men lite tom",
            "inte min grej",
        ],
        ["es-ES"] =
        [
            "el final agarra bien",
            "visualmente fuerte, historia justa",
            "no es lo mio",
        ],
        ["fr-FR"] =
        [
            "la fin tient vraiment",
            "très beau, un peu creux",
            "pas pour moi",
        ],
        ["it-IT"] =
        [
            "il finale regge",
            "bello da vedere, storia così così",
            "non fa per me",
        ],
        ["pt-BR"] =
        [
            "o final segura bem",
            "visual forte, história mediana",
            "não é pra mim",
        ],
    };

    private static readonly Dictionary<string, string[]> ReviewTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tr-TR"] =
        [
            "{title} için: görsel olarak doyuruyor ama hikaye ortalama. Tempo yer yer düşüyor, yine de izlenir.",
            "İlkinden daha sürükleyici ama kitaba uymayan yerler var. {title} görsel olarak doyuruyor, hikaye ortalama.",
            "{title} baya oturmuş. Oyunculuklar iyi, son biraz acele bitmiş gibi.",
            "Açıkçası {title} temposu bana ağır geldi. Efektler süper, konu biraz dağınık.",
            "Görsel şöleni yüksek, hikaye derinliği ortalama bir film. {title} tekrar listemde.",
        ],
        ["en-US"] =
        [
            "{title} looks huge on a big screen. Story is fine, not deep. Still glad I watched it.",
            "Solid craft on {title}. Third act works harder than the middle for me.",
            "I wanted more from {title}'s characters, but the sound and images stick.",
            "{title} is a bit long, yet a few scenes make it worth it.",
        ],
        ["de-DE"] =
        [
            "{title} ist visuell stark, inhaltlich eher mittel. Trotzdem sehenswert.",
            "Bei {title} hält der Schnitt Distanz. Die letzte Einstellung bleibt hängen.",
        ],
        ["ar-SA"] =
        [
            "{title}: الإيقاع بطيء في البداية لكن النهاية تستاهل. تجربة بصرية قوية.",
            "فيلم {title} جميل بصرياً، القصة متوسطة بالنسبة لي.",
        ],
        ["sv-SE"] =
        [
            "{title} ser fantastisk ut. Berättelsen är okej, sista akten räddar mycket.",
            "Snygg film, lite tom i mitten. {title} funkar ändå.",
        ],
        ["es-ES"] =
        [
            "{title} se ve enorme. La historia está bien, no profunda. Vale la pena.",
        ],
        ["fr-FR"] =
        [
            "{title} est magnifique à l'écran. L'histoire reste moyenne, mais ça passe.",
        ],
        ["it-IT"] =
        [
            "{title} è spettacolare da vedere. Storia nella media, ma vale.",
        ],
        ["pt-BR"] =
        [
            "{title} é lindo na tela. História mediana, ainda assim vale.",
        ],
    };

    private static readonly Dictionary<string, string[]> Bios = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tr-TR"] =
        [
            "",
            "",
            "haftasonu 2 film minimum",
            "puanlarım biraz acımasız",
            "dizi bitince boşluk hissi",
            "korku severim ama jump scare değil",
            "eski film > yeni film çoğu zaman",
            "altyazısız izlemem",
            "finali spoiler yemeden konuşun",
            "İstanbul / gece seansı",
            "Greyfurt severim.",
            "sadece izlerim, az yazarım",
            "bilimkurgu kaçışım",
            "dram + yağmurlu hava",
            "aksiyon izlerken mısır şart",
            "listelerim dağınık, affedin",
            "yeniden izleme kralıyım",
            "festival filmi deniyorum bazen",
            "Türk sineması da takip",
            "kötü film de izlenir, not düşerim",
            "sessiz film geceleri",
            "arkadaş tavsiyesiyle geliyorum",
            "puan 6 altı nadiren",
            "fragmana bakmadan girerim",
            "uzun film korkutmuyor",
            "komedi eksiğim var",
            "watchlist şişiyor, izleme yetişmiyor",
            "salonda izlemek ayrı keyif",
            "ses tasarımı dikkatimden kaçmaz",
            "oyunculuk bozarsa çıkarım",
            "üçlemenin ortası genelde zayıf",
            "anime de karışır ara sıra",
            "belgesel mood'u da olur",
            "spoiler = blok",
            "kritik okurum, kendi kararımı veririm",
            "gece 2'de film açan tip",
            "sadece poster'a bakıp seçmem",
            "kötü çeviri sinir",
            "sevdiğim yönetmenleri tekrar ederim",
            "romantik komedi utangaç fanı",
        ],
        ["en-US"] =
        [
            "",
            "",
            "rewatch first, opinions later",
            "slow burns and hallway shots",
            "lists over hot takes",
            "horror nights, comedy mornings",
            "sci-fi is my comfort food",
            "mid credits? I stay",
            "score > trailer music",
            "watching from a tiny apartment",
            "bad movies deserve notes too",
            "festival backlog forever",
            "subtitles on, always",
            "directors over franchises",
            "I rate mean, I mean well",
            "quiet films when the city is loud",
            "action if the stunt team cooks",
            "romance only if it hurts a little",
            "watchlist anxiety is real",
            "poster design nerd",
            "third acts make or break me",
            "no spoilers in my mentions",
            "late night runtime warrior",
            "comedy when the week is rough",
            "docs when fiction fails me",
            "practical effects forever",
            "I quit if the audio mix is trash",
            "one foreign film a week if I can",
            "cinema seats > couch, when I can",
            "draft reviews in notes app",
            "underrated > overhyped",
            "ending credits are part of the movie",
            "genre mutt, no loyalty",
            "still catching up on the 90s",
            "friends send me homework",
        ],
        ["de-DE"] =
        [
            "",
            "Kino und Kaffee.",
            "Sci-Fi zuerst, Drama danach.",
            "Leise Filme, laute Stadt.",
            "Untertitel an.",
            "Festivals wenn Zeit bleibt.",
            "Horror nur mit Licht aus.",
            "Listen länger als Meinungen.",
            "Schnitt entscheidet.",
            "Wochenende = zwei Filme.",
        ],
        ["ar-SA"] =
        [
            "",
            "أقلّدش التقييم.. بس أحب أتكلم عن النهاية",
            "سينما فقط، بدون ضوضاء",
            "أحب الإعادة أكثر من الأول مرة",
            "رعب خفيف، دراما ثقيلة",
            "قوائمي فوضى محبوبة",
            "الترجمة مهمة",
            "أكتب قليل وأشاهد كثير",
        ],
        ["sv-SE"] =
        [
            "",
            "film och kaffe",
            "Sci-fi i Stockholm-mörker",
            "långsamma filmer, snabb te",
            "horror på natten",
            "listor före betyg",
            "undertext alltid",
            "helg = omstart av favoriter",
        ],
        ["es-ES"] =
        [
            "",
            "cine primero, redes después",
            "drama lento y café",
            "terror sin spoilers",
            "listas interminables",
            "me quedo al crédito final",
            "acción si el montaje vuela",
            "finde = dos pelis mínimo",
        ],
        ["fr-FR"] =
        [
            "",
            "cinéma d'abord",
            "plans longs, thé chaud",
            "SF et fins ambiguës",
            "listes plus que notes",
            "horreur uniquement lumières éteintes",
            "sous-titres toujours",
            "week-end = double séance",
        ],
        ["it-IT"] =
        [
            "",
            "prima il cinema",
            "drammi lenti, espresso veloce",
            "liste infinite",
            "horror solo al buio",
            "resto fino ai titoli",
            "azione se il montaggio tiene",
            "weekend: due film almeno",
        ],
        ["pt-BR"] =
        [
            "",
            "cinema primeiro",
            "drama chuvoso",
            "listas maiores que reviews",
            "terror com luz apagada",
            "fico até o crédito final",
            "ficção científica de escape",
            "fim de semana = duas sessões",
        ],
    };

    private static readonly string[] ListNamesTr =
    [
        "izleme istediklerim",
        "tekrar",
        "En iyi dram",
        "En iyi filmler",
        "korku",
    ];

    private static readonly string[] ListNamesEn =
    [
        "to watch",
        "rewatches",
        "comfort",
        "underrated",
    ];

    public static string PickComment(string locale, Random random)
    {
        var key = NormalizeKey(locale);
        var bank = ShortComments.TryGetValue(key, out var items) ? items : ShortComments["en-US"];
        return bank[random.Next(bank.Length)];
    }

    public static string PickReviewTemplate(string locale, Random random)
    {
        var key = NormalizeKey(locale);
        var bank = ReviewTemplates.TryGetValue(key, out var items) ? items : ReviewTemplates["en-US"];
        return bank[random.Next(bank.Length)];
    }

    /// <summary>Stable per <paramref name="stableKey"/> (bot slug) so bios stay fixed and spread across the bank.</summary>
    public static string? PickBio(string locale, string stableKey)
    {
        var key = NormalizeKey(locale);
        var bank = Bios.TryGetValue(key, out var items) ? items : Bios["en-US"];
        var value = bank[StableIndex(stableKey, bank.Length)];
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static int StableIndex(string key, int length)
    {
        if (length <= 0)
        {
            return 0;
        }

        unchecked
        {
            uint hash = 2166136261;
            foreach (var c in key.AsSpan())
            {
                hash ^= c;
                hash *= 16777619;
            }

            return (int)(hash % (uint)length);
        }
    }

    public static string PickListName(string locale, Random random)
    {
        if (locale.StartsWith("tr", StringComparison.OrdinalIgnoreCase))
        {
            return ListNamesTr[random.Next(ListNamesTr.Length)];
        }

        return ListNamesEn[random.Next(ListNamesEn.Length)];
    }

    private static string NormalizeKey(string locale)
    {
        var trimmed = locale.Trim();
        if (ShortComments.ContainsKey(trimmed))
        {
            return trimmed;
        }

        var prefix = trimmed.Split('-')[0].ToLowerInvariant();
        return prefix switch
        {
            "tr" => "tr-TR",
            "en" => "en-US",
            "de" => "de-DE",
            "ar" => "ar-SA",
            "sv" => "sv-SE",
            "es" => "es-ES",
            "fr" => "fr-FR",
            "it" => "it-IT",
            "pt" => "pt-BR",
            _ => "en-US",
        };
    }
}
