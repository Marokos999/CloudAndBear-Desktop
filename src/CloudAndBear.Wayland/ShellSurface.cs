using NWayland.Protocols.XdgShell;

namespace CloudAndBear.Wayland;

/// <summary>xdg_surface: površina sa ulogom u ljusci, prozor ili meni.</summary>
internal sealed class ShellSurface(Compositor compositor, Surface surface)
{
    private (int X, int Y, int Width, int Height)? _pendingGeometry;

    public Surface Surface { get; } = surface;

    public XdgSurface.Server Resource { get; set; } = null!;

    public ClientWindow? Window { get; set; }

    public Popup? Popup { get; set; }

    /// <summary>Meniji otvoreni iz ove površine, redom otvaranja.</summary>
    public List<Popup> Popups { get; } = [];

    /// <summary>Deo površine koji je sam prozor (bez senki koje program crta oko njega).</summary>
    public (int X, int Y, int Width, int Height)? Geometry { get; private set; }

    /// <summary>Prozor kome pripada: sam, ili preko roditelja menija.</summary>
    public ClientWindow? Owner => Window ?? Popup?.Parent?.Owner;

    public bool NeedsFirstConfigure => Window?.NeedsFirstConfigure ?? Popup is { NeedsFirstConfigure: true };

    public void SetGeometry(int x, int y, int width, int height)
    {
        if (width > 0 && height > 0) _pendingGeometry = (x, y, width, height);
    }

    public void ApplyGeometry()
    {
        if (_pendingGeometry is { } geometry) Geometry = geometry;
        _pendingGeometry = null;
    }

    public void Configure()
    {
        if (Window is { } window) window.SendConfigure();
        else Popup?.SendConfigure();
    }

    public uint NextConfigure()
    {
        var serial = compositor.NextSerial();
        Resource.Configure(serial);
        return serial;
    }

    /// <summary>Uloga nestaje (površina ili xdg_surface uništeni, program otišao).</summary>
    public void Remove()
    {
        foreach (var popup in Popups.ToList()) popup.Dismiss();
        Window?.MarkClosed();
        Popup?.Remove();
    }
}

/// <summary>Pravila za položaj menija (xdg_positioner).</summary>
internal sealed record PositionerState
{
    public (int Width, int Height) Size { get; set; } = (1, 1);
    public (int X, int Y, int Width, int Height) Anchor { get; set; }
    public XdgPositioner.AnchorEnum AnchorEdge { get; set; }
    public XdgPositioner.GravityEnum Gravity { get; set; }
    public XdgPositioner.ConstraintAdjustmentEnum Adjustment { get; set; }
    public (int X, int Y) Offset { get; set; }

    /// <summary>
    /// Položaj i veličina menija u odnosu na prozor roditelja, tako da ostane u <paramref name="bounds"/> (ekran u
    /// istim koordinatama): prvo se okreće na drugu stranu, pa pomera, pa smanjuje, koliko program dozvoljava.
    /// </summary>
    public (int X, int Y, int Width, int Height) Place((int Left, int Top, int Right, int Bottom) bounds)
    {
        var anchor = AnchorEdge;
        var gravity = Gravity;
        var (left, right, top, bottom) = Sides((int)anchor);
        var (gLeft, gRight, gTop, gBottom) = Sides((int)gravity);
        var (x, width) = Axis(Anchor.X, Anchor.Width, Size.Width, Offset.X, left, right, gLeft, gRight, bounds.Left, bounds.Right,
            XdgPositioner.ConstraintAdjustmentEnum.FlipX, XdgPositioner.ConstraintAdjustmentEnum.SlideX, XdgPositioner.ConstraintAdjustmentEnum.ResizeX);
        var (y, height) = Axis(Anchor.Y, Anchor.Height, Size.Height, Offset.Y, top, bottom, gTop, gBottom, bounds.Top, bounds.Bottom,
            XdgPositioner.ConstraintAdjustmentEnum.FlipY, XdgPositioner.ConstraintAdjustmentEnum.SlideY, XdgPositioner.ConstraintAdjustmentEnum.ResizeY);
        return (x, y, width, height);
    }

    // ivice i uglovi: None, Top, Bottom, Left, Right, TopLeft, BottomLeft, TopRight, BottomRight
    private static (bool Left, bool Right, bool Top, bool Bottom) Sides(int edge) =>
        (edge is 3 or 5 or 6, edge is 4 or 7 or 8, edge is 1 or 5 or 7, edge is 2 or 6 or 8);

