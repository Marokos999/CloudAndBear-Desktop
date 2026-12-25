using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.LinuxFramebuffer.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using Microsoft.Win32.SafeHandles;

namespace CloudAndBear.Device;

/// <summary>
/// Unos na uređaju: miš i touchpad radi <see cref="PointerInput"/> (libinput), a tastaturu čitamo sami iz /dev/input
/// (LibInputBackend tastaturu ne obrađuje). Tastature se traže na svake sekunde, pa one priključene posle pokretanja
/// (USB, Bluetooth) rade čim se pojave, a nestale se zaboravljaju.
/// </summary>
public sealed class KeyboardInputBackend : IInputBackend
{
    private readonly PointerInput _pointer = new();
    // tastature koje se trenutno čitaju (pristup samo pod lock-om); null dok se otvaraju
    private readonly Dictionary<string, FileStream?> _readers = [];
    private readonly ISettingsService _settings;
    private readonly KeyboardLocks _locks;
    private InputKeyboardSettings _keys = new();
    private readonly KeyboardDevice _ownKeyboard = new();
    private readonly KeyTranslator _translator;
    private Action<RawInputEventArgs>? _onInput;
    private IInputRoot? _root;

    public KeyboardInputBackend(IKeyboardLayoutService layouts, ISettingsService settings, KeyboardLocks locks)
    {
        _settings = settings;
        _locks = locks;
        _keys = settings.Current.KeysOrDefault();
        // promena rasporeda ide na UI nit (menja traku)
        _translator = new KeyTranslator(layouts, () => Dispatcher.UIThread.Post(layouts.Next)) { NumLock = _keys.NumLock };
        // miš i tastaturu čitaju različite niti: događaj miša uzima modifikatore u trenutku kad nastane
        _pointer.KeyModifiers = () =>
        {
            lock (_translator) return _translator.Modifiers;
        };
        locks.Set(_keys.NumLock, false);
        locks.Changed += ShowLocks;
    }

    // podešavanja su promenjena: miš i dodirna tabla odmah, a tastature dobijaju ponavljanje i Num Lock
    private void Apply()
    {
        _pointer.Apply(_settings.Current);
        var keys = _settings.Current.KeysOrDefault();
        if (keys == _keys) return;

        if (keys.NumLock != _keys.NumLock)
        {
            lock (_translator) _translator.NumLock = keys.NumLock;
            _locks.Set(keys.NumLock, _locks.CapsLock);
        }

        _keys = keys;
        lock (_readers)
            foreach (var file in _readers.Values)
                if (file is not null) SetRepeat(file);
    }

    // fokus (polje za unos) drži Avalonijin zajednički uređaj tastature: samo preko njega slova stižu u TextBox;
    // sopstveni uređaj služi kao rezerva dok zajednički ne postoji
    // (Instance nije javno dostupan, pa se čita refleksijom)
    private static readonly System.Reflection.PropertyInfo? SharedKeyboard =
        typeof(KeyboardDevice).GetProperty("Instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

    private KeyboardDevice Keyboard => SharedKeyboard?.GetValue(null) as KeyboardDevice ?? _ownKeyboard;

    /// <summary>Miš i touchpad (granice ekrana na proširenoj radnoj površini).</summary>
    public PointerInput Pointer => _pointer;

    public void Initialize(IScreenInfoProvider info, Action<RawInputEventArgs> onInput)
    {
        _onInput = onInput;
        _pointer.Apply(_settings.Current);
        _settings.Changed += Apply;
        _pointer.Initialize(info, onInput);
        SilenceTerminal();

        new Thread(WatchKeyboards) { IsBackground = true, Name = "keyboards" }.Start();
    }

    public void SetInputRoot(IInputRoot root)
    {
        _root = root;
        _pointer.SetInputRoot(root);
    }

    // ---- konzola iza desktopa ne sme da dobija tastere ----

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(IntPtr fd, ulong request, ref int arg);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(IntPtr fd, ulong request, IntPtr arg);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(IntPtr fd, ulong request, uint[] values);

    private const ulong EVIOCSREP = 0x40084503;   // ponavljanje tastera: {odlaganje ms, razmak ms}
    private const ulong KDGKBMODE = 0x4B44;   // pročitaj režim tastature terminala
    private const ulong KDSKBMODE = 0x4B45;   // postavi režim tastature terminala
    private const int K_OFF = 4;              // terminal ne obrađuje tastere

    private static SafeFileHandle? _tty;
    private static int _oldMode;

    // virtuelni terminal prestaje da obrađuje tastere (inače bi isli i u shell iza desktopa); pri izlasku se vraća.
    // Običan nalog sme to samo na svom (kontrolnom) terminalu, pa se prvo proba /dev/tty (servis ga dobija na tty1),
    // a tek onda /dev/tty0, koji može samo root.
    private static void SilenceTerminal()
    {
        foreach (var path in new[] { "/dev/tty", "/dev/tty0" })
        {
            try
            {
                var tty = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite);
                var h = tty.DangerousGetHandle();
                if (ioctl(h, KDGKBMODE, ref _oldMode) == 0 && ioctl(h, KDSKBMODE, (IntPtr)K_OFF) == 0)
                {
                    _tty = tty;
                    AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreTerminal();
                    AppDomain.CurrentDomain.UnhandledException += (_, _) => RestoreTerminal();
                    return;
                }

                tty.Dispose();   // nije virtuelni terminal (npr. ssh -t) ili nema prava: sledeći pokušaj
            }
            catch
            {
                // nema tog uređaja ili nema prava: sledeći pokušaj
            }
        }

        // nijedan nije uspeo: tasteri će i dalje ići u konzolu
    }

