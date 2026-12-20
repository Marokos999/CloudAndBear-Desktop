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
    /// Zahtev programa preko portala. Snimak celog ekrana bez biranja bi program dobio a da korisnik ništa ne vidi, pa se
    /// za njega prvo pita (kao za deljenje ekrana); biranje dela ekrana korisnik ionako sam potvrđuje.
    /// </summary>
    public async Task<string?> PortalScreenshotAsync(string app, bool interactive)
    {
        if (interactive) return await PortalScreenshotAsync(true);
        if (!await AskShareAsync(app, "traži snimak celog ekrana.")) return null;

        await Task.Delay(200);   // pitanje se sklanja sa ekrana pre snimka
        return await PortalScreenshotAsync(false);
    }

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
    /// <summary>Izvuci tekst: čita tekst sa isečka i kopira ga u međuspremnik; javlja šta se desilo.</summary>
    public async Task ReadScreenshotTextAsync(byte[] png)
    {
        if (!Services.Ocr.IsAvailable)
        {
            Notify("Za tekst sa slike treba paket tesseract-ocr. Nađi ga u Programima.");
            return;
        }

        Notify("Čitam tekst sa slike…");
        var (text, problem) = await Services.Ocr.ReadAsync(png);
        if (problem is not null) Notify($"Tekst nije pročitan: {problem}");
        else if (string.IsNullOrWhiteSpace(text)) Notify("Na izabranom delu nema teksta koji se može pročitati.");
        else
        {
            CopyText?.Invoke(text);
            RememberClipboard(text);
            Notify($"Tekst sa slike je kopiran ({text.Length} znakova).");
        }
    }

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
    // ---- snimak aktivnog prozora (Alt+Print Screen) ----

    /// <summary>Crta zadati deo ekrana u PNG (daje ga pogled); false kad ne uspe.</summary>
    public Func<string, Avalonia.Rect, bool>? CaptureArea { get; set; }

    /// <summary>Alt+Print Screen: samo aktivni prozor, sa okvirom; bez prozora ceo ekran.</summary>
    public string? TakeWindowScreenshot()
    {
        if (ActiveWindow is not { IsMinimized: false } window) return TakeScreenshot();

        var area = new Avalonia.Rect(window.Left, window.Top, window.Width, window.Height);
        return SaveScreenshot(path => CaptureArea?.Invoke(path, area) == true);
    }

    // ---- video snimak ekrana (Ctrl+Shift+Print Screen) ----

    private DispatcherTimer? _recordTimer;
    private string? _recordPath;
    private DateTime _recordStart;
    private bool _isRecording;
    private ICommand? _toggleRecording;

    /// <summary>Slika celog ekrana za video (daje je pogled); null kad ekran ne može da se nacrta.</summary>
    public Func<Services.ScreenFrame?>? GrabScreenFrame { get; set; }

    /// <summary>Slika u sekundi: dovoljno za uputstvo, a ne koči desktop.</summary>
    public const int RecordFps = 10;

    public string RecordingFolder => Path.Combine(Services.Files.Home, "Videos", "Snimci");

    public bool IsRecording
    {
        get => _isRecording;
        private set
        {
            if (Set(ref _isRecording, value)) Raise(nameof(RecordingText));
        }
    }

    /// <summary>Tekst oznake dok se snima: proteklo vreme.</summary>
    public string RecordingText => _isRecording ? $"Snima se {(DateTime.Now - _recordStart):m\\:ss}" : "";

    public ICommand ToggleRecordingCommand => _toggleRecording ??= new RelayCommand(ToggleRecording);

    /// <summary>Ctrl+Shift+Print Screen: počinje ili završava video snimak celog ekrana.</summary>
    public void ToggleRecording()
    {
        if (IsRecording) StopRecording();
        else StartRecording();
    }

    private void StartRecording()
    {
        if (IsCovered) return;   // zaključan ekran se ne snima
        if (GrabScreenFrame?.Invoke() is not { } first)
        {
            Notify("Video snimak nije pokrenut: ekran ne može da se nacrta.");
            return;
        }

        var name = $"Snimak {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        var path = Path.Combine(RecordingFolder, name + ".mp4");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(RecordingFolder, $"{name} ({n}).mp4");
        if (Services.Recorder.Start(path, first.Width, first.Height, RecordFps) is { } problem)
        {
            Notify(problem);
            return;
        }

        _recordPath = path;
        _recordStart = DateTime.Now;
        IsRecording = true;
        Services.Recorder.Write(first.Pixels);
        _recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000.0 / RecordFps) };
        _recordTimer.Tick += (_, _) => RecordFrame();
        _recordTimer.Start();
        Notify("Snimanje ekrana je počelo. Kraj: Ctrl+Shift+Print Screen ili dugme u oznaci gore.");
    }

    /// <summary>Jedna slika u video (zove je tajmer; provere je zovu same).</summary>
    public void RecordFrame()
    {
        if (!IsRecording) return;
        if (IsCovered)
        {
            StopRecording();
            return;
        }

        if (GrabScreenFrame?.Invoke() is { } frame) Services.Recorder.Write(frame.Pixels);
        Raise(nameof(RecordingText));
    }

    public void StopRecording()
    {
        if (!IsRecording) return;

        _recordTimer?.Stop();
        _recordTimer = null;
        IsRecording = false;
        var problem = Services.Recorder.Stop();
        Notify(problem ?? $"Video snimak: Videos/Snimci/{Path.GetFileName(_recordPath)}");
        _recordPath = null;
    }
}
