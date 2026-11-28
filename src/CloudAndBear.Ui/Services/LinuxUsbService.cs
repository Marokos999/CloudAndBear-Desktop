using System.Globalization;
using System.Text.Json;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Prenosivi diskovi preko <c>lsblk</c> (spisak) i <c>udisksctl</c> (paket udisks2; dozvole daje polkit pravilo).
/// Diskovi se montiraju u <c>/media/NALOG/IME</c>.
/// </summary>
public sealed class LinuxUsbService : IUsbService
{
    private const string Columns = "NAME,PATH,TYPE,RM,HOTPLUG,SIZE,FSTYPE,LABEL,MOUNTPOINTS,MODEL,TRAN";

    // lsblk se pokreće samo kad se particije ili montiranja promene, a inače najviše na deset sekundi
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(10);

    // engleske poruke, a imena diskova sa našim slovima ostaju čitljiva
    private static readonly Dictionary<string, string> Locale = new() { ["LC_ALL"] = "C.UTF-8" };

    private static readonly string[] SystemMounts = ["/", "/boot", "/boot/efi", "/home", "/usr", "/var", "[SWAP]"];

    private static readonly string[] NotMountable = ["swap", "crypto_LUKS", "LVM2_member", "linux_raid_member", "zfs_member"];

    private readonly string _lsblk;
    private readonly string _udisksctl;
    private readonly string _partitions;
    private readonly string _mounts;
    private UsbState? _cached;
    private string _signature = "";
    private DateTime _readAt;
    private int _unsettled;

    public LinuxUsbService(string lsblk = "lsblk", string udisksctl = "udisksctl",
        string partitions = "/proc/partitions", string mounts = "/proc/self/mounts")
    {
        _lsblk = lsblk;
        _udisksctl = udisksctl;
        _partitions = partitions;
        _mounts = mounts;
    }

    public async Task<UsbState> GetAsync()
    {
        var signature = ReadText(_partitions) + ReadText(_mounts);
        if (signature != _signature)
        {
            _signature = signature;
            _unsettled = 3;   // udev možda još nije pročitao fajl sistem novog diska: pročitaj još nekoliko puta
        }

        if (_cached is not null && _unsettled == 0 && DateTime.UtcNow - _readAt < MaxAge) return _cached;
        if (_unsettled > 0) _unsettled--;

        var result = await ProcessRunner.RunAsync(_lsblk, ["-J", "-b", "-o", Columns], env: Locale);
        _cached = result.Ok ? Parse(result.Output) : UsbState.Unavailable(ProcessRunner.FirstLine(result));
        _readAt = DateTime.UtcNow;
        return _cached;
    }

    public async Task<UsbResult> MountAsync(string volume)
    {
        var result = await UdisksAsync("mount", volume);
        if (!result.Ok) return new UsbResult(false, Reason(result));

        // "Mounted /dev/sdb1 at /media/cloudandbear/IME" (ranija izdanja sa tačkom na kraju)
        var at = result.Output.IndexOf(" at ", StringComparison.Ordinal);
        return new UsbResult(true, at < 0 ? "" : result.Output[(at + 4)..].TrimEnd('.', ' '));
    }

    public async Task<UsbResult> UnmountAsync(string volume)
    {
        var result = await UdisksAsync("unmount", volume);
        return result.Ok ? new UsbResult(true) : new UsbResult(false, Reason(result));
    }

    public async Task<UsbResult> RemoveAsync(UsbDrive drive)
    {
        foreach (var volume in drive.Volumes.Where(v => v.MountPoint is not null))
        {
            var unmounted = await UnmountAsync(volume.Device);
            if (!unmounted.Ok) return unmounted;
        }

        var off = await UdisksAsync("power-off", drive.Device);
        // neki čitači kartica ne mogu da se isključe: podaci su već upisani, pa disk sme da se izvuče
        return off.Ok ? new UsbResult(true) : new UsbResult(true, $"Uređaj nije isključen ({Reason(off)}), ali su fajlovi demontirani.");
    }

