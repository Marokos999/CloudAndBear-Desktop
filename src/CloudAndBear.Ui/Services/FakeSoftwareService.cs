namespace CloudAndBear.Ui.Services;

/// <summary>
/// Izmišljeni paketi za pregled na PC-u i za proveru. Naredbe "prolaze" kad ih izmišljeni terminal izvrši
/// (<see cref="Apply"/>).
/// </summary>
public sealed class FakeSoftwareService : ISoftwareService
{
    private sealed record Package(string Name, string Description, string Version, bool Installed, string[] Needs);

    private readonly List<Package> _packages =
    [
        new("apt", "commandline package manager", "3.0.3", true, []),
        new("cloudandbear-desktop", "CloudAndBear Desktop", "0.2.0", true, []),
        new("htop", "interactive processes viewer", "3.4.1-5", true, []),
        new("mc", "Midnight Commander - a powerful file manager", "4.8.33-1", false, ["mc-data"]),
        new("mc-data", "Midnight Commander - data files", "4.8.33-1", false, []),
        new("neovim", "heavily refactored vim fork", "0.10.4-8", false, []),
        new("nmap", "The Network Mapper", "7.95+dfsg-3", false, []),
        new("tree", "displays an indented directory tree, in color", "2.2.1-1", false, []),
        new("vim", "Vi IMproved - enhanced vi editor", "9.1.1230-2", true, []),
    ];

    private List<PackageUpdate> _updates = [];
    private bool _refreshed;

    /// <summary>Nadogradnje koje se pojave posle osvežavanja spiska.</summary>
    public List<PackageUpdate> Waiting { get; } =
    [
        new("cloudandbear-desktop", "0.2.0", "0.2.1"),
        new("openssl", "3.5.1-1", "3.5.4-1~deb13u1"),
    ];

    public Task<(IReadOnlyList<PackageUpdate> Updates, string? Error)> UpdatesAsync() =>
        Task.FromResult<(IReadOnlyList<PackageUpdate>, string?)>(([.. _updates], null));

