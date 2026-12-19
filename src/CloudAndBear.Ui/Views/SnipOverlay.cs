using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Biranje dela ekrana za snimak (uzor: Spectacle u Plasmi): preko svega stoji zamrznuta slika ekrana, zatamnjena, a mišem
/// se prevlači pravougaonik koji ostaje svetao. Kad se dugme pusti, izbor ostaje: ima osam ručki za promenu veličine, može
/// da se pomeri prevlačenjem iznutra, a prevlačenje van njega počinje novi. Uz izbor stoji traka sa radnjama: Kopiraj
/// (Ctrl+C), Sačuvaj (Enter ili dvoklik u izboru) i Otkaži (Escape ili desni klik).
/// </summary>
public sealed class SnipOverlay : Panel
{
    /// <summary>Manji izbor od ovoga je slučajan klik: biranje ostaje otvoreno, bez izbora.</summary>
    public const double MinSide = 4;

    /// <summary>Stranica ručke; klik je hvata i malo pored nje (<see cref="HandleReach"/>).</summary>
    public const double HandleSize = 8;

    private const double HandleReach = 8;
    private const double BarGap = 8;

    private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));

    private enum Drag
    {
        None,
        New,
        Move,
        Resize,
    }

    private readonly Surface _surface;
    private readonly Border _bar;
    private Bitmap? _frozen;
    private Rect? _area;
    private Drag _drag;
    private Point _from;            // gde je prevlačenje počelo
    private Rect _start;            // izbor na početku pomeranja ili promene veličine
    private (int X, int Y) _handle; // koja se ručka vuče: -1 leva ili gornja ivica, 1 desna ili donja, 0 ta osa miruje

    public SnipOverlay()
    {
        Focusable = true;
        IsVisible = false;
        _surface = new Surface(this);
        // dugmad ne uzimaju fokus: Enter, Ctrl+C i Escape stalno idu biranju
        var copy = new Button { Content = "Kopiraj", Focusable = false };
        copy.Classes.Add("snipcopy");
        ToolTip.SetTip(copy, "Samo u međuspremnik (Ctrl+C)");
        copy.Click += (_, _) => Finish(Copied);
        var save = new Button { Content = "Sačuvaj", Focusable = false };
        save.Classes.Add("accent");
        save.Classes.Add("snipsave");
        ToolTip.SetTip(save, "U Pictures/Snimci i u međuspremnik (Enter)");
        save.Click += (_, _) => Finish(Selected);
        var cancel = new Button { Content = "Otkaži", Focusable = false };
        cancel.Classes.Add("snipcancel");
        ToolTip.SetTip(cancel, "Escape");
        cancel.Click += (_, _) => Cancelled?.Invoke();
        _bar = new Border
        {
            Padding = new Thickness(6),
            IsVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { copy, save, cancel } },
        };
        _bar.Classes.Add("flyout");
        _bar.Classes.Add("snipbar");
        Children.Add(_surface);
        Children.Add(_bar);
    }

    /// <summary>Sačuvaj: izabran deo zamrznute slike (u merama desktopa). Slika važi do <see cref="Close"/>.</summary>
    public event Action<Bitmap, Rect>? Selected;

    /// <summary>Kopiraj: isti deo, ali samo u međuspremnik.</summary>
    public event Action<Bitmap, Rect>? Copied;

    public event Action? Cancelled;

    public bool IsOpen => _frozen is not null;

    /// <summary>Izabrani pravougaonik (i dok se još prevlači); null dok ništa nije izabrano.</summary>
    public Rect? Selection => _area;

    /// <summary>Traka sa radnjama je na ekranu (izbor postoji i ne prevlači se).</summary>
    public bool IsBarVisible => _bar.IsVisible;

    public void Open(Bitmap frozen)
    {
        _frozen?.Dispose();
        _frozen = frozen;
        _area = null;
        _drag = Drag.None;
        IsVisible = true;
        Changed();
        Focus();
    }

    public void Close()
    {
        _frozen?.Dispose();
        _frozen = null;
        _area = null;
        _drag = Drag.None;
        IsVisible = false;
        Changed();
    }

    /// <summary>Središta osam ručki izbora: uglovi i sredine stranica.</summary>
    public static IEnumerable<(Point At, int X, int Y)> Handles(Rect area)
    {
        for (var y = -1; y <= 1; y++)
            for (var x = -1; x <= 1; x++)
                if (x != 0 || y != 0)
                    yield return (new Point(area.X + area.Width * (x + 1) / 2, area.Y + area.Height * (y + 1) / 2), x, y);
    }

    private void Changed()
    {
        _bar.IsVisible = _area is not null && _drag == Drag.None && _frozen is not null;
        InvalidateArrange();
        _surface.InvalidateVisual();
    }

    private void Finish(Action<Bitmap, Rect>? action)
    {
        if (_frozen is not null && _area is { } area && area.Width >= MinSide && area.Height >= MinSide) action?.Invoke(_frozen, area);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _surface.Measure(availableSize);
        _bar.Measure(availableSize);
        return new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _surface.Arrange(new Rect(finalSize));
        var bar = _bar.DesiredSize;
        var area = _area ?? new Rect(finalSize);
        // traka je ispod izbora, uz njegovu desnu ivicu; kad dole nema mesta ide iznad, a kad ni tamo (izbor je ceo ekran) unutra
        var x = Math.Clamp(area.Right - bar.Width, 0, Math.Max(0, finalSize.Width - bar.Width));
        var y = area.Bottom + BarGap;
        if (y + bar.Height > finalSize.Height) y = area.Top - BarGap - bar.Height;
        if (y < 0) y = Math.Max(0, area.Bottom - BarGap - bar.Height);
        _bar.Arrange(new Rect(Math.Round(x), Math.Round(y), bar.Width, bar.Height));
        return finalSize;
    }

    private void Draw(DrawingContext context)
    {
        var all = new Rect(Bounds.Size);
        if (_frozen is null) return;

        context.DrawImage(_frozen, all);
        if (_area is not { Width: > 0, Height: > 0 } area)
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
        var accent = this.FindResource("AccentBrush") as IBrush ?? Brushes.White;
        var pen = new Pen(accent);
        context.DrawRectangle(null, pen, area);

        // ručke se pojavljuju kad se izbor pusti (dok se tek prevlači, smetale bi)
        if (_drag != Drag.New)
            foreach (var (at, _, _) in Handles(area))
                context.DrawRectangle(Brushes.White, pen, new Rect(at.X - HandleSize / 2, at.Y - HandleSize / 2, HandleSize, HandleSize));

        var size = Text($"{Math.Round(area.Width)} × {Math.Round(area.Height)}", 12);
        var above = area.Top - size.Height - 8;
        context.DrawText(size, new Point(area.Left, above >= 0 ? above : area.Top + 8));
    }

    private FormattedText Text(string text, double size) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this)), size, Brushes.White);

    private static (int X, int Y)? HandleAt(Rect area, Point at)
    {
        foreach (var (center, x, y) in Handles(area))
            if (Math.Abs(center.X - at.X) <= HandleReach && Math.Abs(center.Y - at.Y) <= HandleReach)
                return (x, y);

        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled) return;   // dugme u traci

        e.Handled = true;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            Cancelled?.Invoke();
            return;
        }

        var at = Inside(e.GetPosition(this));
        if (_area is { } area && HandleAt(area, at) is { } handle)
        {
            _drag = Drag.Resize;
            _handle = handle;
            _start = area;
        }
        else if (_area is { } inside && inside.Contains(at))
        {
            if (e.ClickCount == 2)
            {
                Finish(Selected);
                return;
            }

            _drag = Drag.Move;
            _start = inside;
        }
        else
        {
            _drag = Drag.New;
            _area = null;
        }

        _from = at;
        e.Pointer.Capture(this);
        Changed();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag == Drag.None) return;

        Track(Inside(e.GetPosition(this)));
        Changed();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == Drag.None || e.InitialPressMouseButton != MouseButton.Left) return;

        e.Handled = true;
        e.Pointer.Capture(null);
        Track(Inside(e.GetPosition(this)));
        // slučajan klik ne ostavlja izbor; izbor koji je ručkom skupljen ni u šta vraća se na prethodni
        if (_area is not { } area || area.Width < MinSide || area.Height < MinSide) _area = _drag == Drag.New ? null : _start;
        _drag = Drag.None;
        Changed();
    }

    private void Track(Point at)
    {
        switch (_drag)
        {
            case Drag.New:
                _area = new Rect(Math.Min(_from.X, at.X), Math.Min(_from.Y, at.Y), Math.Abs(_from.X - at.X), Math.Abs(_from.Y - at.Y));
                break;
            case Drag.Move:
                _area = new Rect(
                    Math.Clamp(_start.X + at.X - _from.X, 0, Math.Max(0, Bounds.Width - _start.Width)),
                    Math.Clamp(_start.Y + at.Y - _from.Y, 0, Math.Max(0, Bounds.Height - _start.Height)),
                    _start.Width, _start.Height);
                break;
            case Drag.Resize:
                double left = _start.Left, top = _start.Top, right = _start.Right, bottom = _start.Bottom;
                if (_handle.X < 0) left = at.X;
                if (_handle.X > 0) right = at.X;
                if (_handle.Y < 0) top = at.Y;
                if (_handle.Y > 0) bottom = at.Y;
                // ivica sme da pređe preko naspramne: izbor se tada prevrne
                _area = new Rect(Math.Min(left, right), Math.Min(top, bottom), Math.Abs(right - left), Math.Abs(bottom - top));
                break;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Cancelled?.Invoke();
                break;
            case Key.Enter:
                e.Handled = true;
                Finish(Selected);
                break;
            case Key.C when e.KeyModifiers == KeyModifiers.Control:
                e.Handled = true;
                Finish(Copied);
                break;
        }
    }

    private Point Inside(Point at) => new(Math.Clamp(at.X, 0, Bounds.Width), Math.Clamp(at.Y, 0, Bounds.Height));

    // zamrznuta slika, zatamnjenje, okvir i ručke; crta ih biranje, a ovo je samo površina ispod trake sa radnjama
    private sealed class Surface(SnipOverlay owner) : Control
    {
        public override void Render(DrawingContext context) => owner.Draw(context);
    }
}
