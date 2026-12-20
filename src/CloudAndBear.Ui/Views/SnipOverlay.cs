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
/// (Ctrl+C), Sačuvaj (Enter ili dvoklik u izboru) i Otkaži (Escape ili desni klik). Pre toga se po izboru može crtati:
/// olovka, strelica i okvir (dugmad u traci; Ctrl+Z briše poslednji potez). Crtež ulazi u sačuvanu i kopiranu sliku.
/// </summary>
/// <summary>Čime se crta po izboru; <see cref="Select"/> znači da miš pomera i menja izbor.</summary>
public enum SnipTool
{
    Select,
    Pen,
    Arrow,
    Box,
    Marker,
    Ellipse,
    Blur,
    Text,
}

public sealed class SnipOverlay : Panel
{
    /// <summary>Debljina poteza crteža.</summary>
    public const double MarkThickness = 3;

    /// <summary>Stranica kockice zamućenja (mozaika), u merama desktopa.</summary>
    public const double BlurBlock = 10;

    private sealed class Mark(SnipTool tool, List<Point> points)
    {
        public SnipTool Tool { get; } = tool;

        public List<Point> Points { get; } = points;

        /// <summary>Tekst (alatka Tekst).</summary>
        public string Text { get; set; } = "";

        /// <summary>Umanjena slika dela ispod zamućenja; uvećana bez glačanja daje mozaik.</summary>
        public Bitmap? Mosaic { get; set; }
    }

    private Mark? _typing;   // tekst koji se upravo kuca

