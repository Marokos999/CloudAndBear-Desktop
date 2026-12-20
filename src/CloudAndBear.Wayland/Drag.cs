using NWayland;
using NWayland.Protocols.Wayland;
using DndAction = NWayland.Protocols.Wayland.WlDataDeviceManager.DndActionEnum;

namespace CloudAndBear.Wayland;

/// <summary>Prevlačenje sadržaja koje je program započeo (wl_data_device.start_drag).</summary>
internal sealed class Drag(DataSource source)
{
    public DataSource Source { get; } = source;

    /// <summary>Površina preko koje se trenutno prevlači (odredište), i njen prozor.</summary>
    public Surface? Target { get; set; }

    public ClientWindow? TargetWindow { get; set; }

    /// <summary>Uređaji odredišta koji su dobili "enter" (njima ide motion, leave i drop).</summary>
    public List<WlDataDevice.Server> Devices { get; } = [];

    /// <summary>Odredište je prihvatilo neku vrstu podataka.</summary>
    public bool Accepted { get; set; }

    public DndAction Action { get; set; }

    /// <summary>Dugme je pušteno nad odredištem: izvor ostaje živ dok odredište ne pročita podatke.</summary>
    public bool Dropped { get; set; }
}

// Prevlačenje između programa (i unutar jednog, npr. kartice u pregledaču). Dok traje, programi ne dobijaju miš: odredište
// dobija ponudu i enter/motion/leave/drop, a izvor target/action/dnd_drop_performed/dnd_finished ili cancelled.
internal sealed partial class Seat
{
    private Drag? _drag;

    /// <summary>Prevlačenje traje (čita ga i UI nit, da miš usmeri prozoru ispod pokazivača).</summary>
    public bool IsDragActive => _dragActive;

    private volatile bool _dragActive;

    public void StartDrag(ClientState client, DataSource? source, WlDataSource.Server? resource)
    {
        // samo program nad kojim je dugme pritisnuto sme da počne prevlačenje; bez izvora nema šta da se prenese
        if (source is null || _drag is not null || _buttons == 0 || _pointer?.Client != client)
        {
            if (resource is { IsDisposed: false }) resource.Cancelled();
            return;
        }

        LeavePointer();   // po protokolu: tokom prevlačenja programi nemaju pokazivač
        _drag = new Drag(source);
        _dragActive = true;
    }

    // pokazivač je nad prozorom (UI ga tokom prevlačenja šalje prozoru ispod pokazivača)
    private void DragMove(ClientWindow window, double x, double y)
    {
        if (_drag is not { Dropped: false } drag) return;

        var layers = window.Layers();
        var index = layers.FindLastIndex(l => l.Surface.Accepts(x - l.Layer.X, y - l.Layer.Y));
        if (index < 0)
        {
            DragLeave(drag);
            return;
        }

        var (surface, layer) = layers[index];
        var (sx, sy) = (new WlFixed(x - layer.X), new WlFixed(y - layer.Y));
        if (surface == drag.Target)
        {
            foreach (var device in drag.Devices.Where(d => !d.IsDisposed)) device.Motion(Compositor.Time, sx, sy);
            return;
        }

        DragLeave(drag);
        drag.Target = surface;
        drag.TargetWindow = window;
        foreach (var device in surface.Client.DataDevices.Where(d => !d.IsDisposed))
        {
            var offer = device.DataOffer(new Listeners.DragOfferListener(this, drag));
            foreach (var type in drag.Source.Types) offer.Offer(type);
            if (offer.Version >= 3) offer.SourceActions(drag.Source.Actions);
            device.Enter(compositor.NextSerial(), surface.Resource, sx, sy, offer);
            drag.Devices.Add(device);
        }
    }

    private void DragLeave(Drag drag)
    {
        if (drag.Target is null) return;

        foreach (var device in drag.Devices.Where(d => !d.IsDisposed)) device.Leave();
        drag.Devices.Clear();
        drag.Target = null;
        drag.TargetWindow = null;
        drag.Accepted = false;
        drag.Action = DndAction.None;
        if (!drag.Source.Resource.IsDisposed)
        {
            drag.Source.Resource.Target(null);
            if (drag.Source.Resource.Version >= 3) drag.Source.Resource.Action(DndAction.None);
        }
    }

