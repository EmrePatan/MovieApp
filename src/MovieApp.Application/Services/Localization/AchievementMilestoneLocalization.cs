namespace MovieApp.Application.Services.Localization;

public static class AchievementMilestoneLocalization
{
    private sealed record MilestoneCopy(
        string TitleEn,
        string? DescriptionEn,
        string TitleTr,
        string? DescriptionTr,
        string TitleEs,
        string? DescriptionEs,
        string TitleDe,
        string? DescriptionDe,
        string TitleFr,
        string? DescriptionFr,
        string TitleIt,
        string? DescriptionIt,
        string TitlePtBr,
        string? DescriptionPtBr);

    private static readonly Dictionary<string, MilestoneCopy> CopyById =
        new(StringComparer.Ordinal)
        {
            ["first-movie"] = new(
                "First movie watched", "You started your movie journey.",
                "İlk film izlendi", "Film yolculuğuna başladın.",
                "Primera película vista", "Has comenzado tu viaje cinematográfico.",
                "Erster Film gesehen", "Du hast deine Filmreise begonnen.",
                "Premier film regardé", "Vous avez commencé votre parcours cinéma.",
                "Primo film guardato", "Hai iniziato il tuo viaggio nel cinema.",
                "Primeiro filme assistido", "Você começou sua jornada no cinema."),
            // movies-10 / movies-50 are still emitted by ProfileStatisticsBuilder's own milestone list.
            ["movies-10"] = new(
                "10 movies watched", "A solid start to your catalog.",
                "10 film izlendi", "Kataloğuna sağlam bir başlangıç yaptın.",
                "10 películas vistas", "Un buen comienzo para tu catálogo.",
                "10 Filme gesehen", "Ein solider Start für deine Sammlung.",
                "10 films regardés", "Un bon début pour votre catalogue.",
                "10 film guardati", "Un ottimo inizio per il tuo catalogo.",
                "10 filmes assistidos", "Um começo sólido para o seu catálogo."),
            ["movies-50"] = new(
                "50 movies watched", "You are building a serious watch history.",
                "50 film izlendi", "Ciddi bir izleme geçmişi oluşturuyorsun.",
                "50 películas vistas", "Estás construyendo un historial de visionado serio.",
                "50 Filme gesehen", "Du baust eine ernsthafte Filmhistorie auf.",
                "50 films regardés", "Vous construisez un historique de visionnage solide.",
                "50 film guardati", "Stai costruendo una cronologia di visione seria.",
                "50 filmes assistidos", "Você está construindo um histórico sério de filmes."),
            ["movies-25"] = new(
                "25 movies watched", "A solid start to your catalog.",
                "25 film izlendi", "Kataloğuna sağlam bir başlangıç yaptın.",
                "25 películas vistas", "Un buen comienzo para tu catálogo.",
                "25 Filme gesehen", "Ein solider Start für deine Sammlung.",
                "25 films regardés", "Un bon début pour votre catalogue.",
                "25 film guardati", "Un ottimo inizio per il tuo catalogo.",
                "25 filmes assistidos", "Um começo sólido para o seu catálogo."),
            ["movies-100"] = new(
                "100 movies watched", "A true film lover's collection.",
                "100 film izlendi", "Gerçek bir sinemasever koleksiyonu.",
                "100 películas vistas", "La colección de un auténtico cinéfilo.",
                "100 Filme gesehen", "Die Sammlung eines echten Filmfans.",
                "100 films regardés", "La collection d'un vrai cinéphile.",
                "100 film guardati", "La collezione di un vero cinefilo.",
                "100 filmes assistidos", "A coleção de um verdadeiro cinéfilo."),
            ["episodes-100"] = new(
                "100 episodes watched", "Your series habit is real.",
                "100 bölüm izlendi", "Dizi alışkanlığın gerçek.",
                "100 episodios vistos", "Tu hábito de series es real.",
                "100 Folgen gesehen", "Deine Seriengewohnheit ist echt.",
                "100 épisodes regardés", "Votre habitude des séries est bien réelle.",
                "100 episodi guardati", "La tua abitudine alle serie è reale.",
                "100 episódios assistidos", "Seu hábito de séries é real."),
            ["episodes-500"] = new(
                "500 episodes watched", "A major binge milestone.",
                "500 bölüm izlendi", "Büyük bir maraton kilometre taşı.",
                "500 episodios vistos", "Un hito importante de maratón.",
                "500 Folgen gesehen", "Ein großer Binge-Meilenstein.",
                "500 épisodes regardés", "Une étape majeure de binge-watching.",
                "500 episodi guardati", "Un traguardo importante di maratona.",
                "500 episódios assistidos", "Um marco importante de maratona."),
            ["ratings-10"] = new(
                "10 ratings", "You are shaping your taste profile.",
                "10 puan", "Zevk profilini şekillendiriyorsun.",
                "10 valoraciones", "Estás definiendo tu perfil de gustos.",
                "10 Bewertungen", "Du formst dein Geschmacksprofil.",
                "10 notes", "Vous façonnez votre profil de goûts.",
                "10 valutazioni", "Stai definendo il tuo profilo di gusti.",
                "10 avaliações", "Você está moldando seu perfil de gostos."),
            ["ratings-25"] = new(
                "25 ratings", null,
                "25 puan", null,
                "25 valoraciones", null,
                "25 Bewertungen", null,
                "25 notes", null,
                "25 valutazioni", null,
                "25 avaliações", null),
            ["ratings-50"] = new(
                "50 ratings", "Your rating voice is well established.",
                "50 puan", "Puanlama tarzın oturdu.",
                "50 valoraciones", "Tu estilo de valoración está bien definido.",
                "50 Bewertungen", "Dein Bewertungsstil ist etabliert.",
                "50 notes", "Votre style de notation est bien établi.",
                "50 valutazioni", "Il tuo stile di valutazione è consolidato.",
                "50 avaliações", "Seu estilo de avaliação está bem definido."),
            ["first-show-completed"] = new(
                "First series completed", "You finished every episode of a show.",
                "İlk dizi tamamlandı", "Bir dizinin tüm bölümlerini bitirdin.",
                "Primera serie completada", "Has terminado todos los episodios de una serie.",
                "Erste Serie abgeschlossen", "Du hast jede Folge einer Serie gesehen.",
                "Première série terminée", "Vous avez terminé tous les épisodes d'une série.",
                "Prima serie completata", "Hai finito tutti gli episodi di una serie.",
                "Primeira série concluída", "Você terminou todos os episódios de uma série."),
            ["shows-completed-3"] = new(
                "3 series completed", null,
                "3 dizi tamamlandı", null,
                "3 series completadas", null,
                "3 Serien abgeschlossen", null,
                "3 séries terminées", null,
                "3 serie completate", null,
                "3 séries concluídas", null),
            ["genres-5"] = new(
                "5 genres encountered", null,
                "5 tür keşfedildi", null,
                "5 géneros descubiertos", null,
                "5 Genres entdeckt", null,
                "5 genres découverts", null,
                "5 generi scoperti", null,
                "5 gêneros descobertos", null),
            ["award-ballots-1"] = new(
                "First full ballot", "You picked every category of a ceremony.",
                "İlk eksiksiz oy pusulası", "Bir törenin tüm kategorilerinde tahmin yaptın.",
                "Primera quiniela completa", "Has elegido en todas las categorías de una ceremonia.",
                "Erster vollständiger Tippschein", "Du hast in jeder Kategorie einer Verleihung getippt.",
                "Premier bulletin complet", "Vous avez voté dans toutes les catégories d'une cérémonie.",
                "Prima scheda completa", "Hai scelto in tutte le categorie di una cerimonia.",
                "Primeiro palpite completo", "Você palpitou em todas as categorias de uma cerimônia."),
            ["award-ballots-3"] = new(
                "3 full ballots", "Three ceremonies, every category picked.",
                "3 eksiksiz oy pusulası", "Üç törende tüm kategorilerde tahmin yaptın.",
                "3 quinielas completas", "Tres ceremonias con todas las categorías elegidas.",
                "3 vollständige Tippscheine", "Drei Verleihungen, jede Kategorie getippt.",
                "3 bulletins complets", "Trois cérémonies, toutes les catégories remplies.",
                "3 schede complete", "Tre cerimonie, tutte le categorie scelte.",
                "3 palpites completos", "Três cerimônias com todas as categorias preenchidas."),
            ["award-ballots-6"] = new(
                "6 full ballots", "A regular of the awards season.",
                "6 eksiksiz oy pusulası", "Ödül sezonunun müdavimisin.",
                "6 quinielas completas", "Ya eres habitual de la temporada de premios.",
                "6 vollständige Tippscheine", "Ein Stammgast der Preissaison.",
                "6 bulletins complets", "Un habitué de la saison des prix.",
                "6 schede complete", "Un habitué della stagione dei premi.",
                "6 palpites completos", "Presença garantida na temporada de premiações."),
            ["award-winners-5"] = new(
                "5 winners called", "You called five award winners right.",
                "5 doğru kazanan", "Beş ödülün sahibini doğru bildin.",
                "5 ganadores acertados", "Has acertado cinco premios.",
                "5 Gewinner richtig getippt", "Du hast fünf Preisträger richtig vorhergesagt.",
                "5 lauréats trouvés", "Vous avez deviné cinq lauréats.",
                "5 vincitori indovinati", "Hai indovinato cinque premiati.",
                "5 vencedores acertados", "Você acertou cinco premiados."),
            ["award-winners-15"] = new(
                "15 winners called", "Your predictions are getting sharp.",
                "15 doğru kazanan", "Tahminlerin keskinleşiyor.",
                "15 ganadores acertados", "Tus pronósticos son cada vez más finos.",
                "15 Gewinner richtig getippt", "Deine Tipps werden immer treffsicherer.",
                "15 lauréats trouvés", "Vos pronostics s'affûtent.",
                "15 vincitori indovinati", "I tuoi pronostici si fanno precisi.",
                "15 vencedores acertados", "Seus palpites estão cada vez mais certeiros."),
            ["award-winners-40"] = new(
                "40 winners called", "You read the voters like a book.",
                "40 doğru kazanan", "Seçicilerin aklını okuyorsun.",
                "40 ganadores acertados", "Lees a los votantes como un libro abierto.",
                "40 Gewinner richtig getippt", "Du liest die Jury wie ein Buch.",
                "40 lauréats trouvés", "Les votants n'ont plus de secrets pour vous.",
                "40 vincitori indovinati", "Leggi la giuria come un libro aperto.",
                "40 vencedores acertados", "Você lê os votantes como um livro aberto."),
            ["award-top-1"] = new(
                "Top 10% finish", "You beat 90% of players at a ceremony.",
                "İlk %10", "Bir törende oyuncuların %90'ını geride bıraktın.",
                "Entre el 10% mejor", "Superaste al 90% de los jugadores en una ceremonia.",
                "Unter den besten 10 %", "Du hast bei einer Verleihung 90 % der Spieler geschlagen.",
                "Top 10 %", "Vous avez devancé 90 % des joueurs lors d'une cérémonie.",
                "Nel top 10%", "Hai superato il 90% dei giocatori in una cerimonia.",
                "Entre os 10% melhores", "Você superou 90% dos jogadores em uma cerimônia."),
            ["award-top-3"] = new(
                "3 top 10% finishes", "Among the best, again and again.",
                "3 kez ilk %10", "Defalarca en iyiler arasındasın.",
                "3 veces en el 10% mejor", "Entre los mejores una y otra vez.",
                "3-mal unter den besten 10 %", "Immer wieder unter den Besten.",
                "3 fois dans le top 10 %", "Parmi les meilleurs, encore et encore.",
                "3 volte nel top 10%", "Tra i migliori, ancora e ancora.",
                "3 vezes entre os 10% melhores", "Entre os melhores, de novo e de novo."),
            ["award-perfect-1"] = new(
                "Perfect ballot", "Every category of a ceremony, all correct.",
                "Kusursuz oy pusulası", "Bir törenin tüm kategorilerini doğru bildin.",
                "Quiniela perfecta", "Has acertado todas las categorías de una ceremonia.",
                "Perfekter Tippschein", "Alle Kategorien einer Verleihung richtig.",
                "Bulletin parfait", "Toutes les catégories d'une cérémonie trouvées.",
                "Scheda perfetta", "Tutte le categorie di una cerimonia indovinate.",
                "Palpite perfeito", "Todas as categorias de uma cerimônia certas."),
        };

