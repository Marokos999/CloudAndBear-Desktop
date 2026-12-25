using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Wayland;

/// <summary>
/// Spoljni programi na uređaju: Wayland utičnica u <c>XDG_RUNTIME_DIR</c>, spisak instaliranih programa i njihovo
/// pokretanje. Posle pokretanja <c>WAYLAND_DISPLAY</c> važi za sve što desktop pokrene, pa se programi mogu pokrenuti i
/// iz Terminala.
/// </summary>
public sealed class WaylandHost : IExternalApps, IDisposable
{
    private readonly Compositor _compositor;
    private readonly Socket _socket;
    private readonly OpenRequests _open;
    private readonly string _directory;
    private readonly string _path;
    private volatile bool _disposed;
    private int _launched;

    private WaylandHost(string directory, string name, IKeyboardLayoutService layouts, KeyboardLocks? locks)
    {
        _directory = directory;
        _path = Path.Combine(directory, name);
        Display = name;
        _compositor = new Compositor(layouts: layouts.Layouts);
        _compositor.Opened += window => Opened?.Invoke(window);
        _compositor.Copied += text => Copied?.Invoke(text);
        _compositor.CopiedImage += png => CopiedImage?.Invoke(png);

        File.Delete(_path);   // ostatak od prošlog pokretanja (radi samo jedan desktop po korisniku)
        _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _socket.Bind(new UnixDomainSocketEndPoint(_path));
        _socket.Listen(16);
        new Thread(Accept) { IsBackground = true, Name = "wayland-accept" }.Start();
        _open = new OpenRequests(OpenRequests.SocketPath(directory));
        _open.Requested += file => OpenRequested?.Invoke(file);

        uint GroupOf(IReadOnlyList<KeyboardLayout> all, KeyboardLayout current)
        {
            for (var i = 0; i < all.Count; i++)
                if (ReferenceEquals(all[i], current)) return (uint)i;

            return 0;
        }

        void Layout()
        {
            var group = GroupOf(layouts.Layouts, layouts.Current);
            _compositor.Post(() => _compositor.Seat.SetLayout(group));
        }

        // drugi uključeni rasporedi: programi dobijaju novi raspored (grupe su po redu uključenih)
        void LayoutList()
        {
            var (all, current) = (layouts.Layouts, layouts.Current);
            _compositor.Post(() => _compositor.SetLayouts(all, GroupOf(all, current)));
        }

        layouts.Changed += Layout;
        layouts.LayoutsChanged += LayoutList;
        Layout();
        if (locks is null) return;

        void Locks()
        {
            var (num, caps) = (locks.NumLock, locks.CapsLock);
            _compositor.Post(() => _compositor.Seat.SetLocks(num, caps));
        }

        _compositor.Post(() => _compositor.Seat.ExternalLocks = true);
        locks.Changed += Locks;
        Locks();
    }

    /// <summary>
    /// Programi od sada smeju da šalju slike sa grafičke kartice (<c>linux-dmabuf</c>); <paramref name="device"/> je broj
    /// uređaja kartice na kojoj desktop crta, a null to isključuje. Važi za programe koji se pokrenu posle.
    /// </summary>
    public void SetGpu(ulong? device) => _compositor.Post(() => _compositor.GpuDevice = device);

    /// <summary>Ponavljanje držanog tastera u programima (ponavljanja u sekundi, odlaganje u ms).</summary>
    public void SetKeyRepeat(int rate, int delay) => _compositor.Post(() => _compositor.SetRepeat(rate, delay));

    /// <summary>Pokreće server; null kad ne može (nema <c>XDG_RUNTIME_DIR</c> ili biblioteke), desktop tada radi bez njega.</summary>
    public static WaylandHost? TryStart(IKeyboardLayoutService layouts, string? directory = null, string name = "wayland-cab",
        KeyboardLocks? locks = null)
    {
        directory ??= Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            Console.Error.WriteLine("Wayland: nema XDG_RUNTIME_DIR, spoljni programi ne rade.");
            return null;
        }

