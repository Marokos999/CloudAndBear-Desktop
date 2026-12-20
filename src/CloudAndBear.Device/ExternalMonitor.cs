using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.OpenGL;

namespace CloudAndBear.Device;

/// <summary>
/// Spoljni monitor na drugoj grafičkoj kartici: posebna nit svake sekunde traži priključen monitor, uključuje ga po
/// Podešavanjima (proširena radna površina ili ista slika) i prikazuje mu slike. Nit koja crta samo prepiše njegov deo
/// slike iz grafike (<see cref="Capture"/>), a sve ostalo radi ova nit, pa spor ili neispravan monitor ne zaustavlja
/// desktop: greška ga samo isključi i ode u dnevnik.
/// </summary>
internal sealed class ExternalMonitor(string? primaryDevice, PixelSize panel, Func<(bool Extend, bool OnLeft, string? Mode, bool Off, bool Vertical)> settings,
    Action<ScreenArrangement?> arranged, Action redraw, Action<string> log, Action<string?>? currentMode = null,
    int primaryCard = -1, string? panelConnector = null)
{
    private static readonly bool Timing = Environment.GetEnvironmentVariable("CLOUDANDBEAR_MONITOR_TIMING") == "1";

    private readonly AutoResetEvent _wake = new(false);
    private readonly object _frames = new();

    // tri bafera: u jedan upisuje nit koja crta, jedan se prikazuje, a treći čeka kao najnovija slika
    private byte[] _drawing = [], _latest = [], _showing = [];
    private PixelSize _latestSize;
    private bool _fresh;

    private volatile bool _wanted;                // monitor je uključen i čeka slike
    private volatile bool _presented;             // monitor je od uključenja prikazao bar jednu sliku

    /// <summary>Monitor zaista prikazuje sliku (tek tada ekran računara sme da bude crn u načinu "Samo drugi ekran").</summary>
    public bool IsPresenting => _wanted && _presented && _problem is null;
    private volatile string? _problem;            // greška pri čitanju slike, javlja se iz niti koja crta
    private volatile string? _extensionProblem;   // grafika ne može da crta veću površinu
    private GlReader? _reader;

    private double _readMs, _showMs;
    private int _read, _shown;   // pročitanih slika ume da bude više od prikazanih (spor monitor preskače)

    public void Start()
    {
        if (primaryDevice is null) return;   // glavna kartica nije poznata, pa ni koja je druga

        var tracker = new MonitorTracker("/sys/class/drm", Path.GetFileName(primaryDevice), PanelConnector());
        new Thread(() => Run(tracker)) { IsBackground = true, Name = "monitor" }.Start();
    }

    // Priključak na kom je ekran računara, da se drugi priključci iste kartice mogu koristiti za monitor. Izabrani se
    // proverava kod jezgra (mora da prikazuje sliku); kad se ne može utvrditi, monitori na glavnoj kartici se ne diraju.
    private string? PanelConnector()
    {
        if (primaryCard < 0) return null;

        try
        {
            var active = Kms.ActiveConnectors(primaryCard);
            var found = panelConnector is not null && active.Contains(panelConnector) ? panelConnector : active.Count == 1 ? active[0] : null;
            log(found is null
                ? $"Spoljni monitor: ne zna se na kom je priključku ekran računara ({string.Join(", ", active)}); monitori na istoj kartici se ne uključuju."
                : $"Ekran računara je na priključku {found}; drugi priključci iste kartice služe za monitor.");
            return found;
        }
        catch (Exception e)
        {
            log($"Spoljni monitor: priključci glavne kartice se ne čitaju ({e.Message}).");
            return null;
        }
    }

    /// <summary>
    /// Zove nit koja crta, dok je slika još u grafici (pre prikaza na ekranu računara): čita dati deo (mere od gornjeg
    /// levog ugla) iz okvira <paramref name="framebuffer"/> visine <paramref name="height"/>.
    /// </summary>
    public void Capture(IGlContext context, int framebuffer, PixelRect part, int height)
    {
        if (!_wanted) return;

        try
        {
            var clock = Stopwatch.StartNew();
            var length = part.Width * part.Height * 4;
            if (_drawing.Length != length) _drawing = new byte[length];
            var bottom = height - part.Bottom;   // grafika broji redove odozdo
            (_reader ??= new GlReader(context.GlInterface)).Read(context.GlInterface, framebuffer, part.X, bottom, part.Size, _drawing);

            lock (_frames)
            {
                (_drawing, _latest) = (_latest, _drawing);
                _latestSize = part.Size;
                _fresh = true;
                _readMs += clock.Elapsed.TotalMilliseconds;
                _read++;
            }
        }
        catch (Exception e)
        {
            _wanted = false;
            _problem = e.Message;
        }

        _wake.Set();
    }

    /// <summary>Proširenje ne uspeva na ovoj grafici: do ponovnog pokretanja desktopa slika se samo preslikava.</summary>
    public void ExtensionFailed(string reason)
    {
        _extensionProblem = reason;
        _wake.Set();
    }

    private void Run(MonitorTracker tracker)
    {
        ExternalScreen? screen = null;
        MonitorTracker.Port? port = null;
        (bool Extend, bool OnLeft, string? Mode, bool Off, bool Vertical) applied = default;
        var canExtend = true;
        var sinceCheck = Stopwatch.StartNew();
        var sinceReport = Stopwatch.StartNew();
        var first = true;

        void TurnOff()
        {
            _wanted = false;
            _presented = false;
            redraw();   // ekran računara se vraća ako je bio crn ("Samo drugi ekran")
            if (screen is not null && applied.Extend) arranged(null);
            screen?.Dispose();
            screen = null;
            port = null;
            currentMode?.Invoke(null);
        }

        void Arrange(PixelSize monitor, bool onLeft, bool vertical = false) =>
            arranged(vertical ? ScreenArrangement.Stacked(panel, monitor, monitorAbove: onLeft) : ScreenArrangement.SideBySide(panel, monitor, onLeft));

        void TurnOn(MonitorTracker.Port wanted, (bool Extend, bool OnLeft, string? Mode, bool Off, bool Vertical) how)
        {
            port = wanted;
            // proširen monitor radi u izabranom načinu (inače preporučenom), a za istu sliku bira se rezolucija kao na računaru
            var shared = wanted.Device == primaryDevice ? primaryCard : -1;   // monitor na kartici ekrana računara ide kroz njen otvoren fajl
            screen = ExternalScreen.Open(wanted.Device, wanted.Connector, how.Extend ? null : panel, how.Extend ? how.Mode : null, shared);
            applied = how;
            currentMode?.Invoke(screen.Mode.Key);
            var size = $"{screen.Size.Width}x{screen.Size.Height}@{screen.Mode.Hz}";
            log(how.Extend
                ? $"Spoljni monitor {port}: proširena radna površina, {size}, {(how.Vertical ? how.OnLeft ? "iznad" : "ispod" : how.OnLeft ? "levo" : "desno")}."
                : $"Spoljni monitor {port}: preslikavanje u {size}.");
            if (how.Extend) Arrange(screen.Size, how.OnLeft, how.Vertical);

            lock (_frames) _fresh = false;
            _presented = false;
            _wanted = true;
            redraw();   // da slika stigne i kad se na desktopu ništa ne menja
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

                var changed = false;
                if (_extensionProblem is { } extension)
                {
                    _extensionProblem = null;
                    canExtend = false;
                    changed = true;
                    log($"Spoljni monitor: proširenje nije moguće ({extension}). Prikazuje se ista slika.");
                }

                if (first || changed || sinceCheck.Elapsed >= TimeSpan.FromSeconds(1))
                {
                    first = false;
                    sinceCheck.Restart();
                    var how = settings();
                    how.Extend &= canExtend;
                    var wanted = how.Off ? null : tracker.Choose(port);   // "samo glavni ekran": monitor se gasi
                    if (wanted != port)
                    {
                        if (port is not null) log($"Spoljni monitor {port} je isključen.");
                        TurnOff();
                        if (wanted is not null) TurnOn(wanted, how);
                    }
                    else if (screen is not null && (how.Extend != applied.Extend || how.Extend && how.Mode != applied.Mode))
                    {
                        var same = port!;
                        TurnOff();   // druga rezolucija, pa se monitor uključuje iznova
                        TurnOn(same, how);
                    }
                    else if (screen is not null && how.Extend && (how.OnLeft != applied.OnLeft || how.Vertical != applied.Vertical))
                    {
                        applied = how;
                        Arrange(screen.Size, how.OnLeft, how.Vertical);
                        redraw();
                    }
                }

                if (screen is not null && Take(out var frame, out var frameSize))
                {
                    var clock = Stopwatch.StartNew();
                    screen.Show(frame, frameSize);
                    _showMs += clock.Elapsed.TotalMilliseconds;
                    _shown++;
                    if (!_presented)
                    {
                        _presented = true;
                        redraw();   // prva slika je na monitoru: sada ekran računara sme da se zacrni
                    }
                }

                if (Timing && _shown > 0 && sinceReport.Elapsed >= TimeSpan.FromSeconds(5))
                {
                    double readMs;
                    int read;
                    lock (_frames) (readMs, read, _readMs, _read) = (_readMs, _read, 0, 0);
                    log($"merenje: monitor {_shown / sinceReport.Elapsed.TotalSeconds:0.0} slika/s, čitanje {readMs / Math.Max(1, read):0.0} ms, prikaz {_showMs / _shown:0.0} ms");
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

    // deo slike iz grafike, u rasporedu bajtova koji očekuje ekran
    internal sealed class GlReader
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

        public void Read(GlInterface gl, int framebuffer, int x, int y, PixelSize size, byte[] target)
        {
            _getInteger(FramebufferBinding, out var bound);
            gl.BindFramebuffer(Framebuffer, framebuffer);
            for (var i = 0; i < 8 && _getError() != 0; i++) { }   // ranije greške nisu naše

            var pin = GCHandle.Alloc(target, GCHandleType.Pinned);
            try
            {
                _readPixels(x, y, size.Width, size.Height, Bgra, UnsignedByte, pin.AddrOfPinnedObject());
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
