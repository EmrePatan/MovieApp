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
            "sinema benim her şeyim",
            "puanlarım serttir. IMAX > ev",
            "sinema / dizi. puanlarım serttir",
            "Greyfurt severim.",
        ],
        ["en-US"] =
        [
            "",
            "Sci-fi and slow burns.",
            "IMAX > everything",
            "lists > reviews",
        ],
        ["de-DE"] = ["", "Kino und Kaffee.", "Sci-Fi zuerst."],
        ["ar-SA"] = ["", "أقلّدش التقييم.. بس أحب أتكلم عن النهاية", "سينما فقط"],
        ["sv-SE"] = ["", "film och kaffe", "Sci-fi and slow burns. Stockholm."],
        ["es-ES"] = ["", "cine primero", ""],
        ["fr-FR"] = ["", "cinéma d'abord", ""],
        ["it-IT"] = ["", "prima il cinema", ""],
        ["pt-BR"] = ["", "cinema primeiro", ""],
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

    public static string? PickBio(string locale, Random random)
    {
        var key = NormalizeKey(locale);
        var bank = Bios.TryGetValue(key, out var items) ? items : Bios["en-US"];
        var value = bank[random.Next(bank.Length)];
        return string.IsNullOrWhiteSpace(value) ? null : value;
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
