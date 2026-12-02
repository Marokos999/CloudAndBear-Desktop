using System.Diagnostics;
using System.Runtime.InteropServices;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Poklopac laptopa i tasteri za napajanje i mirovanje (<c>/dev/input</c>). Odluku šta se radi donosi desktop
/// (<see cref="PowerSettings"/>), pa se logind-u javlja da ih ne obrađuje sam (blokirajući <i>inhibitor</i> koji traje
/// dok desktop radi). Dok inhibitora nema, događaji se ne prosleđuju: poklopac i taster tada vodi logind, i nijedan
/// ne bi radio dvaput.
/// </summary>
public sealed class PowerInput : IPowerHooks, IDisposable
{
    private const int EvKey = 1, EvSw = 5, SwLid = 0;
    private const ulong EviocgswFourBytes = 0x8004451B;   // EVIOCGSW(4): stanje prekidača, bit 0 je poklopac
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(400);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(IntPtr fd, ulong request, byte[] buffer);

    private readonly Action<string> _log;
    private readonly string _inputDir;
    private readonly string _sysDir;
    private readonly HashSet<string> _watched = [];
    private readonly bool _inhibit;
    private Process? _inhibitor;
    private int _lids;
    private volatile bool _closed;
    private long _lastKey;
    private volatile bool _disposed;

    /// <param name="inhibit">Zauzima logind inhibitor (u proveri bez systemd-a: false).</param>
    public PowerInput(Action<string>? log = null, string inputDir = "/dev/input", string sysDir = "/sys/class/input", bool inhibit = true)
    {
        _log = log ?? (_ => { });
        _inputDir = inputDir;
        _sysDir = sysDir;
        _inhibit = inhibit;
    }

    public bool HasLid => Volatile.Read(ref _lids) > 0 && (!_inhibit || IsHandling);

    public bool IsLidClosed => _closed;

    public event Action<bool>? LidChanged;

    public event Action<PowerKey>? KeyPressed;

    /// <summary>Desktop sada upravlja poklopcem i tasterima (logind ih ne obrađuje).</summary>
    public bool IsHandling => !_inhibit || _inhibitor is { HasExited: false };

    public void Start()
    {
        if (_inhibit) TakeInhibitor();
        new Thread(Watch) { IsBackground = true, Name = "power-input" }.Start();
    }

    // tasteri koji su "napajanje" i "mirovanje" (KEY_POWER, KEY_SLEEP, KEY_SUSPEND)
    public static PowerKey? KeyOf(int code) => code switch
    {
        116 => PowerKey.Power,
        142 or 205 => PowerKey.Sleep,
        _ => null,
    };

    /// <summary>Jedan događaj iz <c>/dev/input</c> (tip, kod, vrednost).</summary>
    public void Handle(int type, int code, int value)
    {
        if (type == EvSw && code == SwLid) SetLid(value != 0);
        else if (type == EvKey && value == 1 && KeyOf(code) is { } key) Press(key);
    }

    private void SetLid(bool closed)
    {
        if (_closed == closed) return;

        _closed = closed;
        if (IsHandling) LidChanged?.Invoke(closed);
    }

    private void Press(PowerKey key)
    {
        // isti taster javlja više uređaja (taster napajanja i tastatura): jedan pritisak se računa jednom
        var now = Environment.TickCount64;
        var last = Interlocked.Exchange(ref _lastKey, now);
        if (now - last < Debounce.TotalMilliseconds) return;

        if (IsHandling) KeyPressed?.Invoke(key);
    }

    // sve dok desktop radi, logind ne obrađuje poklopac i tastere: proces drži inhibitor dok mu stoji otvoren ulaz, pa
    // se inhibitor pušta i kad desktop padne (cev se zatvara)
    private void TakeInhibitor()
    {
        try
        {
            var info = new ProcessStartInfo("systemd-inhibit")
            {
                RedirectStandardInput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in new[]
                     {
                         "--what=handle-lid-switch:handle-power-key:handle-suspend-key:handle-hibernate-key",
                         "--who=CloudAndBear Desktop", "--why=Desktop odlučuje šta rade poklopac i tasteri za napajanje",
                         "--mode=block", "cat",
                     })
                info.ArgumentList.Add(argument);

            _inhibitor = Process.Start(info);
            Task.Run(async () =>
            {
                await Task.Delay(1500);
                if (_inhibitor is { HasExited: true } process)
                    _log("Napajanje: logind ne daje inhibitor, poklopac i tasteri ostaju njegovi: " + (await process.StandardError.ReadToEndAsync()).Trim());
            });
        }
        catch (Exception e)
        {
            _log("Napajanje: systemd-inhibit se ne pokreće, poklopac i tasteri ostaju logind-ovi: " + e.Message);
        }
    }

    private void Watch()
    {
        var skipped = new HashSet<string>();   // uređaji bez poklopca i tastera: ne gledaju se ponovo dok ne nestanu
        while (!_disposed)
        {
            try
            {
                var now = Directory.GetFiles(_inputDir, "event*");
                skipped.IntersectWith(now);
                foreach (var path in now)
                {
                    lock (_watched)
                        if (skipped.Contains(path) || _watched.Contains(path))
                            continue;

                    var name = Path.GetFileName(path);
                    var capabilities = Path.Combine(_sysDir, name, "device", "capabilities");
                    var lid = Capability(Path.Combine(capabilities, "sw"), SwLid);
                    var keys = Capability(Path.Combine(capabilities, "key"), 116) || Capability(Path.Combine(capabilities, "key"), 142)
                               || Capability(Path.Combine(capabilities, "key"), 205);
                    if (!lid && !keys)
                    {
                        skipped.Add(path);
                        continue;
                    }

                    lock (_watched) _watched.Add(path);
                    new Thread(() => Read(path, lid)) { IsBackground = true, Name = "power-" + name }.Start();
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            Thread.Sleep(2000);
        }
    }

    private static bool Capability(string file, int bit)
    {
        try
        {
            return InputCapabilities.Has(File.ReadAllText(file), bit);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private void Read(string path, bool lid)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1);
            if (lid)
            {
                Interlocked.Increment(ref _lids);
                var state = new byte[4];
                if (OperatingSystem.IsLinux() && ioctl(file.SafeFileHandle.DangerousGetHandle(), EviocgswFourBytes, state) >= 0)
                    SetLid((state[0] & 1) != 0);
            }

            var ev = new byte[24];   // struct input_event: 16 bajtova vreme, 2 tip, 2 kod, 4 vrednost
            while (file.Read(ev, 0, ev.Length) == ev.Length)
                Handle(BitConverter.ToUInt16(ev, 16), BitConverter.ToUInt16(ev, 18), BitConverter.ToInt32(ev, 20));
        }
        catch
        {
            // uređaj nestao ili nema pravo čitanja: čitanje se završava
        }
        finally
        {
            if (lid) Interlocked.Decrement(ref _lids);
            lock (_watched) _watched.Remove(path);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        try
        {
            _inhibitor?.StandardInput.Close();
            _inhibitor?.Dispose();
        }
        catch (IOException)
        {
        }
    }
}
