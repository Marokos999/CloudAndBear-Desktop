using Avalonia.Input;
using Avalonia.Input.Raw;

namespace CloudAndBear.Device;

/// <summary>
/// Linux kod dugmeta miša u događaj za Avaloniju. Bočna dugmad ("nazad", "napred") miševi javljaju na dva načina:
/// <c>BTN_SIDE</c>/<c>BTN_EXTRA</c> ili <c>BTN_BACK</c>/<c>BTN_FORWARD</c>; oba znače isto. Bez ikakvog ulaza/izlaza,
/// pa se proverava običnim testom.
/// </summary>
public static class MouseButtons
{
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
}
