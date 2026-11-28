using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Enums;

namespace MovieApp.Application.Services.LibraryImports;

public static class LibraryImportPushText
{
    public static (string Title, string Body) Compose(
        LibraryImportJobStatus reached,
        int count,
        string contentLocale)
    {
        var preview = reached == LibraryImportJobStatus.AwaitingConfirmation;
        return ContentLocaleResolver.Normalize(contentLocale) switch
        {
            ContentLocaleResolver.TurkishTurkey => preview
                ? ("Önizleme hazır", $"Aktarılmaya hazır: {count}. Onaylaman gerekiyor.")
                : ("İçe aktarma tamamlandı", $"Kütüphanene eklenen: {count}."),
            ContentLocaleResolver.SpanishSpain => preview
                ? ("Vista previa lista", $"Listos para importar: {count}. Falta tu confirmación.")
                : ("Importación terminada", $"Añadidos a tu biblioteca: {count}."),
            ContentLocaleResolver.GermanGermany => preview
                ? ("Vorschau bereit", $"Bereit zum Import: {count}. Bitte bestätigen.")
                : ("Import abgeschlossen", $"Zur Bibliothek hinzugefügt: {count}."),
            ContentLocaleResolver.FrenchFrance => preview
                ? ("Aperçu prêt", $"Prêts à importer : {count}. Ta confirmation est requise.")
                : ("Importation terminée", $"Ajoutés à ta bibliothèque : {count}."),
            ContentLocaleResolver.ItalianItaly => preview
                ? ("Anteprima pronta", $"Pronti da importare: {count}. Serve la tua conferma.")
                : ("Importazione completata", $"Aggiunti alla libreria: {count}."),
            ContentLocaleResolver.PortugueseBrazil => preview
                ? ("Prévia pronta", $"Prontos para importar: {count}. Falta confirmar.")
                : ("Importação concluída", $"Adicionados à sua biblioteca: {count}."),
            _ => preview
                ? ("Preview ready", $"Ready to import: {count}. Your confirmation is needed.")
                : ("Import finished", $"Added to your library: {count}."),
        };
    }
}
