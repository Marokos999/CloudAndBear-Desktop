namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljen USB stik za pregled na PC-u i za proveru.</summary>
public sealed class FakeUsbService : IUsbService
{
    public const string Volume = "/dev/sdb1";

    private string? _mountPoint;

    /// <summary>Da li je stik priključen (test ga "priključuje" i "izvlači").</summary>
    public bool Plugged { get; set; } = true;

    /// <summary>Neki program drži fajlove otvorene: demontiranje ne uspeva.</summary>
    public bool Busy { get; set; }

    public bool Available { get; set; } = true;

    public Task<UsbState> GetAsync()
    {
        if (!Available) return Task.FromResult(UsbState.Unavailable("udisks2 nije instaliran"));
        if (!Plugged)
        {
            _mountPoint = null;
            return Task.FromResult(new UsbState(true, []));
        }

        var volume = new UsbVolume(Volume, "PODACI", "exfat", 30_752_000_000, _mountPoint);
        return Task.FromResult(new UsbState(true, [new UsbDrive("/dev/sdb", "SanDisk Ultra", 30_752_636_928, [volume])]));
    }

    public Task<UsbResult> MountAsync(string volume)
    {
        if (!Plugged) return Task.FromResult(new UsbResult(false, "disk nije priključen"));

        _mountPoint = "/media/cloudandbear/PODACI";
        return Task.FromResult(new UsbResult(true, _mountPoint));
    }

    public Task<UsbResult> UnmountAsync(string volume)
    {
        if (Busy) return Task.FromResult(new UsbResult(false, "disk je zauzet: zatvori programe koji koriste fajlove na njemu"));

        _mountPoint = null;
        return Task.FromResult(new UsbResult(true));
    }

    public async Task<UsbResult> RemoveAsync(UsbDrive drive)
    {
        var result = await UnmountAsync(Volume);
        if (result.Ok) Plugged = false;
        return result;
    }
}
