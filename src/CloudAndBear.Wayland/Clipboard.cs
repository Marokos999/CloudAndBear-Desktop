using System.Runtime.InteropServices;
using System.Text;
using NWayland.Protocols.Wayland;

namespace CloudAndBear.Wayland;

/// <summary>Ono što je program ponudio za lepljenje (wl_data_source).</summary>
internal sealed class DataSource(ClientState client)
{
    public ClientState Client { get; } = client;

    public WlDataSource.Server Resource { get; set; } = null!;

    public List<string> Types { get; } = [];

    /// <summary>Šta izvor dozvoljava pri prevlačenju (kopiranje, premeštanje, pitanje).</summary>
    public WlDataDeviceManager.DndActionEnum Actions { get; set; }
}

/// <summary>
/// Međuspremnik: izbor je tekst ili slika desktopa, ili ponuda programa. Program sa tastaturom dobija ponudu; tekst koji program
/// kopira odmah se prenosi i desktopu.
/// </summary>
internal sealed class Clipboard(Compositor compositor)
{
    /// <summary>Najveći tekst koji se prenosi desktopu.</summary>
    private const int Limit = 10_000_000;

    private static readonly string[] TextTypes = ["text/plain;charset=utf-8", "UTF8_STRING", "text/plain", "STRING", "TEXT"];

    private DataSource? _source;
    private byte[]? _data;
    private string[] _dataTypes = [];
    private int _generation;

    public void SetClientSelection(ClientState client, DataSource? source)
    {
        // samo program sa tastaturom sme da menja međuspremnik
        if (compositor.Seat.KeyboardClient != client) return;

        if (_source is { } old && old != source) old.Resource.Cancelled();
        _source = source;
        _data = null;
        _generation++;
        Announce();
        if (source is not null) CopyToDesktop(source, _generation);
    }

    public void SetDesktopText(string text) => SetDesktopData(TextTypes, Encoding.UTF8.GetBytes(text));

    /// <summary>Slika iz desktopa (snimak ekrana): programi je dobijaju kao <c>image/png</c>.</summary>
    public void SetDesktopImage(byte[] png) => SetDesktopData(["image/png"], png);

    private void SetDesktopData(string[] types, byte[] data)
    {
        _source?.Resource.Cancelled();
        _source = null;
        _data = data;
        _dataTypes = types;
        _generation++;
        Announce();
    }

    public void Destroyed(DataSource source)
    {
        compositor.Seat.DragSourceGone(source);
        if (_source != source) return;

        _source = null;
        _generation++;
        Announce();
    }

    public void Gone(ClientState client)
    {
        compositor.Seat.DragClientGone(client);
        if (_source?.Client != client) return;

        _source = null;
        _generation++;
    }

    private void Announce()
    {
        if (compositor.Seat.KeyboardClient is not { } client) return;

        foreach (var device in client.DataDevices) Offer(device);
    }

    /// <summary>Šalje programu trenutni izbor (pre nego što dobije tastaturu i kad se izbor promeni).</summary>
    public void Offer(WlDataDevice.Server device)
    {
        var types = _source?.Types ?? (_data is null ? null : _dataTypes.ToList());
        if (types is null)
        {
            device.Selection(null);
            return;
        }

        var offer = device.DataOffer(new Listeners.DataOfferListener(this, _generation));
        foreach (var type in types) offer.Offer(type);
        device.Selection(offer);
    }

    /// <summary>Program traži sadržaj: piše ga izvor (ili desktop) u dobijeni deskriptor.</summary>
    public void Receive(int generation, string type, int fd)
    {
        if (generation == _generation && _source is { } source)
        {
            source.Resource.Send(type, fd);   // server zatvara deskriptor posle slanja
            return;
        }

        if (generation == _generation && _data is { } bytes && _dataTypes.Contains(type))
        {
            new Thread(() => Pipe.WriteAll(fd, bytes)) { IsBackground = true, Name = "clipboard-write" }.Start();
            return;
        }

        Pipe.Close(fd);
    }

