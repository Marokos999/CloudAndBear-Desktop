using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>Jedan način rada ekrana: rezolucija i osvežavanje.</summary>
/// <param name="Hz">Osvežavanje u hercima, zaokruženo (143,98 je 144).</param>
/// <param name="Preferred">Preporučen način: onaj koji ekran sam navodi kao prvi.</param>
public readonly record struct DisplayMode(int Width, int Height, int Hz, bool Preferred = false)
{
    /// <summary>Tekst koji se pamti u podešavanjima, na primer <c>1920x1080@144</c>.</summary>
    public string Key => $"{Width}x{Height}@{Hz}";

    public string Title => $"{Width} × {Height}, {Hz} Hz";

    public static bool TryParse(string? text, out DisplayMode mode)
    {
        mode = default;
        if (text is null) return false;

        var at = text.IndexOf('@');
        var cross = text.IndexOf('x');
        if (at < 0 || cross < 1 || cross > at) return false;

        if (!int.TryParse(text.AsSpan(0, cross), NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(text.AsSpan(cross + 1, at - cross - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var height)
            || !int.TryParse(text.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var hz)
            || width is < 320 or > 16384 || height is < 200 or > 16384 || hz is < 1 or > 1000)
            return false;

        mode = new DisplayMode(width, height, hz);
        return true;
    }
}

/// <summary>Priključen ekran: unutrašnji (laptop) ili spoljni monitor.</summary>
/// <param name="Current">Ključ (<see cref="DisplayMode.Key"/>) načina koji sada radi; null ako nije poznat.</param>
public sealed record DisplayOutput(string Name, bool IsInternal, IReadOnlyList<DisplayMode> Modes, string? Current);

/// <summary>Ekran i razmera. Mod ekrana računara važi posle ponovnog pokretanja desktopa, a spoljnog odmah.</summary>
/// <param name="ScalePercent">Razmera celog desktopa u procentima (100 do 300, korak 25).</param>
/// <param name="PanelMode">Način rada ekrana računara (<see cref="DisplayMode.Key"/>); null = preporučeni.</param>
/// <param name="MonitorMode">Isto za spoljni monitor.</param>
public sealed record DisplaySettings(int ScalePercent = 100, string? PanelMode = null, string? MonitorMode = null)
{
    public const int MinScale = 100, MaxScale = 300, ScaleStep = 25;

    public double Scale => ScalePercent / 100.0;

    public static DisplaySettings Normalize(DisplaySettings d) => d with
    {
        ScalePercent = Math.Clamp((int)Math.Round(d.ScalePercent / (double)ScaleStep) * ScaleStep, MinScale, MaxScale),
        PanelMode = DisplayMode.TryParse(d.PanelMode, out var panel) ? panel.Key : null,
        MonitorMode = DisplayMode.TryParse(d.MonitorMode, out var monitor) ? monitor.Key : null,
    };
}
