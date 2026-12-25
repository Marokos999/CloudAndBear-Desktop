using NWayland;
using NWayland.Protocols.Wayland;
using DndAction = NWayland.Protocols.Wayland.WlDataDeviceManager.DndActionEnum;

namespace CloudAndBear.Wayland;

/// <summary>Ko daje podatke pri prevlačenju: program (wl_data_source) ili sam desktop (fajlovi iz naših Fajlova).</summary>
internal interface IDragSource
{
    IReadOnlyList<string> Types { get; }

    DndAction Actions { get; }

    /// <summary>Program koji je izvor; null kad je izvor desktop.</summary>
    ClientState? Client { get; }

    /// <summary>Odredište prihvata ovu vrstu (null: ništa).</summary>
    void Target(string? type);

    void Action(DndAction action);

    /// <summary>Piše podatke te vrste u deskriptor i zatvara ga.</summary>
    void Send(string type, int fd);

    void DropPerformed();

    void Finished();

    void Cancelled();
}

/// <summary>Izvor je program.</summary>
internal sealed class ClientDragSource(DataSource source) : IDragSource
{
    public DataSource Source { get; } = source;

    public IReadOnlyList<string> Types => Source.Types;

    public DndAction Actions => Source.Actions;

    public ClientState? Client => Source.Client;

    private WlDataSource.Server? Live => Source.Resource.IsDisposed ? null : Source.Resource;

    public void Target(string? type) => Live?.Target(type);

    public void Action(DndAction action)
    {
        if (Live is { Version: >= 3 } resource) resource.Action(action);
    }

    public void Send(string type, int fd)
    {
        if (Live is { } resource && Source.Types.Contains(type)) resource.Send(type, fd);   // server zatvara deskriptor
        else Pipe.Close(fd);
    }

    public void DropPerformed()
    {
        if (Live is { Version: >= 3 } resource) resource.DndDropPerformed();
    }

    public void Finished()
    {
        if (Live is { Version: >= 3 } resource) resource.DndFinished();
    }

    public void Cancelled() => Live?.Cancelled();
}

/// <summary>Izvor je desktop: gotovi podaci po vrsti (npr. spisak fajlova kao <c>text/uri-list</c>).</summary>
internal sealed class DesktopDragSource(IReadOnlyDictionary<string, byte[]> data, Action<bool> done) : IDragSource
{
    private bool _ended;

    public IReadOnlyList<string> Types { get; } = [.. data.Keys];

    public DndAction Actions => DndAction.Copy;   // fajl se iz Fajlova u program kopira, ne premešta

    public ClientState? Client => null;

    public void Target(string? type)
    {
    }

    public void Action(DndAction action)
    {
    }

    public void Send(string type, int fd)
    {
        if (data.TryGetValue(type, out var bytes)) new Thread(() => Pipe.WriteAll(fd, bytes)) { IsBackground = true, Name = "drag-write" }.Start();
        else Pipe.Close(fd);
    }

    public void DropPerformed()
    {
    }

    public void Finished() => End(true);

    public void Cancelled() => End(false);

    private void End(bool dropped)
    {
        if (_ended) return;

        _ended = true;
        done(dropped);
    }
}

/// <summary>Prevlačenje sadržaja koje je započeo program (wl_data_device.start_drag) ili desktop.</summary>
internal sealed class Drag(IDragSource source)
{
    public IDragSource Source { get; } = source;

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

    /// <summary>Pokazivač je nad delom desktopa koji prima fajlove (naš prozor Fajlovi): odredište je desktop, ne program.</summary>
    public bool OverDesktop { get; set; }
}

