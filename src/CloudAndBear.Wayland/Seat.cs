using System.Runtime.InteropServices;
using CloudAndBear.Ui.Services;
using NWayland;
using NWayland.Protocols.Wayland;

namespace CloudAndBear.Wayland;

/// <summary>Tastatura, miš i kursor: koji prozor ih trenutno ima i šta se šalje njegovom programu.</summary>
internal sealed partial class Seat(Compositor compositor, Keymap keymap)
{
    /// <summary>Jedan podeok točkića u Wayland jedinicama (kao libinput).</summary>
    private const double ScrollStep = 15;

    private readonly List<uint> _keys = [];
    private ClientWindow? _keyboard;
    private Surface? _target;          // površina sa tastaturom: prozor ili njegov meni
    private ClientWindow? _pointerWindow;
    private Surface? _pointer;
    private int _buttons;
    private (uint, uint, uint, uint) _sent;

    public Keymap Keymap => keymap;

    /// <summary>Program čiji prozor ima tastaturu.</summary>
    public ClientState? KeyboardClient => _keyboard?.Surface.Client;

    // ---- tastatura ----

    public void Focus(ClientWindow window, bool focused)
    {
        if (!focused)
        {
            if (_keyboard != window) return;

            foreach (var popup in window.Shell.Popups.ToList()) popup.Dismiss();   // desktop je preuzeo unos
            LeaveKeyboard();
            return;
        }

        if (_keyboard == window || window.IsClosed) return;

        LeaveKeyboard();
        _keyboard = window;
        _target = window.KeyboardTarget;
        foreach (var device in window.Surface.Client.DataDevices) compositor.Clipboard.Offer(device);   // pre tastature
        window.SetFocused(true);
        foreach (var keyboard in window.Surface.Client.Keyboards) Enter(keyboard, _target);
    }

    /// <summary>Otvoren ili zatvoren meni: tastatura prelazi na njega ili se vraća.</summary>
    public void Retarget(ClientWindow window)
    {
        if (_keyboard != window || window.IsClosed) return;

        var target = window.KeyboardTarget;
        if (target == _target) return;

        var keyboards = window.Surface.Client.Keyboards;
        if (_target is { Resource.IsDisposed: false } old)
            foreach (var keyboard in keyboards) keyboard.Leave(compositor.NextSerial(), old.Resource);
        _target = target;
        foreach (var keyboard in keyboards) Enter(keyboard, target);
    }

    /// <summary>Program je tek zatražio tastaturu, a njegov prozor je već ima.</summary>
    public void KeyboardAdded(ClientState client, WlKeyboard.Server keyboard)
    {
        if (_keyboard is { } window && window.Surface.Client == client && _target is { } target) Enter(keyboard, target);
    }

