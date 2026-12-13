using System.Globalization;
using System.Text.RegularExpressions;
using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.Notifications;

public static class ReleaseNotificationBodyLocalization
{
    private static readonly Regex LeadingCountPattern = new(@"^(\d+)\b", RegexOptions.CultureInvariant);

    public static string LocalizeBody(
        UserReleaseNotificationType notificationType,
        string? storedBody,
        string contentLocale)
    {
        // For availability alerts the stored body is the list of platform names.
        if (notificationType == UserReleaseNotificationType.WatchlistAvailable)
        {
            return LocalizeAvailability(storedBody, ContentLocaleResolver.Normalize(contentLocale));
        }

        // For date news the stored body is the date itself.
        if (notificationType is UserReleaseNotificationType.ReleaseDateChanged
            or UserReleaseNotificationType.SeasonDateAnnounced)
        {
            return LocalizeDated(notificationType, storedBody, ContentLocaleResolver.Normalize(contentLocale));
        }

        return LocalizeBody(notificationType, ParseEventCount(storedBody), contentLocale);
    }

    public static string LocalizeBody(
        UserReleaseNotificationType notificationType,
        int eventCount,
        string contentLocale)
    {
        var normalizedLocale = ContentLocaleResolver.Normalize(contentLocale);

        if (notificationType is UserReleaseNotificationType.MovieInTheaters
            or UserReleaseNotificationType.MovieDigital
            or UserReleaseNotificationType.Trailer)
        {
            return LocalizeSingle(notificationType, normalizedLocale);
        }

        return normalizedLocale switch
        {
            ContentLocaleResolver.TurkishTurkey => LocalizeTurkish(notificationType, eventCount),
            ContentLocaleResolver.SpanishSpain => LocalizeSpanish(notificationType, eventCount),
            ContentLocaleResolver.GermanGermany => LocalizeGerman(notificationType, eventCount),
            ContentLocaleResolver.FrenchFrance => LocalizeFrench(notificationType, eventCount),
            ContentLocaleResolver.ItalianItaly => LocalizeItalian(notificationType, eventCount),
            ContentLocaleResolver.PortugueseBrazil => LocalizePortugueseBrazil(notificationType, eventCount),
            _ => LocalizeEnglish(notificationType, eventCount),
        };
    }

    private static string LocalizeSingle(UserReleaseNotificationType type, string locale)
    {
        var (theaters, digital, trailer) = locale switch
        {
            ContentLocaleResolver.TurkishTurkey => ("Sinemalarda gösterimde", "Dijitalde yayında", "Yeni fragman"),
            ContentLocaleResolver.SpanishSpain => ("Ya en cines", "Ya en digital", "Nuevo tráiler"),
            ContentLocaleResolver.GermanGermany => ("Jetzt im Kino", "Jetzt digital verfügbar", "Neuer Trailer"),
            ContentLocaleResolver.FrenchFrance => ("Au cinéma", "Disponible en numérique", "Nouvelle bande-annonce"),
            ContentLocaleResolver.ItalianItaly => ("Ora al cinema", "Ora in digitale", "Nuovo trailer"),
            ContentLocaleResolver.PortugueseBrazil => ("Nos cinemas", "Disponível em digital", "Novo trailer"),
            _ => ("Now in theaters", "Now on digital", "New trailer"),
        };

        return type switch
        {
            UserReleaseNotificationType.MovieInTheaters => theaters,
            UserReleaseNotificationType.MovieDigital => digital,
            _ => trailer,
        };
    }

