using Avalonia;
using Avalonia.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.Views;

/// <summary>Miš ka spoljnom prozoru: isto za sadržaj prozora i za njegove menije.</summary>
internal sealed class ClientPointer
{
    private readonly HashSet<uint> _buttons = [];

    public bool Pressed => _buttons.Count > 0;

    /// <param name="at">Tačka od ugla sadržaja prozora.</param>
    public void Press(IClientWindow window, uint button, Point at)
    {
        window.PointerMove(at.X, at.Y);
        _buttons.Add(button);
        window.PointerButton(button, true);
    }

    public bool Release(IClientWindow window, uint button, Point at)
    {
        if (!_buttons.Remove(button)) return false;

        window.PointerMove(at.X, at.Y);
        window.PointerButton(button, false);
        return true;
    }

    /// <summary>Pušta sve (hvatanje miša je prekinuto ili desktop preuzima prevlačenje).</summary>
    public void ReleaseAll(IClientWindow? window)
    {
        foreach (var button in _buttons) window?.PointerButton(button, false);
        _buttons.Clear();
    }

    // Linux kodovi dugmadi miša
    public static uint? ButtonOf(PointerUpdateKind kind) => kind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => 0x110,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => 0x111,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => 0x112,
        PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton1Released => 0x113,
        PointerUpdateKind.XButton2Pressed or PointerUpdateKind.XButton2Released => 0x114,
        _ => null,
    };
}