    private void Enter(WlKeyboard.Server keyboard, Surface surface)
    {
        keyboard.Enter(compositor.NextSerial(), surface.Resource, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_keys)));
        SendModifiers(keyboard);
    }

    private void LeaveKeyboard()
    {
        if (_keyboard is not { } window) return;

        var target = _target;
        _keyboard = null;
        _target = null;
        _keys.Clear();   // posle "leave" program sam smatra da su svi tasteri pušteni
        keymap.ReleaseAll();
        if (window.IsClosed) return;

        if (target is { Resource.IsDisposed: false })
            foreach (var keyboard in window.Surface.Client.Keyboards) keyboard.Leave(compositor.NextSerial(), target.Resource);
        window.SetFocused(false);
    }

    public void Key(ClientWindow window, uint code, bool pressed)
    {
        // ponavljanje radi sam program, pa se drugi pritisak istog tastera ne šalje
        if (_keyboard != window || pressed == _keys.Contains(code)) return;

        if (pressed) _keys.Add(code);
        else _keys.Remove(code);
        // Caps Lock (58) i Num Lock (69) vodi ulaz uređaja (SetLocks); inače bi se ovde promenili dvaput
        if (!ExternalLocks || code is not (58 or 69)) keymap.Update(code, pressed);
        var state = pressed ? WlKeyboard.KeyStateEnum.Pressed : WlKeyboard.KeyStateEnum.Released;
        foreach (var keyboard in window.Surface.Client.Keyboards)
            keyboard.Key(compositor.NextSerial(), Compositor.Time, code, state);
        if (keymap.Modifiers != _sent)
            foreach (var keyboard in window.Surface.Client.Keyboards)
                SendModifiers(keyboard);
    }

    /// <summary>Stanje Caps Lock i Num Lock javlja neko drugi (uređaj).</summary>
    public bool ExternalLocks { get; set; }

    public void SetLocks(bool numLock, bool capsLock)
    {
        keymap.SetLocks(numLock, capsLock);
        if (_keyboard is { } window)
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

    internal void SendModifiers(WlKeyboard.Server keyboard)
    {
        _sent = keymap.Modifiers;
        var (depressed, latched, locked, group) = _sent;
        keyboard.Modifiers(compositor.NextSerial(), depressed, latched, locked, group);
    }

    // ---- miš ----

    /// <summary>Da li je dugme pritisnuto nad ovim prozorom.</summary>
    public bool IsDragging(ClientWindow window) => _pointerWindow == window && _buttons > 0;

    public void PointerMove(ClientWindow window, double x, double y)
    {
        if (window.IsClosed) return;

        if (_drag is { Dropped: false })
        {
            DragMove(window, x, y);
            return;
        }

        var layers = window.Layers();
        // dok je dugme pritisnuto, miš ostaje na površini na kojoj je pritisnut
        if (_buttons > 0 && _pointerWindow == window && _pointer is { } held)
        {
            var at = layers.FindIndex(l => l.Surface == held);
            if (at >= 0) Motion(held.Client, x - layers[at].Layer.X, y - layers[at].Layer.Y);
            return;
        }

        var index = layers.FindLastIndex(l => l.Surface.Accepts(x - l.Layer.X, y - l.Layer.Y));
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
        if (_drag is { Dropped: false } drag)
        {
            if (drag.TargetWindow == window) DragLeave(drag);
            return;
        }

        if (_pointerWindow == window && _buttons == 0) LeavePointer();
    }

    private void LeavePointer()
    {
        if (_pointer is { Resource.IsDisposed: false } surface)
            foreach (var pointer in surface.Client.Pointers)
            {
                pointer.Leave(compositor.NextSerial(), surface.Resource);
                Frame(pointer);
            }

        ResetPointer();
    }

    private void ResetPointer()
    {
        var window = _pointerWindow;
        _pointer = null;
        _pointerWindow = null;
        _buttons = 0;
        window?.SetCursor(default);   // van prozora kursor je opet naš
    }

    public void PointerButton(ClientWindow window, uint button, bool pressed)
    {
        if (_drag is { Dropped: false })
        {
            if (!pressed) DragDrop();
            return;
        }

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

        // celi podeoci su točkić, a razlomljeni pomeraj dva prsta
        var wheel = horizontal == Math.Truncate(horizontal) && vertical == Math.Truncate(vertical);
        foreach (var pointer in surface.Client.Pointers)
        {
            if (pointer.Version >= 5) pointer.AxisSource(wheel ? WlPointer.AxisSourceEnum.Wheel : WlPointer.AxisSourceEnum.Continuous);
            Axis(pointer, WlPointer.AxisEnum.VerticalScroll, vertical, wheel);
            Axis(pointer, WlPointer.AxisEnum.HorizontalScroll, horizontal, wheel);
            Frame(pointer);
        }
    }

    private static void Axis(WlPointer.Server pointer, WlPointer.AxisEnum axis, double notches, bool wheel)
    {
        if (notches == 0) return;

        if (pointer.Version >= 5 && wheel) pointer.AxisDiscrete(axis, (int)notches);
        pointer.Axis(Compositor.Time, axis, new WlFixed(notches * ScrollStep));
    }

    private static void Frame(WlPointer.Server pointer)
    {
        if (pointer.Version >= 5) pointer.Frame();
    }

    // ---- kursor ----

    /// <summary>Program bira kursor dok je miš nad njim; bez površine ga sakriva.</summary>
    public void SetCursor(ClientState client, Surface? surface, int hotspotX, int hotspotY)
    {
        if (_pointer?.Client != client) return;

        if (surface is not null) surface.IsCursor = true;
        client.CursorSurface = surface;
        client.CursorHotspot = (hotspotX, hotspotY);
        ShowCursor(client);
    }

    /// <summary>Program je nacrtao novu sliku kursora.</summary>
    public void CursorCommitted(Surface surface)
    {
        if (_pointer?.Client == surface.Client && surface.Client.CursorSurface == surface) ShowCursor(surface.Client);
    }

    private void ShowCursor(ClientState client)
    {
        if (_pointerWindow is not { } window) return;

        if (client.CursorSurface is not { } surface) window.SetCursor(new ClientCursor(CursorKind.Hidden));
        else if (surface.Image is { Width: <= 256, Height: <= 256, Gpu: null } image)
        {
            // kopija: slika kursora se ne menja dok je desktop crta
            var copy = new SurfaceImage(image.Width, image.Height, image.Stride, image.Opaque) { Version = image.Version };
            image.Pixels.CopyTo(copy.Pixels, 0);
            window.SetCursor(new ClientCursor(CursorKind.Image, copy, client.CursorHotspot.X, client.CursorHotspot.Y, surface.BufferScale));
        }
    }

    // ---- nestajanje ----

    public void Forget(Surface surface)
    {
        if (surface.Client.CursorSurface == surface)
        {
            surface.Client.CursorSurface = null;
            if (_pointer?.Client == surface.Client) _pointerWindow?.SetCursor(new ClientCursor(CursorKind.Hidden));
        }

        if (_target == surface) _target = null;
        if (_pointer == surface) ResetPointer();
        if (_drag is { Dropped: false } drag && drag.Target == surface) DragLeave(drag);
    }

    public void Forget(ClientWindow window)
    {
        if (_pointerWindow == window) ResetPointer();
        if (_keyboard != window) return;

        _keyboard = null;
        _target = null;
        _keys.Clear();
        keymap.ReleaseAll();
    }
}
