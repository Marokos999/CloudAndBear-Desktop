using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Wayland;

/// <summary>
/// Spoljni programi na uređaju: Wayland utičnica u <c>XDG_RUNTIME_DIR</c> i pokretanje programa. Posle pokretanja
/// <c>WAYLAND_DISPLAY</c> važi za sve što desktop pokrene, pa se programi mogu pokrenuti i iz Terminala.
/// </summary>
public sealed class WaylandHost : IExternalApps, IDisposable
{
    /// <summary>Programi za probu u pokretaču; nude se samo instalirani.</summary>
    private static readonly ExternalProgram[] Known = [new("Foot (proba Waylanda)", "/usr/bin/foot")];

    private readonly Compositor _compositor;
    private readonly Socket _socket;
    private readonly string _path;
    private volatile bool _disposed;

    private WaylandHost(string directory, string name, IKeyboardLayoutService layouts)
    {
        _path = Path.Combine(directory, name);
        Display = name;
        _compositor = new Compositor();
        _compositor.Opened += window => Opened?.Invoke(window);

        File.Delete(_path);   // ostatak od prošlog pokretanja (radi samo jedan desktop po korisniku)
        _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _socket.Bind(new UnixDomainSocketEndPoint(_path));
        _socket.Listen(16);
        new Thread(Accept) { IsBackground = true, Name = "wayland-accept" }.Start();

        void Layout()
        {
            var index = 0;
            for (var i = 0; i < KeyboardLayout.All.Count; i++)
                if (ReferenceEquals(KeyboardLayout.All[i], layouts.Current)) index = i;
            _compositor.Post(() => _compositor.Seat.SetLayout((uint)index));
        }

        layouts.Changed += Layout;
        Layout();
    }

    /// <summary>Pokreće server; null kad ne može (nema <c>XDG_RUNTIME_DIR</c> ili biblioteke), desktop tada radi bez njega.</summary>
    public static WaylandHost? TryStart(IKeyboardLayoutService layouts, string? directory = null, string name = "wayland-cab")
    {
        directory ??= Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            Console.Error.WriteLine("Wayland: nema XDG_RUNTIME_DIR, spoljni programi ne rade.");
            return null;
        }

        try
        {
            var host = new WaylandHost(directory, name, layouts);
            Environment.SetEnvironmentVariable("WAYLAND_DISPLAY", name);
            Environment.SetEnvironmentVariable("XDG_SESSION_TYPE", "wayland");
            return host;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Wayland: server nije pokrenut: {e.Message}");
            return null;
        }
    }

    /// <summary>Ime utičnice (<c>WAYLAND_DISPLAY</c>).</summary>
    public string Display { get; }

    public IReadOnlyList<ExternalProgram> Programs => Known.Where(p => File.Exists(p.Command)).ToList();

    public event Action<IClientWindow>? Opened;

    public string? Launch(ExternalProgram program)
    {
        try
        {
            var start = new ProcessStartInfo(program.Command) { UseShellExecute = false };
            if (Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home) start.WorkingDirectory = home;
            using var process = Process.Start(start);
            return null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return $"{program.Name} nije pokrenut: {e.Message}";
        }
    }

    public void SetScreenSize(int width, int height) => _compositor.SetScreenSize(width, height);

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
        _socket.Dispose();
        File.Delete(_path);
        _compositor.Dispose();
    }
}
