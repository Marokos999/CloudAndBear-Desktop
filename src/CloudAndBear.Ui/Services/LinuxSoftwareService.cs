using System.Globalization;
using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Paketi preko <c>apt-get -s</c>, <c>apt-cache</c> i <c>dpkg-query</c> (bez root prava), a izmene preko
/// <c>pkexec /usr/lib/cloudandbear/apt-run</c> (polkit traži lozinku administratora).
/// </summary>
public sealed partial class LinuxSoftwareService : ISoftwareService
{
    public const int ResultLimit = 200;

    private const string Helper = "/usr/lib/cloudandbear/apt-run";

    private static readonly Dictionary<string, string> Locale = new() { ["LC_ALL"] = "C.UTF-8" };

    private readonly string _aptGet;
    private readonly string _aptCache;
    private readonly string _dpkgQuery;
    private readonly string _dpkgDeb;
    private readonly string _aptMark;
    private readonly string _lists;

    /// <param name="lists">Folder sa preuzetim spiskovima paketa (po njemu se zna kad su poslednji put osveženi).</param>
    public LinuxSoftwareService(string aptGet = "apt-get", string aptCache = "apt-cache", string dpkgQuery = "dpkg-query",
        string dpkgDeb = "dpkg-deb", string aptMark = "apt-mark", string lists = "/var/lib/apt/lists")
    {
        _aptMark = aptMark;
        _lists = lists;
        _aptGet = aptGet;
        _aptCache = aptCache;
        _dpkgQuery = dpkgQuery;
        _dpkgDeb = dpkgDeb;
    }

    /// <summary>Arhitektura računara u Debianovim imenima.</summary>
    public static string Architecture { get; } =
        System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "amd64";

    public async Task<(IReadOnlyList<PackageUpdate> Updates, string? Error)> UpdatesAsync()
    {
        var result = await ProcessRunner.RunAsync(_aptGet, ["-s", "upgrade", "--with-new-pkgs"], 60, Locale);
        if (!result.Ok) return ([], ProcessRunner.FirstLine(result));

        // "Inst ime [stara] (nova izdanje [arh])"; novi paket nema staru verziju
        var updates = SimulatedInstall().Matches(result.Output)
            .Select(m => new PackageUpdate(m.Groups["name"].Value, m.Groups["old"].Value, m.Groups["new"].Value))
            .OrderBy(u => u.Name, StringComparer.Ordinal).ToList();
        return (updates, null);
    }

    public async Task<(IReadOnlyList<PackageInfo> Results, string? Error)> SearchAsync(string query)
    {
        // svaka reč mora da se nađe (u imenu ili opisu); znakovi koje apt-cache čita kao obrazac se štite
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.TrimStart('-')).Where(w => w.Length > 0).Select(Regex.Escape).ToList();
        if (words.Count == 0) return ([], null);

        var result = await ProcessRunner.RunAsync(_aptCache, ["search", .. words], 30, Locale);
        if (!result.Ok) return ([], ProcessRunner.FirstLine(result));