// Prevlačenje između programa (i unutar jednog, npr. kartice u pregledaču) i iz naših Fajlova u program. Dok traje,
// programi ne dobijaju miš: odredište dobija ponudu i enter/motion/leave/drop, a izvor target/action/
// dnd_drop_performed/dnd_finished ili cancelled.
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
        _drag = new Drag(new ClientDragSource(source));
        _dragHasFiles = FileType(source.Types) is not null;
        _dragActive = true;
    }

    /// <summary>Vrsta kojom programi prenose fajlove: spisak adresa (RFC 2483).</summary>
    public const string FileListType = "text/uri-list";

    /// <summary>
    /// Vrsta kojom Firefox prenosi vezu (adresa, pa naslov u sledećem redu, UTF-8). Vezu ka fajlu na ovom računaru
    /// (npr. iz spiska foldera u pregledaču) nudi samo tako, bez <c>text/uri-list</c>: provereno u VM 2026-12-25.
    /// </summary>
    public const string LinkType = "_NETSCAPE_URL";

    /// <summary>Vrsta iz koje desktop čita adrese fajlova, prva koju izvor nudi; null kad ne nudi nijednu.</summary>
    public static string? FileType(IReadOnlyList<string> offered) =>
        offered.Contains(FileListType) ? FileListType : offered.Contains(LinkType) ? LinkType : null;

    /// <summary>Najduži spisak adresa koji desktop prima od programa.</summary>
    private const int FileListLimit = 1_000_000;

    private volatile bool _dragHasFiles;

    /// <summary>Program upravo prevlači fajlove (čita ga i UI nit, da naš prozor Fajlovi ponudi da ih primi).</summary>
    public bool DragHasFiles => _dragActive && _dragHasFiles;

    // desktop fajlove kopira; premešta ih samo kad izvor kopiranje ne dozvoljava (stari izvori ne navode radnje: kopiranje)
    private static DndAction DesktopAction(DndAction offered) =>
        offered == DndAction.None || (offered & DndAction.Copy) != 0 ? DndAction.Copy
        : (offered & DndAction.Move) != 0 ? DndAction.Move
        : DndAction.None;

    /// <summary>
    /// Pokazivač sa fajlovima koje program prevlači došao je nad deo desktopa koji ih prima (naš prozor Fajlovi), ili ga
    /// je napustio. Izvor saznaje da ima odredište i koja je radnja, kao da ih je prihvatio drugi program.
    /// </summary>
    public void DragOverDesktop(bool over)
    {
        if (_drag is not { Dropped: false, Source: ClientDragSource source } drag || drag.OverDesktop == over) return;

        if (!over)
        {
            drag.OverDesktop = false;
            source.Target(null);
            source.Action(DndAction.None);
            return;
        }

        var action = DesktopAction(source.Actions);
        if (action == DndAction.None || FileType(source.Types) is not { } type) return;

        DragLeave(drag);   // prozor programa nad kojim je prevlačenje bilo dobija leave
        drag.OverDesktop = true;
        source.Target(type);
        source.Action(action);
    }

    /// <summary>
    /// Dugme je pušteno nad delom desktopa koji prima fajlove: desktop čita spisak adresa od izvora i javlja mu kraj.
    /// <paramref name="done"/> dobija spisak (null kad nije bilo šta da se primi ili ga izvor nije poslao na vreme) i
    /// da li izvor traži premeštanje umesto kopiranja; poziva se na niti kompozitora.
    /// </summary>
    public void DropOnDesktop(Action<byte[]?, bool> done)
    {
        if (_drag is not { Dropped: false, OverDesktop: true, Source: ClientDragSource source } drag
            || !Pipe.TryCreate(out var read, out var write))
        {
            DragDrop();   // nema odredišta: običan kraj prevlačenja (prekid)
            done(null, false);
            return;
        }

        var move = DesktopAction(source.Actions) == DndAction.Move;
        drag.Dropped = true;
        _dragActive = false;
        source.DropPerformed();
        source.Send(FileType(source.Types) ?? FileListType, write);   // server zatvara svoj kraj cevi posle slanja
        new Thread(() =>
        {
            var bytes = Pipe.ReadAll(read, FileListLimit, TimeSpan.FromSeconds(5));
            compositor.Post(() =>
            {
                // izvor je možda u međuvremenu nestao (tada je prevlačenje već zaključeno)
                if (_drag == drag)
                {
                    if (bytes is null) source.Cancelled();
                    else source.Finished();
                    _drag = null;
                }

                done(bytes, move);
            });
        }) { IsBackground = true, Name = "drag-read" }.Start();
    }

    /// <summary>Desktop počinje prevlačenje (red iz Fajlova): podaci po vrsti; <paramref name="done"/> javlja da li je spušteno.</summary>
    public void StartDesktopDrag(IReadOnlyDictionary<string, byte[]> data, Action<bool> done)
    {
        if (_drag is not null || data.Count == 0)
        {
            done(false);
            return;
        }

        LeavePointer();
        _drag = new Drag(new DesktopDragSource(data, done));
        _dragActive = true;
    }

    /// <summary>Kraj prevlačenja koje vodi desktop: spuštanje na prozor nad kojim je, ili prekid.</summary>
    public void EndDesktopDrag(bool drop)
    {
        if (_drag is not { Dropped: false, Source: DesktopDragSource } drag) return;

        if (drop) DragDrop();
        else
        {
            DragLeave(drag);
            drag.Source.Cancelled();
            _drag = null;
            _dragActive = false;
        }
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

        if (drag.OverDesktop) DragOverDesktop(false);   // sa našeg prozora na prozor programa: desktop više nije odredište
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
        drag.Source.Target(null);
        drag.Source.Action(DndAction.None);
    }

    // dugme je pušteno: spuštanje nad odredištem koje je prihvatilo, inače prekid
    private void DragDrop()
    {
        if (_drag is not { Dropped: false } drag) return;

        var wanted = drag.Target is not null && drag.Accepted && (drag.Action != DndAction.None || drag.Devices.All(d => d.Version < 3));
        if (wanted)
        {
            drag.Dropped = true;
            foreach (var device in drag.Devices.Where(d => !d.IsDisposed)) device.Drop();
            drag.Source.DropPerformed();
            // izvor ostaje dok odredište ne javi "finish" (ili dok jedan od njih ne nestane)
        }
        else
        {
            DragLeave(drag);
            drag.Source.Cancelled();
            _drag = null;
        }

        _dragActive = false;
    }

    internal void DragAccept(Drag drag, string? type)
    {
        if (drag != _drag) return;

        drag.Accepted = type is not null;
        drag.Source.Target(type);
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
        drag.Source.Action(chosen);
    }

    internal void DragReceive(Drag drag, string type, int fd)
    {
        if (drag == _drag) drag.Source.Send(type, fd);
        else Pipe.Close(fd);
    }

    internal void DragFinish(Drag drag)
    {
        if (drag != _drag || !drag.Dropped) return;

        drag.Source.Finished();
        _drag = null;
    }

    /// <summary>Izvor prevlačenja je nestao (program ga je uništio).</summary>
    public void DragSourceGone(DataSource source)
    {
        if (_drag is not { Source: ClientDragSource client } drag || client.Source != source) return;

        if (!drag.Dropped)
            foreach (var device in drag.Devices.Where(d => !d.IsDisposed)) device.Leave();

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
                drag.Source.Cancelled();
                _drag = null;
            }
        }
    }
}