    public Task<(IReadOnlyList<PackageInfo> Results, string? Error)> SearchAsync(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IReadOnlyList<PackageInfo> found = words.Length == 0 ? [] : _packages
            .Where(p => words.All(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || p.Description.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Select(p => new PackageInfo(p.Name, p.Description, p.Installed)).ToList();
        return Task.FromResult<(IReadOnlyList<PackageInfo>, string?)>((found, null));
    }

    public Task<PackageDetails?> DetailsAsync(string name) => Task.FromResult(Find(name) is { } p
        ? new PackageDetails(p.Name, p.Version, p.Installed ? p.Version : "", p.Description + "\n\nIzmišljen opis za pregled na PC-u.", 412_000, 1_840)
        : null);

    public Task<PackagePlan> PlanAsync(string name, bool remove)
    {
        if (Find(name) is not { } p) return Task.FromResult(new PackagePlan([], [], $"Unable to locate package {name}"));

        var plan = remove
            ? new PackagePlan([], [p.Name, .. _packages.Where(o => o.Installed && o.Needs.Contains(p.Name)).Select(o => o.Name)])
            : new PackagePlan([p.Name, .. p.Needs.Where(n => Find(n) is { Installed: false })], []);
        return Task.FromResult(plan);
    }

    public Task<IReadOnlyList<InstalledPackage>> ListInstalledAsync() => Task.FromResult<IReadOnlyList<InstalledPackage>>(
        _packages.Where(p => p.Installed && p.Name != "mc-data").Select(p => new InstalledPackage(p.Name, p.Description, p.Version, 1_840)).ToList());

    /// <summary>Kad je spisak poslednji put osvežen; provera može da ga postavi.</summary>
    public DateTime? LastRefresh { get; set; }

    /// <summary>Koliko je puta spisak osvežen bez terminala (dnevna provera desktopa).</summary>
    public int QuietRefreshes { get; private set; }

    public Task<DateTime?> LastRefreshAsync() => Task.FromResult(LastRefresh);

    public Task<string?> RefreshQuietAsync()
    {
        QuietRefreshes++;
        Apply(["apt-run", "update"]);
        return Task.FromResult<string?>(null);
    }

    public PackageCommand Refresh() => Command("Programi: osvežavanje spiska", "update");
    public PackageCommand Upgrade() => Command("Programi: nadogradnja", "upgrade");
    public PackageCommand Install(string name) => Command($"Programi: instalacija {name}", "install", name);
    public PackageCommand Remove(string name) => Command($"Programi: uklanjanje {name}", "remove", name);

    private static PackageCommand Command(string title, params string[] arguments) =>
        new(title, "pkexec", ["/usr/lib/cloudandbear/apt-run", .. arguments]);

    // instalacioni fajlovi: ime i verzija iz naziva "ime_verzija_arhitektura.deb"
    private readonly Dictionary<string, string> _fromFiles = [];

    /// <summary>Programi koje paket donosi (imena <c>.desktop</c> fajlova); podrazumevano jedan, po imenu paketa.</summary>
    public Dictionary<string, string[]> Programs { get; } = [];

    /// <summary>Zašto instalacija fajla ne bi prošla (po imenu paketa).</summary>
    public Dictionary<string, string> Problems { get; } = [];

    public Task<(PackageFile? File, string? Problem)> InspectFileAsync(string path)
    {
        var parts = Path.GetFileNameWithoutExtension(path).Split('_');
        if (!File.Exists(path) || parts.Length < 2 || parts[0].Length == 0)
            return Task.FromResult<(PackageFile?, string?)>((null, "Ovo nije ispravan instalacioni fajl."));

        var name = parts[0];
        var plan = Problems.TryGetValue(name, out var problem) ? new PackagePlan([], [], problem) : new PackagePlan([name, "libnss3"], []);
        var file = new PackageFile(path, name, parts[1], $"{name} (izmišljen opis za pregled na PC-u)\nProgram koji nije deo desktopa.",
            "Proizvođač <paketi@example.org>", 245_760, _fromFiles.GetValueOrDefault(name, ""), plan);
        return Task.FromResult<(PackageFile?, string?)>((file, null));
    }

    public PackageCommand InstallFile(string path) => Command($"Instalacija: {Path.GetFileName(path)}", "install-file", path);

    public Task<IReadOnlyList<string>> ProgramsOfAsync(string package) => Task.FromResult<IReadOnlyList<string>>(
        _fromFiles.ContainsKey(package) ? Programs.GetValueOrDefault(package, [package]) : []);

    /// <summary>Izvršava "uspelu" naredbu iz izmišljenog terminala.</summary>
    public void Apply(IReadOnlyList<string> arguments)
    {
        switch (arguments.Skip(1).ToArray())
        {
            case ["update"]:
                _refreshed = true;
                LastRefresh = DateTime.UtcNow;
                _updates = [.. Waiting];
                break;
            case ["upgrade"]:
                _updates = [];
                Waiting.Clear();
                break;
            case ["install-file", var path]:
                var parts = Path.GetFileNameWithoutExtension(path).Split('_');
                if (parts.Length >= 2) _fromFiles[parts[0]] = parts[1];
                break;
            case ["install", var name]:
                foreach (var n in new[] { name }.Concat(Find(name)?.Needs ?? [])) Change(n, installed: true);
                break;
            case ["remove", var name]:
                foreach (var n in _packages.Where(p => p.Needs.Contains(name)).Select(p => p.Name).Append(name).ToList())
                    Change(n, installed: false);
                break;
        }
    }

    /// <summary>Da li je spisak ikad osvežen (za proveru).</summary>
    public bool Refreshed => _refreshed;

    private Package? Find(string name) => _packages.FirstOrDefault(p => p.Name == name);

    private void Change(string name, bool installed)
    {
        var i = _packages.FindIndex(p => p.Name == name);
        if (i >= 0) _packages[i] = _packages[i] with { Installed = installed };
    }
}