    private readonly List<Mark> _marks = [];
    private readonly Dictionary<SnipTool, Button> _toolButtons = [];
    private SnipTool _tool;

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
        Mark,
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
        var ocr = new Button { Content = "Izvuci tekst", Focusable = false };
        ocr.Classes.Add("snipocr");
        ToolTip.SetTip(ocr, "Čita tekst sa izabranog dela i kopira ga u međuspremnik");
        ocr.Click += (_, _) => Finish(TextRequested);
        _bar = new Border
        {
            Padding = new Thickness(6),
            IsVisible = false,
            // dva reda: alati za crtanje gore, radnje dole (u jednom redu traka ne staje uz manji izbor)
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        Children =
                        {
                            ToolButton(SnipTool.Pen, "Olovka", "sniptool-pen"), ToolButton(SnipTool.Marker, "Marker", "sniptool-marker"),
                            ToolButton(SnipTool.Arrow, "Strelica", "sniptool-arrow"), ToolButton(SnipTool.Box, "Okvir", "sniptool-box"),
                            ToolButton(SnipTool.Ellipse, "Elipsa", "sniptool-ellipse"), ToolButton(SnipTool.Text, "Tekst", "sniptool-text"),
                            ToolButton(SnipTool.Blur, "Zamuti", "sniptool-blur"), UndoButton(), AllButton(),
                        },
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { ocr, copy, save, cancel } },
                },
            },
        };
        _bar.Classes.Add("flyout");
        _bar.Classes.Add("snipbar");
        Children.Add(_surface);
        Children.Add(_bar);
    }

    private Button ToolButton(SnipTool tool, string title, string name)
    {
        var button = new Button { Content = title, Focusable = false, Padding = new Thickness(8, 4) };
        button.Classes.Add("flat");
        button.Classes.Add(name);
        ToolTip.SetTip(button, "Crtanje po izboru; ponovni klik vraća pomeranje izbora");
        button.Click += (_, _) => Tool = _tool == tool ? SnipTool.Select : tool;
        _toolButtons[tool] = button;
        return button;
    }

    private Button UndoButton()
    {
        var button = new Button { Content = "Poništi", Focusable = false, Padding = new Thickness(8, 4) };
        button.Classes.Add("flat");
        button.Classes.Add("snipundo");
        ToolTip.SetTip(button, "Briše poslednji potez (Ctrl+Z)");
        button.Click += (_, _) => Undo();
        return button;
    }

    /// <summary>Izabrana alatka za crtanje.</summary>
    public SnipTool Tool
    {
        get => _tool;
        set
        {
            EndTyping();
            _tool = value;
            foreach (var (tool, button) in _toolButtons) button.Classes.Set("selected", tool == value);
        }
    }

    /// <summary>Broj poteza crteža.</summary>
    public int MarkCount => _marks.Count;

    /// <summary>Izbor postaje ceo ekran (kao "Ekran" u GNOME-u i Spectacle-u); crteži ostaju.</summary>
    public void SelectAll()
    {
        if (_frozen is null) return;

        _area = new Rect(Bounds.Size);
        _drag = Drag.None;
        Changed();
    }

    private Button AllButton()
    {
        var button = new Button { Content = "Ceo ekran", Focusable = false, Padding = new Thickness(8, 4) };
        button.Classes.Add("flat");
        button.Classes.Add("snipall");
        ToolTip.SetTip(button, "Izbor se širi na ceo ekran (Ctrl+A)");
        button.Click += (_, _) => SelectAll();
        return button;
    }

    /// <summary>Briše poslednji potez.</summary>
    public void Undo()
    {
        if (_marks.Count == 0) return;

        if (ReferenceEquals(_marks[^1], _typing)) _typing = null;
        _marks[^1].Mosaic?.Dispose();
        _marks.RemoveAt(_marks.Count - 1);
        Changed();
    }

    /// <summary>Crta poteze (u merama desktopa); zove ga i čuvanje, da crtež uđe u sliku.</summary>
    public void DrawMarks(DrawingContext context)
    {
        var brush = this.FindResource("AccentBrush") as IBrush ?? Brushes.OrangeRed;
        var pen = new Pen(brush, MarkThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        foreach (var mark in _marks)
        {
            var points = mark.Points;
            if (mark.Tool == SnipTool.Text)
            {
                // dok se kuca, iza teksta stoji crta
                var shown = ReferenceEquals(mark, _typing) ? mark.Text + "|" : mark.Text;
                var text = new FormattedText(shown, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), TextSize, brush);
                context.DrawText(text, points[0]);
                continue;
            }

            if (points.Count < 2) continue;

            switch (mark.Tool)
            {
                case SnipTool.Marker:
                    // jedan potez (ne duž po duž), da se providna boja ne taloži na spojevima
                    var line = new StreamGeometry();
                    using (var figure = line.Open())
                    {
                        figure.BeginFigure(points[0], false);
                        for (var i = 1; i < points.Count; i++) figure.LineTo(points[i]);
                        figure.EndFigure(false);
                    }

                    context.DrawGeometry(null, new Pen(MarkerBrush, MarkerThickness, lineCap: PenLineCap.Square, lineJoin: PenLineJoin.Round), line);
                    break;
                case SnipTool.Ellipse:
                    var oval = new Rect(points[0], points[^1]).Normalize();
                    context.DrawEllipse(null, pen, oval.Center, oval.Width / 2, oval.Height / 2);
                    break;
                case SnipTool.Blur:
                    if (mark.Mosaic is { } mosaic)
                        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
                            context.DrawImage(mosaic, new Rect(points[0], points[^1]).Normalize());
                    break;
                case SnipTool.Pen:
                    for (var i = 1; i < points.Count; i++) context.DrawLine(pen, points[i - 1], points[i]);
                    break;
                case SnipTool.Box:
                    context.DrawRectangle(null, pen, new Rect(points[0], points[^1]).Normalize());
                    break;
                case SnipTool.Arrow:
                    Point from = points[0], to = points[^1];
                    context.DrawLine(pen, from, to);
                    var angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
                    foreach (var side in new[] { angle + 2.6, angle - 2.6 })   // krila vrha, oko 30 stepeni od pravca
                        context.DrawLine(pen, to, new Point(to.X + 14 * Math.Cos(side), to.Y + 14 * Math.Sin(side)));
                    break;
            }
        }
    }

    /// <summary>Veličina slova alatke Tekst.</summary>
    public const double TextSize = 18;

    public const double MarkerThickness = 14;

    private static readonly IBrush MarkerBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xE0, 0x40));

    /// <summary>Tekst koji se upravo kuca alatkom Tekst; null kad se ne kuca.</summary>
    public string? TypingText => _typing?.Text;

    // kraj kucanja: prazan tekst ne ostaje
    private void EndTyping()
    {
        if (_typing is not { } mark) return;

        _typing = null;
        if (mark.Text.Trim().Length == 0) _marks.Remove(mark);
        Changed();
    }

    private void ClearMarks()
    {
        foreach (var mark in _marks) mark.Mosaic?.Dispose();
        _marks.Clear();
        _typing = null;
    }

    // mozaik se pravi dok se vuče (ne tokom crtanja ekrana): deo zamrznute slike umanjen na kockice
    private void UpdateMosaic(Mark mark)
    {
        mark.Mosaic?.Dispose();
        mark.Mosaic = null;
        if (_frozen is null || mark.Points.Count < 2) return;

        var area = new Rect(mark.Points[0], mark.Points[^1]).Normalize();
        if (area.Width < 2 || area.Height < 2) return;

        var small = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)Math.Ceiling(area.Width / BlurBlock)), Math.Max(1, (int)Math.Ceiling(area.Height / BlurBlock))));
        using (var context = small.CreateDrawingContext())
            context.DrawImage(_frozen, area, new Rect(small.Size));
        mark.Mosaic = small;
    }

    /// <summary>Izvuci tekst: izabran deo (bez crteža) ide na čitanje teksta.</summary>
    public event Action<Bitmap, Rect>? TextRequested;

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
        ClearMarks();
        Tool = SnipTool.Select;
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
        ClearMarks();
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
        EndTyping();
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
        DrawMarks(context);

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
        else if (_tool == SnipTool.Text && _area is { } page && page.Contains(at))
        {
            // klik postavlja mesto teksta; kuca se odmah, Enter ili Escape završavaju
            EndTyping();
            _typing = new Mark(SnipTool.Text, [at]);
            _marks.Add(_typing);
            Changed();
            return;
        }
        else if (_tool != SnipTool.Select && _area is { } canvas && canvas.Contains(at))
        {
            EndTyping();
            _drag = Drag.Mark;
            _marks.Add(new Mark(_tool, [at]));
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
            ClearMarks();   // nov izbor počinje bez crteža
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
        if (_drag == Drag.Mark)
        {
            // klik bez prevlačenja ne ostavlja potez
            if (_marks[^1].Points is var drawn && (drawn.Count < 2 || Math.Abs(drawn[0].X - drawn[^1].X) + Math.Abs(drawn[0].Y - drawn[^1].Y) < 3 && drawn.Count == 2))
                _marks.RemoveAt(_marks.Count - 1);
            _drag = Drag.None;
            Changed();
            return;
        }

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
            case Drag.Mark when _area is { } canvas:
                var point = new Point(Math.Clamp(at.X, canvas.Left, canvas.Right), Math.Clamp(at.Y, canvas.Top, canvas.Bottom));
                var points = _marks[^1].Points;
                if (_marks[^1].Tool is SnipTool.Pen or SnipTool.Marker || points.Count < 2) points.Add(point);
                else points[1] = point;
                if (_marks[^1].Tool == SnipTool.Blur) UpdateMosaic(_marks[^1]);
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

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (_typing is null || string.IsNullOrEmpty(e.Text)) return;

        _typing.Text += e.Text;
        e.Handled = true;
        Changed();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // dok se kuca tekst, Enter i Escape završavaju kucanje (ne čuvaju i ne zatvaraju), a Backspace briše slovo
        if (_typing is not null && e.Key is Key.Enter or Key.Escape or Key.Back)
        {
            e.Handled = true;
            if (e.Key == Key.Back)
            {
                if (_typing.Text.Length > 0) _typing.Text = _typing.Text[..^1];
                Changed();
            }
            else EndTyping();

            return;
        }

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
            case Key.A when e.KeyModifiers == KeyModifiers.Control:
                SelectAll();
                e.Handled = true;
                break;
            case Key.Z when e.KeyModifiers == KeyModifiers.Control:
                e.Handled = true;
                Undo();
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
