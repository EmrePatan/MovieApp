using System.Globalization;
using MovieApp.Application.Services.Localization;

namespace MovieApp.Application.Services.WeeklyDigest;

/// <summary>Push title, body and tap target of the weekly recap, in the device's content locale.</summary>
public static class WeeklyDigestText
{
    /// <summary>Watched counts below this are left out: "1 view" reads oddly and says little.</summary>
    private const int MinWatchedToMention = 2;

    private sealed record Strings(
        string Title,
        string DayOne,
        string DayMany,
        string LeavesOne,
        string LeavesMany,
        string EpisodesOneShowOne,
        string EpisodesOneShowMany,
        string EpisodesManyShows,
        string Watched);

    private static readonly Strings English = new(
        "Your weekly recap",
        "1 day",
        "{n} days",
        "{name} from your list leaves {service} in {days}.",
        "{name} and {more} more from your list are leaving platforms soon.",
        "{show} has 1 new episode.",
        "{show} has {n} new episodes.",
        "{n} new episodes in the shows you follow.",
        "You logged {n} views this week.");

    private static readonly Dictionary<string, Strings> ByLocale = new()
    {
        [ContentLocaleResolver.EnglishUnitedStates] = English,
        [ContentLocaleResolver.TurkishTurkey] = new(
            "Haftalık özetin",
            "1 gün",
            "{n} gün",
            "Listendeki {name}, {days} içinde {service} platformundan kalkıyor.",
            "Listendeki {name} ve {more} yapım daha yakında platformlardan kalkıyor.",
            "{show} için 1 yeni bölüm var.",
            "{show} için {n} yeni bölüm var.",
            "Takip ettiğin dizilerde {n} yeni bölüm var.",
            "Bu hafta {n} izleme kaydettin."),
        [ContentLocaleResolver.SpanishSpain] = new(
            "Tu resumen semanal",
            "1 día",
            "{n} días",
            "{name}, de tu lista, sale de {service} en {days}.",
            "{name} y {more} más de tu lista saldrán pronto de las plataformas.",
            "{show} tiene 1 episodio nuevo.",
            "{show} tiene {n} episodios nuevos.",
            "{n} episodios nuevos en las series que sigues.",
            "Esta semana registraste {n} visualizaciones."),
        [ContentLocaleResolver.GermanGermany] = new(
            "Deine Wochenübersicht",
            "1 Tag",
            "{n} Tagen",
            "{name} von deiner Liste verlässt {service} in {days}.",
            "{name} und {more} weitere von deiner Liste verlassen bald die Plattformen.",
            "{show} hat 1 neue Folge.",
            "{show} hat {n} neue Folgen.",
            "{n} neue Folgen bei den Serien, denen du folgst.",
            "Diese Woche hast du {n} Sichtungen eingetragen."),
        [ContentLocaleResolver.FrenchFrance] = new(
            "Ton récap de la semaine",
            "1 jour",
            "{n} jours",
            "{name}, de ta liste, quitte {service} dans {days}.",
            "{name} et {more} autres de ta liste quittent bientôt les plateformes.",
            "{show} a 1 nouvel épisode.",
            "{show} a {n} nouveaux épisodes.",
            "{n} nouveaux épisodes dans les séries que tu suis.",
            "Cette semaine, tu as enregistré {n} visionnages."),
        [ContentLocaleResolver.ItalianItaly] = new(
            "Il tuo riepilogo settimanale",
            "1 giorno",
            "{n} giorni",
            "{name}, dalla tua lista, lascia {service} tra {days}.",
            "{name} e altri {more} della tua lista lasciano presto le piattaforme.",
            "{show} ha 1 nuovo episodio.",
            "{show} ha {n} nuovi episodi.",
            "{n} nuovi episodi nelle serie che segui.",
            "Questa settimana hai registrato {n} visioni."),
        [ContentLocaleResolver.PortugueseBrazil] = new(
            "Seu resumo semanal",
            "1 dia",
            "{n} dias",
            "{name}, da sua lista, sai de {service} em {days}.",
            "{name} e mais {more} da sua lista saem em breve das plataformas.",
            "{show} tem 1 novo episódio.",
            "{show} tem {n} novos episódios.",
            "{n} novos episódios nas séries que você segue.",
            "Nesta semana você registrou {n} visualizações."),
    };

