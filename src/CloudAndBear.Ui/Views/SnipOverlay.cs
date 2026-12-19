using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Biranje dela ekrana za snimak (kao u Windowsu i Ubuntuu): preko svega stoji zamrznuta slika ekrana, zatamnjena, a
/// mišem se prevlači pravougaonik koji ostaje svetao. Puštanje dugmeta javlja izbor, Escape ili desni klik odustaju.
/// </summary>
public sealed class SnipOverlay : Control
{
    /// <summary>Manji izbor od ovoga je slučajan klik: biranje ostaje otvoreno.</summary>
    public const double MinSide = 4;

    private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));

    private Bitmap? _frozen;
    private Point? _from;
    private Point _to;

    public SnipOverlay()
    {
        Focusable = true;
        IsVisible = false;
    }

    /// <summary>Izabran deo zamrznute slike (u merama desktopa). Slika važi do <see cref="Close"/>.</summary>
    public event Action<Bitmap, Rect>? Selected;

    public event Action? Cancelled;

    public bool IsOpen => _frozen is not null;

    /// <summary>Pravougaonik koji se trenutno prevlači.</summary>
    public Rect? Selection => _from is { } from
        ? new Rect(Math.Min(from.X, _to.X), Math.Min(from.Y, _to.Y), Math.Abs(from.X - _to.X), Math.Abs(from.Y - _to.Y))
        : null;

    public void Open(Bitmap frozen)
    {
        _frozen?.Dispose();
        _frozen = frozen;
        _from = null;
        IsVisible = true;
        InvalidateVisual();
        Focus();
    }

    public void Close()
    {
        _frozen?.Dispose();
        _frozen = null;
        _from = null;
        IsVisible = false;
    }

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size);
        if (_frozen is null) return;

        context.DrawImage(_frozen, all);
        if (Selection is not { Width: > 0, Height: > 0 } area)
        {
            context.DrawRectangle(Dim, null, all);
            var hint = Text("Prevuci mišem deo ekrana koji snimaš. Escape odustaje.", 15);
            context.DrawText(hint, new Point((all.Width - hint.Width) / 2, all.Height / 3));
            return;
        }

        // zatamnjeno je sve osim izbora
        context.DrawRectangle(Dim, null, new Rect(0, 0, all.Width, area.Top));
        context.DrawRectangle(Dim, null, new Rect(0, area.Bottom, all.Width, all.Height - area.Bottom));
        context.DrawRectangle(Dim, null, new Rect(0, area.Top, area.Left, area.Height));
        context.DrawRectangle(Dim, null, new Rect(area.Right, area.Top, all.Width - area.Right, area.Height));
        context.DrawRectangle(null, new Pen(this.FindResource("AccentBrush") as IBrush ?? Brushes.White), area);

        var size = Text($"{Math.Round(area.Width)} × {Math.Round(area.Height)}", 12);
        var above = area.Top - size.Height - 4;
        context.DrawText(size, new Point(area.Left, above >= 0 ? above : area.Top + 4));
    }

    private FormattedText Text(string text, double size) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this)), size, Brushes.White);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        e.Handled = true;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            Cancelled?.Invoke();
            return;
        }

        _from = _to = Inside(e.GetPosition(this));
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_from is null) return;

        _to = Inside(e.GetPosition(this));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_from is null || e.InitialPressMouseButton != MouseButton.Left) return;

        e.Handled = true;
        e.Pointer.Capture(null);
        _to = Inside(e.GetPosition(this));
        var area = Selection!.Value;
        if (area.Width < MinSide || area.Height < MinSide || _frozen is null)
        {
            _from = null;
            InvalidateVisual();
            return;
        }

        Selected?.Invoke(_frozen, area);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;

        e.Handled = true;
        Cancelled?.Invoke();
    }

    private Point Inside(Point at) => new(Math.Clamp(at.X, 0, Bounds.Width), Math.Clamp(at.Y, 0, Bounds.Height));
}
