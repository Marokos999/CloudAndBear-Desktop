using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Kamere preko V4L2 (<c>/dev/video*</c>): čitanje slika iz memorije drajvera (mmap), formati YUYV i MJPEG, podešavanja
/// slike (kontrole drajvera). Nalog mora da bude u grupi <c>video</c> (ili da sedi za računarom, logind mu daje pristup).
/// Strukture jezgra se pišu kao nizovi bajtova, sa razmacima kao na 64-bitnom Linuxu.
/// </summary>
public sealed class LinuxCameraService(string sysfs = "/sys/class/video4linux", string dev = "/dev") : ICameraService
{
    internal const uint Yuyv = 0x56595559, Mjpeg = 0x47504A4D;
    private const uint Capture = 1, CapVideoCapture = 0x1, CapStreaming = 0x04000000, CapDeviceCaps = 0x80000000;

    public IReadOnlyList<CameraInfo> List()
    {
        var found = new List<CameraInfo>();
        try
        {
            if (!Directory.Exists(sysfs)) return found;

            // jedna kamera pravi i čvorove bez slike (podaci o slici): ostaju oni koji umeju da snimaju
            foreach (var entry in Directory.GetDirectories(sysfs, "video*").OrderBy(Number))
            {
                var device = Path.Combine(dev, Path.GetFileName(entry));
                var fd = open(device, OpenFlags, 0);
                if (fd < 0) continue;

                try
                {
                    var capability = new byte[104];
                    if (ioctl(fd, 0x80685600, capability) != 0) continue;

                    var caps = BinaryPrimitives.ReadUInt32LittleEndian(capability.AsSpan(84));
                    if ((caps & CapDeviceCaps) != 0) caps = BinaryPrimitives.ReadUInt32LittleEndian(capability.AsSpan(88));
                    if ((caps & CapVideoCapture) == 0 || (caps & CapStreaming) == 0) continue;

                    var name = Text(capability.AsSpan(16, 32));
                    found.Add(new CameraInfo(device, name.Length > 0 ? name : Path.GetFileName(entry)));
                }
                finally
                {
                    close(fd);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException)
        {
        }

        return found;
    }

    private static int Number(string path) => int.TryParse(Path.GetFileName(path).AsSpan(5), out var n) ? n : int.MaxValue;

    public IReadOnlyList<CameraSize> Sizes(string device)
    {
        var fd = open(device, OpenFlags, 0);
        if (fd < 0) return [];

        try
        {
            return Formats(fd).SelectMany(f => f.Sizes).Distinct().OrderByDescending(s => s.Width * s.Height).ToList();
        }
        finally
        {
            close(fd);
        }
    }

    public ICameraSession? Open(string device, CameraSize? size, out string problem)
    {
        problem = "";
        var fd = open(device, OpenFlags, 0);
        if (fd < 0)
        {
            problem = Marshal.GetLastPInvokeError() switch
            {
                13 => "nema dozvole za kameru (nalog nije u grupi video)",
                16 => "kameru koristi drugi program",
                2 or 19 => "kamera nije priključena",
                var code => $"kamera se ne otvara (greška {code})",
            };
            return null;
        }

        try
        {
            var formats = Formats(fd);
            // YUYV se pretvara brže i bez gubitka; MJPEG kad YUYV nema traženu veličinu (veće slike preko USB 2)
            var wanted = size ?? formats.SelectMany(f => f.Sizes).OrderByDescending(s => s.Width * s.Height).FirstOrDefault(s => s.Width <= 1280);
            var format = formats.Where(f => f.Sizes.Contains(wanted)).OrderBy(f => f.Fourcc == Yuyv ? 0 : 1).FirstOrDefault();
            if (format.Fourcc == 0) format = formats.FirstOrDefault();
            if (format.Fourcc == 0)
            {
                problem = "kamera ne daje sliku u formatu koji umemo da čitamo (YUYV, MJPEG)";
                close(fd);
                return null;
            }

            if (wanted.Width == 0) wanted = format.Sizes.FirstOrDefault(new CameraSize(640, 480));
            var session = Session.Start(fd, format.Fourcc, wanted, out problem);
            if (session is null) close(fd);
            return session;
        }
        catch
        {
            close(fd);
            throw;
        }
    }

    private static List<(uint Fourcc, List<CameraSize> Sizes)> Formats(int fd)
    {
        var formats = new List<(uint, List<CameraSize>)>();
        for (uint index = 0; index < 32; index++)
        {
            var description = new byte[64];
            BinaryPrimitives.WriteUInt32LittleEndian(description, index);
            BinaryPrimitives.WriteUInt32LittleEndian(description.AsSpan(4), Capture);
            if (ioctl(fd, 0xC0405602, description) != 0) break;

            var fourcc = BinaryPrimitives.ReadUInt32LittleEndian(description.AsSpan(44));
            if (fourcc is not (Yuyv or Mjpeg)) continue;

            var sizes = new List<CameraSize>();
            for (uint i = 0; i < 64; i++)
            {
                var entry = new byte[44];
                BinaryPrimitives.WriteUInt32LittleEndian(entry, i);
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), fourcc);
                if (ioctl(fd, 0xC02C564A, entry) != 0) break;

                var kind = BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(8));
                if (kind == 1)   // nabrojane veličine
                    sizes.Add(new CameraSize(BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(12)), BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(16))));
                else
                {
                    // opseg veličina: nude se uobičajene koje staju u njega
                    var (minW, maxW) = (BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(12)), BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(16)));
                    var (minH, maxH) = (BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(24)), BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(28)));
                    sizes.AddRange(new CameraSize[] { new(1920, 1080), new(1280, 720), new(640, 480), new(320, 240) }
                        .Where(s => s.Width >= minW && s.Width <= maxW && s.Height >= minH && s.Height <= maxH));
                    break;
                }
            }

            if (sizes.Count > 0) formats.Add((fourcc, sizes));
        }

        return formats;
    }

    internal static string Text(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? bytes : bytes[..end]).Trim();
    }

    /// <summary>Imena uobičajenih podešavanja na srpskom; ostala ostaju kako ih zove drajver.</summary>
    public static string ControlName(uint id, string driverName) => id switch
    {
        0x00980900 => "Svetlina",
        0x00980901 => "Kontrast",
        0x00980902 => "Zasićenje",
        0x00980903 => "Nijansa",
        0x0098090C => "Automatski balans bele",
        0x00980910 => "Gama",
        0x00980911 => "Ekspozicija",
        0x00980912 => "Automatsko pojačanje",
        0x00980913 => "Pojačanje",
        0x00980914 => "Okreni vodoravno",
        0x00980915 => "Okreni uspravno",
        0x0098091B => "Oštrina",
        0x0098091C => "Kompenzacija pozadinskog svetla",
        0x009A0901 => "Automatska ekspozicija",
        _ => driverName,
    };

    /// <summary>YUYV (dva piksela u četiri bajta: Y0 U Y1 V) u B, G, R, A.</summary>
    public static void YuyvToBgra(ReadOnlySpan<byte> source, int width, int height, int stride, byte[] target)
    {
        static byte Clamp(int value) => (byte)(value < 0 ? 0 : value > 255 ? 255 : value);
        for (var y = 0; y < height; y++)
        {
            if (y * stride >= source.Length) break;   // nepotpuna slika

            var row = source.Slice(y * stride, Math.Min(width * 2, source.Length - y * stride));
            var at = y * width * 4;
            for (var x = 0; x + 3 < row.Length; x += 4, at += 8)
            {
                var u = row[x + 1] - 128;
                var v = row[x + 3] - 128;
                var (red, green, blue) = (359 * v >> 8, (88 * u + 183 * v) >> 8, 454 * u >> 8);
                for (var i = 0; i < 2; i++)
                {
                    var luma = row[x + i * 2];
                    var pixel = at + i * 4;
                    target[pixel] = Clamp(luma + blue);
                    target[pixel + 1] = Clamp(luma - green);
                    target[pixel + 2] = Clamp(luma + red);
                    target[pixel + 3] = 255;
                }
            }
        }
    }

    private sealed class Session : ICameraSession
    {
        private const int BufferCount = 4;

        private readonly int _fd;
        private readonly uint _fourcc;
        private readonly int _stride;
        private readonly (IntPtr Address, int Length)[] _buffers;
        private readonly Thread _thread;
        private volatile bool _stopping;
        private int _disposed;

        private Session(int fd, uint fourcc, CameraSize size, int stride, (IntPtr, int)[] buffers)
        {
            (_fd, _fourcc, Size, _stride, _buffers) = (fd, fourcc, size, stride, buffers);
            _thread = new Thread(Read) { IsBackground = true, Name = "kamera" };
        }

        public CameraSize Size { get; }

        public event Action<CameraFrame>? Frame;

        public event Action<string>? Stopped;

        public static Session? Start(int fd, uint fourcc, CameraSize size, out string problem)
        {
            problem = "";
            var format = new byte[208];
            BinaryPrimitives.WriteUInt32LittleEndian(format, Capture);
            BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(8), size.Width);
            BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(12), size.Height);
            BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(16), fourcc);
            BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(20), 1);   // bez preplitanja
            if (ioctl(fd, 0xC0D05605, format) != 0)
            {
                problem = Marshal.GetLastPInvokeError() == 16 ? "kameru koristi drugi program" : $"kamera ne prihvata veličinu {size} (greška {Marshal.GetLastPInvokeError()})";
                return null;
            }

            // drajver sme da izabere drugu veličinu i format: važi ono što je vratio
            var actual = new CameraSize(BinaryPrimitives.ReadInt32LittleEndian(format.AsSpan(8)), BinaryPrimitives.ReadInt32LittleEndian(format.AsSpan(12)));
            var given = BinaryPrimitives.ReadUInt32LittleEndian(format.AsSpan(16));
            var stride = BinaryPrimitives.ReadInt32LittleEndian(format.AsSpan(24));
            if (given is not (Yuyv or Mjpeg) || actual.Width <= 0 || actual.Height <= 0)
            {
                problem = "kamera je izabrala format koji ne umemo da čitamo";
                return null;
            }

            var request = new byte[20];
            BinaryPrimitives.WriteUInt32LittleEndian(request, BufferCount);
            BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(4), Capture);
            BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(8), 1);   // mmap
            if (ioctl(fd, 0xC0145608, request) != 0)
            {
                problem = Marshal.GetLastPInvokeError() == 16 ? "kameru koristi drugi program" : $"kamera ne daje memoriju za slike (greška {Marshal.GetLastPInvokeError()})";
                return null;
            }

            var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(request);
            var buffers = new List<(IntPtr, int)>();
            for (var i = 0; i < count; i++)
            {
                var buffer = NewBuffer(i);
                if (ioctl(fd, 0xC0585609, buffer) != 0) break;

                var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(72));
                var address = mmap(IntPtr.Zero, (nuint)length, 3, 1, fd, BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(64)));
                if (address == new IntPtr(-1)) break;

                buffers.Add((address, length));
                if (ioctl(fd, 0xC058560F, buffer) != 0) break;
            }

            var kind = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(kind, Capture);
            if (buffers.Count < 2 || ioctl(fd, 0x40045612, kind) != 0)
            {
                problem = Marshal.GetLastPInvokeError() == 16 ? "kameru koristi drugi program" : $"kamera ne počinje da šalje slike (greška {Marshal.GetLastPInvokeError()})";
                foreach (var (address, length) in buffers) munmap(address, (nuint)length);
                return null;
            }

            var session = new Session(fd, given, actual, stride > 0 ? stride : actual.Width * 2, buffers.ToArray());
            session._thread.Start();
            return session;
        }

        private static byte[] NewBuffer(int index)
        {
            var buffer = new byte[88];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)index);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), Capture);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(60), 1);   // mmap
            return buffer;
        }

        private void Read()
        {
            var failures = 0;
            while (!_stopping)
            {
                var waiting = new PollFd { Fd = _fd, Events = 1 };
                var ready = poll(ref waiting, 1, 500);
                if (_stopping) return;
                if (ready == 0) continue;

                if (ready < 0 || (waiting.Revents & 0x18) != 0)   // greška ili prekinuta veza: kamera je izvučena
                {
                    Stopped?.Invoke("kamera je isključena");
                    return;
                }

                var buffer = NewBuffer(0);
                if (ioctl(_fd, 0xC0585611, buffer) != 0)
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == 11) continue;   // još nema slike
                    if (error == 19 || ++failures > 20)
                    {
                        Stopped?.Invoke(error == 19 ? "kamera je isključena" : $"kamera ne šalje slike (greška {error})");
                        return;
                    }

                    continue;
                }

                failures = 0;
                var index = (int)BinaryPrimitives.ReadUInt32LittleEndian(buffer);
                var used = (int)BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(8));
                try
                {
                    if (index < _buffers.Length && used > 0 && Convert(_buffers[index].Address, Math.Min(used, _buffers[index].Length)) is { } frame)
                        Frame?.Invoke(frame);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // pokvarena slika (MJPEG preko lošeg kabla) se preskače
                }

                if (!_stopping) ioctl(_fd, 0xC058560F, buffer);
            }
        }

        private byte[] _copy = [];

        private CameraFrame? Convert(IntPtr address, int length)
        {
            // slika se prvo kopira iz memorije drajvera: bafer se odmah vraća kameri
            if (_copy.Length < length) _copy = new byte[length];
            Marshal.Copy(address, _copy, 0, length);
            var source = new ReadOnlySpan<byte>(_copy, 0, length);
            var pixels = new byte[Size.Width * Size.Height * 4];
            if (_fourcc == Yuyv)
            {
                YuyvToBgra(source, Size.Width, Size.Height, _stride, pixels);
                return new CameraFrame(Size.Width, Size.Height, pixels);
            }

            using var decoded = SKBitmap.Decode(source);
            if (decoded is null) return null;

            using var bgra = decoded.ColorType == SKColorType.Bgra8888 ? null : decoded.Copy(SKColorType.Bgra8888);
            var picture = bgra ?? decoded;
            if (picture.Width != Size.Width || picture.Height != Size.Height) return null;

            for (var y = 0; y < Size.Height; y++)
                Marshal.Copy(picture.GetPixels() + y * picture.RowBytes, pixels, y * Size.Width * 4, Size.Width * 4);
            return new CameraFrame(Size.Width, Size.Height, pixels);
        }

        public IReadOnlyList<CameraControl> Controls()
        {
            var controls = new List<CameraControl>();
            if (Volatile.Read(ref _disposed) != 0) return controls;

            var id = 0u;
            for (var i = 0; i < 64; i++)
            {
                var query = new byte[68];
                BinaryPrimitives.WriteUInt32LittleEndian(query, id | 0x80000000);   // sledeće podešavanje posle ovog
                if (ioctl(_fd, 0xC0445624, query) != 0) break;

                id = BinaryPrimitives.ReadUInt32LittleEndian(query);
                var type = BinaryPrimitives.ReadUInt32LittleEndian(query.AsSpan(4));
                var flags = BinaryPrimitives.ReadUInt32LittleEndian(query.AsSpan(56));
                if (type is not (1 or 2) || (flags & 0x1) != 0) continue;   // samo brojevi i prekidači koji su uključeni u drajveru

                var value = new byte[8];
                BinaryPrimitives.WriteUInt32LittleEndian(value, id);
                if (ioctl(_fd, 0xC008561B, value) != 0) continue;

                int At(int offset) => BinaryPrimitives.ReadInt32LittleEndian(query.AsSpan(offset));
                controls.Add(new CameraControl(id, ControlName(id, Text(query.AsSpan(8, 32))), At(40), At(44), Math.Max(1, At(48)), At(52),
                    BinaryPrimitives.ReadInt32LittleEndian(value.AsSpan(4)), type == 2));
            }

            return controls;
        }

        public bool Set(uint id, int value)
        {
            if (Volatile.Read(ref _disposed) != 0) return false;

            var control = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(control, id);
            BinaryPrimitives.WriteInt32LittleEndian(control.AsSpan(4), value);
            return ioctl(_fd, 0xC008561C, control) == 0;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

            _stopping = true;
            if (Thread.CurrentThread != _thread) _thread.Join(TimeSpan.FromSeconds(2));
            var kind = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(kind, Capture);
            ioctl(_fd, 0x40045613, kind);
            foreach (var (address, length) in _buffers) munmap(address, (nuint)length);
            close(_fd);
        }
    }

    private const int OpenFlags = 0x2 | 0x800 | 0x80000;   // O_RDWR | O_NONBLOCK | O_CLOEXEC

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Fd;
        public short Events;
        public short Revents;
    }

    [DllImport("libc", SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, int mode);
    [DllImport("libc")] private static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, nuint request, byte[] argument);
    [DllImport("libc", SetLastError = true)] private static extern int poll(ref PollFd fds, nuint count, int milliseconds);
    [DllImport("libc", SetLastError = true)] private static extern IntPtr mmap(IntPtr address, nuint length, int protection, int flags, int fd, long offset);
    [DllImport("libc")] private static extern int munmap(IntPtr address, nuint length);
}