        try
        {
            var host = new WaylandHost(directory, name, layouts, locks);
            // programi (i oni iz Terminala) treba da koriste Wayland, ne X11
            foreach (var (key, value) in new[]
                     {
                         ("WAYLAND_DISPLAY", name), ("XDG_SESSION_TYPE", "wayland"), ("XDG_CURRENT_DESKTOP", DesktopEntries.Desktop),
                         ("GDK_BACKEND", "wayland"), ("QT_QPA_PLATFORM", "wayland"), ("MOZ_ENABLE_WAYLAND", "1"),
                         ("ELECTRON_OZONE_PLATFORM_HINT", "wayland"),   // programi na Electronu (starije verzije inače traže X11)
                         ("SDL_VIDEODRIVER", "wayland,x11"), ("CLUTTER_BACKEND", "wayland"),   // igre i stariji GNOME programi
                     })
                Environment.SetEnvironmentVariable(key, value);
            ShowProgramButtons(directory);
            return host;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Wayland: server nije pokrenut: {e.Message}");
            return null;
        }
    }

    // tuđi programi sami crtaju okvir: GTK-u (i Firefoxu i Chrome-u, koji ga slušaju) kaže se da pokažu sva tri dugmeta,
    // kao u Windows-u. Korisnikov ~/.config/gtk-*/settings.ini i dalje ima prednost.
    private static void ShowProgramButtons(string directory)
    {
        try
        {
            var config = Path.Combine(directory, "cloudandbear-xdg");
            foreach (var toolkit in new[] { "gtk-3.0", "gtk-4.0" })
            {
                Directory.CreateDirectory(Path.Combine(config, toolkit));
                File.WriteAllText(Path.Combine(config, toolkit, "settings.ini"), "[Settings]\ngtk-decoration-layout=:minimize,maximize,close\n");
            }

            var others = Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS");
            if (string.IsNullOrEmpty(others)) others = "/etc/xdg";
            if (!others.Split(':').Contains(config)) Environment.SetEnvironmentVariable("XDG_CONFIG_DIRS", $"{config}:{others}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Wayland: GTK podešavanje nije upisano: {e.Message}");
        }
    }

    /// <summary>Ime utičnice (<c>WAYLAND_DISPLAY</c>).</summary>
    public string Display { get; }

    public IReadOnlyList<ExternalProgram> Programs => DesktopEntries.Scan(DataDirectories());

    public event Action<IClientWindow>? Opened;

    public event Action<string>? Copied;

    public event Action<byte[]>? CopiedImage;

    public bool IsDragging => _compositor.Seat.IsDragActive;

    public void BeginFileDrag(IReadOnlyList<string> paths, Action<bool>? done = null)
    {
        if (paths.Count == 0) return;

        // spisak fajlova kako ga programi očekuju (RFC 2483), i isti kao običan tekst za programe koji primaju samo tekst
        var list = string.Concat(paths.Select(p => new Uri(p).AbsoluteUri + "\r\n"));
        var data = new Dictionary<string, byte[]>
        {
            ["text/uri-list"] = System.Text.Encoding.UTF8.GetBytes(list),
            ["text/plain;charset=utf-8"] = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", paths)),
        };
        _compositor.Post(() => _compositor.Seat.StartDesktopDrag(data, dropped => done?.Invoke(dropped)));
    }

    public void EndDrag(bool drop) => _compositor.Post(() => _compositor.Seat.EndDesktopDrag(drop));

    public bool DragHasFiles => _compositor.Seat.DragHasFiles;

    public void DragOverDesktop(bool over) => _compositor.Post(() => _compositor.Seat.DragOverDesktop(over));

    public void DropOnDesktop(Action<IReadOnlyList<string>, bool> done) =>
        _compositor.Post(() => _compositor.Seat.DropOnDesktop((bytes, move) =>
            done(bytes is null ? [] : FileUriList.Paths(System.Text.Encoding.UTF8.GetString(bytes)), move)));

    public void SetClipboard(string text) => _compositor.Post(() => _compositor.Clipboard.SetDesktopText(text));

    public void SetClipboardImage(byte[] png) => _compositor.Post(() => _compositor.Clipboard.SetDesktopImage(png));

    public event Action<string>? OpenRequested;

    public async Task<(ExternalProgram? Program, string? Problem)> FindHandlerAsync(string path)
    {
        // xdg-mime poštuje korisnikov izbor i naš spisak podrazumevanih programa (cloudandbear-mimeapps.list)
        var type = await ProcessRunner.RunAsync("xdg-mime", ["query", "filetype", path], timeoutSeconds: 10);
        if (!type.Ok || type.Output.Length == 0) return (null, $"Vrsta fajla nije prepoznata: {ProcessRunner.FirstLine(type)}.");

        var chosen = await ProcessRunner.RunAsync("xdg-mime", ["query", "default", type.Output], timeoutSeconds: 10);
        var id = chosen.Output.Split('\n')[0].Trim();
        var program = DesktopEntries.Handler(DataDirectories(), id, path);
        // naš .desktop fajl bi vratio isti zahtev desktopu, koji ovu vrstu ne otvara
        if (program is null || Path.GetFileName(program.Command[0]) == "CloudAndBear.Device")
            return (null, $"Nema instaliranog programa za ovu vrstu fajla ({type.Output}).");

        return (program, null);
    }

    public async Task<string?> DefaultBrowserAsync()
    {
        // isto pitanje koje postavlja xdg-open kad program otvori vezu
        var chosen = await ProcessRunner.RunAsync("xdg-mime", ["query", "default", "x-scheme-handler/https"], timeoutSeconds: 10);
        var id = chosen.Output.Split('\n')[0].Trim();
        if (!chosen.Ok || id.Length == 0) return null;

        return id.EndsWith(".desktop", StringComparison.Ordinal) ? id[..^".desktop".Length] : id;
    }

    private static IEnumerable<string> DataDirectories()
    {
        var home = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(home) && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } user)
            home = Path.Combine(user, ".local", "share");
        var system = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (string.IsNullOrEmpty(system)) system = "/usr/local/share:/usr/share";
        return new[] { home ?? "" }.Concat(system.Split(':'));
    }


    /// <summary>Pomoćna skripta koja X11 program pokreće u sopstvenom Xwayland prozoru.</summary>
    public const string X11Helper = "/usr/lib/cloudandbear/x11-run";

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _x11 = new();

    public event Action<ProgramFailure>? LaunchFailed;

    /// <summary>Na sistemu postoji sve za X11 programe (Xwayland, ključ pristupa i naša skripta).</summary>
    public static bool X11Available => File.Exists(X11Helper) && File.Exists("/usr/bin/Xwayland") && File.Exists("/usr/bin/xauth");

    public string? Launch(ExternalProgram program)
    {
        if (program.Command.Count == 0 || !DesktopEntries.IsInstalled(program.Command[0]))
            return $"{program.Name} više nije instaliran.";

        // program za koji se u ovoj sesiji već pokazalo da radi samo kao X11 ide pravo u Xwayland prozor
        return Start(program, x11: _x11.ContainsKey(program.Command[0]) && X11Available);
    }

    private string? Start(ExternalProgram program, bool x11)
    {
        try
        {
            // svaki program u svojoj korisničkoj systemd jedinici (odvojen od desktopa), kad korisnik ima svoj systemd
            var separate = File.Exists("/usr/bin/systemd-run") && Path.Exists(Path.Combine(_directory, "systemd", "private"));
            var first = x11 ? X11Helper : program.Command[0];
            var start = new ProcessStartInfo(separate ? "/usr/bin/systemd-run" : first) { UseShellExecute = false };
            string? unit = null;
            if (separate)
            {
                unit = $"cab-app-{Slug(program.Command[0])}-{Environment.ProcessId}-{Interlocked.Increment(ref _launched)}";
                foreach (var argument in new[] { "--user", "--scope", "--collect", "--quiet", "--unit=" + unit, "--" })
                    start.ArgumentList.Add(argument);
                start.ArgumentList.Add(first);
                unit += ".scope";
            }

            if (x11) start.ArgumentList.Add(program.Command[0]);
            foreach (var argument in program.Command.Skip(1)) start.ArgumentList.Add(argument);
            if (Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home) start.WorkingDirectory = home;
            var process = Process.Start(start);
            if (process is not null) Watch(process, program, x11, unit);
            return null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return $"{program.Name} nije pokrenut: {e.Message}";
        }
    }

    // Program koji se odmah ugasi najčešće ne ume Wayland: jednom se proba u Xwayland prozoru, inače se javlja. Neki
    // pokretači (LibreOffice) izađu odmah sa "uspehom" a posao ostave detetu, pa se gleda cela jedinica i njen ispis.
    private void Watch(Process process, ExternalProgram program, bool x11, string? unit)
    {
        var began = Stopwatch.StartNew();
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            int code;
            try
            {
                code = process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                return;
            }
            finally
            {
                process.Dispose();
            }

            if (_disposed || began.Elapsed > ProgramLaunch.QuickExit) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    var displayError = false;
                    if (unit is not null)
                    {
                        // dok u jedinici ima procesa, program još radi (ili se tek diže)
                        while ((await ProcessRunner.RunAsync("systemctl", ["--user", "is-active", "--quiet", unit], timeoutSeconds: 5)).Ok)
                        {
                            if (began.Elapsed > ProgramLaunch.QuickExit) return;

                            await Task.Delay(400);
                        }

                        await Task.Delay(300);   // ispis stiže u dnevnik sa malim zakašnjenjem
                        var log = await ProcessRunner.RunAsync("journalctl", ["--user", "--user-unit=" + unit, "-o", "cat", "--no-pager", "-n", "60"], timeoutSeconds: 10);
                        displayError = ProgramLaunch.IsDisplayError(log.Output);
                    }

                    if (_disposed) return;

                    switch (ProgramLaunch.AfterExit(code, began.Elapsed, x11, X11Available, displayError))
                    {
                        case ProgramLaunch.Next.RetryX11:
                            Console.Error.WriteLine($"Wayland: {program.Name} se odmah ugasio (kod {code}); probam kao X11 program.");
                            _x11[program.Command[0]] = true;
                            if (Start(program, x11: true) is { } problem) Console.Error.WriteLine($"Wayland: {problem}");
                            break;
                        case ProgramLaunch.Next.Report:
                            if (x11) _x11.TryRemove(program.Command[0], out _);   // ni X11 ne pomaže: sledeći put opet običan start
                            Console.Error.WriteLine($"Wayland: {program.Name} se odmah ugasio (kod {code}).");
                            LaunchFailed?.Invoke(new ProgramFailure(program.Name, code, x11, X11Available));
                            break;
                    }
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"Wayland: praćenje programa {program.Name} nije uspelo: {e.Message}");
                }
            });
        };
    }

    private static string Slug(string path) =>
        new(Path.GetFileName(path).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').Take(40).ToArray());

    public WindowProgram Identify(string appId) => DesktopEntries.Identify(DataDirectories(), appId);

    public void SetScreens(IReadOnlyList<ScreenArea> screens) => _compositor.SetScreens(screens);

    public bool InhibitsIdle => _compositor.InhibitsIdle;

    private void Accept()
    {
        while (!_disposed)
        {
            try
            {
                _compositor.Add(_socket.Accept());
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                if (!_disposed) Thread.Sleep(200);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _open.Dispose();
        _socket.Dispose();
        File.Delete(_path);
        _compositor.Dispose();
    }
}
