using Avalonia;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Proširena radna površina u tačkama slike: ekran računara i monitor jedan pored drugog, poravnati uz vrh. Cela
/// površina se crta jednom, a svaki ekran dobija svoj deo.
/// </summary>
public sealed record ScreenArrangement(PixelSize Total, PixelRect Panel, PixelRect Monitor)
{
    public static ScreenArrangement SideBySide(PixelSize panel, PixelSize monitor, bool monitorOnLeft) => new(
        new PixelSize(panel.Width + monitor.Width, Math.Max(panel.Height, monitor.Height)),
        new PixelRect(monitorOnLeft ? monitor.Width : 0, 0, panel.Width, panel.Height),
        new PixelRect(monitorOnLeft ? 0 : panel.Width, 0, monitor.Width, monitor.Height));

    /// <summary>Monitor iznad ili ispod ekrana računara, poravnati uz levu ivicu.</summary>
    public static ScreenArrangement Stacked(PixelSize panel, PixelSize monitor, bool monitorAbove) => new(
        new PixelSize(Math.Max(panel.Width, monitor.Width), panel.Height + monitor.Height),
        new PixelRect(0, monitorAbove ? monitor.Height : 0, panel.Width, panel.Height),
        new PixelRect(0, monitorAbove ? 0 : panel.Height, monitor.Width, monitor.Height));

    /// <summary>Isti raspored u merama pogleda (za ljusku).</summary>
    public ScreenLayout ToLayout(double scale) => new(Panel.ToRect(scale), Monitor.ToRect(scale));

    /// <summary>Tačka na nekom od ekrana najbliža datoj: miš ne ide u prazninu pored nižeg ekrana ni van ivica.</summary>
    public static Point Clamp(Point point, IReadOnlyList<Rect> screens) => screens
        .Select(s => new Point(Math.Clamp(point.X, s.Left, s.Right - 1), Math.Clamp(point.Y, s.Top, s.Bottom - 1)))
        .MinBy(p => (p.X - point.X) * (p.X - point.X) + (p.Y - point.Y) * (p.Y - point.Y));
}
