using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Crta sliku na sredini: uklopljenu u prozor (bez uvećavanja malih) ili u zadatoj razmeri, okrenutu po potrebi.
/// Prevlačenje pomera uvećanu sliku, točkić uvećava oko kursora, dvoklik menja "ceo prozor" i 100 %.
/// </summary>
public sealed class ImageCanvas : Control, IWindowFocusTarget
{
    public static readonly StyledProperty<Bitmap?> SourceProperty = AvaloniaProperty.Register<ImageCanvas, Bitmap?>(nameof(Source));

    public static readonly StyledProperty<double?> ZoomProperty =
        AvaloniaProperty.Register<ImageCanvas, double?>(nameof(Zoom), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> ShownZoomProperty =
        AvaloniaProperty.Register<ImageCanvas, double>(nameof(ShownZoom), 1, defaultBindingMode: BindingMode.OneWayToSource);

    public static readonly StyledProperty<int> DegreesProperty = AvaloniaProperty.Register<ImageCanvas, int>(nameof(Degrees));

    public static readonly StyledProperty<bool> MirrorProperty = AvaloniaProperty.Register<ImageCanvas, bool>(nameof(Mirror));

    private Vector _pan;
    private Point? _dragFrom;
    private bool _zooming;

    static ImageCanvas()
    {
        FocusableProperty.OverrideDefaultValue<ImageCanvas>(true);
        AffectsRender<ImageCanvas>(SourceProperty, ZoomProperty, DegreesProperty, MirrorProperty);
    }

    public ImageCanvas()
    {
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.MediumQuality);
    }

    public Bitmap? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public double? Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public double ShownZoom
    {
        get => GetValue(ShownZoomProperty);
        set => SetValue(ShownZoomProperty, value);
    }

    public int Degrees
    {
        get => GetValue(DegreesProperty);
        set => SetValue(DegreesProperty, value);
    }

    public bool Mirror
    {
        get => GetValue(MirrorProperty);
        set => SetValue(MirrorProperty, value);
    }

    /// <summary>Pomeraj slike od sredine prozora.</summary>
    public Vector Pan => _pan;

    // mere slike posle okretanja
    private Size Turned => Source is not { } image ? default
        : Degrees % 180 == 0 ? new Size(image.PixelSize.Width, image.PixelSize.Height)
        : new Size(image.PixelSize.Height, image.PixelSize.Width);

    private double FitZoom
    {
        get
        {
            var size = Turned;
            return size.Width <= 0 || Bounds.Width <= 0 ? 1 : Math.Min(1, Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height));
        }
    }

    private double Scale => Zoom ?? FitZoom;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SourceProperty || change.Property == DegreesProperty) _pan = default;
        else if (change.Property == ZoomProperty)
        {
            // dugmad i tastatura uvećavaju oko sredine: pomeraj raste zajedno sa slikom
            var (before, after) = change.GetOldAndNewValue<double?>();
            if (after is null) _pan = default;
            else if (!_zooming && before is > 0) _pan *= after.Value / before.Value;
        }
        else if (change.Property != BoundsProperty) return;

        Update();
    }

    private void Update()
    {
        Limit();
        SetCurrentValue(ShownZoomProperty, Scale);
        InvalidateVisual();
    }

    // slika manja od prozora ostaje na sredini, a veća ne može da se odvuče dalje od svoje ivice
    private void Limit()
    {
        var size = Turned * Scale;
        var x = Math.Max(0, (size.Width - Bounds.Width) / 2);
        var y = Math.Max(0, (size.Height - Bounds.Height) / 2);
        _pan = new Vector(Math.Clamp(_pan.X, -x, x), Math.Clamp(_pan.Y, -y, y));
    }

    /// <summary>Matrica koja tačke slike prenosi na kontrolu.</summary>
    public Matrix Placement()
    {
        if (Source is not { } image) return Matrix.Identity;

        return Matrix.CreateTranslation(-image.PixelSize.Width / 2.0, -image.PixelSize.Height / 2.0)
               * Matrix.CreateScale(Mirror ? -1 : 1, 1)
               * Matrix.CreateRotation(Degrees * Math.PI / 180)
               * Matrix.CreateScale(Scale, Scale)
               * Matrix.CreateTranslation(Bounds.Width / 2 + _pan.X, Bounds.Height / 2 + _pan.Y);
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));   // cela površina prima miša
        if (Source is not { } image) return;

        using (context.PushTransform(Placement()))
            context.DrawImage(image, new Rect(0, 0, image.PixelSize.Width, image.PixelSize.Height));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Source is null || e.Delta.Y == 0) return;

        var before = Scale;
        var after = Math.Clamp(before * Math.Pow(ImageViewModel.ZoomStep, e.Delta.Y), ImageViewModel.MinZoom, ImageViewModel.MaxZoom);
        // tačka slike pod kursorom ostaje pod kursorom
        var from = e.GetPosition(this) - new Point(Bounds.Width / 2, Bounds.Height / 2);
        var pan = new Vector(from.X, from.Y) - (new Vector(from.X, from.Y) - _pan) * (after / before);
        _zooming = true;
        _pan = pan;
        SetCurrentValue(ZoomProperty, after);
        _zooming = false;
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        Focus();
        if (e.ClickCount == 2) SetCurrentValue(ZoomProperty, Zoom is null ? 1 : (double?)null);
        else
        {
            _dragFrom = e.GetPosition(this);
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is not { } from) return;

        var at = e.GetPosition(this);
        _pan += new Vector(at.X - from.X, at.Y - from.Y);
        _dragFrom = at;
        Limit();
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragFrom is null) return;

        _dragFrom = null;
        e.Pointer.Capture(null);
    }
}