    /// <summary>Najveća slika koja se prenosi desktopu.</summary>
    private const int ImageLimit = 32_000_000;

    private void CopyToDesktop(DataSource source, int generation)
    {
        var type = TextTypes.FirstOrDefault(source.Types.Contains);
        // bez teksta: slika (PNG) ide u istoriju međuspremnika desktopa
        if (type is null && source.Types.Contains("image/png"))
        {
            if (!Pipe.TryCreate(out var imageRead, out var imageWrite)) return;

            source.Resource.Send("image/png", imageWrite);
            new Thread(() =>
            {
                if (Pipe.ReadAll(imageRead, ImageLimit, TimeSpan.FromSeconds(5)) is { Length: > 8 } png)
                    compositor.Post(() =>
                    {
                        if (generation == _generation) compositor.CopyImage(png);
                    });
            }) { IsBackground = true, Name = "clipboard-image" }.Start();
            return;
        }

        if (type is null || !Pipe.TryCreate(out var read, out var write)) return;

        source.Resource.Send(type, write);   // server zatvara deskriptor posle slanja
        new Thread(() =>
        {
            if (Pipe.ReadAll(read, Limit, TimeSpan.FromSeconds(5)) is { } bytes)
                compositor.Post(() =>
                {
                    if (generation == _generation) compositor.Copy(Encoding.UTF8.GetString(bytes));
                });
        }) { IsBackground = true, Name = "clipboard-read" }.Start();
    }
}

/// <summary>Cevi za prenos međuspremnika (deskriptori koje program i desktop dele).</summary>
internal static class Pipe
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Fd;
        public short Events;
        public short Returned;
    }

    private const int CloseOnExec = 0x80000;
    private const short PollIn = 1;

    [DllImport("libc", SetLastError = true)] private static extern int pipe2([Out] int[] fds, int flags);
    [DllImport("libc", SetLastError = true)] private static extern int poll(ref PollFd fds, nuint count, int milliseconds);
    [DllImport("libc", SetLastError = true)] private static extern nint read(int fd, [Out] byte[] buffer, nint count);
    [DllImport("libc", SetLastError = true)] private static extern nint write(int fd, ref byte buffer, nint count);
    [DllImport("libc")] private static extern int close(int fd);

    public static bool TryCreate(out int readEnd, out int writeEnd)
    {
        var fds = new int[2];
        var ok = pipe2(fds, CloseOnExec) == 0;
        (readEnd, writeEnd) = ok ? (fds[0], fds[1]) : (-1, -1);
        return ok;
    }

    public static void Close(int fd) => close(fd);

    /// <summary>Čita do kraja i zatvara; null kad program ne završi na vreme ili pošalje previše.</summary>
    public static byte[]? ReadAll(int fd, int limit, TimeSpan patience)
    {
        try
        {
            var data = new MemoryStream();
            var chunk = new byte[65536];
            var until = DateTime.UtcNow + patience;
            while (true)
            {
                var left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                var waiting = new PollFd { Fd = fd, Events = PollIn };
                if (left <= 0 || poll(ref waiting, 1, left) <= 0) return null;

                var n = (int)read(fd, chunk, chunk.Length);
                if (n == 0) return data.ToArray();
                if (n < 0 || data.Length + n > limit) return null;
                data.Write(chunk, 0, n);
            }
        }
        finally
        {
            close(fd);
        }
    }

    /// <summary>Piše sve i zatvara; prekinuta cev (program odustao) se zanemaruje.</summary>
    public static void WriteAll(int fd, byte[] bytes)
    {
        for (var done = 0; done < bytes.Length;)
        {
            var n = (int)write(fd, ref bytes[done], bytes.Length - done);
            if (n <= 0) break;
            done += n;
        }

        close(fd);
    }
}
