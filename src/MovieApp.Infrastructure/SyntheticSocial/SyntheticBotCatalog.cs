namespace MovieApp.Infrastructure.SyntheticSocial;

internal static class SyntheticBotCatalog
{
    public const string EmailDomain = "synthetic.movieapp.local";

    public sealed record BotSeed(
        string Slug,
        string DisplayName,
        string Locale,
        string Tone,
        string RegisterBias,
        string GenreLane,
        int ActiveHourStartUtc,
        int ActiveHourEndUtc,
        bool IsLurker,
        string? Handle = null)
    {
        /// <summary>Public @username. Defaults to <see cref="Slug"/> (email local-part stays on Slug).</summary>
        public string PublicHandle => string.IsNullOrWhiteSpace(Handle) ? Slug : Handle.Trim();
    }

    /// <summary>Fallback only when the catalog has no person profile paths (empty DB / tests).</summary>
    public static string AvatarUrlForSlug(string slug) =>
        $"https://api.dicebear.com/9.x/notionists/png?seed={Uri.EscapeDataString(slug)}&size=128";

    public static string TmdbAvatarUrl(string profilePath)
    {
        var path = profilePath.StartsWith('/') ? profilePath : "/" + profilePath;
        return $"https://image.tmdb.org/t/p/w185{path}";
    }

    /// <summary>Stable TMDB face per slug when paths exist; otherwise Dicebear fallback.</summary>
    public static string ResolveAvatarUrl(string slug, IReadOnlyList<string> profilePaths)
    {
        if (profilePaths.Count == 0)
        {
            return AvatarUrlForSlug(slug);
        }

        return TmdbAvatarUrl(profilePaths[StableIndex(slug, profilePaths.Count)]);
    }

    public static int StableIndex(string key, int length)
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

    /// <summary>Target watched-movie count so follower seals are not all Level 1.</summary>
    public static int DesiredWatchedCount(string slug, bool isLurker)
    {
        if (isLurker)
        {
            return StableIndex(slug, 5) == 0 ? 2 + StableIndex(slug + ":w", 6) : 0;
        }

        // 30–140 → mixes movies tiers (25/100) so levels spread past 1.
        int[] buckets = [30, 40, 55, 80, 110, 140];
        return buckets[StableIndex(slug, buckets.Length)];
    }

    public static int DesiredRatingCount(int watchedCount, string slug)
    {
        if (watchedCount <= 0)
        {
            return 0;
        }

        // Prefer enough ratings for tier 10/25/50 when watches allow.
        var floor = Math.Min(watchedCount, 12 + StableIndex(slug + ":r", 50));
        return Math.Clamp(floor, 1, watchedCount);
    }

