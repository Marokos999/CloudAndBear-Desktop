using System.Runtime.InteropServices;

namespace CloudAndBear.Ui.Input;

/// <summary>
/// Slova rasporeda iz xkeyboard-config-a (preko <c>libxkbcommon</c>), u istom obliku kao ručne tabele
/// (<see cref="KeyboardLayout.Letters"/>): za svaki taster četiri nivoa (bez Shift-a, Shift, AltGr, Shift+AltGr). Mrtvi tasteri
/// (na primer ´ na nemačkoj tastaturi) daju sam znak, bez spajanja sa sledećim slovom. Bez Linuxa nema šta da se čita:
/// pregled na PC-u dobija praznu tabelu (kao US).
/// </summary>
internal static class XkbTables
{
    private const string Xkb = "libxkbcommon.so.0";

    // tasteri sa slovima i znakovima (evdev kodovi): brojevi, tri reda slova, ~ \ i taster pored levog Shift-a
    private static readonly int[] Codes = [.. Enumerable.Range(2, 12), .. Enumerable.Range(16, 12), .. Enumerable.Range(30, 12),
        .. Enumerable.Range(43, 11), 86];

    [StructLayout(LayoutKind.Sequential)]
    private struct RuleNames
    {
        public IntPtr Rules, Model, Layout, Variant, Options;
    }

    [DllImport(Xkb)] private static extern IntPtr xkb_context_new(int flags);
    [DllImport(Xkb)] private static extern void xkb_context_unref(IntPtr context);
    [DllImport(Xkb)] private static extern IntPtr xkb_keymap_new_from_names(IntPtr context, ref RuleNames names, int flags);
    [DllImport(Xkb)] private static extern void xkb_keymap_unref(IntPtr keymap);
    [DllImport(Xkb)] private static extern int xkb_keymap_key_get_syms_by_level(IntPtr keymap, uint key, uint layout, uint level, out IntPtr syms);
    [DllImport(Xkb)] private static extern uint xkb_keysym_to_utf32(uint keysym);

    /// <summary>
    /// Raspored sa zadatom oznakom (<c>de</c> ili <c>de(nodeadkeys)</c>); null kad ga xkbcommon ne poznaje ili se ne učitava.
    /// </summary>
    public static Dictionary<int, KeyboardLayout.Letters>? Build(string id)
    {
        var table = new Dictionary<int, KeyboardLayout.Letters>();
        if (!OperatingSystem.IsLinux()) return table;

        var (layout, variant) = Split(id);
        IntPtr context = IntPtr.Zero, keymap = IntPtr.Zero;
        IntPtr rules = IntPtr.Zero, layoutText = IntPtr.Zero, variantText = IntPtr.Zero;
        try
        {
            context = xkb_context_new(0);
            if (context == IntPtr.Zero) return null;

            rules = Marshal.StringToCoTaskMemUTF8("evdev");
            layoutText = Marshal.StringToCoTaskMemUTF8(layout);
            variantText = variant is null ? IntPtr.Zero : Marshal.StringToCoTaskMemUTF8(variant);
            var names = new RuleNames { Rules = rules, Layout = layoutText, Variant = variantText };
            keymap = xkb_keymap_new_from_names(context, ref names, 0);
            if (keymap == IntPtr.Zero) return null;

            foreach (var code in Codes)
            {
                string? Level(uint level)
                {
                    var count = xkb_keymap_key_get_syms_by_level(keymap, (uint)code + 8, 0, level, out var syms);
                    return count < 1 ? null : Text((uint)Marshal.ReadInt32(syms));
                }

                if (Level(0) is not { } normal) continue;

                table[code] = new KeyboardLayout.Letters(normal, Level(1) ?? normal, Level(2), Level(3));
            }

            return table;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (keymap != IntPtr.Zero) xkb_keymap_unref(keymap);
            if (context != IntPtr.Zero) xkb_context_unref(context);
            foreach (var pointer in new[] { rules, layoutText, variantText })
                if (pointer != IntPtr.Zero) Marshal.FreeCoTaskMem(pointer);
        }
    }

    /// <summary><c>de(nodeadkeys)</c> je raspored <c>de</c> i varijanta <c>nodeadkeys</c>.</summary>
    public static (string Layout, string? Variant) Split(string id)
    {
        var open = id.IndexOf('(');
        return open > 0 && id.EndsWith(')') ? (id[..open], id[(open + 1)..^1]) : (id, null);
    }

    // znak koji keysym daje; mrtvi tasteri (0xFE50...) su sam znak (´ ` ^ ~), a ostalo bez znaka (strelice, F tasteri) se preskače
    private static string? Text(uint keysym)
    {
        if (keysym is >= 0xFE50 and <= 0xFE5C)
            return DeadKeys[keysym - 0xFE50];

        var codePoint = xkb_keysym_to_utf32(keysym);
        return codePoint is 0 or < 0x20 or 0x7F ? null : char.ConvertFromUtf32((int)codePoint);
    }

    private static readonly string[] DeadKeys =
        ["`", "´", "^", "~", "¯", "˘", "˙", "¨", "˚", "˝", "ˇ", "¸", "˛"];
}