    private async Task<CommandResult> UdisksAsync(string verb, string device)
    {
        // sinhronizacija na sporom stiku pri demontiranju ume da potraje
        var result = await ProcessRunner.RunAsync(_udisksctl, [verb, "-b", device, "--no-user-interaction"], timeoutSeconds: 120, env: Locale);
        _cached = null;
        return result;
    }

    private static string Reason(CommandResult result)
    {
        var text = result.Error + "\n" + result.Output;
        if (result.ExitCode == -1) return result.Error.Contains("nije instaliran") ? "udisks2 nije instaliran" : result.Error;
        if (text.Contains("NotAuthorized")) return "nalog nema dozvolu za ovaj disk";
        if (text.Contains("DeviceBusy") || text.Contains("target is busy"))
            return "disk je zauzet: zatvori programe koji koriste fajlove na njemu";
        if (text.Contains("unknown filesystem type") || text.Contains("wrong fs type"))
            return "fajl sistem nije podržan ili je oštećen";
        return ProcessRunner.FirstLine(result);
    }

    private static string ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    // ---- čitanje izlaza lsblk -J ----

    /// <summary>Prenosivi diskovi iz izlaza <c>lsblk -J -b</c>.</summary>
    public static UsbState Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var drives = new List<UsbDrive>();
            foreach (var disk in document.RootElement.GetProperty("blockdevices").EnumerateArray())
            {
                var transport = Text(disk, "tran");
                var removable = transport == "usb" || Flag(disk, "rm") || (transport == "mmc" && Flag(disk, "hotplug"));
                if (Text(disk, "type") != "disk" || !removable || Number(disk, "size") <= 0) continue;   // prazan čitač kartica ima veličinu 0

                var parts = Descendants(disk).ToList();
                if (parts.Prepend(disk).SelectMany(Mounts).Any(IsSystem)) continue;   // sa ovog diska radi sistem

                var withFiles = parts.Where(p => Text(p, "fstype").Length > 0).ToList();
                if (withFiles.Count == 0 && Text(disk, "fstype").Length > 0) withFiles.Add(disk);   // stik bez particija

                var volumes = withFiles.Select(v => new UsbVolume(Text(v, "path"), Text(v, "label"), Text(v, "fstype"),
                    Number(v, "size"), Mounts(v).FirstOrDefault(), !NotMountable.Contains(Text(v, "fstype")))).ToList();

                var name = Text(disk, "model").Trim();
                drives.Add(new UsbDrive(Text(disk, "path"), name.Length > 0 ? name : "Prenosivi disk", Number(disk, "size"), volumes));
            }

            return new UsbState(true, drives);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return UsbState.Unavailable("izlaz programa lsblk nije razumljiv");
        }
    }

    private static bool IsSystem(string mount) =>
        SystemMounts.Contains(mount) || mount.StartsWith("/run/live", StringComparison.Ordinal)
        || mount.StartsWith("/lib/live", StringComparison.Ordinal) || mount.StartsWith("/usr/lib/live", StringComparison.Ordinal);

    private static IEnumerable<JsonElement> Descendants(JsonElement device)
    {
        if (!device.TryGetProperty("children", out var children)) yield break;

        foreach (var child in children.EnumerateArray())
        {
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    private static IEnumerable<string> Mounts(JsonElement device) =>
        device.TryGetProperty("mountpoints", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!).ToList()
            : [];

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    // starija izdanja lsblk daju brojeve i tačno/netačno kao tekst
    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.String && v.GetString() == "1"));

    private static long Number(JsonElement e, string name) =>
        !e.TryGetProperty(name, out var v) ? 0
        : v.ValueKind == JsonValueKind.Number ? v.GetInt64()
        : long.TryParse(Text(e, name), CultureInfo.InvariantCulture, out var n) ? n : 0;
}