    private (int Position, int Size) Axis(int start, int length, int size, int offset, bool anchorLow, bool anchorHigh, bool gravityLow,
        bool gravityHigh, int min, int max, XdgPositioner.ConstraintAdjustmentEnum flip, XdgPositioner.ConstraintAdjustmentEnum slide,
        XdgPositioner.ConstraintAdjustmentEnum resize)
    {
        int At(bool low, bool high, bool toLow, bool toHigh)
        {
            var point = low ? start : high ? start + length : start + length / 2;
            return offset + (toLow ? point - size : toHigh ? point : point - size / 2);
        }

        bool Fits(int p) => p >= min && p + size <= max;

        var position = At(anchorLow, anchorHigh, gravityLow, gravityHigh);
        if (Fits(position)) return (position, size);

        if (Adjustment.HasFlag(flip))
        {
            var flipped = At(anchorHigh, anchorLow, gravityHigh, gravityLow);
            if (Fits(flipped)) return (flipped, size);
        }

        if (Adjustment.HasFlag(slide))
        {
            if (position + size > max) position = max - size;
            if (position < min) position = min;
        }

        if (Adjustment.HasFlag(resize))
        {
            if (position < min)
            {
                size -= min - position;
                position = min;
            }

            if (position + size > max) size = max - position;
        }

        return (position, Math.Max(1, size));
    }
}

/// <summary>xdg_popup: meni, padajući spisak ili oblačić programa.</summary>
internal sealed class Popup(Compositor compositor, ShellSurface shell, ShellSurface? parent, PositionerState positioner)
{
    private PositionerState _positioner = positioner;
    private bool _dismissed;

    public ShellSurface Shell { get; } = shell;

    public ShellSurface? Parent { get; private set; } = parent;

    public XdgPopup.Server Resource { get; set; } = null!;

    /// <summary>Položaj u odnosu na prozor roditelja.</summary>
    public int X { get; private set; }

    public int Y { get; private set; }

    public bool NeedsFirstConfigure { get; private set; } = true;

    /// <summary>Meni preuzima tastaturu i zatvara se klikom van programa.</summary>
    public bool Grabbed { get; set; }

    public bool Mapped { get; private set; }

    public void SendConfigure()
    {
        if (_dismissed || Parent is null || Resource.IsDisposed) return;

        NeedsFirstConfigure = false;
        var (windowX, windowY) = Parent.Owner?.ScreenPosition ?? default;
        var (parentX, parentY) = OriginOf(Parent);
        // meni ostaje na ekranu na kom je mesto uz koje se otvara
        var anchor = _positioner.Anchor;
        var screen = compositor.Screens[compositor.ScreenAt(windowX + parentX + anchor.X + anchor.Width / 2,
            windowY + parentY + anchor.Y + anchor.Height / 2)];
        var left = screen.X - windowX - parentX;
        var top = screen.Y - windowY - parentY;
        var (x, y, width, height) = _positioner.Place((left, top, left + screen.Width, top + screen.Height));
        (X, Y) = (x, y);
        Resource.Configure(x, y, width, height);
        Shell.NextConfigure();
    }

    public void Reposition(PositionerState positioner, uint token)
    {
        _positioner = positioner;
        if (Resource.Version >= 3) Resource.Repositioned(token);
        SendConfigure();
        Parent?.Owner?.Redraw();
    }

    // gde je ugao prozora roditelja (glavnog prozora ili menija) u odnosu na ugao glavnog prozora
    private static (int X, int Y) OriginOf(ShellSurface surface)
    {
        var x = 0;
        var y = 0;
        for (var s = surface; s.Popup is { Parent: { } above } popup; s = above)
        {
            x += popup.X;
            y += popup.Y;
        }

        return (x, y);
    }

    /// <summary>Potvrđen sadržaj površine menija.</summary>
    public void Committed()
    {
        var mapped = !_dismissed && Shell.Surface.Image is not null;
        if (mapped == Mapped) return;

        Mapped = mapped;
        if (Parent?.Owner is { } window) compositor.Seat.Retarget(window);
    }

    /// <summary>Zatvara meni (i one otvorene iz njega) i javlja programu.</summary>
    public void Dismiss()
    {
        if (_dismissed) return;

        foreach (var child in Shell.Popups.ToList()) child.Dismiss();
        _dismissed = true;
        Mapped = false;
        if (!Resource.IsDisposed) Resource.PopupDone();
        Detach();
    }

    /// <summary>Program je uništio meni.</summary>
    public void Remove()
    {
        _dismissed = true;
        Mapped = false;
        Detach();
        if (Shell.Popup == this) Shell.Popup = null;
    }

    private void Detach()
    {
        if (Parent is not { } above) return;

        var window = above.Owner;
        above.Popups.Remove(this);
        Parent = null;
        if (window is null) return;

        compositor.Seat.Retarget(window);
        window.Redraw();
    }
}
