namespace CloudAndBear.Ui.Services.Remote;

/// <summary>
/// Taster koji VNC klijent šalje (X11 keysym) → taster tastature (evdev kod), po američkom rasporedu. Znak i njegov par sa
/// Shift-om daju isti taster (klijent Shift šalje posebno), pa kucanje odgovara kad je raspored na oba kraja isti.
/// </summary>
public static class VncKeys
{
    private const string Letters = "qwertyuiop    asdfghjkl     zxcvbnm";   // evdev 16.. (q=16, a=30, z=44)

    private static readonly Dictionary<uint, int> Special = new()
    {
        [0xff08] = 14, [0xff09] = 15, [0xff0d] = 28, [0xff1b] = 1, [0xff63] = 110, [0xffff] = 111,
        [0xff50] = 102, [0xff57] = 107, [0xff55] = 104, [0xff56] = 109, [0xff51] = 105, [0xff52] = 103, [0xff53] = 106, [0xff54] = 108,
        [0xffe1] = 42, [0xffe2] = 54, [0xffe3] = 29, [0xffe4] = 97, [0xffe9] = 56, [0xffea] = 100, [0xfe03] = 100,
        [0xffeb] = 125, [0xffec] = 126, [0xffe7] = 125, [0xffe8] = 126, [0xffe5] = 58, [0xff7f] = 69, [0xff67] = 127,
        [0xff8d] = 96, [0xff61] = 99, [0xff13] = 119, [0xff14] = 70, [0xfe20] = 15,
    };

    private static readonly Dictionary<char, int> Symbols = new()
    {
        [' '] = 57, ['1'] = 2, ['!'] = 2, ['2'] = 3, ['@'] = 3, ['3'] = 4, ['#'] = 4, ['4'] = 5, ['$'] = 5, ['5'] = 6, ['%'] = 6,
        ['6'] = 7, ['^'] = 7, ['7'] = 8, ['&'] = 8, ['8'] = 9, ['*'] = 9, ['9'] = 10, ['('] = 10, ['0'] = 11, [')'] = 11,
        ['-'] = 12, ['_'] = 12, ['='] = 13, ['+'] = 13, ['['] = 26, ['{'] = 26, [']'] = 27, ['}'] = 27, [';'] = 39, [':'] = 39,
        ['\''] = 40, ['"'] = 40, ['`'] = 41, ['~'] = 41, ['\\'] = 43, ['|'] = 43, [','] = 51, ['<'] = 51, ['.'] = 52, ['>'] = 52,
        ['/'] = 53, ['?'] = 53,
    };

    /// <returns>Kod tastera, ili null kad za taj znak nema tastera (ne prenosi se).</returns>
    public static int? ToEvdev(uint keysym)
    {
        if (Special.TryGetValue(keysym, out var special)) return special;
        if (keysym is >= 0xffbe and <= 0xffc7) return 59 + (int)(keysym - 0xffbe);   // F1–F10
        if (keysym is 0xffc8 or 0xffc9) return 87 + (int)(keysym - 0xffc8);          // F11, F12
        if (keysym is >= 0xffb0 and <= 0xffb9)                                        // brojevi na numeričkom delu
            return new[] { 82, 79, 80, 81, 75, 76, 77, 71, 72, 73 }[keysym - 0xffb0];
        if (keysym > 0x7e) return null;

        var c = char.ToLowerInvariant((char)keysym);
        if (c is >= 'a' and <= 'z') return 16 + Letters.IndexOf(c);
        return Symbols.TryGetValue(c, out var symbol) ? symbol : null;
    }
}
