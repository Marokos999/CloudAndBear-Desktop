using System.Runtime.InteropServices;
using System.Text;
using CloudAndBear.Ui.Input;

namespace CloudAndBear.Wayland;

/// <summary>
/// XKB raspored koji dobijaju programi: po jedna grupa za svaki uključeni raspored desktopa, istim redom, preko
/// <c>libxkbcommon</c>. Rasporedi iz xkeyboard-config-a se uključuju svojom oznakom, a naši (SR, SR-US) iz istih tabela
/// koje koristi desktop. Stanje pamti pritisnute tastere i javlja modifikatore.
/// </summary>
public sealed class Keymap : IDisposable
{
    private const int FormatText = 1;
    private const int Depressed = 1 << 0;
    private const int Latched = 1 << 1;
    private const int Locked = 1 << 2;

    private IntPtr _context;
    private IntPtr _keymap;
    private IntPtr _state;
    private uint _group;

    public Keymap(IReadOnlyList<KeyboardLayout>? layouts = null)
    {
        _context = xkb_context_new(0);
        _keymap = _context == IntPtr.Zero ? IntPtr.Zero : xkb_keymap_new_from_string(_context, Source(layouts ?? KeyboardLayout.All), FormatText, 0);
        if (_keymap == IntPtr.Zero) throw new InvalidOperationException("xkbcommon ne može da sastavi raspored tastature (paket xkb-data?)");

        Text = TextOf(_keymap);
        _state = xkb_state_new(_keymap);
    }

    private static string TextOf(IntPtr keymap)
    {
        var text = xkb_keymap_get_as_string(keymap, FormatText);
        var result = Marshal.PtrToStringUTF8(text)!;
        free(text);
        return result;
    }

    /// <summary>
    /// Sastavlja raspored iznova za druge uključene rasporede (izabran je <paramref name="group"/>); Caps Lock i Num Lock ostaju.
    /// Vraća false kad xkbcommon ne može da sastavi novi raspored: tada ostaje stari.
    /// </summary>
    public bool Rebuild(IReadOnlyList<KeyboardLayout> layouts, uint group)
    {
        var keymap = _context == IntPtr.Zero ? IntPtr.Zero : xkb_keymap_new_from_string(_context, Source(layouts), FormatText, 0);
        if (keymap == IntPtr.Zero) return false;

        var locked = xkb_state_serialize_mods(_state, Locked);
        xkb_state_unref(_state);
        xkb_keymap_unref(_keymap);
        _keymap = keymap;
        Text = TextOf(keymap);
        _group = group;
        _state = xkb_state_new(keymap);
        xkb_state_update_mask(_state, 0, 0, locked, 0, 0, group);
        return true;
    }

    // Grupe nasih rasporeda (SR, SR-US) se prave iz istih tabela koje koristi desktop (osnova je US), pa programi dobijaju
    // potpuno ista slova, a rasporedi iz xkeyboard-config-a se uključuju svojom oznakom. AltGr je desni Alt na svim našim
    // rasporedima osim US (ostali ga sami određuju).
    private static string Source(IReadOnlyList<KeyboardLayout> layouts)
    {
        var symbols = new StringBuilder("include \"pc");
        for (var group = 1; group <= layouts.Count; group++)
        {
            var layout = layouts[group - 1];
            var suffix = group == 1 ? "" : $":{group}";
            // AltGr (desni Alt) je treći nivo svuda osim na US-u; neki rasporedi (ruski) to sami ne određuju
            var altGr = ReferenceEquals(layout, KeyboardLayout.Us) ? "" : $"+level3(ralt_switch){suffix}";
            symbols.Append($"+{layout.XkbId ?? "us"}{suffix}{altGr}");
        }

        symbols.AppendLine("+inet(evdev)\"");

        for (var group = 1; group <= layouts.Count; group++)
        {
            var layout = layouts[group - 1];
            symbols.AppendLine($"name[Group{group}] = \"{layout.Label}\";");
            if (layout.XkbId is not null) continue;

            for (var code = 1; code < 100; code++)
            {
                if (!layout.TryGet(code, out var letters) || KeyName(code) is not { } key) continue;

                var letter = letters.Normal is [var c] && char.IsLetter(c);
                var type = letter ? "FOUR_LEVEL_SEMIALPHABETIC" : "FOUR_LEVEL";   // Caps Lock važi samo za slova
                var levels = string.Join(", ", new[] { letters.Normal, letters.Shifted, letters.AltGr, letters.ShiftAltGr ?? letters.AltGr }
                    .Select(Symbol));
                symbols.AppendLine($"key <{key}> {{ type[Group{group}] = \"{type}\", symbols[Group{group}] = [ {levels} ] }};");
            }
        }

        return "xkb_keymap {\n xkb_keycodes { include \"evdev+aliases(qwerty)\" };\n xkb_types { include \"complete\" };\n" +
               " xkb_compat { include \"complete\" };\n xkb_symbols {\n" + symbols + " };\n};\n";
    }

    private static string Symbol(string? text) => text is null ? "NoSymbol" : $"U{char.ConvertToUtf32(text, 0):X4}";

