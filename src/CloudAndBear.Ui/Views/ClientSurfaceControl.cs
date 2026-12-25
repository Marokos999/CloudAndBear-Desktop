using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Sadržaj prozora spoljnog programa: crta njegove slojeve, prosleđuje mu tastaturu i miša i javlja mu veličinu i
/// mesto. Meniji se crtaju u <see cref="ClientPopupLayer"/>. Prečice desktopa (Alt+Tab...) ostaju desktopu.
/// </summary>
public sealed class ClientSurfaceControl : Control, IWindowFocusTarget
{
    private readonly ClientBitmaps _bitmaps = new(popups: false);
    private readonly HashSet<uint> _keys = [];
    private readonly ClientPointer _pointer = new();
    private List<ClientBitmaps.Piece> _pieces = [];
    private ClientWindowViewModel? _vm;
    private ClientWindowViewModel? _attached;
    private DesktopView? _desktop;
    private Point? _origin;
    private Point? _moving;   // program je zatražio pomeranje prozora: poslednje mesto miša na desktopu
    private Point _lastOnDesktop;
    private bool _unshown;

    static ClientSurfaceControl() => FocusableProperty.OverrideDefaultValue<ClientSurfaceControl>(true);

    public ClientSurfaceControl()
    {
        ClipToBounds = true;
        LayoutUpdated += (_, _) => ReportPlace();
    }

