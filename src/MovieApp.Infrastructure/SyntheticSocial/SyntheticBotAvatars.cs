namespace MovieApp.Infrastructure.SyntheticSocial;

internal enum SyntheticAvatarGender
{
    Male,
    Female,
    Neutral,
}

internal enum SyntheticAvatarKind
{
    PersonFace,
    MoviePoster,
    TvPoster,
    Scenic,
}

internal readonly record struct SyntheticAvatarPools(
    IReadOnlyList<string> MalePersonPaths,
    IReadOnlyList<string> FemalePersonPaths,
    IReadOnlyList<string> MoviePosterPaths,
    IReadOnlyList<string> TvPosterPaths);

/// <summary>
/// Mixed avatars: gendered faces, movie/TV posters, nature/animal stills.
/// </summary>
internal static class SyntheticBotAvatars
{
    private static readonly HashSet<string> FemaleFirstNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "ayşe", "ayse", "elif", "zeynep", "seda", "selin", "leyla", "irem", "gülşah", "gulsah",
        "pınar", "pinar", "nazlı", "nazli", "melis", "ceren", "damla", "ece", "buse", "aslı", "asli",
        "tuğçe", "tugce", "rabia", "mara", "lena", "noura", "sofia", "sofía", "claire", "bia", "hanna",
        "amelie", "amélie", "giulia", "yasmin", "nina", "sara", "nora", "camille", "ana", "amy", "katie",
        "mira", "huda", "paula", "elena", "maya", "ines", "inés", "chloé", "chloe", "julia", "harper",
        "larissa", "anja", "liv", "lea", "noémie", "noemie", "chiara", "tina", "vera", "alice", "layla",
        "aylin",
    };

    private static readonly HashSet<string> MaleFirstNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "enes", "mert", "can", "ali", "yusuf", "ahmet", "kemal", "berken", "ufuk", "serkan", "ismail",
        "mehmet", "turgay", "hasan", "jack", "jake", "omar", "erik", "lucas", "marco", "pedro", "linus",
        "emre", "burak", "onur", "tolga", "kaan", "hakan", "volkan", "serhat", "yiğit", "yigit", "furkan",
        "barış", "baris", "caner", "jonas", "diego", "luca", "ben", "owen", "hugo", "rafa", "felix",
        "bruno", "noah", "lars", "seth", "paolo", "marc", "ivan", "iván", "miles", "chris", "sam",
        "nicopico", "nico", "martin", "ghent", "nick", "and",
    };

    private static readonly HashSet<string> NeutralOrAmbiguous = new(StringComparer.OrdinalIgnoreCase)
    {
        "deniz", "jordan", "alex", "casey", "riley", "quinn", "jamie", "taylor", "drew", "varyata",
        "dolares", "creadigol", "chaplinkubrick", "silent", "night", "cine", "safa", "ghent", "frames",
    };

    private static readonly string[] ScenicTags =
    [
        "nature", "forest", "ocean", "mountain", "animal", "cat", "dog", "bird", "landscape", "sunset",
    ];

    public static SyntheticAvatarGender InferGender(string displayName)
    {
        var first = FirstToken(displayName);
        if (first.Length == 0)
        {
            return SyntheticAvatarGender.Neutral;
        }

        if (NeutralOrAmbiguous.Contains(first))
        {
            return SyntheticAvatarGender.Neutral;
        }

        if (FemaleFirstNames.Contains(first))
        {
            return SyntheticAvatarGender.Female;
        }

        if (MaleFirstNames.Contains(first))
        {
            return SyntheticAvatarGender.Male;
        }

        // Trailing soft vowels common in TR/Romance female given names.
        if (first.EndsWith('a') || first.EndsWith('e') || first.EndsWith('ı') || first.EndsWith('i'))
        {
            if (first.EndsWith("er", StringComparison.Ordinal)
                || first.EndsWith("ar", StringComparison.Ordinal)
                || first.EndsWith("an", StringComparison.Ordinal))
            {
                return SyntheticAvatarGender.Neutral;
            }
        }

        return SyntheticAvatarGender.Neutral;
    }

    public static SyntheticAvatarKind PickKind(string slug, SyntheticAvatarGender gender)
    {
        // Neutral bots skip faces — posters/scenic only (avoids wrong-gender stills).
        if (gender == SyntheticAvatarGender.Neutral)
        {
            return (SyntheticBotCatalog.StableIndex(slug + ":kind", 3) switch
            {
                0 => SyntheticAvatarKind.MoviePoster,
                1 => SyntheticAvatarKind.TvPoster,
                _ => SyntheticAvatarKind.Scenic,
            });
        }

        return SyntheticBotCatalog.StableIndex(slug + ":kind", 5) switch
        {
            0 or 1 => SyntheticAvatarKind.PersonFace,
            2 => SyntheticAvatarKind.MoviePoster,
            3 => SyntheticAvatarKind.TvPoster,
            _ => SyntheticAvatarKind.Scenic,
        };
    }

    public static string ResolveUrl(string slug, string displayName, SyntheticAvatarPools pools)
    {
        var gender = InferGender(displayName);
        var kind = PickKind(slug, gender);

        return kind switch
        {
            SyntheticAvatarKind.PersonFace => ResolveFace(slug, gender, pools),
            SyntheticAvatarKind.MoviePoster => ResolvePathOrFallback(
                slug,
                pools.MoviePosterPaths,
                pools.TvPosterPaths,
                ScenicUrl(slug)),
            SyntheticAvatarKind.TvPoster => ResolvePathOrFallback(
                slug,
                pools.TvPosterPaths,
                pools.MoviePosterPaths,
                ScenicUrl(slug)),
            _ => ScenicUrl(slug),
        };
    }

    public static SyntheticAvatarGender InferPersonGender(string personName) =>
        InferGender(personName);

    private static string ResolveFace(string slug, SyntheticAvatarGender gender, SyntheticAvatarPools pools)
    {
        var paths = gender == SyntheticAvatarGender.Female
            ? pools.FemalePersonPaths
            : pools.MalePersonPaths;

        if (paths.Count > 0)
        {
            return SyntheticBotCatalog.TmdbAvatarUrl(paths[SyntheticBotCatalog.StableIndex(slug, paths.Count)]);
        }

        // Gendered photoreal fallback when catalog people are missing/unclassified.
        var n = SyntheticBotCatalog.StableIndex(slug + ":ru", 99);
        var folder = gender == SyntheticAvatarGender.Female ? "women" : "men";
        return $"https://randomuser.me/api/portraits/{folder}/{n}.jpg";
    }

    private static string ResolvePathOrFallback(
        string slug,
        IReadOnlyList<string> primary,
        IReadOnlyList<string> secondary,
        string scenicFallback)
    {
        if (primary.Count > 0)
        {
            return SyntheticBotCatalog.TmdbAvatarUrl(primary[SyntheticBotCatalog.StableIndex(slug, primary.Count)]);
        }

        if (secondary.Count > 0)
        {
            return SyntheticBotCatalog.TmdbAvatarUrl(secondary[SyntheticBotCatalog.StableIndex(slug, secondary.Count)]);
        }

        return scenicFallback;
    }

    private static string ScenicUrl(string slug)
    {
        var tag = ScenicTags[SyntheticBotCatalog.StableIndex(slug + ":scenic", ScenicTags.Length)];
        var lockId = SyntheticBotCatalog.StableIndex(slug + ":lock", 10_000);
        return $"https://loremflickr.com/200/200/{tag}?lock={lockId}";
    }

    private static string FirstToken(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return string.Empty;
        }

        var span = displayName.AsSpan().Trim();
        var space = span.IndexOf(' ');
        var token = space < 0 ? span : span[..space];
        // Strip punctuation / digits from handles like "Ahmet 35"
        Span<char> buffer = stackalloc char[token.Length];
        var len = 0;
        foreach (var c in token)
        {
            if (char.IsLetter(c) || c is '\'' or '-')
            {
                buffer[len++] = c;
            }
        }

        return len == 0 ? string.Empty : new string(buffer[..len]);
    }
}
