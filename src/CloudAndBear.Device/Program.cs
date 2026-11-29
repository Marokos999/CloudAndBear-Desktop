using Avalonia;
using Avalonia.Controls;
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

        // komande instalirane iz arhiva (~/.local/bin) rade u Terminalu i iz pokretača, i kad ih profil ne doda
        if (Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home)
        {
            var commands = Path.Combine(home, ".local", "bin");
            var path = Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin";
            if (!path.Split(':').Contains(commands)) Environment.SetEnvironmentVariable("PATH", $"{commands}:{path}");
        }

        // raspored tastature je zajednički: ulaz ga menja (Alt+Shift), traka ga prikazuje
        var layouts = new KeyboardLayoutService(KeyboardLayoutService.DefaultStateFile());
        // Num Lock i Caps Lock: vodi ih ulaz, a programi (Wayland) dobijaju isto stanje
        var locks = new KeyboardLocks();
        // Wayland server za spoljne programe (null kad ne može da se pokrene: desktop radi i bez njega)
        var wayland = WaylandHost.TryStart(layouts, locks: locks);
        _ = Task.Run(SessionSetup.RunAsync);   // posle Wayland servera, da korisnički servisi dobiju njegovu utičnicu

        // kao korisnik, desktop se podrazumevano pokreće zaključan: na njemu su njegovi fajlovi
        var screens = new ScreenService();
        var preferences = new SettingsService(SettingsService.DefaultFile(), userSession ? new DesktopSettings(LockOnStart: true) : null);
        App.Services = DesktopServices.Create(layouts, preferences, wayland) with { Screens = screens };
        void Repeat()
        {
            var keys = preferences.Current.KeysOrDefault();
            wayland?.SetKeyRepeat(keys.RepeatRate, keys.RepeatDelay);
        }

        preferences.Changed += Repeat;
        Repeat();

        var card = Option(args, "--card") ?? FindCard();
        var scale = double.TryParse(Option(args, "--scale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 1.0;

        var started = false;
        try
        {
            var device = CardWait.Open(() => new DrmCard(card), c => CardWait.IsMaster(c.Fd), Console.Error.WriteLine);
            var panel = new DrmOutput(device, false, new DrmOutputOptions { Scaling = scale });
            // monitor na drugoj grafičkoj kartici proširuje radnu površinu ili prikazuje istu sliku (Podešavanja)
            var output = new ScreenOutput(panel);
            var input = new KeyboardInputBackend(layouts, preferences, locks);
            var settings = App.Services!.Settings;
            var monitor = new ExternalMonitor(card, panel.PixelSize,
                () => (settings.Current.ExtendDesktop, settings.Current.MonitorOnLeft),
                arrangement => Arrange(output, input.Pointer, screens, arrangement), Redraw, Console.Error.WriteLine);
            output.Monitor = monitor;

            return BuildAvaloniaApp()
                .AfterSetup(_ =>
                {
                    started = true;
                    SilenceConsole();   // tek kad ekran radi: pri grešci terminal ostaje kakav je bio
                    monitor.Start();
                })
                .StartLinuxDirect(args, output, input);
        }
        catch (Exception e) when (!started)
        {
            // ekran nije mogao da se otvori: kratka poruka umesto pada (greške posle pokretanja i dalje padaju, da se vide)
            Console.Error.WriteLine(DisplayError.Describe(e, card));
            return DisplayError.ExitCode;
        }
    }

    // iscrtava ceo desktop ponovo, i kad se na njemu ništa nije promenilo
    private static void Redraw() => Dispatcher.UIThread.Post(() => MainView?.InvalidateVisual());

    private static Control? MainView => (Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView;

    // monitor je uključen, isključen ili premešten: veća površina za crtanje, miš po oba ekrana i raspored u ljusci
    private static void Arrange(ScreenOutput output, PointerInput pointer, ScreenService screens, ScreenArrangement? arrangement) =>
        Dispatcher.UIThread.Post(() =>
        {
            output.Arrangement = arrangement;
            var layout = arrangement?.ToLayout(output.Scaling);
            pointer.Screens = layout is null ? null : [layout.Primary, layout.Secondary];
            screens.Set(layout);
            // Avalonia na DRM-u sama ne javlja novu veličinu površine
            if (MainView is { } view && TopLevel.GetTopLevel(view)?.PlatformImpl is { } window)
                window.Resized?.Invoke(output.PixelSize.ToSize(output.Scaling), WindowResizeReason.Unspecified);
            MainView?.InvalidateVisual();
        });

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
