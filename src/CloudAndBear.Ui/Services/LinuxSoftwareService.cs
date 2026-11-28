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

    public LinuxSoftwareService(string aptGet = "apt-get", string aptCache = "apt-cache", string dpkgQuery = "dpkg-query")
    {
        _aptGet = aptGet;
        _aptCache = aptCache;
        _dpkgQuery = dpkgQuery;
    }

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

        var fields = new Dictionary<string, string>();
        var key = "";
        foreach (var line in result.Output.Split('\n'))
        {
            if (line.StartsWith(' ') && key.Length > 0)
                fields[key] += "\n" + (line.Trim() == "." ? "" : line.Trim());
            else if (line.IndexOf(':') is > 0 and var colon)
            {
                key = line[..colon];
                fields.TryAdd(key, line[(colon + 1)..].Trim());
            }
        }

        string Field(string field) => fields.GetValueOrDefault(field, "");
        long Number(string field) => long.TryParse(Field(field), CultureInfo.InvariantCulture, out var n) ? n : 0;

        var description = Field("Description-en") is { Length: > 0 } english ? english : Field("Description");
        var installed = (await InstalledAsync(name)).GetValueOrDefault(name, "");
        return new PackageDetails(name, Field("Version"), installed, description, Number("Size"), Number("Installed-Size"));
    }

    public async Task<PackagePlan> PlanAsync(string name, bool remove)
    {
        var result = await ProcessRunner.RunAsync(_aptGet, ["-s", remove ? "remove" : "install", Checked(name)], 60, Locale);
        if (!result.Ok)
        {
            var lines = (result.Output + "\n" + result.Error).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return new PackagePlan([], [], lines.FirstOrDefault(l => l.StartsWith("E:", StringComparison.Ordinal))?[2..].Trim()
                                          ?? ProcessRunner.FirstLine(result));
        }

        List<string> Changes(string verb) => result.Output.Split('\n')
            .Where(l => l.StartsWith(verb + " ", StringComparison.Ordinal))
            .Select(l => l.Split(' ')[1]).ToList();
        return new PackagePlan(Changes("Inst"), Changes("Remv"));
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
}
