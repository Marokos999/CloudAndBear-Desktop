using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.LinuxFramebuffer;
using Avalonia.LinuxFramebuffer.Output;
using Avalonia.Threading;
using CloudAndBear.Ui;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using CloudAndBear.Wayland;

namespace CloudAndBear.Device;

/// <summary>
/// Desktop na uređaju (Debian): crta preko DRM/KMS direktno na ekran, bez X11 i Waylanda. Isti pogledi kao u
/// pregledu na PC-u (<c>CloudAndBear.Ui</c>), ovde samo ulaz (tastatura, miš), izbor grafičke kartice i servisi koji
/// čitaju pravi sistem.
/// <para>Opcije: <c>--card=/dev/dri/card1</c> (inače se bira ona na kojoj je ekran), <c>--scale=1.5</c>.</para>
/// <para><c>--open FAJL...</c> ne pokreće desktop, nego traži od pokrenutog da otvori fajl ili folder (tako ga zovu naši
/// <c>.desktop</c> fajlovi, preko xdg-open-a i drugih programa).</para>
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsLinux())
        {
            Console.Error.WriteLine("CloudAndBear.Device radi samo na Linuxu (DRM). Na PC-u koristi CloudAndBear.Preview.");
            return 1;
        }

        if (args is ["--open", .. var files]) return OpenRequests.Run(files, Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), Console.Error);

        // kao korisnik računara (prvi put): preuzmi podešavanja ranijeg sistemskog naloga
        var userSession = UserState.IsUserSession(Environment.GetEnvironmentVariable);
        if (userSession) UserState.Adopt(UserState.Folder(), UserState.ServiceDirectory);

        // raspored tastature je zajednički: ulaz ga menja (Alt+Shift), traka ga prikazuje
        var layouts = new KeyboardLayoutService(KeyboardLayoutService.DefaultStateFile());
        // Wayland server za spoljne programe (null kad ne može da se pokrene: desktop radi i bez njega)
        var wayland = WaylandHost.TryStart(layouts);
        _ = Task.Run(SessionSetup.RunAsync);   // posle Wayland servera, da korisnički servisi dobiju njegovu utičnicu

        // kao korisnik, desktop se podrazumevano pokreće zaključan: na njemu su njegovi fajlovi
        App.Services = DesktopServices.Create(layouts,
            new SettingsService(SettingsService.DefaultFile(), userSession ? new DesktopSettings(LockOnStart: true) : null), wayland);

        var card = Option(args, "--card") ?? FindCard();
        var scale = double.TryParse(Option(args, "--scale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 1.0;

        var started = false;
        try
        {
            var device = CardWait.Open(() => new DrmCard(card), c => CardWait.IsMaster(c.Fd), Console.Error.WriteLine);
            var output = new DrmOutput(device, false, new DrmOutputOptions { Scaling = scale });
            // monitor na drugoj grafičkoj kartici prikazuje istu sliku
            var monitor = new ExternalMonitor(card, output.PixelSize, Redraw, Console.Error.WriteLine);

            return BuildAvaloniaApp()
                .AfterSetup(_ =>
                {
                    started = true;
                    SilenceConsole();   // tek kad ekran radi: pri grešci terminal ostaje kakav je bio
                    monitor.Start();
                })
                .StartLinuxDirect(args, new MirrorOutput(output, monitor.Capture), new KeyboardInputBackend(layouts));
        }
        catch (Exception e) when (!started)
        {
            // ekran nije mogao da se otvori: kratka poruka umesto pada (greške posle pokretanja i dalje padaju, da se vide)
            Console.Error.WriteLine(DisplayError.Describe(e, card));
            return DisplayError.ExitCode;
        }
    }

    // iscrtava ceo desktop ponovo, i kad se na njemu ništa nije promenilo
    private static void Redraw() => Dispatcher.UIThread.Post(() =>
        (Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView?.InvalidateVisual());

    private static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseHarfBuzz()
            .WithInterFont()
            .LogToTrace();

    private static string? Option(string[] args, string name) =>
        args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];

    // Kartica na kojoj je priključen ekran: laptop ima dve grafike (npr. card0 bez ekrana i card1 sa eDP-1), a Avalonia
    // bi uzela prvu. Unutrašnji ekran (eDP, LVDS) ima prednost nad spoljnim.
    private static string? FindCard()
    {
        try
        {
            var connected = Directory.GetDirectories("/sys/class/drm", "card*-*")
                .Where(IsConnected)
                .OrderBy(d => d.Contains("eDP") || d.Contains("LVDS") ? 0 : 1)
                .ThenBy(d => d, StringComparer.Ordinal)
                .FirstOrDefault();

            if (connected is null) return null;

            var name = Path.GetFileName(connected);   // npr. card1-eDP-1
            return "/dev/dri/" + name[..name.IndexOf('-')];
        }
        catch
        {
            return null;
        }
    }

    private static bool IsConnected(string dir)
    {
        try
        {
            return File.ReadAllText(Path.Combine(dir, "status")).Trim() == "connected";
        }
        catch
        {
            return false;
        }
    }

    // tastatura ne sme da odjekuje u konzolu iza ekrana: poseban zadatak čita i odbacuje sve što stigne
    private static void SilenceConsole()
    {
        new Thread(() =>
        {
            try
            {
                Console.CursorVisible = false;
                while (true) Console.ReadKey(true);
            }
            catch
            {
                // nema konzole (npr. servis bez terminala)
            }
        })
        {
            IsBackground = true,
            Name = "console",
        }.Start();
    }
}
