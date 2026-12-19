using System.Runtime.InteropServices;
using Avalonia;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Spoljni monitor na sopstvenoj grafičkoj kartici: dva bafera koja puni procesor ("dumb buffer") i naizmenično se
/// prikazuju. Radi sa svakim upravljačkim programom, i kad je to druga kartica (HDMI na NVIDIA grafici). Prvi koji
/// otvori karticu postaje njen master; zatvaranjem se kartica pušta, da grafika može da spava. Sve se zove iz jedne niti.
/// </summary>
internal sealed class ExternalScreen : IDisposable
{
    private const int FlipTimeoutMs = 1000;

    private sealed record Buffer(uint Handle, uint Framebuffer, IntPtr Map, nuint Length, int Pitch);

    private readonly int _card;
    private readonly bool _shared;   // kartica je i ekran računara: njen fajl drži Avalonia, mi ga ne zatvaramo i ne čitamo njene događaje
    private readonly List<Buffer> _buffers = [];
    private uint _crtc;
    private int _front;
    private bool _flipping;

    public PixelSize Size { get; private set; }

    /// <summary>Način rada (rezolucija i osvežavanje) u kom monitor radi.</summary>
    public DisplayMode Mode { get; private set; }

    private ExternalScreen(int card, bool shared) => (_card, _shared) = (card, shared);

    /// <summary>
    /// Otvara priključak i uključuje ga u rezoluciji koju daje <see cref="FrameCopy.ChooseMode"/>; kad slika nije zadata
    /// (proširena radna površina), u načinu koji je korisnik izabrao (<paramref name="wanted"/>), inače preporučenom.
    /// </summary>
    /// <param name="sharedCard">
    /// Otvoren fajl kartice kad je monitor na istoj kartici kao ekran računara (samo taj fajl sme da menja njene ekrane);
    /// negativno kad je monitor na drugoj kartici, koja se tada otvara ovde.
    /// </param>
    public static ExternalScreen Open(string device, string connector, PixelSize? picture, string? wanted = null, int sharedCard = -1)
    {
        var card = sharedCard >= 0 ? sharedCard : Kms.open(device, Kms.ReadWrite | Kms.CloseOnExec);
        if (card < 0) throw Failed($"otvaranje {device}", -Marshal.GetLastPInvokeError());

        var screen = new ExternalScreen(card, sharedCard >= 0);
        try
        {
            screen.TurnOn(connector, picture, wanted);
            return screen;
        }
        catch
        {
            screen.Dispose();
            throw;
        }
    }

    /// <summary>Prikazuje sliku (kako je daje <c>glReadPixels</c>); čeka da prethodna bude prikazana.</summary>
    public void Show(byte[] frame, PixelSize frameSize)
    {
        WaitForFlip();
        var next = _buffers[1 - _front];
        FrameCopy.Place(frame, frameSize, next.Map, Size, next.Pitch);

        // na zajedničkoj kartici potvrde prikaza čita Avalonia (za ekran računara), pa se naša ne traži: kad prethodna
        // slika još nije prikazana, kartica odbije novu (EBUSY) i pokušava se ponovo
        var result = Kms.drmModePageFlip(_card, _crtc, next.Framebuffer, _shared ? 0 : Kms.PageFlipEvent, IntPtr.Zero);
        for (var waited = 0; _shared && result == -Kms.Busy && waited < FlipTimeoutMs; waited += 2)
        {
            Thread.Sleep(2);
            result = Kms.drmModePageFlip(_card, _crtc, next.Framebuffer, 0, IntPtr.Zero);
        }

        if (result != 0) throw Failed("prikaz slike", result);

        _front = 1 - _front;
        _flipping = !_shared;
    }

    private void TurnOn(string connectorName, PixelSize? picture, string? wanted)
    {
        var resourcesPointer = Kms.drmModeGetResources(_card);
        if (resourcesPointer == IntPtr.Zero) throw Failed("čitanje priključaka", -Marshal.GetLastPInvokeError());

        var connectorPointer = IntPtr.Zero;
        try
        {
            var resources = Marshal.PtrToStructure<Kms.Resources>(resourcesPointer);
            Kms.Connector connector = default;
            for (var i = 0; i < resources.CountConnectors && connectorPointer == IntPtr.Zero; i++)
            {
                var candidate = Kms.drmModeGetConnector(_card, (uint)Marshal.ReadInt32(resources.Connectors, i * 4));
                if (candidate == IntPtr.Zero) continue;

                connector = Marshal.PtrToStructure<Kms.Connector>(candidate);
                var name = $"{Marshal.PtrToStringUTF8(Kms.drmModeGetConnectorTypeName(connector.Type))}-{connector.TypeId}";
                if (name == connectorName && connector.Connection == Kms.Connected && connector.CountModes > 0) connectorPointer = candidate;
                else Kms.drmModeFreeConnector(candidate);
            }

            if (connectorPointer == IntPtr.Zero) throw new IOException($"priključak {connectorName} nema monitor ili rezoluciju");

            var step = Marshal.SizeOf<Kms.Mode>();
            var all = Enumerable.Range(0, connector.CountModes)
                .Select(i => Marshal.PtrToStructure<Kms.Mode>(connector.Modes + i * step))
                .ToList();
            var modes = all
                .Select(m => (Size: new PixelSize(m.Width, m.Height), Preferred: (m.Type & Kms.PreferredMode) != 0))
                .ToList();
            var chosen = picture is null && wanted is not null
                ? DisplayModes.Choose(all.Select(DisplayModes.Of).ToList(), wanted)
                : FrameCopy.ChooseMode(modes, picture);
            Size = modes[chosen].Size;
            Mode = DisplayModes.Of(all[chosen]);
            _crtc = FindCrtc(resources, connector, BusyCrtcs(resources, connector.Id));

            _buffers.Add(CreateBuffer());
            _buffers.Add(CreateBuffer());

            var result = Kms.drmModeSetCrtc(_card, _crtc, _buffers[0].Framebuffer, 0, 0, [connector.Id], 1, connector.Modes + chosen * step);
            if (result != 0) throw Failed("uključivanje ekrana", result);
        }
        finally
        {
            if (connectorPointer != IntPtr.Zero) Kms.drmModeFreeConnector(connectorPointer);
            Kms.drmModeFreeResources(resourcesPointer);
        }
    }

