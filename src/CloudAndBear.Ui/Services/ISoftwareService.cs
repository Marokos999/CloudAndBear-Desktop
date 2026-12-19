namespace CloudAndBear.Ui.Services;

/// <param name="OldVersion">Prazno za paket koji nadogradnja tek dodaje.</param>
public sealed record PackageUpdate(string Name, string OldVersion, string NewVersion);

public sealed record PackageInfo(string Name, string Description, bool Installed);

/// <param name="InstalledVersion">Prazno kad paket nije instaliran.</param>
/// <param name="DownloadBytes">Veličina preuzimanja.</param>
/// <param name="InstalledKb">Zauzeće na disku u KiB.</param>
public sealed record PackageDetails(
    string Name, string Version, string InstalledVersion, string Description, long DownloadBytes, long InstalledKb);

/// <summary>Paket koji je korisnik sam instalirao (ne zavisnost koju je neki drugi paket povukao).</summary>
/// <param name="InstalledKb">Zauzeće na disku u KiB.</param>
public sealed record InstalledPackage(string Name, string Description, string Version, long InstalledKb);

/// <summary>Šta bi radnja promenila (proba bez ikakvih izmena).</summary>
public sealed record PackagePlan(IReadOnlyList<string> Install, IReadOnlyList<string> Remove, string? Error = null);

/// <summary>Naredba koja menja pakete: pokreće se u prozoru terminala, gde se unosi lozinka i vidi ispis.</summary>
public sealed record PackageCommand(string Title, string Program, IReadOnlyList<string> Arguments);

/// <summary>Instalacioni fajl (<c>.deb</c>) i šta bi njegova instalacija promenila.</summary>
/// <param name="InstalledVersion">Prazno kad program nije instaliran.</param>
/// <param name="InstalledKb">Zauzeće na disku u KiB (0 kad paket ne kaže).</param>
/// <param name="Maintainer">Ko je paket napravio (kako sam kaže).</param>
public sealed record PackageFile(
    string Path, string Name, string Version, string Description, string Maintainer, long InstalledKb,
    string InstalledVersion, PackagePlan Plan);

/// <summary>Paketi (apt): šta čeka nadogradnju, pretraga, opis, i naredbe za izmene.</summary>
public interface ISoftwareService
{
    /// <summary>Paketi koje bi nadogradnja promenila, prema poslednje preuzetim spiskovima.</summary>
    Task<(IReadOnlyList<PackageUpdate> Updates, string? Error)> UpdatesAsync();

    Task<(IReadOnlyList<PackageInfo> Results, string? Error)> SearchAsync(string query);

    Task<PackageDetails?> DetailsAsync(string name);

    /// <summary>Proba instalacije (<c>remove</c> false) ili uklanjanja paketa.</summary>
    Task<PackagePlan> PlanAsync(string name, bool remove);

    /// <summary>Ručno instalirani paketi (bez zavisnosti), po imenu.</summary>
    Task<IReadOnlyList<InstalledPackage>> ListInstalledAsync();

    /// <summary>Kad su spiskovi paketa poslednji put preuzeti (UTC); null kad se ne zna.</summary>
    Task<DateTime?> LastRefreshAsync();

    /// <summary>Preuzima spiskove paketa bez prozora terminala (ne traži lozinku); null kad uspe, inače razlog.</summary>
    Task<string?> RefreshQuietAsync();

    PackageCommand Refresh();

    PackageCommand Upgrade();

    PackageCommand Install(string name);

    PackageCommand Remove(string name);

    /// <summary>Čita instalacioni fajl i probom proverava šta bi se promenilo (bez root prava i bez izmena).</summary>
    Task<(PackageFile? File, string? Problem)> InspectFileAsync(string path);

    PackageCommand InstallFile(string path);

    /// <summary>Programi koje je instalirani paket doneo: imena njihovih <c>.desktop</c> fajlova.</summary>
    Task<IReadOnlyList<string>> ProgramsOfAsync(string package);
}

public static class ProtectedPackages
{
    /// <summary>Bez njih sistem ili desktop prestaju da rade (isti spisak proverava i pomoćna skripta apt-run).</summary>
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>
    {
        "cloudandbear-desktop", "systemd", "systemd-sysv", "apt", "dpkg", "sudo", "polkitd", "pkexec", "network-manager", "linux-image-amd64",
    };
}