    private static void RestoreTerminal()
    {
        if (_tty is null || _tty.IsClosed) return;

        ioctl(_tty.DangerousGetHandle(), KDSKBMODE, (IntPtr)_oldMode);
        _tty.Dispose();
    }

    // ---- čitanje tastature ----

    // tastere uređaja čitamo iz sysfs-a, bez ioctl poziva (vidi InputCapabilities)
    private static bool IsKeyboard(string path)
    {
        try
        {
            return InputCapabilities.IsKeyboard(
                File.ReadAllText($"/sys/class/input/{Path.GetFileName(path)}/device/capabilities/key"));
        }
        catch
        {
            return false;
        }
    }

    // Na svake sekunde traži nove tastature i za svaku pokreće čitanje. Čitanje se završi kad uređaj nestane
    // (isključen) ili kad ga nije moguće otvoriti (udev još nije dao prava); u oba slučaja putanja se zaboravlja,
    // pa se uređaj koji se vrati, ili dobije prava, uzima ponovo.
    private void WatchKeyboards()
    {
        while (true)
        {
            try
            {
                foreach (var path in Directory.GetFiles("/dev/input", "event*"))
                {
                    lock (_readers)
                    {
                        if (_readers.ContainsKey(path)) continue;
                    }

                    if (!IsKeyboard(path)) continue;

                    lock (_readers) _readers[path] = null;
                    new Thread(() =>
                    {
                        Read(path);
                        lock (_readers) _readers.Remove(path);
                        lock (_translator) _translator.ReleaseAll();
                    }) { IsBackground = true, Name = "kbd-" + Path.GetFileName(path) }.Start();
                }
            }
            catch
            {
                // /dev/input se ne čita: pokušaj ponovo
            }

            Thread.Sleep(1000);
        }
    }

    private void Read(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
            lock (_readers) _readers[path] = file;
            SetRepeat(file);
            WriteLeds(path);
            var ev = new byte[24];   // struct input_event: 16 bajtova vreme, 2 tip, 2 kod, 4 vrednost
            while (file.Read(ev, 0, ev.Length) == ev.Length)
            {
                if (BitConverter.ToUInt16(ev, 16) == 1)   // EV_KEY
                    OnKey(BitConverter.ToUInt16(ev, 18), BitConverter.ToInt32(ev, 20));
            }
        }
        catch
        {
            // uređaj nestao ili nema pravo čitanja: čitanje se završava
        }
    }

    // koliko se taster drži pre ponavljanja i koliko često se ponavlja (ponavljanje daje jezgro)
    private void SetRepeat(FileStream file)
    {
        try
        {
            ioctl(file.SafeFileHandle.DangerousGetHandle(), EVIOCSREP, [(uint)_keys.RepeatDelay, (uint)(1000 / _keys.RepeatRate)]);
        }
        catch (ObjectDisposedException)
        {
            // tastatura je upravo isključena
        }
    }

    // lampice za Num Lock i Caps Lock na svim tastaturama
    private void ShowLocks()
    {
        List<string> paths;
        lock (_readers) paths = _readers.Keys.ToList();
        foreach (var path in paths) WriteLeds(path);
    }

    private void WriteLeds(string path)
    {
        var events = new byte[3 * 24];   // dva stanja lampica i kraj paketa
        void Event(int at, ushort type, ushort code, int value)
        {
            BitConverter.TryWriteBytes(events.AsSpan(at * 24 + 16), type);
            BitConverter.TryWriteBytes(events.AsSpan(at * 24 + 18), code);
            BitConverter.TryWriteBytes(events.AsSpan(at * 24 + 20), value);
        }

        Event(0, 0x11, 0, _locks.NumLock ? 1 : 0);    // EV_LED, LED_NUML
        Event(1, 0x11, 1, _locks.CapsLock ? 1 : 0);   // EV_LED, LED_CAPSL
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 0);
            file.Write(events);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // uređaj bez lampica ili bez prava upisa
        }
    }

    /// <summary>Udaljeni desktop: taster ide istim putem kao sa tastature računara (raspored, prečice, zaključan ekran).</summary>
    public void InjectKey(int code, bool down) => OnKey(code, down ? 1 : 0);

    private void OnKey(int code, int value)
    {
        var root = _root;
        if (root is null) return;

        // bočno dugme miša koje stiže kao taster, a u podešavanjima radi i kao desni klik
        if (code is 158 or 159 && MouseButtons.Remap((uint)code, _settings.Current.MouseOrDefault().ExtraRightClick) == MouseButtons.Right)
        {
            if (value != 2) _pointer.Button(MouseButtons.Right, value == 1, touchpad: true);
            return;
        }

        KeyResult? result;
        bool num, caps;
        lock (_translator)
        {
            result = _translator.OnKey(code, value);
            (num, caps) = (_translator.NumLock, _translator.CapsLock);
        }

        if (code is 58 or 69 && value == 1) _locks.Set(num, caps);
        // samo tasteri koji nisu slova: ono što se kuca se ne beleži
        if (value == 1 && (result is null || code is 158 or 159))
            InputLog.Once($"taster {code}{(result is null ? " (ne prenosi se)" : " (nazad ili napred)")}");
        if (result is not { } r) return;

        var time = (ulong)Environment.TickCount64;
        var type = r.Down ? RawKeyEventType.KeyDown : RawKeyEventType.KeyUp;

        Dispatcher.UIThread.Post(() =>
        {
            var keyboard = Keyboard;
            _onInput?.Invoke(new RawKeyEventArgs(keyboard, time, root, type, r.Key, r.Modifiers, r.Physical, r.KeySymbol, KeyDeviceType.Keyboard));
            if (r.Text is not null)
                _onInput?.Invoke(new RawTextInputEventArgs(keyboard, time, root, r.Text));
        });
    }
}
