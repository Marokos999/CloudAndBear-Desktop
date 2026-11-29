using Avalonia.Input;

namespace CloudAndBear.Ui.Input;

/// <summary>
/// Linux (evdev) kod za fizički taster: spoljni programi dobijaju kodove, pa sami primenjuju raspored tastature.
/// </summary>
public static class EvdevKeys
{
    private static readonly Dictionary<PhysicalKey, uint> Codes = Build();

    /// <summary>Kod tastera, ili 0 za taster koji ne prosleđujemo.</summary>
    public static uint CodeOf(PhysicalKey key) => Codes.GetValueOrDefault(key);

    private static Dictionary<PhysicalKey, uint> Build()
    {
        var codes = new Dictionary<PhysicalKey, uint>();

        // redom po kodovima, od zadatog
        void Row(uint first, params PhysicalKey[] keys)
        {
            for (var i = 0; i < keys.Length; i++) codes[keys[i]] = first + (uint)i;
        }

        Row(1, PhysicalKey.Escape, PhysicalKey.Digit1, PhysicalKey.Digit2, PhysicalKey.Digit3, PhysicalKey.Digit4, PhysicalKey.Digit5,
            PhysicalKey.Digit6, PhysicalKey.Digit7, PhysicalKey.Digit8, PhysicalKey.Digit9, PhysicalKey.Digit0, PhysicalKey.Minus,
            PhysicalKey.Equal, PhysicalKey.Backspace, PhysicalKey.Tab, PhysicalKey.Q, PhysicalKey.W, PhysicalKey.E, PhysicalKey.R,
            PhysicalKey.T, PhysicalKey.Y, PhysicalKey.U, PhysicalKey.I, PhysicalKey.O, PhysicalKey.P, PhysicalKey.BracketLeft,
            PhysicalKey.BracketRight, PhysicalKey.Enter, PhysicalKey.ControlLeft, PhysicalKey.A, PhysicalKey.S, PhysicalKey.D,
            PhysicalKey.F, PhysicalKey.G, PhysicalKey.H, PhysicalKey.J, PhysicalKey.K, PhysicalKey.L, PhysicalKey.Semicolon,
            PhysicalKey.Quote, PhysicalKey.Backquote, PhysicalKey.ShiftLeft, PhysicalKey.Backslash, PhysicalKey.Z, PhysicalKey.X,
            PhysicalKey.C, PhysicalKey.V, PhysicalKey.B, PhysicalKey.N, PhysicalKey.M, PhysicalKey.Comma, PhysicalKey.Period,
            PhysicalKey.Slash, PhysicalKey.ShiftRight, PhysicalKey.NumPadMultiply, PhysicalKey.AltLeft, PhysicalKey.Space,
            PhysicalKey.CapsLock, PhysicalKey.F1, PhysicalKey.F2, PhysicalKey.F3, PhysicalKey.F4, PhysicalKey.F5, PhysicalKey.F6,
            PhysicalKey.F7, PhysicalKey.F8, PhysicalKey.F9, PhysicalKey.F10, PhysicalKey.NumLock, PhysicalKey.ScrollLock,
            PhysicalKey.NumPad7, PhysicalKey.NumPad8, PhysicalKey.NumPad9, PhysicalKey.NumPadSubtract, PhysicalKey.NumPad4,
            PhysicalKey.NumPad5, PhysicalKey.NumPad6, PhysicalKey.NumPadAdd, PhysicalKey.NumPad1, PhysicalKey.NumPad2,
            PhysicalKey.NumPad3, PhysicalKey.NumPad0, PhysicalKey.NumPadDecimal);
        Row(86, PhysicalKey.IntlBackslash, PhysicalKey.F11, PhysicalKey.F12);
        Row(96, PhysicalKey.NumPadEnter, PhysicalKey.ControlRight, PhysicalKey.NumPadDivide, PhysicalKey.PrintScreen, PhysicalKey.AltRight);
        Row(102, PhysicalKey.Home, PhysicalKey.ArrowUp, PhysicalKey.PageUp, PhysicalKey.ArrowLeft, PhysicalKey.ArrowRight,
            PhysicalKey.End, PhysicalKey.ArrowDown, PhysicalKey.PageDown, PhysicalKey.Insert, PhysicalKey.Delete);
        Row(125, PhysicalKey.MetaLeft, PhysicalKey.MetaRight, PhysicalKey.ContextMenu);
        Row(158, PhysicalKey.BrowserBack, PhysicalKey.BrowserForward);
        // ostali tasteri: dodatni, F13-F24 i tasteri za muziku i pregledač
        Row(89, PhysicalKey.IntlRo);
        Row(117, PhysicalKey.NumPadEqual);
        Row(119, PhysicalKey.Pause);
        Row(121, PhysicalKey.NumPadComma);
        Row(124, PhysicalKey.IntlYen);
        Row(128, PhysicalKey.BrowserStop);
        Row(138, PhysicalKey.Help);
        Row(140, PhysicalKey.LaunchApp2);
        Row(142, PhysicalKey.Sleep);
        Row(155, PhysicalKey.LaunchMail, PhysicalKey.BrowserFavorites);
        Row(163, PhysicalKey.MediaTrackNext, PhysicalKey.MediaPlayPause, PhysicalKey.MediaTrackPrevious, PhysicalKey.MediaStop);
        Row(172, PhysicalKey.BrowserHome, PhysicalKey.BrowserRefresh);
        Row(183, PhysicalKey.F13, PhysicalKey.F14, PhysicalKey.F15, PhysicalKey.F16, PhysicalKey.F17, PhysicalKey.F18,
            PhysicalKey.F19, PhysicalKey.F20, PhysicalKey.F21, PhysicalKey.F22, PhysicalKey.F23, PhysicalKey.F24);
        Row(217, PhysicalKey.BrowserSearch);
        return codes;
    }
}
