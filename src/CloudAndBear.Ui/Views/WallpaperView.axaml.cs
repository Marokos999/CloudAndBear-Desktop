using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Animirana pozadina: smenjuje sličice iz Assets/wallpaper (12 u sekundi, petlja).
/// Izbor preko promenljive okruženja CLOUDANDBEAR_WALLPAPER: "static" = samo statična slika medveda
/// (štedi procesor, na primer na slabom uređaju). Za snimke i proveru: CLOUDANDBEAR_WALLPAPER_FRAME=N
/// prikazuje sličicu N i zaustavlja animaciju.
/// </summary>
public partial class WallpaperView : UserControl
{
    private const string FrameUri = "avares://CloudAndBear.Ui/Assets/wallpaper/f{0:000}.jpg";
    private const int Fps = 12;

    private readonly List<byte[]> _frames = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1000.0 / Fps) };
    private int _index;

    public WallpaperView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Step();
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

        if (string.Equals(Environment.GetEnvironmentVariable("CLOUDANDBEAR_WALLPAPER"), "static", StringComparison.OrdinalIgnoreCase))
            return;

        if (_frames.Count == 0)
            LoadFrames();
        if (_frames.Count == 0)
            return;                                   // nema sličica: ostaje statična slika

        var fixedFrame = Environment.GetEnvironmentVariable("CLOUDANDBEAR_WALLPAPER_FRAME");
        if (int.TryParse(fixedFrame, out var n))
        {
            ShowFrame(Math.Clamp(n, 0, _frames.Count - 1));
            return;                                   // zaustavljeno na izabranoj sličici
        }

        ShowFrame(_index);
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Prelazi na sledeću sličicu (posle poslednje ide prva).</summary>
    public void Step()
    {
        if (_frames.Count == 0)
            return;
        ShowFrame((_index + 1) % _frames.Count);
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
        var previous = Frame.Source as IDisposable;
        Frame.Source = new Bitmap(new MemoryStream(_frames[index]));
        previous?.Dispose();
    }
}