    public static string Title(string contentLocale) => Pick(contentLocale).Title;

    public static string Body(WeeklyDigestPayload payload, string contentLocale)
    {
        var strings = Pick(contentLocale);
        var sentences = new List<string>(3);

        if (payload.LeavingCount > 0 && payload.Leaving is { } leaving)
        {
            var days = leaving.Days <= 1
                ? strings.DayOne
                : Fill(strings.DayMany, ("n", leaving.Days.ToString(CultureInfo.InvariantCulture)));

            sentences.Add(payload.LeavingCount == 1
                ? Fill(strings.LeavesOne, ("name", leaving.Name), ("service", leaving.Service), ("days", days))
                : Fill(
                    strings.LeavesMany,
                    ("name", leaving.Name),
                    ("more", (payload.LeavingCount - 1).ToString(CultureInfo.InvariantCulture))));
        }

        if (payload.EpisodeCount > 0)
        {
            var count = payload.EpisodeCount.ToString(CultureInfo.InvariantCulture);
            if (payload.Show is { } show)
            {
                sentences.Add(payload.EpisodeCount == 1
                    ? Fill(strings.EpisodesOneShowOne, ("show", show.Name))
                    : Fill(strings.EpisodesOneShowMany, ("show", show.Name), ("n", count)));
            }
            else
            {
                sentences.Add(Fill(strings.EpisodesManyShows, ("n", count)));
            }
        }

        if (payload.NewsCount > 0)
        {
            sentences.Add(Fill(News(contentLocale), ("n", payload.NewsCount.ToString(CultureInfo.InvariantCulture))));
        }

        if (payload.Watched >= MinWatchedToMention)
        {
            sentences.Add(Fill(strings.Watched, ("n", payload.Watched.ToString(CultureInfo.InvariantCulture))));
        }

        return string.Join(' ', sentences);
    }

    /// <summary>
    /// Where a tap opens: one leaving title goes to that title, several to the leaving-soon list, new
    /// episodes of one show to that show, otherwise to the upcoming list.
    /// </summary>
    public static (string Target, Guid? Id) Target(WeeklyDigestPayload payload)
    {
        if (payload.LeavingCount == 1 && payload.Leaving is { } leaving)
        {
            return (leaving.Type == "movie" ? "movie" : "tv", leaving.Id);
        }

        if (payload.LeavingCount > 1)
        {
            return ("leaving-soon", null);
        }

        if (payload.EpisodeShowCount == 1 && payload.Show is { } show)
        {
            return ("tv", show.Id);
        }

        return ("upcoming", null);
    }

    /// <summary>Alerts the daily limit held back. The count keeps the wording free of singular forms.</summary>
    private static string News(string contentLocale) =>
        ContentLocaleResolver.Normalize(contentLocale) switch
        {
            ContentLocaleResolver.TurkishTurkey => "Bildirim kutunda bekleyen haber sayısı: {n}.",
            ContentLocaleResolver.SpanishSpain => "Novedades sin enviar en tu bandeja: {n}.",
            ContentLocaleResolver.GermanGermany => "Weitere Neuigkeiten in deinem Postfach: {n}.",
            ContentLocaleResolver.FrenchFrance => "Autres nouveautés dans tes notifications : {n}.",
            ContentLocaleResolver.ItalianItaly => "Altre novità nelle tue notifiche: {n}.",
            ContentLocaleResolver.PortugueseBrazil => "Outras novidades nas suas notificações: {n}.",
            _ => "More updates waiting in your notifications: {n}.",
        };

    private static Strings Pick(string contentLocale) =>
        ByLocale.GetValueOrDefault(ContentLocaleResolver.Normalize(contentLocale), English);

    private static string Fill(string template, params (string Key, string Value)[] values)
    {
        foreach (var (key, value) in values)
        {
            template = template.Replace("{" + key + "}", value, StringComparison.Ordinal);
        }

        return template;
    }
}
