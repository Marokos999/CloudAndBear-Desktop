using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Međuspremnik koji dele terminal, uređivač teksta i spoljni programi. Na uređaju nema sistemskog (nema Wayland-a
/// sistema), pa se tekst pamti unutar desktopa.
/// </summary>
internal static class AppClipboard
{
    private static string _text = "";

    /// <summary>Kopirano u desktopu (da stigne i do spoljnih programa).</summary>
    public static event Action<string>? Copied;

    /// <summary>Nešto je kopirano, u desktopu ili u spoljnom programu (za istoriju međuspremnika).</summary>
    public static event Action<string>? Stored;

    public static void Set(Visual owner, string text)
    {
        _text = text;
        _ = SetSystemAsync(owner, text);
        Copied?.Invoke(text);
        Stored?.Invoke(text);
    }

    /// <summary>Kopirano u spoljnom programu: pamti se, a ne vraća se programima.</summary>
    public static void Remember(Visual owner, string text)
    {
        _text = text;
        _ = SetSystemAsync(owner, text);
        Stored?.Invoke(text);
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