    // XKB ime tastera za evdev kod (samo tasteri sa slovima)
    private static string? KeyName(int code) => code switch
    {
        >= 2 and <= 13 => $"AE{code - 1:00}",
        >= 16 and <= 27 => $"AD{code - 15:00}",
        >= 30 and <= 40 => $"AC{code - 29:00}",
        >= 44 and <= 53 => $"AB{code - 43:00}",
        41 => "TLDE",
        43 => "BKSL",
        86 => "LSGT",
        _ => null,
    };

    /// <summary>Ceo raspored kao tekst, koji se šalje programima.</summary>
    public string Text { get; private set; }

    /// <summary>Novi memfd sa rasporedom (sa nulom na kraju) i njegova dužina; zatvara ga onaj ko ga dobije.</summary>
    public (int Fd, uint Size) CreateFile()
    {
        var bytes = Encoding.UTF8.GetBytes(Text + "\0");
        var fd = memfd_create("cloudandbear-keymap", 1 /* MFD_CLOEXEC */);
        if (fd < 0) throw new IOException($"memfd_create: greška {Marshal.GetLastPInvokeError()}");
        for (var done = 0; done < bytes.Length;)
        {
            var n = (int)write(fd, ref bytes[done], bytes.Length - done);
            if (n <= 0) throw new IOException($"upis rasporeda: greška {Marshal.GetLastPInvokeError()}");
            done += n;
        }

        return (fd, (uint)bytes.Length);
    }

    /// <summary>Taster pritisnut ili pušten (evdev kod).</summary>
    public void Update(uint code, bool pressed) => xkb_state_update_key(_state, code + 8, pressed ? 1 : 0);

    /// <summary>Izabrani raspored (0 US, 1 SR, 2 SR-US).</summary>
    public void SetLayout(uint group)
    {
        _group = group;
        var (depressed, latched, locked, _) = Modifiers;
        xkb_state_update_mask(_state, depressed, latched, locked, 0, 0, group);
    }

    /// <summary>Num Lock i Caps Lock onako kako ih vodi ulaz uređaja.</summary>
    public void SetLocks(bool numLock, bool capsLock)
    {
        uint Mask(string name, bool on) => on && xkb_keymap_mod_get_index(_keymap, name) is var index && index < 32 ? 1u << (int)index : 0;
        var (depressed, latched, _, _) = Modifiers;
        xkb_state_update_mask(_state, depressed, latched, Mask("Lock", capsLock) | Mask("Mod2", numLock), 0, 0, _group);
    }

    /// <summary>Pušta sve tastere (fokus je otišao); Caps Lock i raspored ostaju.</summary>
    public void ReleaseAll()
    {
        var locked = xkb_state_serialize_mods(_state, Locked);
        xkb_state_unref(_state);
        _state = xkb_state_new(_keymap);
        xkb_state_update_mask(_state, 0, 0, locked, 0, 0, _group);
    }

    public (uint Depressed, uint Latched, uint Locked, uint Group) Modifiers =>
        (xkb_state_serialize_mods(_state, Depressed), xkb_state_serialize_mods(_state, Latched),
            xkb_state_serialize_mods(_state, Locked), _group);

    /// <summary>Znak koji taster daje u trenutnom stanju (za proveru prema rasporedima desktopa).</summary>
    public string Letter(uint code)
    {
        var buffer = new byte[16];
        var length = xkb_state_key_get_utf8(_state, code + 8, buffer, buffer.Length);
        return Encoding.UTF8.GetString(buffer, 0, Math.Clamp(length, 0, buffer.Length - 1));
    }

    public void Dispose()
    {
        if (_state != IntPtr.Zero) xkb_state_unref(_state);
        if (_keymap != IntPtr.Zero) xkb_keymap_unref(_keymap);
        if (_context != IntPtr.Zero) xkb_context_unref(_context);
        _state = _keymap = _context = IntPtr.Zero;
    }

    private const string Xkb = "libxkbcommon.so.0";

    [DllImport(Xkb)] private static extern IntPtr xkb_context_new(int flags);
    [DllImport(Xkb)] private static extern void xkb_context_unref(IntPtr context);
    [DllImport(Xkb)] private static extern IntPtr xkb_keymap_new_from_string(IntPtr context, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int format, int flags);
    [DllImport(Xkb)] private static extern IntPtr xkb_keymap_get_as_string(IntPtr keymap, int format);
    [DllImport(Xkb)] private static extern void xkb_keymap_unref(IntPtr keymap);
    [DllImport(Xkb)] private static extern uint xkb_keymap_mod_get_index(IntPtr keymap, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Xkb)] private static extern IntPtr xkb_state_new(IntPtr keymap);
    [DllImport(Xkb)] private static extern void xkb_state_unref(IntPtr state);
    [DllImport(Xkb)] private static extern int xkb_state_update_key(IntPtr state, uint key, int direction);
    [DllImport(Xkb)] private static extern int xkb_state_update_mask(IntPtr state, uint depressed, uint latched, uint locked, uint depressedLayout, uint latchedLayout, uint lockedLayout);
    [DllImport(Xkb)] private static extern uint xkb_state_serialize_mods(IntPtr state, int components);
    [DllImport(Xkb)] private static extern int xkb_state_key_get_utf8(IntPtr state, uint key, byte[] buffer, nint size);

    [DllImport("libc", SetLastError = true)] private static extern int memfd_create([MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint flags);
    [DllImport("libc", SetLastError = true)] private static extern nint write(int fd, ref byte buffer, nint count);
    [DllImport("libc")] private static extern void free(IntPtr memory);
}