    internal ClientWindowViewModel? Model => _attached;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _vm = DataContext as ClientWindowViewModel;
        if (this.IsAttachedToVisualTree()) Connect();
        ReportSize(Bounds.Size);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _desktop = this.FindAncestorOfType<DesktopView>();
        Connect();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Disconnect();
        _desktop = null;
    }

    private void Connect()
    {
        if (_attached == _vm) return;

        Disconnect();
        if (_vm is null) return;

        _attached = _vm;
        _vm.FrameChanged += Update;
        _vm.CursorChanged += ShowCursor;
        _vm.MoveRequested += BeginMove;
        _desktop?.Popups.Add(this);
        Update();
    }

    private void Disconnect()
    {
        if (_attached is { } vm)
        {
            vm.FrameChanged -= Update;
            vm.CursorChanged -= ShowCursor;
            vm.MoveRequested -= BeginMove;
            _desktop?.Popups.Remove(this);
            _desktop?.ClearCursor(this);
        }

        _attached = null;
        _origin = null;
        _pieces = [];
        _bitmaps.Dispose();
    }

    // ---------- slika ----------

    private void Update()
    {
        if (_attached is not { } vm) return;

        _pieces = _bitmaps.Update(vm.Window);
        _desktop?.Popups.Refresh(this);
        _unshown = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // cela površina prima miša, i pre prve slike
        context.DrawRectangle(Brushes.Black, null, new Rect(Bounds.Size));
        foreach (var piece in _pieces) piece.Draw(context, piece.Target);

        // program crta sledeću sliku tek kad je ova prikazana (skriven prozor ga zaustavlja)
        if (!_unshown || !IsEffectivelyVisible) return;

        _unshown = false;
        _attached?.Window.Shown();
    }

    // ---------- veličina i mesto ----------

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? _vm?.Window.Width ?? 0 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? _vm?.Window.Height ?? 0 : availableSize.Height);

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ReportSize(e.NewSize);
    }

    private void ReportSize(Size size)
    {
        if (_vm is null || size.Width < 1 || size.Height < 1) return;

        var width = (int)Math.Round(size.Width);
        var height = (int)Math.Round(size.Height);
        if (width != _vm.Window.Width || height != _vm.Window.Height) _vm.Window.Resize(width, height);
    }

    // programu treba mesto na ekranu da meniji ostanu na njemu
    private void ReportPlace()
    {
        if (_attached is null || _desktop is null || this.TranslatePoint(default, _desktop) is not { } origin || origin == _origin) return;

        _origin = origin;
        _attached.Window.Place((int)Math.Round(origin.X), (int)Math.Round(origin.Y));
        _desktop.Popups.Invalidate();
    }

    // ---------- tastatura ----------

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _attached?.Window.Focus(true);
        InvalidateVisual();   // vraćen minimizovan prozor: slika se prikaže i programu javi
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _keys.Clear();
        _attached?.Window.Focus(false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_attached is null || e.Handled || DesktopShortcuts.IsReserved(e.Key, e.KeyModifiers)) return;

        var code = EvdevKeys.CodeOf(e.PhysicalKey);
        if (code == 0) return;

        if (_keys.Add(code)) _attached.Window.Key(code, true);   // ponavljanje radi sam program
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        var code = EvdevKeys.CodeOf(e.PhysicalKey);
        if (_attached is null || !_keys.Remove(code)) return;

        _attached.Window.Key(code, false);
        e.Handled = true;
    }

    // tekst program sastavlja sam iz tastera; ne sme da stigne drugoj kontroli
    protected override void OnTextInput(TextInputEventArgs e) => e.Handled = true;

    /// <summary>
    /// Desktop je iskoristio prečicu sa Alt dok je program imao tastaturu: program dobija odlazak i povratak tastature,
    /// inače bi puštanje Alt-a shvatio kao sam Alt (Firefox tada otvara meni).
    /// </summary>
    internal void Interrupt()
    {
        if (_attached is not { } vm || _keys.Count == 0 || !IsFocused) return;

        _keys.Clear();
        vm.Window.Focus(false);
        vm.Window.Focus(true);
    }

    // ---------- miš ----------

    private void ShowCursor()
    {
        if (_attached is { } vm && (IsPointerOver || _pointer.Pressed)) _desktop?.ShowCursor(this, vm.Window.Cursor);
    }

    private void Move(PointerEventArgs e)
    {
        if (_attached is not { } vm) return;

        if (_desktop is not null) _lastOnDesktop = e.GetPosition(_desktop);
        ReportPlace();
        if (_moving is { } from)
        {
            _moving = _lastOnDesktop;
            vm.Drag(_lastOnDesktop.X - from.X, _lastOnDesktop.Y - from.Y);
            return;
        }

        // program prevlači sadržaj (drag and drop): miš ide prozoru ispod pokazivača, ne ovom u kom je pritisnut
        if (_pointer.Pressed && IsClientDrag)
        {
            RouteDrag();
            return;
        }

        var at = e.GetPosition(this);
        vm.Window.PointerMove(at.X, at.Y);
        _desktop?.ShowCursor(this, vm.Window.Cursor);
    }

    private ClientSurfaceControl? _dragOver;   // prozor nad kojim je sadržaj koji se prevlači

    private DesktopViewModel? DesktopModel => _desktop?.DataContext as DesktopViewModel;

    private bool IsClientDrag => DesktopModel?.Services.External.IsDragging == true;

    private void RouteDrag()
    {
        if (_desktop is null || DesktopModel is not { } desktop) return;

        // naš prozor Fajlovi prima fajlove koje program prevlači: dok je pokazivač nad njim, nijedan prozor programa nije odredište
        var files = _desktop.DropTargetAt(_lastOnDesktop);
        var target = files is not null
            ? null
            : _desktop.Popups.SurfaceAt(_lastOnDesktop, _desktop,
                surface => desktop.Windows.FirstOrDefault(w => ReferenceEquals(w.Content, surface.Model))?.ZIndex ?? -1);
        if (target != _dragOver)
        {
            _dragOver?._attached?.Window.PointerLeave();
            _dragOver = target;
        }

        _desktop.ClientDragOver(files, _lastOnDesktop);

        if (target?._attached is { } over && _desktop.TranslatePoint(_lastOnDesktop, target) is { } at) over.Window.PointerMove(at.X, at.Y);
    }

    // kraj prevlačenja sadržaja: puštanje dugmeta spušta sadržaj na prozor nad kojim je (ili prekida)
    private bool EndClientDrag()
    {
        if (!IsClientDrag && _dragOver is null) return false;

        _dragOver = null;
        _desktop?.ClientDragDrop();   // nad našim Fajlovima desktop preuzima fajlove, pre puštanja dugmeta koje bi prevlačenje prekinulo
        _pointer.ReleaseAll(_attached?.Window);
        return true;
    }

    // program je počeo prevlačenje svog prozora (svoje trake): dalje ga pomera desktop
    private void BeginMove()
    {
        if (_attached is not { } vm || !_pointer.Pressed) return;

        _moving = _lastOnDesktop;
        _pointer.ReleaseAll(vm.Window);
        vm.Window.PointerLeave();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Move(e);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        Move(e);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_pointer.Pressed || _moving is not null) return;

        _attached?.Window.PointerLeave();
        _desktop?.ClearCursor(this);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_attached is not { } vm || ClientPointer.ButtonOf(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button) return;

        Focus();
        Move(e);
        _pointer.Press(vm.Window, button, e.GetPosition(this));
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_attached is not { } vm) return;

        if (_moving is not null)
        {
            _moving = null;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (EndClientDrag())
        {
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (ClientPointer.ButtonOf(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button
            || !_pointer.Release(vm.Window, button, e.GetPosition(this))) return;

        if (!_pointer.Pressed) e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _moving = null;
        _dragOver = null;
        _desktop?.ClientDragCancel();
        _pointer.ReleaseAll(_attached?.Window);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_attached is not { } vm) return;

        Move(e);
        vm.Window.PointerScroll(0 - e.Delta.X, 0 - e.Delta.Y);   // 0 - x da ne nastane "minus nula"
        e.Handled = true;
    }
}
