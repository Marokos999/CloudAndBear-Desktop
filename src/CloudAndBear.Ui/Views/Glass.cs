using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;
using Avalonia.VisualTree;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// "Staklo" od pozadine (uzor ML4W): pilule nemaju prozore ispod sebe, pa ispod njih uvek stoji samo pozadina. Prava
/// zamućenost se ne računa po kadru (DRM crta softverski), nego se slika pozadine jednom smanji 16 puta (kod animirane
/// pozadine pri svakoj sličici) i pilula crta svoj isečak te male slike uvećan glatkim filterom; to izgleda kao blur.
/// Preko toga ide providna boja pilule.
/// </summary>
public sealed class GlassSource
{
    /// <summary>Za koliko se slika pozadine smanjuje; veći broj je jače zamućenje.</summary>
    public const int Divisor = 16;

    private readonly WallpaperView _wallpaper;
    private Bitmap? _last;
    private RenderTargetBitmap? _small;

    public GlassSource(Visual owner, WallpaperView wallpaper)
    {
        Owner = owner;
        _wallpaper = wallpaper;
        wallpaper.Shown += bitmap =>
        {
            _last = bitmap;
            Render();
        };
        wallpaper.SizeChanged += (_, _) => Render();
    }

    /// <summary>Pogled u čijim se merama računaju položaji pilula (koren desktopa).</summary>
    public Visual Owner { get; }

    /// <summary>Gde je pozadina glavnog ekrana (isto što i slika, isečena kao UniformToFill).</summary>
    public Rect Area => _wallpaper.Bounds;

    /// <summary>Smanjena slika pozadine (već sa tamnim slojem koji pozadina ima), ili null dok se slika ne prikaže.</summary>
    public RenderTargetBitmap? Small => _small;

    public event Action? Changed;

    private void Render()
    {
        var area = Area;
        if (_last is null || area.Width < 1 || area.Height < 1) return;

        var size = new PixelSize((int)Math.Ceiling(area.Width / Divisor), (int)Math.Ceiling(area.Height / Divisor));
        if (_small is null || _small.PixelSize != size)
        {
            _small?.Dispose();
            _small = new RenderTargetBitmap(size, new Vector(96, 96));
        }

        var painter = new SmallPainter(_last, Application.Current?.FindResource("WallpaperDimBrush") as IBrush);
        painter.Measure(new Size(size.Width, size.Height));
        painter.Arrange(new Rect(0, 0, size.Width, size.Height));
        _small.Render(painter);
        Changed?.Invoke();
    }

    // slika pozadine u malom, popunjena kao UniformToFill i sa istim tamnim slojem kao pozadina
    private sealed class SmallPainter : Control
    {
        private readonly Bitmap _image;
        private readonly IBrush? _dim;

        public SmallPainter(Bitmap image, IBrush? dim)
        {
            _image = image;
            _dim = dim;
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        }

        public override void Render(DrawingContext context)
        {
            var width = Bounds.Width;
            var height = Bounds.Height;
            var scale = Math.Max(width / _image.Size.Width, height / _image.Size.Height);
            var (drawnWidth, drawnHeight) = (_image.Size.Width * scale, _image.Size.Height * scale);
            context.DrawImage(_image, new Rect(_image.Size), new Rect((width - drawnWidth) / 2, (height - drawnHeight) / 2, drawnWidth, drawnHeight));
            if (_dim is not null) context.DrawRectangle(_dim, null, new Rect(0, 0, width, height));
        }
    }
}

/// <summary>Zajednički izvor "stakla" za sve pilule u desktopu (nasleđuje se niz stablo).</summary>
public static class Glass
{
    public static readonly AttachedProperty<GlassSource?> SourceProperty =
        AvaloniaProperty.RegisterAttached<Control, GlassSource?>("Source", typeof(Glass), inherits: true);

    public static GlassSource? GetSource(Control control) => control.GetValue(SourceProperty);

    public static void SetSource(Control control, GlassSource? value) => control.SetValue(SourceProperty, value);
}

/// <summary>
/// Pozadina pilule: isečak zamućene pozadine ispod nje i providna boja preko njega. Oblik (zaobljenje) uzima od ivice
/// <see cref="Shape"/>; bez izvora stakla (na primer drugi monitor) crta samo boju.
/// </summary>
public sealed class GlassLayer : Control
{
    public static readonly StyledProperty<IBrush?> TintProperty = AvaloniaProperty.Register<GlassLayer, IBrush?>(nameof(Tint));

    private GlassSource? _source;
    private Border? _shape;
    private Point? _drawnAt;

    static GlassLayer()
    {
        AffectsRender<GlassLayer>(TintProperty);
    }

    public GlassLayer()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.MediumQuality);

        // prozor se pomera, a isečak pozadine mora da prati mesto na kom je
        LayoutUpdated += (_, _) =>
        {
            if (_source is not null && this.TranslatePoint(default, _source.Owner) != _drawnAt) InvalidateVisual();
        };
    }

    /// <summary>Providna boja preko zamućene pozadine.</summary>
    public IBrush? Tint
    {
        get => GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>Ivica pilule čije zaobljenje se prati.</summary>
    public Border? Shape
    {
        get => _shape;
        set
        {
            _shape = value;
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _source = Glass.GetSource(this);
        if (_source is not null) _source.Changed += OnChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_source is not null) _source.Changed -= OnChanged;
        _source = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnChanged() => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        var radius = _shape?.CornerRadius.TopLeft ?? 0;
        _drawnAt = _source is null ? null : this.TranslatePoint(default, _source.Owner);
        using (context.PushGeometryClip(new RectangleGeometry(bounds, radius, radius)))
        {
            if (_source is { Small: { } small } source && this.TranslatePoint(default, source.Owner) is { } at)
            {
                var from = at - source.Area.Position;
                var divisor = GlassSource.Divisor;
                context.DrawImage(small, new Rect(from.X / divisor, from.Y / divisor, bounds.Width / divisor, bounds.Height / divisor), bounds);
            }

            if (Tint is { } tint) context.DrawRectangle(tint, null, bounds);
        }
    }
}
