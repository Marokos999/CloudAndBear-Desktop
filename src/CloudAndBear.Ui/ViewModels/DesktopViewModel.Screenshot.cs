using System.Windows.Input;
using Avalonia.Threading;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Snimak ekrana: Print Screen i dugme "Snimak" u bočnoj traci biraju deo ekrana mišem (izbor ostaje dok se ne potvrdi:
/// Sačuvaj ili Enter ga čuva u <c>Pictures/Snimci</c> i kopira, Kopiraj ili Ctrl+C samo kopira), Shift+Print Screen snima
/// ceo ekran odmah. Sačuvana slika ide i u međuspremnik spoljnih programa.
/// </summary>
public sealed partial class DesktopViewModel
{
    private ICommand? _screenshotCommand;

    /// <summary>Crta ceo ekran u PNG na zadatoj putanji (daje ga pogled); false kad ne uspe.</summary>
    public Func<string, bool>? CaptureScreen { get; set; }

    /// <summary>Otvara biranje dela ekrana (daje ga pogled); false kad ekran ne može da se nacrta.</summary>
    public Func<bool>? BeginRegionCapture { get; set; }

    /// <summary>Folder u koji idu snimci.</summary>
    public string ScreenshotFolder => Path.Combine(Services.Files.Home, "Pictures", "Snimci");

    /// <summary>Koliko dugme čeka da se bočna traka skloni pre snimanja.</summary>
    public TimeSpan ScreenshotDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Dugme u bočnoj traci: prvo zatvara traku (da ne bude na slici), pa otvara biranje.</summary>
    public ICommand ScreenshotCommand => _screenshotCommand ??= new RelayCommand(() =>
    {
        CloseFlyouts();
        DispatcherTimer.RunOnce(SnipScreen, ScreenshotDelay);
    });

    private TaskCompletionSource<string?>? _portalShot;

    /// <summary>
    /// Snimak koji je preko portala tražio program: ceo ekran odmah, ili (<paramref name="interactive"/>) biranje dela
    /// ekrana, kad se čeka da korisnik sačuva izbor. Vraća putanju do slike; null kad je odustao ili snimak nije uspeo.
    /// </summary>
    public Task<string?> PortalScreenshotAsync(bool interactive)
    {
        if (IsCovered) return Task.FromResult<string?>(null);   // zaključan ekran se ne snima
        if (!interactive) return Task.FromResult(TakeScreenshot());

        _portalShot?.TrySetResult(null);
        var pending = _portalShot = new TaskCompletionSource<string?>();
        if (BeginRegionCapture?.Invoke() != true) pending.TrySetResult(null);
        return pending.Task;
    }

    /// <summary>Biranje dela ekrana je zatvoreno (javlja pogled): ako ništa nije sačuvano, program dobija odustajanje.</summary>
    public void RegionCaptureEnded()
    {
        if (_portalShot is { } pending) Dispatcher.UIThread.Post(() => pending.TrySetResult(null));   // čuvanje, ako ga ima, stiže pre ovoga
    }

    /// <summary>Print Screen: biranje dela ekrana mišem.</summary>
    public void SnipScreen()
    {
        if (BeginRegionCapture?.Invoke() != true) Notify("Snimak ekrana nije uspeo.");
    }

    /// <summary>Shift+Print Screen: ceo ekran kakav jeste; vraća putanju, ili null kad snimak nije uspeo.</summary>
    public string? TakeScreenshot() => SaveScreenshot(path => CaptureScreen?.Invoke(path) == true);

    /// <summary>Isečak samo u međuspremnik programa (dugme Kopiraj i Ctrl+C u biranju), bez fajla.</summary>
    public void CopyScreenshot(byte[] png)
    {
        CopyImage(png);
        Notify("Snimak ekrana je kopiran.");
    }

    /// <summary>
    /// Daje ime novom snimku, čuva ga zadatom radnjom, kopira u međuspremnik programa i javlja gde je; vraća putanju,
    /// ili null kad čuvanje nije uspelo.
    /// </summary>
    public string? SaveScreenshot(Func<string, bool> save)
    {
        var name = $"Snimak {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        var path = Path.Combine(ScreenshotFolder, name + ".png");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(ScreenshotFolder, $"{name} ({n}).png");

        if (!save(path))
        {
            Notify("Snimak ekrana nije sačuvan.");
            return null;
        }

        try
        {
            CopyImage(File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // slika je sačuvana, samo se ne lepi
        }

        Notify($"Snimak ekrana: Pictures/Snimci/{Path.GetFileName(path)}");
        _portalShot?.TrySetResult(path);
        return path;
    }
}
