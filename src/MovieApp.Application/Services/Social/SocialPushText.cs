using MovieApp.Application.Services.Localization;

namespace MovieApp.Application.Services.Social;

/// <summary>Localized push body for each social notification type ("{actor}" is the push title).</summary>
public static class SocialPushText
{
    public const string ActivityLike = "ActivityLike";
    public const string CommentLike = "CommentLike";
    public const string NewComment = "NewComment";
    public const string CommentReply = "CommentReply";
    public const string NewFollower = "NewFollower";
    public const string FollowRequest = "FollowRequest";
    public const string FollowAccepted = "FollowAccepted";
    public const string WatchlistInvite = "WatchlistInvite";
    public const string WatchlistInviteAccepted = "WatchlistInviteAccepted";
    public const string WatchlistItemAdded = "WatchlistItemAdded";
    public const string PickedTogetherNamed = "PickedTogetherNamed";

    public static string? Compose(string notificationType, string? deviceLocale)
    {
        var locale = string.IsNullOrWhiteSpace(deviceLocale)
            ? ContentLocaleResolver.EnglishUnitedStates
            : ContentLocaleResolver.Normalize(deviceLocale);

        return notificationType switch
        {
            ActivityLike => Pick(locale, "liked your post", "paylaşımını beğendi", "le gustó tu publicación",
                "gefällt dein Beitrag", "a aimé votre publication", "ha messo mi piace al tuo post",
                "curtiu sua publicação"),
            CommentLike => Pick(locale, "liked your comment", "yorumunu beğendi", "le gustó tu comentario",
                "gefällt dein Kommentar", "a aimé votre commentaire", "ha messo mi piace al tuo commento",
                "curtiu seu comentário"),
            NewComment => Pick(locale, "commented on your post", "paylaşımına yorum yaptı",
                "comentó tu publicación", "hat deinen Beitrag kommentiert", "a commenté votre publication",
                "ha commentato il tuo post", "comentou na sua publicação"),
            CommentReply => Pick(locale, "replied to your comment", "yorumuna yanıt verdi",
                "respondió a tu comentario", "hat auf deinen Kommentar geantwortet",
                "a répondu à votre commentaire", "ha risposto al tuo commento", "respondeu ao seu comentário"),
            NewFollower => Pick(locale, "started following you", "seni takip etmeye başladı",
                "empezó a seguirte", "folgt dir jetzt", "a commencé à vous suivre", "ha iniziato a seguirti",
                "começou a seguir você"),
            FollowRequest => Pick(locale, "wants to follow you", "seni takip etmek istiyor",
                "quiere seguirte", "möchte dir folgen", "souhaite vous suivre", "vuole seguirti",
                "quer seguir você"),
            FollowAccepted => Pick(locale, "accepted your follow request", "takip isteğini kabul etti",
                "aceptó tu solicitud de seguimiento", "hat deine Folgeanfrage angenommen",
                "a accepté votre demande d'abonnement", "ha accettato la tua richiesta di follow",
                "aceitou seu pedido para seguir"),
            WatchlistInvite => Pick(locale, "invited you to a shared list", "seni ortak bir listeye davet etti",
                "te invitó a una lista compartida", "hat dich zu einer gemeinsamen Liste eingeladen",
                "vous a invité à une liste partagée", "ti ha invitato a una lista condivisa",
                "convidou você para uma lista compartilhada"),
            WatchlistInviteAccepted => Pick(locale, "joined your shared list", "ortak listene katıldı",
                "se unió a tu lista compartida", "ist deiner gemeinsamen Liste beigetreten",
                "a rejoint votre liste partagée", "si è unito alla tua lista condivisa",
                "entrou na sua lista compartilhada"),
            WatchlistItemAdded => Pick(locale, "added titles to your shared list", "ortak listenize yapım ekledi",
                "añadió títulos a vuestra lista compartida", "hat Titel zu eurer gemeinsamen Liste hinzugefügt",
                "a ajouté des titres à votre liste partagée", "ha aggiunto titoli alla vostra lista condivisa",
                "adicionou títulos à lista compartilhada de vocês"),
            PickedTogetherNamed => Pick(locale, "shared your pick together and named you",
                "birlikte seçiminizi adınla paylaştı", "compartió vuestra elección y te nombró",
                "hat eure gemeinsame Wahl geteilt und dich genannt",
                "a partagé votre choix commun en vous citant",
                "ha condiviso la vostra scelta con il tuo nome",
                "compartilhou a escolha de vocês com seu nome"),
            _ => null,
        };
    }

    private static string Pick(
        string locale, string en, string tr, string es, string de, string fr, string it, string pt) =>
        locale switch
        {
            ContentLocaleResolver.TurkishTurkey => tr,
            ContentLocaleResolver.SpanishSpain => es,
            ContentLocaleResolver.GermanGermany => de,
            ContentLocaleResolver.FrenchFrance => fr,
            ContentLocaleResolver.ItalianItaly => it,
            ContentLocaleResolver.PortugueseBrazil => pt,
            _ => en,
        };
}
