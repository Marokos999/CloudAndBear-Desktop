using System.Windows.Input;
using Avalonia.Threading;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Snimak ekrana: taster Print Screen i dugme "Snimak" u bočnoj traci. Slika ide u <c>Pictures/Snimci</c>.</summary>
public sealed partial class DesktopViewModel
{
    private ICommand? _screenshotCommand;

    /// <summary>Crta ceo ekran u PNG na zadatoj putanji (daje ga pogled); false kad ne uspe.</summary>
    public Func<string, bool>? CaptureScreen { get; set; }

    /// <summary>Folder u koji idu snimci.</summary>
    public string ScreenshotFolder => Path.Combine(Services.Files.Home, "Pictures", "Snimci");

    /// <summary>Koliko dugme čeka da se bočna traka skloni pre snimanja.</summary>
    public TimeSpan ScreenshotDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Dugme u bočnoj traci: prvo zatvara traku (da ne bude na slici), pa snima.</summary>
    public ICommand ScreenshotCommand => _screenshotCommand ??= new RelayCommand(() =>
    {
        CloseFlyouts();
        DispatcherTimer.RunOnce(() => TakeScreenshot(), ScreenshotDelay);
    });

    /// <summary>Snima ekran kakav jeste i javlja gde je slika; vraća putanju, ili null kad snimak nije uspeo.</summary>
    public string? TakeScreenshot()
    {
        var name = $"Snimak {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        var path = Path.Combine(ScreenshotFolder, name + ".png");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(ScreenshotFolder, $"{name} ({n}).png");

        if (CaptureScreen?.Invoke(path) != true)
        {
            Notify("Snimak ekrana nije sačuvan.");
            return null;
        }

        Notify($"Snimak ekrana: Pictures/Snimci/{Path.GetFileName(path)}");
        return path;
    }
}
