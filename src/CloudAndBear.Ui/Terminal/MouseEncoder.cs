using Avalonia.Input;

namespace CloudAndBear.Ui.Terminal;

/// <summary>Šta se desilo mišem (za <see cref="MouseEncoder"/>).</summary>
public enum MouseAction
{
    /// <summary>Taster pritisnut.</summary>
    Press,

    /// <summary>Taster pušten.</summary>
    Release,

    /// <summary>Pomeranje miša (sa pritisnutim tasterom ili bez njega).</summary>
    Move,

    /// <summary>Točkić: <see cref="MouseButtonKind.WheelUp"/> ili <see cref="MouseButtonKind.WheelDown"/>.</summary>
    Wheel,
}

public enum MouseButtonKind
{
    Left = 0,
    Middle = 1,
    Right = 2,

    /// <summary>Nijedan taster (pomeranje bez pritisnutog tastera).</summary>
    None = 3,

    WheelUp = 64,
    WheelDown = 65,
}

/// <summary>
/// Pretvara događaj miša u bajtove koje program traži (xterm praćenje miša): režimi 1000 (klikovi), 1002 (i prevlačenje),
/// 1003 (i pomeranje), a oblik je SGR (1006), urxvt (1015) ili stari X10 (koordinate do 223). Ćelije su od nule.
/// </summary>
public static class MouseEncoder
{
    /// <summary>Najveća kolona ili red koji stari X10 oblik može da zapiše (255 - 32).</summary>
    public const int X10Limit = 223;

    /// <summary>
    /// Bajtovi za program, ili null kad događaj ne treba slati (režim ga ne traži, ili ne staje u oblik).
    /// </summary>
    /// <param name="mode">0 nema praćenja, 1000, 1002 ili 1003.</param>
    /// <param name="button">Taster; za pomeranje taster koji je pritisnut, a <see cref="MouseButtonKind.None"/> ako nijedan.</param>
    public static byte[]? Encode(int mode, bool sgr, bool urxvt, MouseAction action, MouseButtonKind button,
        KeyModifiers modifiers, int col, int row)
    {
        if (mode == 0) return null;

        // 1000: samo klikovi i točkić; 1002: i pomeranje dok je taster pritisnut; 1003: i pomeranje bez tastera
        if (action == MouseAction.Move && (mode == 1000 || (mode == 1002 && button == MouseButtonKind.None))) return null;

        var code = (int)button;
        if (action == MouseAction.Release && !sgr) code = 3;   // stari oblici ne kažu koji je taster pušten
        if ((modifiers & KeyModifiers.Shift) != 0) code += 4;
        if ((modifiers & KeyModifiers.Alt) != 0) code += 8;
        if ((modifiers & KeyModifiers.Control) != 0) code += 16;
        if (action == MouseAction.Move) code += 32;

        var x = Math.Max(col, 0) + 1;
        var y = Math.Max(row, 0) + 1;

        if (sgr)
            return System.Text.Encoding.ASCII.GetBytes($"\x1b[<{code};{x};{y}{(action == MouseAction.Release ? 'm' : 'M')}");

        if (urxvt)
            return System.Text.Encoding.ASCII.GetBytes($"\x1b[{code + 32};{x};{y}M");

        if (x > X10Limit || y > X10Limit) return null;   // ne staje: bolje ništa nego pogrešno mesto

        return [0x1b, (byte)'[', (byte)'M', (byte)(code + 32), (byte)(x + 32), (byte)(y + 32)];
    }
}
