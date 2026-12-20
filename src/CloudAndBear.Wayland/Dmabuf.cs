using System.Buffers.Binary;
using System.Runtime.InteropServices;
using CloudAndBear.Ui.Services;
using NWayland;
using NWayland.Protocols.LinuxDmabufV1;
using NWayland.Protocols.Wayland;

namespace CloudAndBear.Wayland;

/// <summary>
/// Formati slika koje programi smeju da pošalju sa grafičke kartice i tabela kojom im se to javlja
/// (<c>zwp_linux_dmabuf_feedback_v1.format_table</c>: po 16 bajtova, format, 4 prazna i modifikator).
/// </summary>
public static class DmabufFormats
{
    public const uint Argb8888 = 0x34325241, Xrgb8888 = 0x34325258, Abgr8888 = 0x34324241, Xbgr8888 = 0x34324258;

    public const ulong Linear = 0;

    /// <summary>Formati sa jednom ravni od 32 bita; modifikator "nije naveden" (isti drajver ga zna sam) i linearan.</summary>
    public static IReadOnlyList<(uint Format, ulong Modifier)> Pairs { get; } =
    [
        (Argb8888, GpuBuffer.NoModifier), (Argb8888, Linear), (Xrgb8888, GpuBuffer.NoModifier), (Xrgb8888, Linear),
        (Abgr8888, GpuBuffer.NoModifier), (Abgr8888, Linear), (Xbgr8888, GpuBuffer.NoModifier), (Xbgr8888, Linear),
    ];

    /// <summary>
    /// Format koji umemo da crtamo. Raspored memorije (modifier) se ne proverava: program koji pravi bafer bez izbora
    /// rasporeda (Chrome) javlja onaj koji mu je dao drajver, a uvoz u EGL ga prihvata.
    /// </summary>
    public static bool Supports(uint format, ulong modifier) => Pairs.Any(p => p.Format == format);

    public static bool IsOpaque(uint format) => format is Xrgb8888 or Xbgr8888;

    public static byte[] Table()
    {
        var table = new byte[Pairs.Count * 16];
        for (var i = 0; i < Pairs.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(i * 16), Pairs[i].Format);
            BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(i * 16 + 8), Pairs[i].Modifier);
        }

        return table;
    }

    /// <summary>Redni brojevi svih parova iz tabele, po 16 bita (<c>tranche_formats</c>).</summary>
    public static byte[] Indices()
    {
        var indices = new byte[Pairs.Count * 2];
        for (var i = 0; i < Pairs.Count; i++) BinaryPrimitives.WriteUInt16LittleEndian(indices.AsSpan(i * 2), (ushort)i);
        return indices;
    }

    /// <summary>
    /// Broj uređaja (<c>dev_t</c>) iz sadržaja <c>/sys/class/drm/…/dev</c> ("226:128"), kako ga računa glibc; null kad
    /// tekst nije takav.
    /// </summary>
    public static ulong? DeviceNumber(string? text)
    {
        var parts = text?.Trim().Split(':');
        if (parts is not { Length: 2 } || !uint.TryParse(parts[0], out var major) || !uint.TryParse(parts[1], out var minor)) return null;

        return ((ulong)(major & 0x00000fffu) << 8) | ((ulong)(major & 0xfffff000u) << 32)
            | (minor & 0x000000ffu) | ((ulong)(minor & 0xffffff00u) << 12);
    }
}

/// <summary>Protokol <c>zwp_linux_dmabuf_v1</c> (verzija 4): program šalje slike sa grafičke kartice umesto deljene memorije.</summary>
internal static class DmabufListeners
{
    private const int MaxSide = 16384;

    public sealed class ManagerListener(Compositor compositor, ClientState client) : ZwpLinuxDmabufV1.ServerListener
    {
        protected override void Destroy(ZwpLinuxDmabufV1.Server resource)
        {
        }

        protected override void CreateParams(ZwpLinuxDmabufV1.Server resource,
            NewId<ZwpLinuxBufferParamsV1.Server, ZwpLinuxBufferParamsV1.ServerListener> id) =>
            id.GetAndConsume(new ParamsListener(client));

        protected override void GetDefaultFeedback(ZwpLinuxDmabufV1.Server resource,
            NewId<ZwpLinuxDmabufFeedbackV1.Server, ZwpLinuxDmabufFeedbackV1.ServerListener> id) =>
            Describe(id.GetAndConsume(new FeedbackListener()));

        protected override void GetSurfaceFeedback(ZwpLinuxDmabufV1.Server resource,
            NewId<ZwpLinuxDmabufFeedbackV1.Server, ZwpLinuxDmabufFeedbackV1.ServerListener> id, WlSurface.Server surface) =>
            Describe(id.GetAndConsume(new FeedbackListener()));

        // jedna grupa formata, ista za sve površine: uređaj je kartica na kojoj desktop crta
        private void Describe(ZwpLinuxDmabufFeedbackV1.Server feedback)
        {
            var table = DmabufFormats.Table();
            var fd = MemoryFile(table);
            var device = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(device, compositor.GpuDevice ?? 0);
            feedback.FormatTable(fd, (uint)table.Length);
            feedback.MainDevice(device);
            feedback.TrancheTargetDevice(device);
            feedback.TrancheFormats(DmabufFormats.Indices());
            feedback.TrancheFlags(0);
            feedback.TrancheDone();
            feedback.Done();
        }
    }

    private sealed class FeedbackListener : ZwpLinuxDmabufFeedbackV1.ServerListener
    {
        protected override void Destroy(ZwpLinuxDmabufFeedbackV1.Server resource)
        {
        }
    }