    /// <summary>Fixed seed list: first N active, rest lurkers (trimmed by options).</summary>
    public static IReadOnlyList<BotSeed> All { get; } =
    [
        // Active TR-heavy
        new("enessahin", "Enes Şahin", "tr-TR", "casual", "local", "general", 8, 23, false),
        new("merth", "Mert H", "tr-TR", "cinephile", "reviewish", "drama", 10, 22, false),
        new("denizgece", "Deniz Gece", "tr-TR", "hype", "local", "scifi", 12, 2, false),
        new("aylinotes2", "Aylin Notes", "tr-TR", "casual", "typo", "drama", 9, 23, false),
        new("safalfidan27", "Safa Lfidan", "tr-TR", "casual", "neutral", "general", 11, 23, false),
        new("caneyup", "Can Eyüp", "tr-TR", "cinephile", "reviewish", "scifi", 14, 1, false),
        new("varyata", "Varyata", "tr-TR", "dry", "local", "general", 10, 22, false),
        new("seda_ozgur", "Seda Özgür", "tr-TR", "casual", "local", "romance", 12, 23, false),
        new("ali3rsan", "Ali Erşan", "tr-TR", "cinephile", "reviewish", "drama", 15, 2, false),
        new("yusuftapci", "Yusuf Tapci", "tr-TR", "hype", "typo", "action", 9, 23, false),
        new("ahmet35", "Ahmet 35", "tr-TR", "dry", "local", "general", 8, 21, false),
        new("chaplinkubrick", "CHAPLINKUBRICK", "tr-TR", "cinephile", "reviewish", "drama", 16, 3, false),
        new("kemalguler", "Kemal Güler", "tr-TR", "hype", "local", "scifi", 10, 23, false),
        new("berkenk", "Berken K", "tr-TR", "casual", "neutral", "scifi", 11, 22, false),
        new("ufukbasuslu", "Ufuk Basuslu", "tr-TR", "dry", "typo", "general", 13, 23, false),
        new("serkancelik", "Serkan Çelik", "tr-TR", "hype", "local", "action", 9, 22, false),
        new("ismailg", "Ismail G", "tr-TR", "casual", "typo", "scifi", 10, 23, false),
        new("mehmetvarol", "Mehmet Varol", "tr-TR", "dry", "local", "general", 12, 22, false),
        new("turgaybugda", "Turgay Buğda", "tr-TR", "cinephile", "reviewish", "drama", 17, 2, false),
        new("dolares", "Dolares", "tr-TR", "casual", "neutral", "romance", 11, 23, false),
        new("creadigol", "Creadigol", "tr-TR", "casual", "local", "general", 10, 22, false),
        new("greyfurthasan", "Greyfurt Hasan", "tr-TR", "casual", "local", "fantasy", 14, 1, false),
        new("korkukolik", "Korkukolik", "tr-TR", "hype", "local", "horror", 20, 4, false),
        new("sinematalebesi", "Sinema Talebesi", "tr-TR", "cinephile", "reviewish", "drama", 13, 23, false),
        new("jackryantr", "Jack Ryan", "tr-TR", "dry", "neutral", "action", 8, 20, false),

        // EN / EU active
        new("jakerewatch", "Jake Rewatch", "en-US", "hype", "typo", "action", 14, 4, false),
        new("maraframes", "Mara Frames", "en-US", "cinephile", "reviewish", "drama", 15, 3, false),
        new("ghent1", "Ghent", "en-US", "cinephile", "reviewish", "scifi", 12, 2, false),
        new("cmorris632", "C Morris", "en-US", "casual", "typo", "general", 16, 5, false),
        new("and_mikkelsen", "And Mikkelsen", "en-US", "hype", "local", "scifi", 13, 3, false),
        new("lenakino", "Lena Kino", "de-DE", "dry", "reviewish", "drama", 11, 22, false),
        new("martinscorsese", "Martin Scorsese Fan", "en-US", "dry", "local", "drama", 10, 23, false),
        new("nicopicojr", "Nico Pico", "en-US", "casual", "local", "comedy", 15, 4, false),
        new("silentdawn", "Silent Dawn", "en-US", "cinephile", "reviewish", "horror", 18, 5, false),
        new("framesofnick", "Frames of Nick", "en-US", "casual", "neutral", "general", 14, 3, false),

        // AR / SV / more EU
        new("nourafilm", "Noura Film", "ar-SA", "casual", "local", "drama", 12, 23, false),
        new("omarreel", "Omar Reel", "ar-SA", "cinephile", "reviewish", "scifi", 14, 2, false),
        new("eriknatt", "Erik Natt", "sv-SE", "casual", "local", "horror", 16, 2, false),
        new("sofiareel", "Sofia Reel", "sv-SE", "dry", "neutral", "drama", 10, 21, false),
        new("lucasmotion", "Lucas Motion", "es-ES", "casual", "local", "action", 13, 23, false),
        new("clairevue", "Claire Vue", "fr-FR", "cinephile", "reviewish", "drama", 12, 22, false),
        new("marcoframe", "Marco Frame", "it-IT", "casual", "local", "comedy", 11, 23, false),
        new("bialente", "Bia Lente", "pt-BR", "hype", "local", "romance", 14, 2, false),
        new("hannascene", "Hanna Scene", "de-DE", "casual", "typo", "horror", 19, 3, false),
        new("pedrocorte", "Pedro Corte", "pt-BR", "dry", "reviewish", "drama", 15, 1, false),
        new("ameliecut", "Amelie Cut", "fr-FR", "casual", "local", "romance", 10, 22, false),
        new("giuliareel", "Giulia Reel", "it-IT", "cinephile", "neutral", "drama", 12, 23, false),
        new("yasminbox", "Yasmin Box", "ar-SA", "hype", "local", "general", 11, 23, false),
        new("linuswatch", "Linus Watch", "sv-SE", "casual", "typo", "scifi", 13, 1, false),
        new("emrek58", "Emre K", "tr-TR", "casual", "neutral", "general", 9, 22, false),
        new("selinreel", "Selin Reel", "tr-TR", "casual", "local", "romance", 10, 22, false),
        new("burakframe", "Burak Frame", "tr-TR", "hype", "typo", "action", 12, 1, false),
        new("leyla_cut", "Leyla Cut", "tr-TR", "cinephile", "reviewish", "drama", 14, 23, false),
        new("nightowltr", "Night Owl TR", "tr-TR", "dry", "local", "horror", 20, 4, false),
        new("cinecafe42", "Cine Cafe", "en-US", "casual", "neutral", "comedy", 11, 23, false),

        // Lurkers (follow graph filler) — natural names; email slug stays lurkNN
        new("lurk01", "Ayşe Korkmaz", "tr-TR", "casual", "neutral", "general", 0, 23, true, "aysekorkmaz"),
        new("lurk02", "Burak Yılmaz", "tr-TR", "casual", "neutral", "general", 0, 23, true, "burakyilmaz"),
        new("lurk03", "Elif Demir", "tr-TR", "casual", "neutral", "drama", 0, 23, true, "elifdemir"),
        new("lurk04", "Caner Aydın", "tr-TR", "casual", "neutral", "scifi", 0, 23, true, "caneraydin"),
        new("lurk05", "Zeynep Kara", "tr-TR", "casual", "neutral", "horror", 0, 23, true, "zeynepkara"),
        new("lurk06", "Sam Ortiz", "en-US", "casual", "neutral", "general", 0, 23, true, "samortiz"),
        new("lurk07", "Nina Brooks", "en-US", "casual", "neutral", "drama", 0, 23, true, "ninabrooks"),
        new("lurk08", "Chris Lang", "en-US", "casual", "neutral", "comedy", 0, 23, true, "chrislng"),
        new("lurk09", "Jonas Weber", "de-DE", "casual", "neutral", "general", 0, 23, true, "jonasweber"),
        new("lurk10", "Sara Alami", "ar-SA", "casual", "neutral", "general", 0, 23, true, "saraalami"),
        new("lurk11", "Nora Lind", "sv-SE", "casual", "neutral", "general", 0, 23, true, "noralind"),
        new("lurk12", "Diego Ruiz", "es-ES", "casual", "neutral", "general", 0, 23, true, "diegoruiz"),
        new("lurk13", "Camille Roux", "fr-FR", "casual", "neutral", "general", 0, 23, true, "camilleroux"),
        new("lurk14", "Luca Bianchi", "it-IT", "casual", "neutral", "general", 0, 23, true, "lucabianchi"),
        new("lurk15", "Ana Souza", "pt-BR", "casual", "neutral", "general", 0, 23, true, "anasouza"),
        new("lurk16", "Mert Özkan", "tr-TR", "casual", "neutral", "action", 0, 23, true, "mertozkan"),
        new("lurk17", "İrem Çetin", "tr-TR", "casual", "neutral", "romance", 0, 23, true, "iremctn"),
        new("lurk18", "Onur Sağlam", "tr-TR", "casual", "neutral", "fantasy", 0, 23, true, "onursaglam"),
        new("lurk19", "Amy Keller", "en-US", "casual", "neutral", "horror", 0, 23, true, "amykeller"),
        new("lurk20", "Ben Torres", "en-US", "casual", "neutral", "scifi", 0, 23, true, "bentorres"),
        new("lurk21", "Gülşah Arı", "tr-TR", "casual", "neutral", "general", 0, 23, true, "gulsahari"),
        new("lurk22", "Tolga Erdem", "tr-TR", "casual", "neutral", "general", 0, 23, true, "tolgaerdem"),
        new("lurk23", "Pınar Aksoy", "tr-TR", "casual", "neutral", "drama", 0, 23, true, "pinaraksoy"),
        new("lurk24", "Emre Taş", "tr-TR", "casual", "neutral", "scifi", 0, 23, true, "emretas"),
        new("lurk25", "Katie Ng", "en-US", "casual", "neutral", "general", 0, 23, true, "katieng"),
        new("lurk26", "Owen Blake", "en-US", "casual", "neutral", "drama", 0, 23, true, "owenblake"),
        new("lurk27", "Mira Schulz", "de-DE", "casual", "neutral", "horror", 0, 23, true, "miraschulz"),
        new("lurk28", "Huda Nasser", "ar-SA", "casual", "neutral", "drama", 0, 23, true, "hudanasser"),
        new("lurk29", "Erik Holm", "sv-SE", "casual", "neutral", "scifi", 0, 23, true, "erikholm"),
        new("lurk30", "Paula Méndez", "es-ES", "casual", "neutral", "action", 0, 23, true, "paulamendez"),
        new("lurk31", "Hugo Petit", "fr-FR", "casual", "neutral", "romance", 0, 23, true, "hugopetit"),
        new("lurk32", "Giulia Rossi", "it-IT", "casual", "neutral", "comedy", 0, 23, true, "giuliarossi"),
        new("lurk33", "Rafa Lima", "pt-BR", "casual", "neutral", "drama", 0, 23, true, "rafalima"),
        new("lurk34", "Seda Uçar", "tr-TR", "casual", "neutral", "general", 0, 23, true, "sedaucar"),
        new("lurk35", "Kaan Polat", "tr-TR", "casual", "neutral", "general", 0, 23, true, "kaanpolat"),
        new("lurk36", "Nazlı Eren", "tr-TR", "casual", "neutral", "horror", 0, 23, true, "nazlieren"),
        new("lurk37", "Jordan Lee", "en-US", "casual", "neutral", "general", 0, 23, true, "jordanlee"),
        new("lurk38", "Maya Quinn", "en-US", "casual", "neutral", "action", 0, 23, true, "mayaquinn"),
        new("lurk39", "Felix Braun", "de-DE", "casual", "neutral", "drama", 0, 23, true, "felixbraun"),
        new("lurk40", "Layla Hassan", "ar-SA", "casual", "neutral", "general", 0, 23, true, "laylahassan"),
        new("lurk41", "Alice Berg", "sv-SE", "casual", "neutral", "general", 0, 23, true, "aliceberg"),
        new("lurk42", "Barış Kılıç", "tr-TR", "casual", "neutral", "comedy", 0, 23, true, "bariskilic"),
        new("lurk43", "Melis Yurt", "tr-TR", "casual", "neutral", "general", 0, 23, true, "melisyurt"),
        new("lurk44", "Drew Patel", "en-US", "casual", "neutral", "fantasy", 0, 23, true, "drewpatel"),
        new("lurk45", "Sofía Vega", "es-ES", "casual", "neutral", "drama", 0, 23, true, "sofiavega"),
        new("lurk46", "Léon Dubois", "fr-FR", "casual", "neutral", "scifi", 0, 23, true, "leondubois"),
        new("lurk47", "Elena Conti", "it-IT", "casual", "neutral", "general", 0, 23, true, "elenaconti"),
        new("lurk48", "Bruno Costa", "pt-BR", "casual", "neutral", "action", 0, 23, true, "brunocosta"),
        new("lurk49", "Ceren Mutlu", "tr-TR", "casual", "neutral", "romance", 0, 23, true, "cerenmutlu"),
        new("lurk50", "Riley Fox", "en-US", "casual", "neutral", "horror", 0, 23, true, "rileyfox"),
        new("lurk51", "Hakan Sezer", "tr-TR", "casual", "neutral", "general", 0, 23, true, "hakansezer"),
        new("lurk52", "Damla Koç", "tr-TR", "casual", "neutral", "drama", 0, 23, true, "damlakoc"),
        new("lurk53", "Alex Rivera", "en-US", "casual", "neutral", "general", 0, 23, true, "alexrivera"),
        new("lurk54", "Tina Vogt", "de-DE", "casual", "neutral", "general", 0, 23, true, "tinavogt"),
        new("lurk55", "Rami Fadel", "ar-SA", "casual", "neutral", "scifi", 0, 23, true, "ramifadel"),
        new("lurk56", "Vera Nils", "sv-SE", "casual", "neutral", "drama", 0, 23, true, "veranils"),
        new("lurk57", "Volkan Ateş", "tr-TR", "casual", "neutral", "action", 0, 23, true, "volkanates"),
        new("lurk58", "Casey Morgan", "en-US", "casual", "neutral", "comedy", 0, 23, true, "caseymorgan"),
        new("lurk59", "Inés Pardo", "es-ES", "casual", "neutral", "general", 0, 23, true, "inespardo"),
        new("lurk60", "Chloé Martin", "fr-FR", "casual", "neutral", "general", 0, 23, true, "chloemartin"),
        new("lurk61", "Ece Bulut", "tr-TR", "casual", "neutral", "fantasy", 0, 23, true, "ecebulut"),
        new("lurk62", "Serhat İnce", "tr-TR", "casual", "neutral", "general", 0, 23, true, "serhatince"),
        new("lurk63", "Taylor Reed", "en-US", "casual", "neutral", "drama", 0, 23, true, "taylorreed"),
        new("lurk64", "Marco Esposito", "it-IT", "casual", "neutral", "romance", 0, 23, true, "marcoespo"),
        new("lurk65", "Julia Freitas", "pt-BR", "casual", "neutral", "general", 0, 23, true, "juliafreitas"),
        new("lurk66", "Buse Akın", "tr-TR", "casual", "neutral", "horror", 0, 23, true, "buseakin"),
        new("lurk67", "Noah Price", "en-US", "casual", "neutral", "scifi", 0, 23, true, "noahprice"),
        new("lurk68", "Lars Klein", "de-DE", "casual", "neutral", "action", 0, 23, true, "larsklein"),
        new("lurk69", "Maya Farouk", "ar-SA", "casual", "neutral", "drama", 0, 23, true, "mayafarouk"),
        new("lurk70", "Saga Ek", "sv-SE", "casual", "neutral", "general", 0, 23, true, "sagaek"),
        new("lurk71", "Yiğit Sönmez", "tr-TR", "casual", "neutral", "general", 0, 23, true, "yigitsonmez"),
        new("lurk72", "Harper Cole", "en-US", "casual", "neutral", "general", 0, 23, true, "harpercole"),
        new("lurk73", "Marc Soler", "es-ES", "casual", "neutral", "comedy", 0, 23, true, "marcsoler"),
        new("lurk74", "Inès Moreau", "fr-FR", "casual", "neutral", "drama", 0, 23, true, "inesmoreau"),
        new("lurk75", "Aslı Güneş", "tr-TR", "casual", "neutral", "scifi", 0, 23, true, "asligunes"),
        new("lurk76", "Seth Cooper", "en-US", "casual", "neutral", "horror", 0, 23, true, "sethcooper"),
        new("lurk77", "Paolo Greco", "it-IT", "casual", "neutral", "general", 0, 23, true, "paologreco"),
        new("lurk78", "Larissa Dias", "pt-BR", "casual", "neutral", "romance", 0, 23, true, "larissadias"),
        new("lurk79", "Deniz Uslu", "tr-TR", "casual", "neutral", "drama", 0, 23, true, "denizuslu"),
        new("lurk80", "Jamie West", "en-US", "casual", "neutral", "action", 0, 23, true, "jamiewest"),
        new("lurk81", "Anja Meyer", "de-DE", "casual", "neutral", "scifi", 0, 23, true, "anjameyer"),
        new("lurk82", "Omar Khalil", "ar-SA", "casual", "neutral", "general", 0, 23, true, "omarkhalil"),
        new("lurk83", "Liv Åström", "sv-SE", "casual", "neutral", "horror", 0, 23, true, "livastrom"),
        new("lurk84", "Furkan Öz", "tr-TR", "casual", "neutral", "general", 0, 23, true, "furkanoz"),
        new("lurk85", "Elena Ward", "en-US", "casual", "neutral", "drama", 0, 23, true, "elenaward"),
        new("lurk86", "Iván Castro", "es-ES", "casual", "neutral", "scifi", 0, 23, true, "ivancastro"),
        new("lurk87", "Noémie Blanc", "fr-FR", "casual", "neutral", "action", 0, 23, true, "noemieblanc"),
        new("lurk88", "Tuğçe Arslan", "tr-TR", "casual", "neutral", "comedy", 0, 23, true, "tugcearslan"),
        new("lurk89", "Quinn Hayes", "en-US", "casual", "neutral", "fantasy", 0, 23, true, "quinnhayes"),
        new("lurk90", "Chiara Moretti", "it-IT", "casual", "neutral", "drama", 0, 23, true, "chiaramoretti"),
        new("lurk91", "Pedro Nunes", "pt-BR", "casual", "neutral", "general", 0, 23, true, "pedronunes"),
        new("lurk92", "Rabia Şen", "tr-TR", "casual", "neutral", "horror", 0, 23, true, "rabiasen"),
        new("lurk93", "Miles Grant", "en-US", "casual", "neutral", "general", 0, 23, true, "milesgrant"),
        new("lurk94", "Lea Hoffmann", "de-DE", "casual", "neutral", "drama", 0, 23, true, "leahoffmann"),
        new("lurk95", "Yusuf Mansour", "ar-SA", "casual", "neutral", "action", 0, 23, true, "yusufmansour"),
    ];

    public static string EmailForSlug(string slug) => $"{slug}@{EmailDomain}";
}
