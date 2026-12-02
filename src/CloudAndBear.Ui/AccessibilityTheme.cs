using Avalonia;

namespace CloudAndBear.Ui;

/// <summary>
/// Veličina teksta: osnovne veličine slova iz <c>Tokens.axaml</c> se množe procentom iz Podešavanja. Vrednosti idu u
/// resurse aplikacije, koji imaju prednost nad temom, pa se svi <c>DynamicResource</c> odmah osveže.
/// </summary>
public static class AccessibilityTheme
{
    // slova u prozorima i traci; sat na zaključanom ekranu (96) i naslov ekrana ostaju kakvi jesu
    private static readonly (string Key, double Size)[] Sizes =
        [("FontSizeCaption", 13), ("FontSizeBody", 16), ("FontSizeTitle", 22), ("FontSizeHeadline", 32)];

    public static void Apply(Application? application, int percent)
    {
        if (application is null) return;

        foreach (var (key, size) in Sizes) application.Resources[key] = size * percent / 100.0;
    }
}