    private sealed class ParamsListener(ClientState client) : ZwpLinuxBufferParamsV1.ServerListener
    {
        private (int Fd, uint Offset, uint Stride, ulong Modifier)? _plane;
        private bool _used;
        private bool _fatal;   // poslata je greška protokola: program je odjavljen, pa se više ništa ne javlja

        protected override void Destroy(ZwpLinuxBufferParamsV1.Server resource) => Drop();

        private void Drop()
        {
            if (_plane is { } plane) close(plane.Fd);
            _plane = null;
        }

        protected override void Add(ZwpLinuxBufferParamsV1.Server resource, WaylandFd fd, uint planeIdx, uint offset, uint stride,
            uint modifierHi, uint modifierLo)
        {
            var file = fd.Consume();
            if (_used || planeIdx != 0 || _plane is not null)
            {
                close(file);
                // više ravni (video formati) ne nudimo, pa ih ispravan program i ne šalje
                resource.PostError(_used ? ZwpLinuxBufferParamsV1.ErrorEnum.AlreadyUsed
                    : planeIdx != 0 ? ZwpLinuxBufferParamsV1.ErrorEnum.PlaneIdx : ZwpLinuxBufferParamsV1.ErrorEnum.PlaneSet, "neispravna ravan bafera");
                return;
            }

            _plane = (file, offset, stride, ((ulong)modifierHi << 32) | modifierLo);
        }

        private DmabufBuffer? Take(ZwpLinuxBufferParamsV1.Server resource, int width, int height, uint format,
            ZwpLinuxBufferParamsV1.FlagsEnum flags)
        {
            _fatal = true;
            if (_used)
            {
                resource.PostError(ZwpLinuxBufferParamsV1.ErrorEnum.AlreadyUsed, "parametri su već iskorišćeni");
                return null;
            }

            _used = true;
            if (_plane is not { } plane)
            {
                resource.PostError(ZwpLinuxBufferParamsV1.ErrorEnum.Incomplete, "bafer nema ravan");
                return null;
            }

            if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide)
            {
                resource.PostError(ZwpLinuxBufferParamsV1.ErrorEnum.InvalidDimensions, "neispravna veličina bafera");
                return null;
            }

            if (plane.Stride < width * 4L)
            {
                resource.PostError(ZwpLinuxBufferParamsV1.ErrorEnum.OutOfBounds, "red bafera je prekratak");
                return null;
            }

            _fatal = false;
            // nepodržan format ili okrenuta slika: program dobija "nije uspelo" i prelazi na deljenu memoriju
            if (flags != 0 || !DmabufFormats.Supports(format, plane.Modifier) || GpuFrames.Failed)
            {
                Console.Error.WriteLine($"GPU ubrzanje programa: bafer odbijen (format {format:x8}, raspored {plane.Modifier:x}, zastavice {(uint)flags}, {width}x{height}{(GpuFrames.Failed ? ", ubrzanje je isključeno" : "")}).");
                return null;
            }

            _plane = null;   // fajl sada pripada baferu
            var buffer = new DmabufBuffer(new GpuBuffer(width, height, format, plane.Modifier, plane.Fd, plane.Offset, plane.Stride,
                DmabufFormats.IsOpaque(format)));
            client.Dmabufs.Add(buffer);
            return buffer;
        }

        protected override void Create(ZwpLinuxBufferParamsV1.Server resource, int width, int height, uint format,
            ZwpLinuxBufferParamsV1.FlagsEnum flags)
        {
            if (Take(resource, width, height, format, flags) is { } buffer) buffer.Resource = resource.Created(new BufferListener(client, buffer));
            else if (!_fatal) resource.Failed();
            Drop();
        }

        protected override void CreateImmed(ZwpLinuxBufferParamsV1.Server resource, NewId<WlBuffer.Server, WlBuffer.ServerListener> id,
            int width, int height, uint format, ZwpLinuxBufferParamsV1.FlagsEnum flags)
        {
            if (Take(resource, width, height, format, flags) is { } buffer) buffer.Resource = id.GetAndConsume(new BufferListener(client, buffer));
            else if (!_fatal) resource.PostError(ZwpLinuxBufferParamsV1.ErrorEnum.InvalidWlBuffer, "bafer se ne može napraviti");
            Drop();
        }
    }

    internal sealed class BufferListener(ClientState client, DmabufBuffer buffer) : WlBuffer.ServerListener, IBufferSource
    {
        public ClientBuffer Buffer => buffer;

        protected override void Destroy(WlBuffer.Server resource)
        {
            buffer.Resource = null;
            buffer.Gpu.Close();
            client.Dmabufs.Remove(buffer);
        }
    }

    private static int MemoryFile(byte[] bytes)
    {
        var fd = memfd_create("cloudandbear-dmabuf-formats", 1 /* MFD_CLOEXEC */);
        if (fd < 0) throw new IOException($"memfd_create: greška {Marshal.GetLastPInvokeError()}");
        for (var done = 0; done < bytes.Length;)
        {
            var n = (int)write(fd, ref bytes[done], bytes.Length - done);
            if (n <= 0) throw new IOException($"upis tabele formata: greška {Marshal.GetLastPInvokeError()}");
            done += n;
        }

        return fd;
    }

    [DllImport("libc", SetLastError = true)] private static extern int memfd_create([MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint flags);
    [DllImport("libc", SetLastError = true)] private static extern nint write(int fd, ref byte buffer, nint count);
    [DllImport("libc")] private static extern int close(int fd);
}

/// <summary>Slušalac <c>wl_buffer</c>-a koji zna svoj bafer (deljena memorija ili grafička kartica).</summary>
internal interface IBufferSource
{
    ClientBuffer Buffer { get; }
}