    // dugme je pušteno: spuštanje nad odredištem koje je prihvatilo, inače prekid
    private void DragDrop()
    {
        if (_drag is not { Dropped: false } drag) return;

        var source = drag.Source.Resource;
        var wanted = drag.Target is not null && drag.Accepted && (drag.Action != DndAction.None || drag.Devices.All(d => d.Version < 3));
        if (wanted)
        {
            drag.Dropped = true;
            foreach (var device in drag.Devices.Where(d => !d.IsDisposed)) device.Drop();
            if (!source.IsDisposed && source.Version >= 3) source.DndDropPerformed();
            // izvor ostaje dok odredište ne javi "finish" (ili dok jedan od njih ne nestane)
        }
        else
        {
            DragLeave(drag);
            if (!source.IsDisposed) source.Cancelled();
            _drag = null;
        }

        _dragActive = false;
    }

    internal void DragAccept(Drag drag, string? type)
    {
        if (drag != _drag) return;

        drag.Accepted = type is not null;
        if (!drag.Source.Resource.IsDisposed) drag.Source.Resource.Target(type);
    }

    internal void DragActions(Drag drag, WlDataOffer.Server offer, DndAction actions, DndAction preferred)
    {
        if (drag != _drag) return;

        // radnja koju dozvoljavaju i izvor i odredište; prednost ima ona koju odredište želi
        var both = actions & drag.Source.Actions;
        var chosen = preferred != DndAction.None && (both & preferred) == preferred ? preferred
            : (both & DndAction.Copy) != 0 ? DndAction.Copy
            : (both & DndAction.Move) != 0 ? DndAction.Move
            : (both & DndAction.Ask) != 0 ? DndAction.Ask
            : DndAction.None;
        drag.Action = chosen;
        if (!offer.IsDisposed) offer.Action(chosen);
        if (drag.Source.Resource is { IsDisposed: false, Version: >= 3 } source) source.Action(chosen);
    }

    internal void DragReceive(Drag drag, string type, int fd)
    {
        if (drag == _drag && !drag.Source.Resource.IsDisposed && drag.Source.Types.Contains(type)) drag.Source.Resource.Send(type, fd);   // server zatvara deskriptor
        else Pipe.Close(fd);
    }

    internal void DragFinish(Drag drag)
    {
        if (drag != _drag || !drag.Dropped) return;

        if (drag.Source.Resource is { IsDisposed: false, Version: >= 3 } source) source.DndFinished();
        _drag = null;
    }

    /// <summary>Izvor prevlačenja je nestao (program ga je uništio).</summary>
    public void DragSourceGone(DataSource source)
    {
        if (_drag?.Source != source) return;

        if (!_drag.Dropped)
        {
            foreach (var device in _drag.Devices.Where(d => !d.IsDisposed)) device.Leave();
        }

        _drag = null;
        _dragActive = false;
    }

    /// <summary>Program je otišao: prevlačenje u kom je bio izvor ili odredište se završava.</summary>
    public void DragClientGone(ClientState client)
    {
        if (_drag is not { } drag) return;

        if (drag.Source.Client == client)
        {
            if (!drag.Dropped)
                foreach (var device in drag.Devices.Where(d => !d.IsDisposed)) device.Leave();
            _drag = null;
            _dragActive = false;
        }
        else if (drag.Target?.Client == client)
        {
            drag.Devices.Clear();
            drag.Target = null;
            drag.TargetWindow = null;
            drag.Accepted = false;
            if (drag.Dropped)
            {
                // odredište je nestalo pre nego što je pročitalo: izvoru se javlja prekid
                if (!drag.Source.Resource.IsDisposed) drag.Source.Resource.Cancelled();
                _drag = null;
            }
        }
    }
}
