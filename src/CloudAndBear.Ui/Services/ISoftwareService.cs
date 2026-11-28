namespace CloudAndBear.Ui.Services;

/// <param name="OldVersion">Prazno za paket koji nadogradnja tek dodaje.</param>
public sealed record PackageUpdate(string Name, string OldVersion, string NewVersion);

public sealed record PackageInfo(string Name, string Description, bool Installed);

/// <param name="InstalledVersion">Prazno kad paket nije instaliran.</param>
/// <param name="DownloadBytes">Veličina preuzimanja.</param>
/// <param name="InstalledKb">Zauzeće na disku u KiB.</param>
public sealed record PackageDetails(
    string Name, string Version, string InstalledVersion, string Description, long DownloadBytes, long InstalledKb);

/// <summary>Šta bi radnja promenila (proba bez ikakvih izmena).</summary>
public sealed record PackagePlan(IReadOnlyList<string> Install, IReadOnlyList<string> Remove, string? Error = null);

/// <summary>Naredba koja menja pakete: pokreće se u prozoru terminala, gde se unosi lozinka i vidi ispis.</summary>
public sealed record PackageCommand(string Title, string Program, IReadOnlyList<string> Arguments);

/// <summary>Paketi (apt): šta čeka nadogradnju, pretraga, opis, i naredbe za izmene.</summary>
public interface ISoftwareService
{
    /// <summary>Paketi koje bi nadogradnja promenila, prema poslednje preuzetim spiskovima.</summary>
    Task<(IReadOnlyList<PackageUpdate> Updates, string? Error)> UpdatesAsync();

    Task<(IReadOnlyList<PackageInfo> Results, string? Error)> SearchAsync(string query);

    Task<PackageDetails?> DetailsAsync(string name);

    /// <summary>Proba instalacije (<c>remove</c> false) ili uklanjanja paketa.</summary>
    Task<PackagePlan> PlanAsync(string name, bool remove);

    PackageCommand Refresh();

    PackageCommand Upgrade();

    PackageCommand Install(string name);

    PackageCommand Remove(string name);
}

public static class ProtectedPackages
{
    /// <summary>Bez njih sistem ili desktop prestaju da rade (isti spisak proverava i pomoćna skripta apt-run).</summary>
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>
    {
        "cloudandbear-desktop", "systemd", "systemd-sysv", "apt", "dpkg", "sudo", "polkitd", "pkexec", "network-manager", "linux-image-amd64",
    };
}
