namespace MovieApp.Application.Services.CatalogShare;

internal static class PublicProfileWebCopy
{
    internal sealed record Copy(
        string TitleFormat,
        string Followers,
        string Following,
        string FilmDna,
        string ShelfWatched,
        string ShelfLiked,
        string ShelfWatchlist,
        string ShelfWatching,
        string Movies,
        string Series);

    private static readonly Dictionary<string, Copy> ByLanguage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new("{0} on Movie Cave", "Followers", "Following", "Film DNA", "Watched", "Favorites", "Watchlist", "Watching now", "Movies", "Series"),
        ["tr"] = new("{0} Movie Cave'de", "Takipçi", "Takip", "Film DNA", "İzlenenler", "Favoriler", "İzleme listesi", "İzleniyor", "Film", "Dizi"),
        ["de"] = new("{0} auf Movie Cave", "Follower", "Folgt", "Film-DNA", "Gesehen", "Favoriten", "Watchlist", "Läuft gerade", "Filme", "Serien"),
        ["es"] = new("{0} en Movie Cave", "Seguidores", "Siguiendo", "ADN cinéfilo", "Vistas", "Favoritas", "Por ver", "Viendo", "Películas", "Series"),
        ["fr"] = new("{0} sur Movie Cave", "Abonnés", "Abonnements", "ADN cinéma", "Vus", "Favoris", "À voir", "En cours", "Films", "Séries"),
        ["it"] = new("{0} su Movie Cave", "Follower", "Seguiti", "DNA cinematografico", "Visti", "Preferiti", "Da guardare", "In corso", "Film", "Serie"),
        ["pt"] = new("{0} no Movie Cave", "Seguidores", "Seguindo", "DNA de cinema", "Assistidos", "Favoritos", "Para assistir", "Assistindo", "Filmes", "Séries"),
    };

    internal static Copy Resolve(string? acceptLanguageHeader)
    {
        var language = CatalogShareWebCopy.ResolveLanguageCode(acceptLanguageHeader);
        return ByLanguage.TryGetValue(language, out var copy) ? copy : ByLanguage["en"];
    }

    internal static string ShelfTitle(string key, Copy copy) => key switch
    {
        "watched" => copy.ShelfWatched,
        "liked" => copy.ShelfLiked,
        "watchlist" => copy.ShelfWatchlist,
        "watching" => copy.ShelfWatching,
        _ => key,
    };
}
