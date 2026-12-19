using System.Runtime.InteropServices;

namespace CloudAndBear.Device;

/// <summary>
/// Pozivi libdrm-a i libc-a za spoljni monitor (Avalonijini su interni): samo ono što koristi
/// <see cref="ExternalScreen"/>. Funkcije libdrm-a grešku vraćaju kao negativan errno.
/// </summary>
internal static class Kms
{
    private const string Drm = "libdrm.so.2";

    public const int ReadWrite = 2, CloseOnExec = 0x80000;
    public const int Connected = 1;
    public const int Busy = 16;   // EBUSY
    public const uint PreferredMode = 1 << 3;
    public const uint PageFlipEvent = 1;
    public const int ProtectReadWrite = 3, MapShared = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Resources
    {
        public int CountFbs;
        public IntPtr Fbs;
        public int CountCrtcs;
        public IntPtr Crtcs;
        public int CountConnectors;
        public IntPtr Connectors;
        public int CountEncoders;
        public IntPtr Encoders;
        public uint MinWidth, MaxWidth, MinHeight, MaxHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Mode
    {
        public uint Clock;
        public ushort Width, HSyncStart, HSyncEnd, HTotal, HSkew, Height, VSyncStart, VSyncEnd, VTotal, VScan;
        public uint Refresh, Flags, Type;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Connector
    {
        public uint Id, EncoderId, Type, TypeId;
        public int Connection;
        public uint WidthMm, HeightMm;
        public int SubPixel;
        public int CountModes;
        public IntPtr Modes;
        public int CountProps;
        public IntPtr Props;
        public IntPtr PropValues;
        public int CountEncoders;
        public IntPtr Encoders;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Encoder
    {
        public uint Id, Type, CrtcId, PossibleCrtcs, PossibleClones;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        public int Fd;
        public short Events, Revents;
    }

    [DllImport("libc", SetLastError = true)] public static extern int open(string path, int flags);
    [DllImport("libc")] public static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] public static extern int poll(ref PollFd fds, ulong count, int timeoutMs);
    [DllImport("libc", SetLastError = true)] public static extern nint read(int fd, byte[] buffer, nuint count);
    [DllImport("libc", SetLastError = true)] public static extern IntPtr mmap(IntPtr address, nuint length, int protection, int flags, int fd, long offset);
    [DllImport("libc")] public static extern int munmap(IntPtr address, nuint length);

    [DllImport(Drm)] public static extern IntPtr drmModeGetResources(int fd);
    [DllImport(Drm)] public static extern void drmModeFreeResources(IntPtr resources);
    [DllImport(Drm)] public static extern IntPtr drmModeGetConnector(int fd, uint id);
    /// <summary>Kao <see cref="drmModeGetConnector"/>, ali bez ispitivanja monitora (samo zapamćeno stanje).</summary>
    [DllImport(Drm)] public static extern IntPtr drmModeGetConnectorCurrent(int fd, uint id);
    [DllImport(Drm)] public static extern void drmModeFreeConnector(IntPtr connector);
    [DllImport(Drm)] public static extern IntPtr drmModeGetConnectorTypeName(uint type);
    [DllImport(Drm)] public static extern IntPtr drmModeGetEncoder(int fd, uint id);
    [DllImport(Drm)] public static extern void drmModeFreeEncoder(IntPtr encoder);
    [DllImport(Drm)] public static extern int drmModeCreateDumbBuffer(int fd, uint width, uint height, uint bpp, uint flags, out uint handle, out uint pitch, out ulong size);
    [DllImport(Drm)] public static extern int drmModeMapDumbBuffer(int fd, uint handle, out ulong offset);
    [DllImport(Drm)] public static extern int drmModeDestroyDumbBuffer(int fd, uint handle);
    [DllImport(Drm)] public static extern int drmModeAddFB(int fd, uint width, uint height, byte depth, byte bpp, uint pitch, uint handle, out uint id);
    [DllImport(Drm)] public static extern int drmModeRmFB(int fd, uint id);
    [DllImport(Drm)] public static extern int drmModeSetCrtc(int fd, uint crtc, uint fb, uint x, uint y, uint[]? connectors, int count, IntPtr mode);

    /// <summary>Priključci koji trenutno prikazuju sliku (imaju koder sa kontrolerom slike), po imenu.</summary>
    public static List<string> ActiveConnectors(int fd)
    {
        var names = new List<string>();
        var resourcesPointer = drmModeGetResources(fd);
        if (resourcesPointer == IntPtr.Zero) return names;

        try
        {
            var resources = Marshal.PtrToStructure<Resources>(resourcesPointer);
            for (var i = 0; i < resources.CountConnectors; i++)
            {
                var pointer = drmModeGetConnectorCurrent(fd, (uint)Marshal.ReadInt32(resources.Connectors, i * 4));
                if (pointer == IntPtr.Zero) continue;

                var connector = Marshal.PtrToStructure<Connector>(pointer);
                drmModeFreeConnector(pointer);
                if (connector.EncoderId == 0) continue;

                var encoderPointer = drmModeGetEncoder(fd, connector.EncoderId);
                if (encoderPointer == IntPtr.Zero) continue;

                var crtc = Marshal.PtrToStructure<Encoder>(encoderPointer).CrtcId;
                drmModeFreeEncoder(encoderPointer);
                if (crtc != 0) names.Add($"{Marshal.PtrToStringUTF8(drmModeGetConnectorTypeName(connector.Type))}-{connector.TypeId}");
            }
        }
        finally
        {
            drmModeFreeResources(resourcesPointer);
        }

        return names;
    }

    /// <summary>Ime priključka kako ga piše jezgro u <c>/sys/class/drm</c> (na primer <c>HDMI-A-1</c>); null kad se ne može pročitati.</summary>
    public static string? ConnectorName(int fd, uint id)
    {
        var pointer = drmModeGetConnectorCurrent(fd, id);
        if (pointer == IntPtr.Zero) return null;

        var connector = Marshal.PtrToStructure<Connector>(pointer);
        drmModeFreeConnector(pointer);
        return $"{Marshal.PtrToStringUTF8(drmModeGetConnectorTypeName(connector.Type))}-{connector.TypeId}";
    }
    [DllImport(Drm)] public static extern int drmModePageFlip(int fd, uint crtc, uint fb, uint flags, IntPtr userData);
}
