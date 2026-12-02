using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Animirana pozadina: smenjuje sličice iz Assets/wallpaper (12 u sekundi, petlja). Animaciju isključuje svojstvo
/// <see cref="Animated"/> (Podešavanja) ili promenljiva okruženja CLOUDANDBEAR_WALLPAPER=static (štedi procesor, na primer
/// na slabom uređaju); tada se vidi statična slika medveda. Za snimke i proveru: CLOUDANDBEAR_WALLPAPER_FRAME=N
/// prikazuje sličicu N i zaustavlja animaciju.
/// </summary>
public partial class WallpaperView : UserControl
{
    public static readonly StyledProperty<bool> AnimatedProperty =
        AvaloniaProperty.Register<WallpaperView, bool>(nameof(Animated), defaultValue: true);

    private const string FrameUri = "avares://CloudAndBear.Ui/Assets/wallpaper/f{0:000}.jpg";
    private const string StaticUri = "avares://CloudAndBear.Ui/Assets/wallpaper-bear.jpg";
    private const int Fps = 12;

    public static readonly StyledProperty<WallpaperChoice?> ChoiceProperty =
        AvaloniaProperty.Register<WallpaperView, WallpaperChoice?>(nameof(Choice));

    private Bitmap? _custom;                    // slika izabrane pozadine (preliv ili fajl), uništava se kad se zameni
    private readonly List<byte[]> _frames = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1000.0 / Fps) };
    private Bitmap? _frameBitmap;   // sličica koju smo mi napravili (uništava se kad se zameni)
    private Bitmap? _static;        // statična slika, pravi se jednom
    private int _index;

    public WallpaperView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Step();
    }

    /// <summary>
    /// Izabrana pozadina; medved (ili ništa) je animacija ili statična slika, a ostale (preliv, slika iz foldera) su uvek
    /// statične.
    /// </summary>
    public WallpaperChoice? Choice
    {
        get => GetValue(ChoiceProperty);
        set => SetValue(ChoiceProperty, value);
    }

    /// <summary>Da li se pozadina animira (inače je statična slika).</summary>
    public bool Animated
    {
        get => GetValue(AnimatedProperty);
        set => SetValue(AnimatedProperty, value);
    }

    /// <summary>Broj učitanih sličica (0 dok se ne učitaju ili kad je animacija isključena).</summary>
    public int FrameCount => _frames.Count;

    /// <summary>Redni broj sličice koja se trenutno vidi.</summary>
    public int CurrentFrame => _index;

    /// <summary>Da li tajmer trenutno smenjuje sličice.</summary>
    public bool IsRunning => _timer.IsEnabled;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Apply();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if ((change.Property == AnimatedProperty || change.Property == ChoiceProperty) && TopLevel.GetTopLevel(this) is not null)
            Apply();
    }

    /// <summary>Javlja svaku sliku koja se prikaže (sličica animacije ili statična), da "staklo" ispod pilula bude od iste slike.</summary>
    public event Action<Bitmap>? Shown;

    /// <summary>Prelazi na sledeću sličicu (posle poslednje ide prva).</summary>
    public void Step()
    {
        if (_frames.Count == 0)
            return;
        ShowFrame((_index + 1) % _frames.Count);
    }

    /// <summary>Postavlja ono što treba po trenutnim podešavanjima: animaciju, zaustavljenu sličicu ili statičnu sliku.</summary>
    private void Apply()
    {
        if (Choice is { Kind: not WallpaperKind.Bear } choice)
        {
            ShowChoice(choice);
            return;
        }

        var forcedStatic = string.Equals(Environment.GetEnvironmentVariable("CLOUDANDBEAR_WALLPAPER"), "static", StringComparison.OrdinalIgnoreCase);
        if (forcedStatic || !Animated)
        {
            ShowStatic();
            return;
        }

        if (_frames.Count == 0)
            LoadFrames();
        if (_frames.Count == 0)
        {
            ShowStatic();                             // nema sličica: ostaje statična slika
            return;
        }

        var fixedFrame = Environment.GetEnvironmentVariable("CLOUDANDBEAR_WALLPAPER_FRAME");
        if (int.TryParse(fixedFrame, out var n))
        {
            _timer.Stop();
            ShowFrame(Math.Clamp(n, 0, _frames.Count - 1));
            return;                                   // zaustavljeno na izabranoj sličici
        }

        ShowFrame(_index);
        _timer.Start();
    }

    private void LoadFrames()
    {
        for (var i = 0; ; i++)
        {
            var uri = new Uri(string.Format(FrameUri, i));
            if (!AssetLoader.Exists(uri))
                break;
            using var stream = AssetLoader.Open(uri);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            _frames.Add(memory.ToArray());            // JPEG ostaje sažet; dekodira se samo sličica koja se crta
        }
    }

    private void ShowFrame(int index)
    {
        _index = index;
        var previous = _frameBitmap;
        _frameBitmap = new Bitmap(new MemoryStream(_frames[index]));
        Frame.Source = _frameBitmap;
        Shown?.Invoke(_frameBitmap);
        previous?.Dispose();
        ReleaseCustom();
    }

    private void ShowStatic()
    {
        _timer.Stop();
        _static ??= new Bitmap(AssetLoader.Open(new Uri(StaticUri)));

        var previous = _frameBitmap;
        _frameBitmap = null;
        Frame.Source = _static;
        Shown?.Invoke(_static);
        previous?.Dispose();
        ReleaseCustom();
    }

    // izabrana pozadina koja nije medved: preliv ili slika iz foldera; nikad se ne animira
    private void ShowChoice(WallpaperChoice choice)
    {
        _timer.Stop();
        Bitmap bitmap;
        try
        {
            bitmap = WallpaperImages.Load(choice);
        }
        catch (Exception)
        {
            ShowStatic();   // slika koja se ne čita (obrisana, oštećena): ostaje medved
            return;
        }

        var previousFrame = _frameBitmap;
        var previousCustom = _custom;
        _frameBitmap = null;
        _custom = bitmap;
        Frame.Source = bitmap;
        Shown?.Invoke(bitmap);
        previousFrame?.Dispose();
        previousCustom?.Dispose();
    }

    private void ReleaseCustom()
    {
        _custom?.Dispose();
        _custom = null;
    }
}
