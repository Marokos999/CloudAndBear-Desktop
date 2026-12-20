using CloudAndBear.Ui.Services.Remote;

namespace CloudAndBear.Device;

/// <summary>Unos sa udaljenog desktopa (VNC) pretvara u isti unos koji daju miš i tastatura računara.</summary>
internal sealed class DeviceRemoteInput(PointerInput pointer, KeyboardInputBackend keyboard) : IRemoteInput
{
    private static readonly uint[] Buttons = [0x110, 0x112, 0x111];   // levo, srednje, desno (evdev)

    public void Move(double x, double y) => pointer.RemoteMove(x, y);

    public void Button(int button, bool down)
    {
        if (button is >= 0 and < 3) pointer.Button(Buttons[button], down, touchpad: true);   // bez zamene dugmadi iz podešavanja miša
    }

    public void Scroll(int steps) => pointer.RemoteScroll(steps);

    public void Key(uint keysym, bool down)
    {
        if (VncKeys.ToEvdev(keysym) is { } code) keyboard.InjectKey(code, down);
    }
}
