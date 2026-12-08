namespace Miploo.Core;

/// <summary>The first-run tour's menu items and the card under the paw, in English and Turkish. Kept apart from
/// <see cref="Key"/> so the main table stays one readable file; looked up the same way
/// (<c>L10n.String(L10n.TourKey.ShowTour)</c>). Port of <c>L10n+Tour.swift</c>, copied verbatim.</summary>
public static partial class L10n
{
    /// <summary>Declaration order is the Swift <c>allCases</c> order.</summary>
    public enum TourKey
    {
        ShowTour,
        SkipTour,
        CardTitle,
        StepCopy,
        StepCopyDetail,
        CopyPrompt,
        Copied,
        CopyPromptHelp,
        StepMake,
        StepMakeDetail,
        StepImport,
        StepImportDetail,
        ImportImage,
        ImportHelp,
        Done,
        DoneHelp,
    }

    /// <summary><c>"tr…"</c> selects Turkish; anything else selects English. <c>null</c> means
    /// <see cref="CurrentLanguage"/>.</summary>
    public static string String(TourKey key, string? language = null) =>
        IsTurkish(language ?? CurrentLanguage) ? TurkishTour(key) : EnglishTour(key);

    private static string EnglishTour(TourKey key) => key switch
    {
        TourKey.ShowTour => "Show Tour",
        TourKey.SkipTour => "Skip Tour",
        TourKey.CardTitle => "Make your own pet",
        TourKey.StepCopy => "Copy the prompt",
        TourKey.StepCopyDetail => "It asks for all eight actions in one image.",
        TourKey.CopyPrompt => "Copy Prompt",
        TourKey.Copied => "Copied",
        TourKey.CopyPromptHelp => "Copies the one-image prompt to the clipboard",
        TourKey.StepMake => "Make it in ChatGPT",
        TourKey.StepMakeDetail => "Attach a photo of your pet, paste the prompt, then download the image at full size.",
        TourKey.StepImport => "Import the image",
        TourKey.StepImportDetail => "Miploo cuts it into frames for you.",
        TourKey.ImportImage => "Import…",
        TourKey.ImportHelp => "Opens the import window and ends the tour",
        TourKey.Done => "Done",
        TourKey.DoneHelp => "Closes this card and ends the tour",
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown tour key."),
    };

    private static string TurkishTour(TourKey key) => key switch
    {
        TourKey.ShowTour => "Tanıtım Turu",
        TourKey.SkipTour => "Turu Atla",
        TourKey.CardTitle => "Kendi petini yap",
        TourKey.StepCopy => "Prompt’u kopyala",
        TourKey.StepCopyDetail => "Sekiz hareketin hepsini tek görselde ister.",
        TourKey.CopyPrompt => "Prompt Kopyala",
        TourKey.Copied => "Kopyalandı",
        TourKey.CopyPromptHelp => "Tek görselli prompt’u panoya kopyalar",
        TourKey.StepMake => "ChatGPT’de üret",
        TourKey.StepMakeDetail => "Petinin fotoğrafını ekle, prompt’u yapıştır, çıkan görseli tam boyutta indir.",
        TourKey.StepImport => "Görseli içe aktar",
        TourKey.StepImportDetail => "Miploo onu senin için karelere ayırır.",
        TourKey.ImportImage => "İçe Aktar…",
        TourKey.ImportHelp => "İçe aktarma penceresini açar ve turu bitirir",
        TourKey.Done => "Bitir",
        TourKey.DoneHelp => "Bu kartı kapatır ve turu bitirir",
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown tour key."),
    };
}
