using Avalonia.Input;
using Avalonia.Input.Raw;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Linux kod dugmeta miša u događaj za Avaloniju. Bočna dugmad ("nazad", "napred") miševi javljaju na dva načina:
/// <c>BTN_SIDE</c>/<c>BTN_EXTRA</c> ili <c>BTN_BACK</c>/<c>BTN_FORWARD</c>; oba znače isto. Bez ikakvog ulaza/izlaza,
/// pa se proverava običnim testom.
/// </summary>
public static class MouseButtons
{
    public const uint Right = 0x111;

    /// <summary>Po jedan kod za svako dugme koje desktop prenosi (za puštanje svih kad se miš isključi).</summary>
    public static readonly IReadOnlyList<uint> All = [0x110, 0x111, 0x112, 0x113, 0x114];

    /// <summary>Događaj i oznaka dugmeta, ili null za dugme koje ne prenosimo.</summary>
    public static (RawPointerEventType Type, RawInputModifiers Flag)? Of(uint code, bool down) => code switch
    {
        0x110 => (down ? RawPointerEventType.LeftButtonDown : RawPointerEventType.LeftButtonUp, RawInputModifiers.LeftMouseButton),
        0x111 => (down ? RawPointerEventType.RightButtonDown : RawPointerEventType.RightButtonUp, RawInputModifiers.RightMouseButton),
        0x112 => (down ? RawPointerEventType.MiddleButtonDown : RawPointerEventType.MiddleButtonUp, RawInputModifiers.MiddleMouseButton),
        0x113 or 0x116 => (down ? RawPointerEventType.XButton1Down : RawPointerEventType.XButton1Up, RawInputModifiers.XButton1MouseButton),
        0x114 or 0x115 => (down ? RawPointerEventType.XButton2Down : RawPointerEventType.XButton2Up, RawInputModifiers.XButton2MouseButton),
        _ => null,
    };

    /// <summary>
    /// Dugme koje je u podešavanjima određeno da radi i kao desni klik postaje desni; ostala ostaju. Kod može biti i
    /// taster "nazad" (158) ili "napred" (159), kojim neki miševi javljaju bočna dugmad.
    /// </summary>
    public static uint Remap(uint code, ExtraRightClick extra) => (extra, code) switch
    {
        (ExtraRightClick.Back, 0x113 or 0x116 or 158) => Right,
        (ExtraRightClick.Forward, 0x114 or 0x115 or 159) => Right,
        (ExtraRightClick.Middle, 0x112) => Right,
        _ => code,
    };
}
