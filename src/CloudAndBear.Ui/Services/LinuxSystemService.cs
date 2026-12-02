using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>Stanje sistema iz /proc i /sys; napajanje preko systemctl-a (polkit pravila dozvoljavaju nalogu cloudandbear).</summary>
public sealed class LinuxSystemService : ISystemService
{
    public string OsName
    {
        get
        {
            var line = Read("/etc/os-release")?.Split('\n').FirstOrDefault(l => l.StartsWith("PRETTY_NAME="));
            return line is null ? "Linux" : line["PRETTY_NAME=".Length..].Trim('"');
        }
    }

    public string Kernel => Read("/proc/sys/kernel/osrelease") ?? "?";

    public string Hostname => Environment.MachineName;

    public string CpuModel
    {
        get
        {
            var model = Read("/proc/cpuinfo")?.Split('\n')
                .FirstOrDefault(l => l.StartsWith("model name"))?.Split(':', 2)[1].Trim();
            return $"{model ?? "procesor"}, {Environment.ProcessorCount} jezgara";
        }
    }

    public string TimeZone => TimeZoneInfo.Local.Id;

    public TimeSpan Uptime() =>
        double.TryParse(Read("/proc/uptime")?.Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromMilliseconds(Environment.TickCount64);

    public (long Total, long Idle)? CpuTimes()
    {
        // prva linija: cpu  user nice system idle iowait irq softirq steal ...
        var line = Read("/proc/stat")?.Split('\n')[0];
        if (line is null || !line.StartsWith("cpu ")) return null;

        var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(long.Parse).ToArray();
        return f.Length < 5 ? null : (f.Sum(), f[3] + f[4]);
    }

    public (long Used, long Total)? Memory()
    {
        var text = Read("/proc/meminfo");
        if (text is null) return null;

        long? Kb(string key) => text.Split('\n')
            .Where(l => l.StartsWith(key + ":"))
            .Select(l => (long?)long.Parse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]))
            .FirstOrDefault();

        return Kb("MemTotal") is { } total && Kb("MemAvailable") is { } free
            ? ((total - free) * 1024, total * 1024)
            : null;
    }

    public (long Used, long Total)? Disk()
    {
        try
        {
            var d = new DriveInfo("/");
            return (d.TotalSize - d.AvailableFreeSpace, d.TotalSize);
        }
        catch
        {
            return null;
        }
    }

    // fajl sistemi na diskovima (tmpfs, proc, overlay i slični se ne prikazuju)
    private static readonly HashSet<string> DiskFileSystems =
        ["ext2", "ext3", "ext4", "btrfs", "xfs", "f2fs", "zfs", "vfat", "exfat", "ntfs", "ntfs3", "fuseblk", "iso9660"];

    public IReadOnlyList<VolumeUsage> Volumes()
    {
        var volumes = new List<VolumeUsage>();
        foreach (var line in Read(_mounts)?.Split('\n') ?? [])
        {
            // uređaj mesto tip opcije...; razmaci i slično su zapisani oktalno (\040)
            var f = line.Split(' ');
            if (f.Length < 3 || !DiskFileSystems.Contains(f[2])) continue;

            var device = Unescape(f[0]);
            var mount = Unescape(f[1]);
            if (volumes.Any(v => v.Device == device)) continue;   // isti disk montiran na još jedno mesto

            if (_size(mount) is { Total: > 0 } size) volumes.Add(new VolumeUsage(mount, device, f[2], size.Used, size.Total));
        }

        return volumes;
    }

    private static string Unescape(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());

    private static (long Used, long Total)? Size(string mount)
    {
        try
        {
            var d = new DriveInfo(mount);
            return (d.TotalSize - d.AvailableFreeSpace, d.TotalSize);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private readonly string _powerSupply;
    private readonly string _mounts;
    private readonly Func<string, (long Used, long Total)?> _size;

    /// <param name="powerSupply">Folder sa podacima o napajanju (test zadaje svoj).</param>
    /// <param name="mounts">Spisak montiranja.</param>
    /// <param name="size">Zauzeće montiranog mesta.</param>
    public LinuxSystemService(string powerSupply = "/sys/class/power_supply", string mounts = "/proc/self/mounts",
        Func<string, (long Used, long Total)?>? size = null)
    {
        _powerSupply = powerSupply;
        _mounts = mounts;
        _size = size ?? Size;
    }

    // BAT* je baterija računara; baterije miša i tastature imaju druga imena
    private string? BatteryDir() =>
        Directory.Exists(_powerSupply) ? Directory.GetDirectories(_powerSupply, "BAT*").FirstOrDefault() : null;

    public bool OnBattery() => BatteryDir() is { } bat && Read(bat + "/status") == "Discharging";

    public (int Percent, string Status)? Battery()
    {
        var bat = BatteryDir();
        if (bat is null || !int.TryParse(Read(bat + "/capacity"), out var percent)) return null;

        var status = Read(bat + "/status") switch
        {
            "Charging" => "puni se",
            "Discharging" => "prazni se",
            "Full" => "puna",
            "Not charging" => "ne puni se",
            var s => s ?? "?",
        };
        return (percent, status);
    }

    public Task<string?> RestartAsync() => SystemctlAsync("reboot");

    public Task<string?> ShutdownAsync() => SystemctlAsync("poweroff");

    public Task<string?> SuspendAsync() => SystemctlAsync("suspend");

    public void ExitToConsole() => Environment.Exit(0);

    // izlaz sa greškom: servis se ponovo pokreće posle dve sekunde (Restart=on-failure), a čist izlaz bi vratio konzolu
    public void RestartDesktop() => Environment.Exit(75);

    private static async Task<string?> SystemctlAsync(string verb)
    {
        var r = await ProcessRunner.RunAsync("systemctl", [verb]);
        return r.Ok ? null : ProcessRunner.FirstLine(r);
    }

    private static string? Read(string path)
    {
        try
        {
            return File.ReadAllText(path).Trim();
        }
        catch
        {
            return null;
        }
    }
}
