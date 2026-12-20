using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Prozor Kamere: slike sa niti kamere se prepisuju u bitmapu na niti prikaza, najviše jedna na čekanju.</summary>
public partial class CameraView : UserControl
{
    private CameraViewModel? _camera;
    private WriteableBitmap? _bitmap;
    private int _pending;

    public CameraView()
    {
        InitializeComponent();
        Focusable = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Detach();
        _camera = DataContext as CameraViewModel;
        if (_camera is null) return;

        _camera.FrameArrived += OnFrame;
        _camera.PropertyChanged += OnChanged;
        ApplyMirror();
        Show();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        PhotoButton.Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Detach();
    }

    private void Detach()
    {
        if (_camera is null) return;

        _camera.FrameArrived -= OnFrame;
        _camera.PropertyChanged -= OnChanged;
        _camera = null;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CameraViewModel.Mirror)) ApplyMirror();
    }

    private void ApplyMirror() => Preview.RenderTransform = _camera?.Mirror == true ? new ScaleTransform(-1, 1) : null;

    // nit kamere: sledeća slika se ne zakazuje dok prethodna nije prikazana
    private void OnFrame()
    {
        if (Interlocked.Exchange(ref _pending, 1) != 0) return;

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _pending, 0);
            Show();
        }, DispatcherPriority.Render);
    }

    private void Show()
    {
        if (_camera?.Latest is not { } frame)
        {
            Preview.Source = null;
            return;
        }

        if (_bitmap is null || _bitmap.PixelSize.Width != frame.Width || _bitmap.PixelSize.Height != frame.Height)
            _bitmap = new WriteableBitmap(new PixelSize(frame.Width, frame.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);

        using (var locked = _bitmap.Lock())
        {
            for (var y = 0; y < frame.Height; y++)
                Marshal.Copy(frame.Pixels, y * frame.Width * 4, locked.Address + y * locked.RowBytes, frame.Width * 4);
        }

        Preview.Source = _bitmap;
        Preview.InvalidateVisual();
    }

    // razmak slika (i kad fokus nije na dugmetu)
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Space || e.Source is Button or ToggleSwitch or ComboBox or Slider) return;

        _camera?.TakePhoto();
        e.Handled = true;
    }
}
