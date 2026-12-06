using MovieApp.Application.Models.WatchProviders;

namespace MovieApp.Application.Services.CatalogShare;

/// <summary>Copy for the "where to watch in Türkiye" block on public film and series pages (7 languages).</summary>
internal static class CatalogWatchProvidersWebCopy
{
    internal sealed record Copy(
        string Heading,
        string Flatrate,
        string Free,
        string Ads,
        string Rent,
        string Buy);

    private static readonly Dictionary<string, Copy> ByLanguage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new("Where to watch in Türkiye", "Stream", "Free", "Free with ads", "Rent", "Buy"),
        ["tr"] = new("Türkiye'de nerede izlenir", "Abonelikle", "Ücretsiz", "Reklamlı ücretsiz", "Kirala", "Satın al"),
        ["de"] = new("Wo man es in der Türkei sehen kann", "Streaming", "Kostenlos", "Kostenlos mit Werbung", "Leihen", "Kaufen"),
        ["es"] = new("Dónde ver en Turquía", "Streaming", "Gratis", "Gratis con anuncios", "Alquilar", "Comprar"),
        ["fr"] = new("Où regarder en Turquie", "Streaming", "Gratuit", "Gratuit avec pubs", "Louer", "Acheter"),
        ["it"] = new("Dove guardarlo in Turchia", "Streaming", "Gratis", "Gratis con pubblicità", "Noleggia", "Acquista"),
        ["pt"] = new("Onde assistir na Turquia", "Streaming", "Grátis", "Grátis com anúncios", "Alugar", "Comprar"),
    };

    internal static Copy Resolve(string? acceptLanguageHeader)
    {
        var language = CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader);
        return ByLanguage.TryGetValue(language, out var copy) ? copy : ByLanguage["en"];
    }

    internal static string Label(Copy copy, WatchProviderAvailabilityType type) => type switch
    {
        WatchProviderAvailabilityType.Flatrate => copy.Flatrate,
        WatchProviderAvailabilityType.Free => copy.Free,
        WatchProviderAvailabilityType.Ads => copy.Ads,
        WatchProviderAvailabilityType.Rent => copy.Rent,
        WatchProviderAvailabilityType.Buy => copy.Buy,
        _ => copy.Flatrate,
    };
}
