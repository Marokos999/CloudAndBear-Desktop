namespace CloudAndBear.Ui.Services;

/// <summary>
/// Novi USB uređaji dok je ekran zaključan (uzor: UsbProtection u GNOME-u): sistem tada ne uključuje nove diskove, mrežne
/// kartice i slično; tastature i miševi rade. Već priključeno se ne dira.
/// </summary>
public interface IUsbLockService
{
    /// <summary>Uključuje ili isključuje blokadu; netačno kad nije uspelo (nema skripte ili dozvole).</summary>
    Task<bool> SetAsync(bool locked);
}

/// <summary>Za pregled na PC-u i provere: samo pamti šta je traženo.</summary>
public sealed class FakeUsbLockService : IUsbLockService
{
    public List<bool> Calls { get; } = [];

    public bool Locked => Calls.Count > 0 && Calls[^1];

    public Task<bool> SetAsync(bool locked)
    {
        Calls.Add(locked);
        return Task.FromResult(true);
    }
}

/// <summary><c>pkexec /usr/lib/cloudandbear/usb-lock on|off</c>; polkit pravilo ga pušta bez lozinke.</summary>
public sealed class LinuxUsbLockService(string pkexec = "pkexec", string helper = "/usr/lib/cloudandbear/usb-lock") : IUsbLockService
{
    public static IReadOnlyList<string> Arguments(string helper, bool locked) => [helper, locked ? "on" : "off"];

    private readonly SemaphoreSlim _order = new(1, 1);   // zaključaj pa otključaj ne smeju da se preteknu

    public async Task<bool> SetAsync(bool locked)
    {
        await _order.WaitAsync();
        try
        {
            var result = await ProcessRunner.RunAsync(pkexec, Arguments(helper, locked), timeoutSeconds: 15);
            if (!result.Ok) Console.Error.WriteLine($"USB uz zaključan ekran: {ProcessRunner.FirstLine(result)}");
            return result.Ok;
        }
        finally
        {
            _order.Release();
        }
    }
}