    private static string LocalizeDated(UserReleaseNotificationType type, string? storedDate, string locale)
    {
        var (moved, season, pattern) = locale switch
        {
            ContentLocaleResolver.TurkishTurkey => ("Yeni çıkış tarihi", "Yeni sezon tarihi", "d MMMM yyyy"),
            ContentLocaleResolver.SpanishSpain => ("Nueva fecha de estreno", "Fecha de la nueva temporada", "d 'de' MMMM 'de' yyyy"),
            ContentLocaleResolver.GermanGermany => ("Neuer Starttermin", "Termin der neuen Staffel", "d. MMMM yyyy"),
            ContentLocaleResolver.FrenchFrance => ("Nouvelle date de sortie", "Date de la nouvelle saison", "d MMMM yyyy"),
            ContentLocaleResolver.ItalianItaly => ("Nuova data di uscita", "Data della nuova stagione", "d MMMM yyyy"),
            ContentLocaleResolver.PortugueseBrazil => ("Nova data de lançamento", "Data da nova temporada", "d 'de' MMMM 'de' yyyy"),
            _ => ("New release date", "New season date", "MMMM d, yyyy"),
        };

        var label = type == UserReleaseNotificationType.ReleaseDateChanged ? moved : season;
        return DateOnly.TryParseExact(
            storedDate?.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? $"{label}: {date.ToString(pattern, CultureInfo.GetCultureInfo(locale))}"
            : label;
    }

    private static string LocalizeAvailability(string? platforms, string locale)
    {
        var names = platforms?.Trim() ?? string.Empty;
        return locale switch
        {
            ContentLocaleResolver.TurkishTurkey => $"Listendeki yapım artık platformunda: {names}",
            ContentLocaleResolver.SpanishSpain => $"De tu lista, ya disponible en {names}",
            ContentLocaleResolver.GermanGermany => $"Von deiner Watchlist, jetzt bei {names}",
            ContentLocaleResolver.FrenchFrance => $"De ta liste, désormais sur {names}",
            ContentLocaleResolver.ItalianItaly => $"Dalla tua lista, ora su {names}",
            ContentLocaleResolver.PortugueseBrazil => $"Da sua lista, agora em {names}",
            _ => $"From your watchlist, now on {names}",
        };
    }

    internal static int ParseEventCount(string? storedBody)
    {
        if (string.IsNullOrWhiteSpace(storedBody))
        {
            return 1;
        }

        var match = LeadingCountPattern.Match(storedBody.Trim());
        if (match.Success && int.TryParse(match.Groups[1].Value, out var parsed) && parsed > 0)
        {
            return parsed;
        }

        return 1;
    }

    private static string LocalizeEnglish(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 new episode" : $"{eventCount} new episodes",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "New season premiere" : $"{eventCount} new season premieres",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Now available" : $"{eventCount} releases",
            _ => string.Empty,
        };

    private static string LocalizeTurkish(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 yeni bölüm" : $"{eventCount} yeni bölüm",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "Yeni sezon yayında" : $"{eventCount} yeni sezon",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Şimdi yayında" : $"{eventCount} yeni çıkış",
            _ => string.Empty,
        };

    private static string LocalizeSpanish(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 episodio nuevo" : $"{eventCount} episodios nuevos",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "Estreno de nueva temporada" : $"{eventCount} estrenos de temporada",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Ya disponible" : $"{eventCount} estrenos",
            _ => string.Empty,
        };

    private static string LocalizeGerman(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 neue Folge" : $"{eventCount} neue Folgen",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "Neue Staffel verfügbar" : $"{eventCount} neue Staffeln",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Jetzt verfügbar" : $"{eventCount} neue Veröffentlichungen",
            _ => string.Empty,
        };

    private static string LocalizeFrench(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 nouvel épisode" : $"{eventCount} nouveaux épisodes",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "Nouvelle saison disponible" : $"{eventCount} nouvelles saisons",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Disponible maintenant" : $"{eventCount} nouvelles sorties",
            _ => string.Empty,
        };

    private static string LocalizeItalian(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 nuovo episodio" : $"{eventCount} nuovi episodi",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "Nuova stagione disponibile" : $"{eventCount} nuove stagioni",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Ora disponibile" : $"{eventCount} nuove uscite",
            _ => string.Empty,
        };

    private static string LocalizePortugueseBrazil(UserReleaseNotificationType notificationType, int eventCount) =>
        notificationType switch
        {
            UserReleaseNotificationType.NewEpisodes =>
                eventCount == 1 ? "1 novo episódio" : $"{eventCount} novos episódios",
            UserReleaseNotificationType.NewSeason =>
                eventCount == 1 ? "Nova temporada disponível" : $"{eventCount} novas temporadas",
            UserReleaseNotificationType.MovieReleased =>
                eventCount == 1 ? "Disponível agora" : $"{eventCount} novos lançamentos",
            _ => string.Empty,
        };
}
