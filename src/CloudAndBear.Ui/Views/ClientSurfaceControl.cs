using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Sadržaj prozora spoljnog programa: crta njegove slojeve, prosleđuje mu tastaturu i miša i javlja mu veličinu.
/// Prečice desktopa (Alt+Tab...) ostaju desktopu.
/// </summary>
public sealed class ClientSurfaceControl : Control, IWindowFocusTarget
{
    private readonly Dictionary<SurfaceImage, (WriteableBitmap Bitmap, long Version)> _bitmaps = [];
    private readonly List<(SurfaceImage Image, Point At)> _layers = [];
    private readonly HashSet<uint> _keys = [];
    private readonly HashSet<uint> _buttons = [];
    private ClientWindowViewModel? _vm;
    private bool _unshown;

    static ClientSurfaceControl() => FocusableProperty.OverrideDefaultValue<ClientSurfaceControl>(true);

    public ClientSurfaceControl() => ClipToBounds = true;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null) _vm.FrameChanged -= Update;
        _vm = DataContext as ClientWindowViewModel;
        if (_vm is null) return;

        _vm.FrameChanged += Update;
        Update();
        ReportSize(Bounds.Size);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is not null) _vm.FrameChanged -= Update;
        foreach (var (bitmap, _) in _bitmaps.Values) bitmap.Dispose();
        _bitmaps.Clear();
        _layers.Clear();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_vm is null) return;

        _vm.FrameChanged -= Update;
        _vm.FrameChanged += Update;
        Update();
    }

    // ---------- slika ----------

    // prekopira nove slike programa u bitmape (pikseli važe samo dok traje čitanje)
    private void Update()
    {
        if (_vm is null) return;

        _layers.Clear();
        var used = new HashSet<SurfaceImage>();
        _vm.Window.Read(layers =>
        {
            foreach (var layer in layers)
            {
                var image = layer.Image;
                used.Add(image);
                if (!_bitmaps.TryGetValue(image, out var entry))
                    entry = (new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888,
                        image.Opaque ? AlphaFormat.Opaque : AlphaFormat.Premul), -1);
                if (entry.Version != image.Version)
                {
                    Copy(image, entry.Bitmap);
                    entry.Version = image.Version;
                }

                _bitmaps[image] = entry;
                _layers.Add((image, new Point(layer.X, layer.Y)));
            }
        });

        foreach (var stale in _bitmaps.Keys.Where(k => !used.Contains(k)).ToList())
        {
            _bitmaps[stale].Bitmap.Dispose();
            _bitmaps.Remove(stale);
        }

        _unshown = true;
        InvalidateVisual();
    }

    private static void Copy(SurfaceImage image, WriteableBitmap bitmap)
    {
        using var target = bitmap.Lock();
        var row = image.Width * 4;
        for (var y = 0; y < image.Height; y++)
            Marshal.Copy(image.Pixels, y * image.Stride, target.Address + y * target.RowBytes, row);
    }

    public override void Render(DrawingContext context)
    {
        // cela površina prima miša, i pre prve slike
        context.DrawRectangle(Brushes.Black, null, new Rect(Bounds.Size));
        foreach (var (image, at) in _layers)
            if (_bitmaps.TryGetValue(image, out var entry))
                context.DrawImage(entry.Bitmap, new Rect(at, new Size(image.Width, image.Height)));

        // program crta sledeću sliku tek kad je ova prikazana (skriven prozor ga zaustavlja)
        if (!_unshown || !IsEffectivelyVisible) return;

        _unshown = false;
        _vm?.Window.Shown();
    }

    // ---------- veličina ----------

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

    // ---------- tastatura ----------

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _vm?.Window.Focus(true);
        InvalidateVisual();   // vraćen minimizovan prozor: slika se prikaže i programu javi
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _keys.Clear();
        _vm?.Window.Focus(false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_vm is null || e.Handled || DesktopShortcuts.IsReserved(e.Key, e.KeyModifiers)) return;

        var code = EvdevKeys.CodeOf(e.PhysicalKey);
        if (code == 0) return;

        if (_keys.Add(code)) _vm.Window.Key(code, true);   // ponavljanje radi sam program
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        var code = EvdevKeys.CodeOf(e.PhysicalKey);
        if (_vm is null || !_keys.Remove(code)) return;

        _vm.Window.Key(code, false);
        e.Handled = true;
    }

    // tekst program sastavlja sam iz tastera; ne sme da stigne drugoj kontroli
    protected override void OnTextInput(TextInputEventArgs e) => e.Handled = true;

    // ---------- miš ----------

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
        if (_buttons.Count == 0) _vm?.Window.PointerLeave();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm is null || ButtonOf(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button) return;

        Focus();
        Move(e);
        _buttons.Add(button);
        e.Pointer.Capture(this);
        _vm.Window.PointerButton(button, true);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_vm is null || ButtonOf(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button || !_buttons.Remove(button)) return;

        Move(e);
        _vm.Window.PointerButton(button, false);
        if (_buttons.Count == 0) e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        foreach (var button in _buttons) _vm?.Window.PointerButton(button, false);
        _buttons.Clear();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_vm is null) return;

        Move(e);
        _vm.Window.PointerScroll(0 - e.Delta.X, 0 - e.Delta.Y);   // 0 - x da ne nastane "minus nula"
        e.Handled = true;
    }

    private void Move(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        _vm?.Window.PointerMove(at.X, at.Y);
    }

    // Linux kodovi dugmadi miša
    private static uint? ButtonOf(PointerUpdateKind kind) => kind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => 0x110,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => 0x111,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => 0x112,
        PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton1Released => 0x113,
        PointerUpdateKind.XButton2Pressed or PointerUpdateKind.XButton2Released => 0x114,
        _ => null,
    };
}