    public static string GetTitle(string milestoneId, string contentLocale, string fallbackTitle)
    {
        if (!CopyById.TryGetValue(milestoneId, out var copy))
        {
            return fallbackTitle;
        }

        return ResolveTitle(contentLocale, copy, fallbackTitle);
    }

    public static string GetDescription(
        string milestoneId,
        string contentLocale,
        string fallbackDescription)
    {
        if (!CopyById.TryGetValue(milestoneId, out var copy))
        {
            return fallbackDescription;
        }

        return ResolveDescription(contentLocale, copy, fallbackDescription);
    }

    private static string ResolveTitle(string contentLocale, MilestoneCopy copy, string fallback)
    {
        var normalizedLocale = ContentLocaleResolver.Normalize(contentLocale);
        var title = normalizedLocale switch
        {
            ContentLocaleResolver.TurkishTurkey => copy.TitleTr,
            ContentLocaleResolver.SpanishSpain => copy.TitleEs,
            ContentLocaleResolver.GermanGermany => copy.TitleDe,
            ContentLocaleResolver.FrenchFrance => copy.TitleFr,
            ContentLocaleResolver.ItalianItaly => copy.TitleIt,
            ContentLocaleResolver.PortugueseBrazil => copy.TitlePtBr,
            _ => copy.TitleEn,
        };

        return string.IsNullOrWhiteSpace(title) ? fallback : title;
    }

    private static string ResolveDescription(string contentLocale, MilestoneCopy copy, string fallback)
    {
        var normalizedLocale = ContentLocaleResolver.Normalize(contentLocale);
        var description = normalizedLocale switch
        {
            ContentLocaleResolver.TurkishTurkey => copy.DescriptionTr,
            ContentLocaleResolver.SpanishSpain => copy.DescriptionEs,
            ContentLocaleResolver.GermanGermany => copy.DescriptionDe,
            ContentLocaleResolver.FrenchFrance => copy.DescriptionFr,
            ContentLocaleResolver.ItalianItaly => copy.DescriptionIt,
            ContentLocaleResolver.PortugueseBrazil => copy.DescriptionPtBr,
            _ => copy.DescriptionEn,
        };

        return string.IsNullOrWhiteSpace(description) ? fallback : description;
    }
}
