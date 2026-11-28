using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.OpenGL;

namespace CloudAndBear.Device;

/// <summary>
/// Preslikavanje na spoljni monitor: posebna nit svake sekunde traži priključen monitor na drugoj grafičkoj kartici i
/// prikazuje mu svaku nacrtanu sliku. Nit koja crta samo prepiše sliku iz grafike (<see cref="Capture"/>), a sve ostalo
/// radi ova nit, pa spor ili neispravan monitor ne zaustavlja desktop: greška ga samo isključi i ode u dnevnik.
/// </summary>
internal sealed class ExternalMonitor(string? primaryDevice, PixelSize picture, Action redraw, Action<string> log)
{
    private static readonly bool Timing = Environment.GetEnvironmentVariable("CLOUDANDBEAR_MONITOR_TIMING") == "1";

    private readonly AutoResetEvent _wake = new(false);
    private readonly object _frames = new();

    // tri bafera: u jedan upisuje nit koja crta, jedan se prikazuje, a treći čeka kao najnovija slika
    private byte[] _drawing = [], _latest = [], _showing = [];
    private PixelSize _latestSize;
    private bool _fresh;

    private volatile bool _wanted;        // monitor je uključen i čeka slike
    private volatile string? _problem;    // greška pri čitanju slike, javlja se iz niti koja crta
    private GlReader? _reader;

    private double _readMs, _showMs;
    private int _shown;

    public void Start()
    {
        if (primaryDevice is null) return;   // glavna kartica nije poznata, pa ni koja je druga

        var tracker = new MonitorTracker("/sys/class/drm", Path.GetFileName(primaryDevice));
        new Thread(() => Run(tracker)) { IsBackground = true, Name = "monitor" }.Start();
    }

    /// <summary>Zove nit koja crta, dok je slika još u grafici (pre prikaza na glavnom ekranu).</summary>
    public void Capture(IGlContext context, PixelSize size)
    {
        if (!_wanted) return;

        try
        {
            var clock = Stopwatch.StartNew();
            if (_drawing.Length != size.Width * size.Height * 4) _drawing = new byte[size.Width * size.Height * 4];
            (_reader ??= new GlReader(context.GlInterface)).Read(context.GlInterface, size, _drawing);

            lock (_frames)
            {
                (_drawing, _latest) = (_latest, _drawing);
                _latestSize = size;
                _fresh = true;
                _readMs += clock.Elapsed.TotalMilliseconds;
            }
        }
        catch (Exception e)
        {
            _wanted = false;
            _problem = e.Message;
        }

        _wake.Set();
    }

    private void Run(MonitorTracker tracker)
    {
        ExternalScreen? screen = null;
        MonitorTracker.Port? port = null;
        var sinceCheck = Stopwatch.StartNew();
        var sinceReport = Stopwatch.StartNew();
        var first = true;

        void TurnOff()
        {
            _wanted = false;
            screen?.Dispose();
            screen = null;
            port = null;
        }

        void Fail(string reason)
        {
            log($"Spoljni monitor {port}: {reason}. Isključen je dok se ponovo ne priključi.");
            if (port is not null) tracker.Failed(port);
            TurnOff();
        }

        while (true)
        {
            _wake.WaitOne(TimeSpan.FromSeconds(1));
            try
            {
                if (_problem is { } problem)
                {
                    _problem = null;
                    Fail(problem);
                }

                if (first || sinceCheck.Elapsed >= TimeSpan.FromSeconds(1))
                {
                    first = false;
                    sinceCheck.Restart();
                    var wanted = tracker.Choose(port);
                    if (wanted != port)
                    {
                        if (port is not null) log($"Spoljni monitor {port} je isključen.");
                        TurnOff();
                        if (wanted is not null)
                        {
                            port = wanted;
                            screen = ExternalScreen.Open(wanted.Device, wanted.Connector, picture);
                            log($"Spoljni monitor {port}: preslikavanje u {screen.Size.Width}x{screen.Size.Height}.");
                            lock (_frames) _fresh = false;
                            _wanted = true;
                            redraw();   // da slika stigne i kad se na desktopu ništa ne menja
                        }
                    }
                }

                if (screen is not null && Take(out var frame, out var size))
                {
                    var clock = Stopwatch.StartNew();
                    screen.Show(frame, size);
                    _showMs += clock.Elapsed.TotalMilliseconds;
                    _shown++;
                }

                if (Timing && _shown > 0 && sinceReport.Elapsed >= TimeSpan.FromSeconds(5))
                {
                    double read;
                    lock (_frames) (read, _readMs) = (_readMs, 0);
                    log($"merenje: monitor {_shown / sinceReport.Elapsed.TotalSeconds:0.0} slika/s, čitanje {read / _shown:0.0} ms, prikaz {_showMs / _shown:0.0} ms");
                    (_shown, _showMs) = (0, 0);
                    sinceReport.Restart();
                }
            }
            catch (Exception e)
            {
                Fail(e.Message);
            }
        }
    }

    private bool Take(out byte[] frame, out PixelSize size)
    {
        lock (_frames)
        {
            if (_fresh) (_latest, _showing) = (_showing, _latest);
            var taken = _fresh;
            _fresh = false;
            (frame, size) = (_showing, _latestSize);
            return taken;
        }
    }

    // slika iz podrazumevanog bafera (onog koji ide na glavni ekran), u rasporedu bajtova koji očekuje ekran
    private sealed class GlReader
    {
        private const int Framebuffer = 0x8D40, FramebufferBinding = 0x8CA6, Bgra = 0x80E1, UnsignedByte = 0x1401;

        private delegate void ReadPixels(int x, int y, int width, int height, int format, int type, IntPtr pixels);
        private delegate void GetIntegerv(int name, out int value);
        private delegate int GetError();

        private readonly ReadPixels _readPixels;
        private readonly GetIntegerv _getInteger;
        private readonly GetError _getError;

        public GlReader(GlInterface gl)
        {
            T Function<T>(string name) => Marshal.GetDelegateForFunctionPointer<T>(gl.GetProcAddress(name));
            _readPixels = Function<ReadPixels>("glReadPixels");
            _getInteger = Function<GetIntegerv>("glGetIntegerv");
            _getError = Function<GetError>("glGetError");
        }

        public void Read(GlInterface gl, PixelSize size, byte[] target)
        {
            _getInteger(FramebufferBinding, out var bound);
            gl.BindFramebuffer(Framebuffer, 0);
            for (var i = 0; i < 8 && _getError() != 0; i++) { }   // ranije greške nisu naše

            var pin = GCHandle.Alloc(target, GCHandleType.Pinned);
            try
            {
                _readPixels(0, 0, size.Width, size.Height, Bgra, UnsignedByte, pin.AddrOfPinnedObject());
            }
            finally
            {
                pin.Free();
            }

            var error = _getError();
            gl.BindFramebuffer(Framebuffer, bound);
            if (error != 0) throw new InvalidOperationException($"grafika ne daje sliku (glReadPixels 0x{error:x})");
        }
    }
}