        var installed = await InstalledAsync();
        var first = query.Trim().ToLowerInvariant();
        var found = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(" - ", 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => new PackageInfo(parts[0].Trim(), parts[1].Trim(), installed.ContainsKey(parts[0].Trim())))
            // tačno ime, pa imena koja počinju upitom, pa koja ga sadrže, pa pogodci samo u opisu
            .OrderBy(p => p.Name == first ? 0 : p.Name.StartsWith(first, StringComparison.Ordinal) ? 1 : p.Name.Contains(first, StringComparison.Ordinal) ? 2 : 3)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .Take(ResultLimit).ToList();
        return (found, null);
    }

    public async Task<PackageDetails?> DetailsAsync(string name)
    {
        var result = await ProcessRunner.RunAsync(_aptCache, ["show", "--no-all-versions", Checked(name)], 30, Locale);
        if (!result.Ok) return null;

        var fields = Fields(result.Output);
        string Field(string field) => fields.GetValueOrDefault(field, "");
        long Number(string field) => long.TryParse(Field(field), CultureInfo.InvariantCulture, out var n) ? n : 0;

        var description = Field("Description-en") is { Length: > 0 } english ? english : Field("Description");
        var installed = (await InstalledAsync(name)).GetValueOrDefault(name, "");
        return new PackageDetails(name, Field("Version"), installed, description, Number("Size"), Number("Installed-Size"));
    }

    public Task<PackagePlan> PlanAsync(string name, bool remove) => SimulateAsync(remove ? "remove" : "install", Checked(name));

    // "apt-get -s": šta bi se instaliralo i uklonilo, ili zašto ne može
    private async Task<PackagePlan> SimulateAsync(string action, string target)
    {
        var result = await ProcessRunner.RunAsync(_aptGet, ["-s", action, target], 60, Locale);
        if (!result.Ok)
        {
            var lines = (result.Output + "\n" + result.Error).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            // " paket : Depends: libx (>= 2) but it is not installable": korisniku treba šta nedostaje
            var missing = lines.Select(l => Missing().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();
            return new PackagePlan([], [], missing.Count > 0
                ? $"nedostaje {string.Join(", ", missing)} (osveži spisak u aplikaciji Programi, pa pokušaj ponovo)"
                : lines.FirstOrDefault(l => l.StartsWith("E:", StringComparison.Ordinal))?[2..].Trim() ?? ProcessRunner.FirstLine(result));
        }

        List<string> Changes(string verb) => result.Output.Split('\n')
            .Where(l => l.StartsWith(verb + " ", StringComparison.Ordinal))
            .Select(l => l.Split(' ')[1]).ToList();
        return new PackagePlan(Changes("Inst"), Changes("Remv"));
    }

    public async Task<(PackageFile? File, string? Problem)> InspectFileAsync(string path)
    {
        if (!IsPackagePath(path)) return (null, "Fajl nije pronađen.");

        var result = await ProcessRunner.RunAsync(_dpkgDeb, ["-f", path], 60, Locale);
        if (!result.Ok) return (null, $"Ovo nije ispravan instalacioni fajl: {ProcessRunner.FirstLine(result)}");

        var fields = Fields(result.Output);
        string Field(string field) => fields.GetValueOrDefault(field, "");
        var name = Field("Package");
        if (!PackageName().IsMatch(name)) return (null, "Ovo nije ispravan instalacioni fajl: nema ime paketa.");

        var installed = (await InstalledAsync(name)).GetValueOrDefault(name, "");
        var architecture = Field("Architecture");
        var plan = architecture != "all" && architecture != Architecture
            ? new PackagePlan([], [], $"program je za {architecture}, a ovaj računar je {Architecture}")
            : name != "cloudandbear-desktop" && ProtectedPackages.Names.Contains(name)
                ? new PackagePlan([], [], "ovo je deo sistema i ne menja se fajlom")
                : await SimulateAsync("install", path);
        var removed = plan.Remove.Where(ProtectedPackages.Names.Contains).ToList();
        if (removed.Count > 0) plan = new PackagePlan([], [], $"uklonio bi i {string.Join(", ", removed)}");

        long.TryParse(Field("Installed-Size"), CultureInfo.InvariantCulture, out var size);
        return (new PackageFile(path, name, Field("Version"), Field("Description"), Field("Maintainer"), size, installed, plan), null);
    }

    public PackageCommand InstallFile(string path) =>
        IsPackagePath(path) ? Command($"Instalacija: {System.IO.Path.GetFileName(path)}", "install-file", path)
            : throw new ArgumentException($"nije instalacioni fajl: {path}", nameof(path));

    public async Task<IReadOnlyList<string>> ProgramsOfAsync(string package)
    {
        var result = await ProcessRunner.RunAsync(_dpkgQuery, ["-L", Checked(package)], 30, Locale);
        return result.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => DesktopFile().Match(line)).Where(m => m.Success)
            .Select(m => m.Groups[1].Value.Replace('/', '-')).ToList();
    }

    // puna putanja do postojećeg .deb fajla (apt bi sve drugo shvatio kao ime paketa ili opciju)
    private static bool IsPackagePath(string path) =>
        System.IO.Path.IsPathRooted(path) && path.EndsWith(".deb", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    // polja iz zapisa o paketu; redovi koji počinju razmakom nastavljaju prethodno polje
    private static Dictionary<string, string> Fields(string record)
    {
        var fields = new Dictionary<string, string>();
        var key = "";
        foreach (var line in record.Split('\n'))
        {
            if (line.StartsWith(' ') && key.Length > 0)
                fields[key] += "\n" + (line.Trim() == "." ? "" : line.Trim());
            else if (line.IndexOf(':') is > 0 and var colon)
            {
                key = line[..colon];
                fields.TryAdd(key, line[(colon + 1)..].Trim());
            }
        }

        return fields;
    }

    public async Task<IReadOnlyList<InstalledPackage>> ListInstalledAsync()
    {
        // ručno instalirani (apt-mark) koji su zaista na disku (dpkg-query), sa veličinom i kratkim opisom
        var manual = await ProcessRunner.RunAsync(_aptMark, ["showmanual"], 30, Locale);
        if (!manual.Ok) return [];

        var names = manual.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var result = await ProcessRunner.RunAsync(_dpkgQuery,
            ["-W", "-f", "${db:Status-Status}\t${Package}\t${Version}\t${Installed-Size}\t${binary:Summary}\n"], 30, Locale);
        return ParseInstalled(result.Output, names);
    }

    /// <summary>Redovi <c>stanje, ime, verzija, veličina u KiB, opis</c> razdvojeni tabulatorom; ostaju instalirani sa spiska <paramref name="manual"/>.</summary>
    public static IReadOnlyList<InstalledPackage> ParseInstalled(string output, IReadOnlySet<string> manual) =>
        output.Split('\n').Select(line => line.Split('\t'))
            .Where(p => p.Length == 5 && p[0] == "installed" && manual.Contains(p[1]))
            .Select(p => new InstalledPackage(p[1], p[4].Trim(), p[2], long.TryParse(p[3], CultureInfo.InvariantCulture, out var kb) ? kb : 0))
            .DistinctBy(p => p.Name).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();

    public Task<DateTime?> LastRefreshAsync()
    {
        // "apt update" piše u folder spiskova i u "partial" ispod njega: važi poslednja izmena
        DateTime? last = null;
        foreach (var path in new[] { _lists, Path.Combine(_lists, "partial") })
        {
            try
            {
                if (!Directory.Exists(path)) continue;

                var time = Directory.GetLastWriteTimeUtc(path);
                if (last is null || time > last) last = time;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // ne zna se
            }
        }

        return Task.FromResult(last);
    }

    public async Task<string?> RefreshQuietAsync()
    {
        // ista naredba kao dugme "Proveri"; polkit pravilo je dozvoljava bez lozinke, pa ne treba terminal
        var result = await ProcessRunner.RunAsync("pkexec", [Helper, "update"], 300, Locale);
        return result.Ok ? null : ProcessRunner.FirstLine(result);
    }

    public PackageCommand Refresh() => Command("Programi: osvežavanje spiska", "update");

    public PackageCommand Upgrade() => Command("Programi: nadogradnja", "upgrade");

    public PackageCommand Install(string name) => Command($"Programi: instalacija {name}", "install", Checked(name));

    public PackageCommand Remove(string name) => Command($"Programi: uklanjanje {name}", "remove", Checked(name));

    private static PackageCommand Command(string title, params string[] arguments) => new(title, "pkexec", [Helper, .. arguments]);

    // instalirani paketi: ime -> verzija (sve, ili samo traženi)
    private async Task<Dictionary<string, string>> InstalledAsync(string? only = null)
    {
        string[] args = ["-W", "-f", "${db:Status-Status}\t${Package}\t${Version}\n", .. only is null ? [] : new[] { only }];
        var result = await ProcessRunner.RunAsync(_dpkgQuery, args, 30, Locale);
        var installed = new Dictionary<string, string>();
        foreach (var line in result.Output.Split('\n'))
        {
            var parts = line.Split('\t');
            if (parts.Length == 3 && parts[0] == "installed") installed[parts[1]] = parts[2].Trim();
        }

        return installed;
    }

    /// <summary>Ime paketa po pravilima Debiana (ništa što bi program shvatio kao opciju ili putanju).</summary>
    private static string Checked(string name) =>
        PackageName().IsMatch(name) ? name : throw new ArgumentException($"neispravno ime paketa: {name}", nameof(name));

    [GeneratedRegex(@"^[a-z0-9][a-z0-9+.-]*$")]
    private static partial Regex PackageName();

    [GeneratedRegex(@"^Inst (?<name>\S+)(?: \[(?<old>[^\]]*)\])? \((?<new>\S+)", RegexOptions.Multiline)]
    private static partial Regex SimulatedInstall();

    [GeneratedRegex(@"(?:Pre-)?Depends: (\S+(?: \([^)]*\))?)")]
    private static partial Regex Missing();

    [GeneratedRegex(@"/share/applications/(.+)\.desktop$")]
    private static partial Regex DesktopFile();
}
