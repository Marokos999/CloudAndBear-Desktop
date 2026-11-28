using NWayland;
using NWayland.Protocols.Wayland;

namespace CloudAndBear.Wayland;

/// <summary>Tastatura i miš: koji prozor ih trenutno ima i šta se šalje njegovom programu.</summary>
internal sealed class Seat(Compositor compositor, Keymap keymap)
{
    /// <summary>Jedan podeok točkića u Wayland jedinicama (kao libinput).</summary>
    private const double ScrollStep = 15;

    private readonly HashSet<uint> _keys = [];
    private ClientWindow? _keyboard;
    private ClientWindow? _pointerWindow;
    private Surface? _pointer;
    private int _buttons;
    private (uint, uint, uint, uint) _sent;

    public Keymap Keymap => keymap;

    // ---- tastatura ----

    public void Focus(ClientWindow window, bool focused)
    {
        if (!focused)
        {
            if (_keyboard == window) LeaveKeyboard();
            return;
        }

        if (_keyboard == window || window.IsClosed) return;

        LeaveKeyboard();
        _keyboard = window;
        window.SetFocused(true);
        foreach (var keyboard in window.Surface.Client.Keyboards) Enter(keyboard, window);
    }

    /// <summary>Program je tek zatražio tastaturu, a njegov prozor je već ima.</summary>
    public void KeyboardAdded(ClientState client, WlKeyboard.Server keyboard)
    {
        if (_keyboard is { } window && window.Surface.Client == client) Enter(keyboard, window);
    }

    private void Enter(WlKeyboard.Server keyboard, ClientWindow window)
    {
        keyboard.Enter(compositor.NextSerial(), window.Surface.Resource, ReadOnlySpan<byte>.Empty);
        SendModifiers(keyboard);
    }

    private void LeaveKeyboard()
    {
        if (_keyboard is not { } window) return;

        _keyboard = null;
        _keys.Clear();   // posle "leave" program sam smatra da su svi tasteri pušteni
        keymap.ReleaseAll();
        if (window.IsClosed) return;

        foreach (var keyboard in window.Surface.Client.Keyboards) keyboard.Leave(compositor.NextSerial(), window.Surface.Resource);
        window.SetFocused(false);
    }

    public void Key(ClientWindow window, uint code, bool pressed)
    {
        // ponavljanje radi sam program, pa se drugi pritisak istog tastera ne šalje
        if (_keyboard != window || !(pressed ? _keys.Add(code) : _keys.Remove(code))) return;

        keymap.Update(code, pressed);
        var state = pressed ? WlKeyboard.KeyStateEnum.Pressed : WlKeyboard.KeyStateEnum.Released;
        foreach (var keyboard in window.Surface.Client.Keyboards)
            keyboard.Key(compositor.NextSerial(), Compositor.Time, code, state);
        if (keymap.Modifiers != _sent)
            foreach (var keyboard in window.Surface.Client.Keyboards)
                SendModifiers(keyboard);
    }

    public void SetLayout(uint group)
    {
        keymap.SetLayout(group);
        if (_keyboard is { } window)
            foreach (var keyboard in window.Surface.Client.Keyboards)
                SendModifiers(keyboard);
    }

    private void SendModifiers(WlKeyboard.Server keyboard)
    {
        _sent = keymap.Modifiers;
        var (depressed, latched, locked, group) = _sent;
        keyboard.Modifiers(compositor.NextSerial(), depressed, latched, locked, group);
    }

    // ---- miš ----

    public void PointerMove(ClientWindow window, double x, double y)
    {
        if (window.IsClosed) return;

        var layers = window.Layers();
        // dok je dugme pritisnuto, miš ostaje na površini na kojoj je pritisnut
        if (_buttons > 0 && _pointerWindow == window && _pointer is { } held)
        {
            var at = layers.FindIndex(l => l.Surface == held);
            if (at >= 0) Motion(held.Client, x - layers[at].Layer.X, y - layers[at].Layer.Y);
            return;
        }

        var index = layers.FindLastIndex(l => x >= l.Layer.X && y >= l.Layer.Y
                                              && x < l.Layer.X + l.Layer.Image.Width && y < l.Layer.Y + l.Layer.Image.Height);
        if (index < 0)
        {
            LeavePointer();
            return;
        }

        var (surface, layer) = layers[index];
        if (surface == _pointer)
        {
            Motion(surface.Client, x - layer.X, y - layer.Y);
            return;
        }

        LeavePointer();
        _pointer = surface;
        _pointerWindow = window;
        foreach (var pointer in surface.Client.Pointers)
        {
            pointer.Enter(compositor.NextSerial(), surface.Resource, new WlFixed(x - layer.X), new WlFixed(y - layer.Y));
            Frame(pointer);
        }
    }

    private void Motion(ClientState client, double x, double y)
    {
        foreach (var pointer in client.Pointers)
        {
            pointer.Motion(Compositor.Time, new WlFixed(x), new WlFixed(y));
            Frame(pointer);
        }
    }

    public void PointerLeave(ClientWindow window)
    {
        if (_pointerWindow == window && _buttons == 0) LeavePointer();
    }

    private void LeavePointer()
    {
        if (_pointer is { } surface)
            foreach (var pointer in surface.Client.Pointers)
            {
                pointer.Leave(compositor.NextSerial(), surface.Resource);
                Frame(pointer);
            }

        _pointer = null;
        _pointerWindow = null;
        _buttons = 0;
    }

    public void PointerButton(ClientWindow window, uint button, bool pressed)
    {
        if (_pointerWindow != window || _pointer is not { } surface || (!pressed && _buttons == 0)) return;

        _buttons += pressed ? 1 : -1;
        var state = pressed ? WlPointer.ButtonStateEnum.Pressed : WlPointer.ButtonStateEnum.Released;
        foreach (var pointer in surface.Client.Pointers)
        {
            pointer.Button(compositor.NextSerial(), Compositor.Time, button, state);
            Frame(pointer);
        }
    }

    public void PointerScroll(ClientWindow window, double horizontal, double vertical)
    {
        if (_pointerWindow != window || _pointer is not { } surface) return;

        foreach (var pointer in surface.Client.Pointers)
        {
            if (pointer.Version >= 5) pointer.AxisSource(WlPointer.AxisSourceEnum.Wheel);
            Axis(pointer, WlPointer.AxisEnum.VerticalScroll, vertical);
            Axis(pointer, WlPointer.AxisEnum.HorizontalScroll, horizontal);
            Frame(pointer);
        }
    }

    private static void Axis(WlPointer.Server pointer, WlPointer.AxisEnum axis, double notches)
    {
        if (notches == 0) return;

        if (pointer.Version >= 5 && notches == Math.Truncate(notches)) pointer.AxisDiscrete(axis, (int)notches);
        pointer.Axis(Compositor.Time, axis, new WlFixed(notches * ScrollStep));
    }

    private static void Frame(WlPointer.Server pointer)
    {
        if (pointer.Version >= 5) pointer.Frame();
    }

    // ---- nestajanje ----

    public void Forget(Surface surface)
    {
        if (_pointer != surface) return;

        _pointer = null;
        _pointerWindow = null;
        _buttons = 0;
    }

    public void Forget(ClientWindow window)
    {
        if (_pointerWindow == window) Forget(_pointer!);
        if (_keyboard != window) return;

        _keyboard = null;
        _keys.Clear();
        keymap.ReleaseAll();
    }
}
