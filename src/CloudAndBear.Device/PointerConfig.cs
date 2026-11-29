using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Šta se zadaje libinput-u za jedan uređaj (miš ili dodirnu tablu), po podešavanjima. Bez ulaza i izlaza, pa se
/// proverava običnim testom.
/// </summary>
/// <param name="Speed">Brzina pokazivača, od -1 do 1.</param>
/// <param name="Flat">Bez ubrzanja.</param>
/// <param name="Click">Kako se na dodirnoj tabli pritiskom dobija desni klik; null za miš.</param>
/// <param name="SendEvents">Režim slanja događaja: 0 uključen, 1 isključen, 2 isključen dok je priključen miš.</param>
/// <param name="ScrollFactor">Koliko se množi pomeraj skrolovanja.</param>
public sealed record PointerConfig(bool LeftHanded, double Speed, bool Flat, bool NaturalScroll, bool Tap, bool TapDrag,
    TouchpadClick? Click, bool DisableWhileTyping, uint SendEvents, double ScrollFactor)
{
    public static PointerConfig For(DesktopSettings settings, bool touchpad)
    {
        var mouse = settings.MouseOrDefault();
        if (!touchpad)
            return new(mouse.LeftHanded, mouse.Speed / 100.0, !mouse.Acceleration, mouse.NaturalScroll, false, false, null, false, 0,
                mouse.ScrollSpeed / 100.0);

        var pad = settings.TouchpadOrDefault();
        var send = !pad.Enabled ? 1u : pad.OffWithMouse ? 2u : 0u;
        // zamenjeni tasteri važe i za dodirnu tablu (kao u Windows-u)
        return new(mouse.LeftHanded, pad.Speed / 100.0, false, pad.NaturalScroll, pad.TapToClick, pad.TapDrag, pad.Click,
            pad.DisableWhileTyping, send, pad.ScrollSpeed / 100.0);
    }
}
