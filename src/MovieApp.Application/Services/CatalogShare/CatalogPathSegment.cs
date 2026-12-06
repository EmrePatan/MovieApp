using System.Globalization;
using System.Text;

namespace MovieApp.Application.Services.CatalogShare;

/// <summary>
/// Readable catalog path segment: <c>interstellar-2014-&lt;id&gt;</c>. The id is the catalog GUID as 22
/// base64url characters, so a page resolves from the id alone and the slug is cosmetic. A bare GUID
/// segment stays valid (old shared links) and is redirected to the canonical segment by the endpoint.
/// </summary>
public static class CatalogPathSegment
{
    private const int EncodedIdLength = 22;
    private const int MaxSlugLength = 60;

    private static readonly Dictionary<char, string> Transliterations = new()
    {
        ['ı'] = "i", ['ß'] = "ss", ['ø'] = "o", ['đ'] = "d", ['ł'] = "l",
        ['æ'] = "ae", ['œ'] = "oe", ['þ'] = "th", ['ð'] = "d",
    };

    public static string EncodeId(Guid id) =>
        Convert.ToBase64String(id.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryDecodeId(string encoded, out Guid id)
    {
        id = Guid.Empty;
        if (encoded.Length != EncodedIdLength)
        {
            return false;
        }

        var base64 = encoded.Replace('-', '+').Replace('_', '/') + "==";
        var bytes = new byte[16];
        if (!Convert.TryFromBase64String(base64, bytes, out var written) || written != 16)
        {
            return false;
        }

        id = new Guid(bytes);
        return true;
    }

    public static string Slugify(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(title.Length);
        foreach (var character in title.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(character);
            if (Transliterations.TryGetValue(lower, out var replacement))
            {
                builder.Append(replacement);
            }
            else if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(lower);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > MaxSlugLength)
        {
            var cut = slug.LastIndexOf('-', MaxSlugLength);
            slug = (cut > 0 ? slug[..cut] : slug[..MaxSlugLength]).Trim('-');
        }

        return slug;
    }

    /// <summary>Title and year are optional: an empty slug (for example a non-Latin title) leaves <c>year-id</c> or just the id.</summary>
    public static string Build(string? title, int? year, Guid id)
    {
        var parts = new List<string>(3);
        var slug = Slugify(title);
        if (slug.Length > 0)
        {
            parts.Add(slug);
        }

        if (year is > 0)
        {
            parts.Add(year.Value.ToString(CultureInfo.InvariantCulture));
        }

        parts.Add(EncodeId(id));
        return string.Join('-', parts);
    }

    /// <summary>Accepts a bare GUID or <c>[slug-][year-]id22</c>. The id is the last 22 characters.</summary>
    public static bool TryParseId(string? segment, out Guid id)
    {
        id = Guid.Empty;
        if (string.IsNullOrWhiteSpace(segment))
        {
            return false;
        }

        if (Guid.TryParse(segment, out id))
        {
            return id != Guid.Empty;
        }

        if (segment.Length < EncodedIdLength)
        {
            return false;
        }

        if (segment.Length > EncodedIdLength && segment[segment.Length - EncodedIdLength - 1] != '-')
        {
            return false;
        }

        return TryDecodeId(segment[^EncodedIdLength..], out id) && id != Guid.Empty;
    }
}
