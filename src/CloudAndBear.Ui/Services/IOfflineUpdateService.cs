namespace CloudAndBear.Ui.Services;

/// <summary>
/// Nadogradnja paketa pre gašenja (uzor: "Install pending software updates" u RHEL-u): paketi se instaliraju u zasebnoj
/// systemd jedinici, a računar se zatim sam gasi ili restartuje.
/// </summary>
public interface IOfflineUpdateService
{
    /// <summary>Pokreće nadogradnju pa gašenje (ili restart). Vraća tekst greške, a null kad je krenulo.</summary>
    Task<string?> StartAsync(bool restart);
}

/// <summary>Za pregled na PC-u i provere: pamti šta je traženo.</summary>
public sealed class FakeOfflineUpdateService : IOfflineUpdateService
{
    public List<bool> Started { get; } = [];

    public string? Problem { get; set; }

    public Task<string?> StartAsync(bool restart)
    {
        if (Problem is null) Started.Add(restart);
        return Task.FromResult(Problem);
    }
}

/// <summary><c>pkexec /usr/lib/cloudandbear/offline-update poweroff|reboot</c>; polkit pravilo ga pušta bez lozinke.</summary>
public sealed class LinuxOfflineUpdateService(string pkexec = "pkexec", string helper = "/usr/lib/cloudandbear/offline-update") : IOfflineUpdateService
{
    public static IReadOnlyList<string> Arguments(string helper, bool restart) => [helper, restart ? "reboot" : "poweroff"];

    public async Task<string?> StartAsync(bool restart)
    {
        try
        {
            var result = await ProcessRunner.RunAsync(pkexec, Arguments(helper, restart), timeoutSeconds: 20);
            return result.ExitCode == 0 ? null : "Nadogradnja pre gašenja nije pokrenuta: " + (result.Error.Trim().Length > 0 ? result.Error.Trim() : $"izlaz {result.ExitCode}");
        }
        catch (Exception e)
        {
            return "Nadogradnja pre gašenja nije pokrenuta: " + e.Message;
        }
    }
}
