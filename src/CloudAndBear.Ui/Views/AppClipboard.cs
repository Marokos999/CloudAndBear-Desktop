using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Međuspremnik koji dele terminal i uređivač teksta. Na uređaju nema sistemskog (nema Wayland-a), pa se tekst
/// pamti i unutar desktopa.
/// </summary>
internal static class AppClipboard
{
    private static string _text = "";

    public static void Set(Visual owner, string text)
    {
        _text = text;
        _ = SetSystemAsync(owner, text);
    }

    public static async Task<string> GetAsync(Visual owner)
    {
        string? text = null;
        try
        {
            if (TopLevel.GetTopLevel(owner)?.Clipboard is { } clipboard) text = await clipboard.TryGetTextAsync();
        }
        catch
        {
            // međuspremnik nedostupan: ide interni
        }

        return text ?? _text;
    }

    private static async Task SetSystemAsync(Visual owner, string text)
    {
        try
        {
            if (TopLevel.GetTopLevel(owner)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
        }
        catch
        {
            // ostaje interni međuspremnik
        }
    }
}
