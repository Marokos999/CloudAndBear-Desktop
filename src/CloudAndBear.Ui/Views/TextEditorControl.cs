using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CloudAndBear.Ui.Editing;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Crta <see cref="TextBuffer"/>: brojevi redova, tekst, izbor i kursor, uz tastaturu i miša. Crtaju se samo vidljivi
/// redovi, pa i veliki fajl ostaje brz. Skrolovanje preko <see cref="ScrollViewer"/>-a (<see cref="ILogicalScrollable"/>).
/// </summary>
public sealed class TextEditorControl : Control, ILogicalScrollable, IWindowFocusTarget
{
    private const double FontSize = 15;

    private readonly Typeface _face = new(new FontFamily("Cascadia Mono, DejaVu Sans Mono, Consolas, Liberation Mono, monospace"));
    private readonly Dictionary<(string Text, int Tone), FormattedText> _texts = new();
    // boje sintakse (na tamnoj podlozi uređivača): ključna reč, niska, komentar, broj
    private static readonly IBrush[] SyntaxBrushes =
    [
        new SolidColorBrush(Color.Parse("#6CB6FF")).ToImmutable(), new SolidColorBrush(Color.Parse("#E0A458")).ToImmutable(),
        new SolidColorBrush(Color.Parse("#7F8C98")).ToImmutable(), new SolidColorBrush(Color.Parse("#C5A5F5")).ToImmutable(),
    ];
    private readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromMilliseconds(530) };
    private readonly StringBuilder _run = new();
    private readonly double _cellW;
    private readonly double _cellH;
    private IBrush _background = Brushes.Black;
    private IBrush _foreground = Brushes.White;
    private IBrush _muted = Brushes.Gray;
    private IBrush _caret = Brushes.Orange;
    private IBrush _selection = Brushes.SteelBlue;
    private IBrush _currentLine = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
    private TextEditorViewModel? _vm;
    private Vector _offset;
    private Size _extent;
    private int _widest;
    private int _measuredVersion = -1;
    private TextPos _lastCaret;
    private bool _followCaret = true;
    private bool _caretOn = true;
    private bool _dragging;

    static TextEditorControl() => FocusableProperty.OverrideDefaultValue<TextEditorControl>(true);

    public TextEditorControl()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        var sample = new FormattedText("MMMMMMMMMM", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _face, FontSize, Brushes.White);
        _cellW = sample.Width / 10.0;
        _cellH = Math.Ceiling(sample.Height) + 1;
        _blink.Tick += (_, _) =>
        {
            _caretOn = !_caretOn;
            InvalidateVisual();
        };
    }

    public double CellWidth => _cellW;

    public double CellHeight => _cellH;

    /// <summary>Širina leve ivice sa brojevima redova.</summary>
    public double GutterWidth => (Math.Max(3, (Buffer?.LineCount ?? 1).ToString(CultureInfo.InvariantCulture).Length) + 2) * _cellW;

    private TextBuffer? Buffer => _vm?.Buffer;

    // ---------- prelom dugih redova ----------

    private int[] _rowStart = [];   // prvi red prikaza svakog reda teksta
    private int _rows;
    private int _mapVersion = -1;
    private int _mapCols = -1;

    /// <summary>Dugi redovi se prelamaju na širinu prozora (nema vodoravnog klizača).</summary>
    public bool Wrap => _vm is { Wrap: true };

    private int WrapColumns => Math.Max(8, (int)((Bounds.Width - GutterWidth - 8) / _cellW));

    // koliko redova prikaza zauzima svaki red teksta; računa se iznova samo kad se promeni tekst ili širina
    private void Remap(TextBuffer buffer)
    {
        if (!Wrap)
        {
            _rows = buffer.LineCount;
            _mapVersion = -1;
            return;
        }

        var cols = WrapColumns;
        if (_mapVersion == buffer.Version && _mapCols == cols && _rowStart.Length == buffer.LineCount) return;

        _mapVersion = buffer.Version;
        _mapCols = cols;
        if (_rowStart.Length != buffer.LineCount) _rowStart = new int[buffer.LineCount];
        var row = 0;
        for (var i = 0; i < _rowStart.Length; i++)
        {
            _rowStart[i] = row;
            var line = buffer.Line(i);
            var width = TextBuffer.VisualColumn(line, line.Length);
            row += Math.Max(1, (width + cols - 1) / cols);
        }

        _rows = row;
    }

    private int RowOf(int line) => Wrap && line < _rowStart.Length ? _rowStart[line] : line;

    private int RowsOf(int line) => Wrap && line < _rowStart.Length ? (line + 1 < _rowStart.Length ? _rowStart[line + 1] : _rows) - _rowStart[line] : 1;

    private int LineAtRow(int row)
    {
        if (!Wrap || _rowStart.Length == 0) return row;

        var index = Array.BinarySearch(_rowStart, row);
        return Math.Clamp(index >= 0 ? index : ~index - 1, 0, _rowStart.Length - 1);
    }

    // red prikaza i ćelija u njemu za mesto u tekstu (kraj punog reda ostaje na njegovoj desnoj ivici)
    private (int Row, int Column) CellOf(TextBuffer buffer, TextPos position)
    {
        var column = TextBuffer.VisualColumn(buffer.Line(position.Line), position.Column);
        if (!Wrap) return (position.Line, column);

        var part = Math.Min(column / _mapCols, RowsOf(position.Line) - 1);
        return (RowOf(position.Line) + part, column - part * _mapCols);
    }

    private bool CanEdit => _vm is { CanEdit: true };

    // ---------- veza sa ViewModel-om ----------

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
        {
            _vm.Buffer.Changed -= OnChanged;
            _vm.PropertyChanged -= OnEditorChanged;
        }

        _vm = DataContext as TextEditorViewModel;
        if (_vm is not null)
        {
            _vm.Buffer.Changed += OnChanged;
            _vm.PropertyChanged += OnEditorChanged;
        }

        _measuredVersion = -1;
        OnChanged();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        IBrush Find(string key, IBrush fallback) =>
            this.TryFindResource(key, out var value) && value is Color c ? new SolidColorBrush(c).ToImmutable() : fallback;

        _background = Find("TerminalBackgroundColor", _background);
        _foreground = Find("TerminalForegroundColor", _foreground);
        _muted = Find("TextMutedColor", _muted);
        _caret = Find("TerminalCursorColor", _caret);
        _selection = Find("TerminalSelectionColor", _selection);
        _texts.Clear();
        InvalidateVisual();
    }

    // prelom uključen ili isključen, ili drugi fajl (druga boja sintakse)
    private void OnEditorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(TextEditorViewModel.Wrap) or nameof(TextEditorViewModel.Path))) return;

        _followCaret = true;
        UpdateScroll();
        InvalidateVisual();
    }

    // promenjen tekst ili kursor: nova mera, pa prikaz prati kursor (ne i posle upisa fajla)
    private void OnChanged()
    {
        if (Buffer is not { } buffer) return;

        var edited = buffer.Version != _measuredVersion;
        if (edited)
        {
            _measuredVersion = buffer.Version;
            _widest = 0;
            for (var i = 0; i < buffer.LineCount; i++)
            {
                var line = buffer.Line(i);
                var tabs = 0;
                while (tabs < line.Length && line[tabs] == '\t') tabs++;
                _widest = Math.Max(_widest, line.Length + tabs * (TextBuffer.TabSize - 1));
            }
        }

        if (edited || buffer.Caret != _lastCaret)
        {
            _lastCaret = buffer.Caret;
            _followCaret = true;
            _caretOn = true;
        }

        UpdateScroll();
        InvalidateVisual();
    }

    // ---------- skrolovanje ----------

    public bool CanHorizontallyScroll { get; set; }

    public bool CanVerticallyScroll { get; set; }

    public bool IsLogicalScrollEnabled => true;

    public Size ScrollSize => new(_cellW * 4, _cellH * 3);

    public Size PageScrollSize => new(Bounds.Width, Math.Max(_cellH, Bounds.Height - _cellH));

    public Size Extent => _extent;

    public Size Viewport => Bounds.Size;

    public Vector Offset
    {
        get => _offset;
        set
        {
            var clamped = Clamp(value);
            if (clamped == _offset) return;
            _offset = clamped;
            InvalidateVisual();
            ScrollInvalidated?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ScrollInvalidated;

    public bool BringIntoView(Control target, Rect targetRect) => false;

    public Control? GetControlInDirection(NavigationDirection direction, Control? from) => null;

    public void RaiseScrollInvalidated(EventArgs e) => ScrollInvalidated?.Invoke(this, e);

    private Vector Clamp(Vector offset) => new(
        Math.Clamp(offset.X, 0, Math.Max(0, _extent.Width - Bounds.Width)),
        Math.Clamp(offset.Y, 0, Math.Max(0, _extent.Height - Bounds.Height)));

    private void UpdateScroll()
    {
        if (Buffer is not { } buffer) return;

        Remap(buffer);
        var wrap = Wrap;
        var caretColumn = TextBuffer.VisualColumn(buffer.Line(buffer.Caret.Line), buffer.Caret.Column);
        _extent = wrap
            ? new Size(Bounds.Width, _rows * _cellH + 4)
            : new Size(GutterWidth + (Math.Max(_widest, caretColumn) + 4) * _cellW, buffer.LineCount * _cellH + 4);

        var offset = _offset;
        if (_followCaret && Bounds.Width > 0 && Bounds.Height > 0)
        {
            _followCaret = false;
            var x = caretColumn * _cellW;
            var width = Bounds.Width - GutterWidth;
            if (wrap) offset = offset.WithX(0);
            else if (x < offset.X + 2 * _cellW) offset = offset.WithX(x - 6 * _cellW);
            else if (x > offset.X + width - 2 * _cellW) offset = offset.WithX(x - width + 6 * _cellW);

            var y = CellOf(buffer, buffer.Caret).Row * _cellH;
            if (y < offset.Y) offset = offset.WithY(y);
            else if (y + _cellH > offset.Y + Bounds.Height) offset = offset.WithY(y + _cellH - Bounds.Height);
        }

        _offset = Clamp(offset);
        ScrollInvalidated?.Invoke(this, EventArgs.Empty);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 80 * _cellW : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 24 * _cellH : availableSize.Height);

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateScroll();
    }

    // ---------- crtanje ----------

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(_background, null, new Rect(Bounds.Size));
        if (Buffer is not { } buffer || !CanEdit) return;

        if (_texts.Count > 3000) _texts.Clear();

        Remap(buffer);
        var wrap = Wrap;
        var cols = wrap ? _mapCols : 0;
        var gutter = GutterWidth;
        var first = Math.Max(0, LineAtRow(Math.Max(0, (int)(_offset.Y / _cellH))));
        var last = Math.Min(buffer.LineCount - 1, LineAtRow((int)((_offset.Y + Bounds.Height) / _cellH)));
        var left = gutter + 4 - _offset.X;
        var (start, end) = buffer.Selection;

        if (!buffer.HasSelection && IsFocused)
            context.DrawRectangle(_currentLine, null,
                new Rect(0, RowOf(buffer.Caret.Line) * _cellH - _offset.Y, Bounds.Width, RowsOf(buffer.Caret.Line) * _cellH));

        using (context.PushClip(new Rect(gutter, 0, Math.Max(0, Bounds.Width - gutter), Bounds.Height)))
        {
            for (var i = first; i <= last; i++)
            {
                var line = buffer.Line(i);
                var selected = buffer.HasSelection && i >= start.Line && i <= end.Line;
                var from = selected && i == start.Line ? TextBuffer.VisualColumn(line, start.Column) : 0;
                // izabran prelaz u sledeći red vidi se kao jedna ćelija više
                var to = !selected ? 0 : i == end.Line ? TextBuffer.VisualColumn(line, end.Column) : TextBuffer.VisualColumn(line, line.Length) + 1;

                // uz prelom red teksta ide u više redova prikaza: svaki crta svoj deo, isečen na širinu
                var parts = RowsOf(i);
                for (var part = 0; part < parts; part++)
                {
                    var y = (RowOf(i) + part) * _cellH - _offset.Y;
                    var shift = part * cols;
                    var partFrom = wrap ? Math.Max(from, shift) : from;
                    var partTo = wrap && part < parts - 1 ? Math.Min(to, shift + cols) : to;
                    if (partTo > partFrom)
                        context.DrawRectangle(_selection, null, new Rect(left + (partFrom - shift) * _cellW, y, (partTo - partFrom) * _cellW, _cellH));

                    _drawnLine = i;
                    if (!wrap) DrawLine(context, line, left, y);
                    else
                    {
                        using (context.PushClip(new Rect(gutter + (part == 0 ? 0 : 4), y, (part == 0 ? 4 : 0) + cols * _cellW, _cellH)))
                            DrawLine(context, line, left - shift * _cellW, y, shift - 2, shift + cols + 2);
                    }
                }
            }

            if (IsFocused && _caretOn)
            {
                var cell = CellOf(buffer, buffer.Caret);
                context.DrawRectangle(_caret, null, new Rect(left + cell.Column * _cellW - 1, cell.Row * _cellH - _offset.Y, 2, _cellH));
            }
        }

        for (var i = first; i <= last; i++)
        {
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);
            Draw(context, number, i != buffer.Caret.Line ? 1 : 0, gutter - (number.Length + 1) * _cellW, RowOf(i) * _cellH - _offset.Y);
        }
    }

    // obični znaci jedne ćelije crtaju se u nizu, a tabulatori, široki i neobični znaci tačno na svojoj ćeliji
    private int _drawnLine;
    private bool[] _commentStarts = [];
    private int _commentVersion = -1;
    private string? _commentLanguage;

    // da li red počinje u komentaru otvorenom ranije; računa se jednom po izmeni teksta (do 20.000 redova)
    private bool StartsInComment(int index)
    {
        if (Buffer is not { } buffer || _vm?.Language is not { } language || buffer.LineCount > 20000) return false;

        if (_commentVersion != buffer.Version || _commentLanguage != language)
        {
            _commentStarts = Syntax.CommentStarts(buffer.Line, buffer.LineCount, language);
            _commentVersion = buffer.Version;
            _commentLanguage = language;
        }

        return index < _commentStarts.Length && _commentStarts[index];
    }

    private void DrawLine(DrawingContext context, string line, double left, double y, int? fromCell = null, int? toCell = null)
    {
        var kinds = Syntax.Kinds(line, _vm?.Language, StartsInComment(_drawnLine), out _);
        var tone = 0;
        var from = fromCell ?? (int)(_offset.X / _cellW) - 2;
        var to = toCell ?? from + (int)(Bounds.Width / _cellW) + 4;
        var visual = 0;
        var runStart = 0;
        _run.Clear();

        void Flush()
        {
            if (_run.Length == 0) return;
            var text = _run.ToString();
            if (!string.IsNullOrWhiteSpace(text)) Draw(context, text, tone, left + runStart * _cellW, y);
            _run.Clear();
        }

        for (var at = 0; at < line.Length && visual <= to;)
        {
            var (cells, length) = TextBuffer.Measure(line, at, visual);
            var c = line[at];
            if (visual + cells >= from)
            {
                var kind = kinds is null ? 0 : kinds[at] == SyntaxKind.Plain ? 0 : (int)kinds[at] + 1;   // 1 je prigušen ton (brojevi redova)
                if (kind != tone)
                {
                    Flush();
                    tone = kind;
                }

                if (length == 1 && cells == 1 && c is >= ' ' and < ' ' && c != '\u007f')
                {
                    if (_run.Length == 0) runStart = visual;
                    _run.Append(c);
                }
                else if (cells == 0 && !char.IsControl(c) && _run.Length > 0) _run.Append(line, at, length);   // kvačica uz slovo
                else
                {
                    Flush();
                    if (cells > 0 && c != '\t' && !char.IsControl(c)) Draw(context, line.Substring(at, length), tone, left + visual * _cellW, y);
                }
            }

            visual += cells;
            at += length;
        }

        Flush();
    }

    // ton: 0 običan tekst, 1 prigušen, 2 i dalje boje sintakse
    private void Draw(DrawingContext context, string text, int tone, double x, double y)
    {
        if (!_texts.TryGetValue((text, tone), out var formatted))
            _texts[(text, tone)] = formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _face,
                FontSize, tone == 0 ? _foreground : tone == 1 ? _muted : SyntaxBrushes[tone - 2]);

        context.DrawText(formatted, new Point(x, y));
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _caretOn = true;
        _blink.Start();
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _blink.Stop();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _blink.Stop();
    }

    // ---------- tastatura ----------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Buffer is not { } buffer || e.Handled) return;

        var mods = e.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta);
        // Alt+Tab, Alt+F4... rešava desktop
        if (DesktopShortcuts.IsReserved(e.Key, mods) || (mods & (KeyModifiers.Alt | KeyModifiers.Meta)) != 0) return;

        var shift = (mods & KeyModifiers.Shift) != 0;
        var ctrl = (mods & KeyModifiers.Control) != 0;
        var page = Math.Max(1, (int)(Bounds.Height / _cellH) - 1);

        switch (e.Key)
        {
            case Key.Left: buffer.MoveLeft(shift, ctrl); break;
            case Key.Right: buffer.MoveRight(shift, ctrl); break;
            case Key.Up when ctrl: Offset = _offset.WithY(_offset.Y - _cellH); break;
            case Key.Down when ctrl: Offset = _offset.WithY(_offset.Y + _cellH); break;
            case Key.Up: buffer.MoveVertical(-1, shift); break;
            case Key.Down: buffer.MoveVertical(1, shift); break;
            case Key.PageUp: buffer.MoveVertical(-page, shift); break;
            case Key.PageDown: buffer.MoveVertical(page, shift); break;
            case Key.Home when ctrl: buffer.MoveToStart(shift); break;
            case Key.End when ctrl: buffer.MoveToEnd(shift); break;
            case Key.Home: buffer.MoveHome(shift); break;
            case Key.End: buffer.MoveEnd(shift); break;
            case Key.A when ctrl: buffer.SelectAll(); break;
            case Key.C when ctrl:
            case Key.Insert when ctrl:
                Copy();
                break;
            case Key.X when ctrl: Cut(); break;
            case Key.Delete when shift && !ctrl && buffer.HasSelection: Cut(); break;
            case Key.V when ctrl:
            case Key.Insert when shift:
                _ = PasteAsync();
                break;
            case Key.Z when ctrl && shift:
            case Key.Y when ctrl:
                if (CanEdit) buffer.Redo();
                break;
            case Key.Z when ctrl:
                if (CanEdit) buffer.Undo();
                break;
            case Key.Back:
                if (CanEdit) buffer.Backspace(ctrl);
                break;
            case Key.Delete:
                if (CanEdit) buffer.Delete(ctrl);
                break;
            case Key.Enter when !ctrl:
                if (CanEdit) buffer.NewLine();
                break;
            case Key.Tab when !ctrl:
                if (CanEdit) buffer.Tab(shift);
                break;
            default:
                return;   // ostale prečice (Ctrl+S, Ctrl+F...) obrađuje pogled
        }

        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (Buffer is not { } buffer || !CanEdit || string.IsNullOrEmpty(e.Text)) return;

        // kontrolni znakovi stižu kao tasteri (Enter, Tab, Ctrl+slovo)
        var text = new string(e.Text.Where(c => c >= ' ' && c != '\u007f').ToArray());
        if (text.Length == 0) return;

        buffer.Insert(text);
        e.Handled = true;
    }

    /// <summary>Meni na desni klik: iseci, kopiraj, nalepi, izaberi sve, poništi i ponovi.</summary>
    public IReadOnlyList<TaskMenuEntry> ContextMenu()
    {
        var editor = DataContext as TextEditorViewModel;
        bool Selected() => Buffer is { HasSelection: true };
        return
        [
            new("Iseci", new RelayCommand(Cut, () => Selected() && CanEdit)),
            new("Kopiraj", new RelayCommand(Copy, Selected)),
            new("Nalepi", new RelayCommand(() => _ = PasteAsync(), () => CanEdit)),
            new("Izaberi sve", new RelayCommand(() => Buffer?.SelectAll()), StartsGroup: true),
            .. editor is null ? Array.Empty<TaskMenuEntry>() :
            [
                new TaskMenuEntry("Poništi", editor.Undo, StartsGroup: true),
                new TaskMenuEntry("Ponovi", editor.Redo),
            ],
        ];
    }

    public void Copy()
    {
        if (Buffer is { HasSelection: true } buffer) AppClipboard.Set(this, buffer.SelectedText);
    }

    public void Cut()
    {
        if (Buffer is not { HasSelection: true } buffer || !CanEdit) return;

        Copy();
        buffer.Delete();
    }

    public async Task PasteAsync()
    {
        if (Buffer is not { } buffer || !CanEdit) return;

        var text = await AppClipboard.GetAsync(this);
        if (text.Length > 0) buffer.Insert(text);
    }

    // ---------- miš ----------

    /// <summary>Mesto u tekstu ispod tačke kontrole.</summary>
    public TextPos PositionAt(Point point)
    {
        if (Buffer is not { } buffer) return default;

        if (Wrap)
        {
            Remap(buffer);
            var row = (int)Math.Floor((point.Y + _offset.Y) / _cellH);
            if (row >= _rows) return buffer.End;

            var wrapped = LineAtRow(Math.Max(0, row));
            var cell = (Math.Max(0, row) - _rowStart[wrapped]) * _mapCols + Math.Clamp((point.X - GutterWidth - 4) / _cellW, 0, _mapCols);
            return new TextPos(wrapped, TextBuffer.ColumnAt(buffer.Line(wrapped), cell));
        }

        var line = (int)Math.Floor((point.Y + _offset.Y) / _cellH);
        if (line >= buffer.LineCount) return buffer.End;

        line = Math.Max(0, line);
        var visual = (point.X - GutterWidth - 4 + _offset.X) / _cellW;
        return new TextPos(line, TextBuffer.ColumnAt(buffer.Line(line), visual));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Buffer is not { } buffer || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        Focus();
        var point = e.GetPosition(this);
        var position = PositionAt(point);
        if (point.X < GutterWidth || e.ClickCount >= 3) buffer.SelectLine(position.Line);
        else if (e.ClickCount == 2) buffer.SelectWord(position);
        else
        {
            buffer.SetCaret(position, (e.KeyModifiers & KeyModifiers.Shift) != 0);
            _dragging = true;
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging && Buffer is { } buffer) buffer.SetCaret(PositionAt(e.GetPosition(this)), select: true);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // desni klik: meni sa radnjama nad tekstom
        if (e.InitialPressMouseButton == MouseButton.Right && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<DesktopView>(this) is { } desktop)
        {
            Focus();
            desktop.ShowContextMenu(ContextMenu(), e.GetPosition(desktop));
            e.Handled = true;
            return;
        }

        if (!_dragging) return;

        _dragging = false;
        e.Pointer.Capture(null);
    }
}