    // kontroleri slike koje koriste drugi priključci (na zajedničkoj kartici: ekran računara)
    private HashSet<uint> BusyCrtcs(Kms.Resources resources, uint ownConnector)
    {
        var busy = new HashSet<uint>();
        for (var i = 0; i < resources.CountConnectors; i++)
        {
            var pointer = Kms.drmModeGetConnectorCurrent(_card, (uint)Marshal.ReadInt32(resources.Connectors, i * 4));
            if (pointer == IntPtr.Zero) continue;

            var other = Marshal.PtrToStructure<Kms.Connector>(pointer);
            Kms.drmModeFreeConnector(pointer);
            if (other.Id == ownConnector || other.EncoderId == 0) continue;

            var encoderPointer = Kms.drmModeGetEncoder(_card, other.EncoderId);
            if (encoderPointer == IntPtr.Zero) continue;

            var crtc = Marshal.PtrToStructure<Kms.Encoder>(encoderPointer).CrtcId;
            Kms.drmModeFreeEncoder(encoderPointer);
            if (crtc != 0) busy.Add(crtc);
        }

        return busy;
    }

    // kontroler slike koji priključak već koristi, inače prvi slobodan koji njegov koder dozvoljava
    private uint FindCrtc(Kms.Resources resources, Kms.Connector connector, HashSet<uint> busy)
    {
        for (var i = 0; i < connector.CountEncoders; i++)
        {
            var pointer = Kms.drmModeGetEncoder(_card, (uint)Marshal.ReadInt32(connector.Encoders, i * 4));
            if (pointer == IntPtr.Zero) continue;

            var encoder = Marshal.PtrToStructure<Kms.Encoder>(pointer);
            Kms.drmModeFreeEncoder(pointer);
            if (encoder.CrtcId != 0 && !busy.Contains(encoder.CrtcId)) return encoder.CrtcId;

            for (var c = 0; c < resources.CountCrtcs; c++)
            {
                var crtc = (uint)Marshal.ReadInt32(resources.Crtcs, c * 4);
                if ((encoder.PossibleCrtcs & (1u << c)) != 0 && !busy.Contains(crtc)) return crtc;
            }
        }

        throw new IOException("nema slobodnog kontrolera slike (CRTC)");
    }

    private Buffer CreateBuffer()
    {
        var result = Kms.drmModeCreateDumbBuffer(_card, (uint)Size.Width, (uint)Size.Height, 32, 0, out var handle, out var pitch, out var length);
        if (result != 0) throw Failed("pravljenje bafera", result);

        uint framebuffer = 0;
        try
        {
            result = Kms.drmModeAddFB(_card, (uint)Size.Width, (uint)Size.Height, 24, 32, pitch, handle, out framebuffer);
            if (result != 0) throw Failed("prijava bafera", result);

            result = Kms.drmModeMapDumbBuffer(_card, handle, out var offset);
            if (result != 0) throw Failed("priprema bafera", result);

            var map = Kms.mmap(IntPtr.Zero, (nuint)length, Kms.ProtectReadWrite, Kms.MapShared, _card, (long)offset);
            if (map == -1) throw Failed("preslikavanje bafera", -Marshal.GetLastPInvokeError());

            return new Buffer(handle, framebuffer, map, (nuint)length, (int)pitch);
        }
        catch
        {
            if (framebuffer != 0) Kms.drmModeRmFB(_card, framebuffer);
            Kms.drmModeDestroyDumbBuffer(_card, handle);
            throw;
        }
    }

    private void WaitForFlip()
    {
        if (!_flipping) return;

        var wait = new Kms.PollFd { Fd = _card, Events = 1 };   // POLLIN
        var ready = Kms.poll(ref wait, 1, FlipTimeoutMs);
        if (ready <= 0) throw new IOException(ready == 0 ? "ekran ne potvrđuje prikaz slike" : $"čekanje na ekran (errno {Marshal.GetLastPInvokeError()})");

        // na ovoj kartici stižu samo potvrde naših slika: dovoljno ih je pročitati
        var events = new byte[256];
        if (Kms.read(_card, events, (nuint)events.Length) <= 0) throw Failed("potvrda prikaza", -Marshal.GetLastPInvokeError());
        _flipping = false;
    }

    private static IOException Failed(string what, int result) => new($"{what} nije uspelo (errno {Math.Abs(result)})");

    public void Dispose()
    {
        // na zajedničkoj kartici se fajl ne zatvara, pa se ekran gasi izričito (inače bi ostala poslednja slika)
        if (_shared && _crtc != 0) Kms.drmModeSetCrtc(_card, _crtc, 0, 0, 0, null, 0, IntPtr.Zero);

        foreach (var buffer in _buffers)
        {
            Kms.munmap(buffer.Map, buffer.Length);
            Kms.drmModeRmFB(_card, buffer.Framebuffer);
            Kms.drmModeDestroyDumbBuffer(_card, buffer.Handle);
        }

        _buffers.Clear();
        if (!_shared) Kms.close(_card);
    }
}
