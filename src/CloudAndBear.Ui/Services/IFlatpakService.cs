using System.Diagnostics;

namespace CloudAndBear.Ui.Services;

/// <summary>Program iz Flatpak izvora (Flathub).</summary>
public sealed record FlatpakApp(string Id, string Name, string Description, bool Installed);

/// <summary>
/// Flatpak kao drugi izvor programa (uzor: Discover i GNOME Software): pretraga na Flathub-u, instalacija i uklanjanje za
/// korisnika (<c>--user</c>, bez administratora). Radnje idu u prozor terminala, kao i za pakete.
/// </summary>
public interface IFlatpakService
{
    bool IsAvailable { get; }

    Task<IReadOnlyList<FlatpakApp>> SearchAsync(string query);

    Task<IReadOnlyList<FlatpakApp>> ListInstalledAsync();

    PackageCommand Install(string id);

    PackageCommand Remove(string id);
}

/// <summary>Izmišljen Flatpak za pregled i provere.</summary>
public sealed class FakeFlatpakService : IFlatpakService
{
    public bool IsAvailable { get; set; }

    public List<FlatpakApp> Catalog { get; } = [];

    public HashSet<string> InstalledIds { get; } = [];

    public Task<IReadOnlyList<FlatpakApp>> SearchAsync(string query) => Task.FromResult<IReadOnlyList<FlatpakApp>>(
        Catalog.Where(a => a.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || a.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(a => a with { Installed = InstalledIds.Contains(a.Id) }).ToList());

    public Task<IReadOnlyList<FlatpakApp>> ListInstalledAsync() => Task.FromResult<IReadOnlyList<FlatpakApp>>(
        Catalog.Where(a => InstalledIds.Contains(a.Id)).Select(a => a with { Installed = true }).ToList());

    public PackageCommand Install(string id) => new("Instalacija " + id, "flatpak", ["install", id]);

    public PackageCommand Remove(string id) => new("Uklanjanje " + id, "flatpak", ["uninstall", id]);

    /// <summary>Kao da je radnja u terminalu završena.</summary>
    public void Apply(PackageCommand command)
    {
        if (command.Arguments[0] == "install") InstalledIds.Add(command.Arguments[^1]);
        else InstalledIds.Remove(command.Arguments[^1]);
    }
}

/// <summary>Flatpak preko programa <c>flatpak</c>; Flathub se dodaje za korisnika pri prvoj instalaciji.</summary>
public sealed class LinuxFlatpakService(string program = "/usr/bin/flatpak") : IFlatpakService
{
    public const string FlathubUrl = "https://dl.flathub.org/repo/flathub.flatpakrepo";

    public bool IsAvailable => File.Exists(program);

    /// <summary>Redovi ispisa sa kolonama razdvojenim tabulatorom: oznaka, naziv, opis.</summary>
    public static IReadOnlyList<FlatpakApp> Parse(string output, bool installed, IReadOnlySet<string>? installedIds = null)
    {
        var apps = new List<FlatpakApp>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\t');
            // oznaka programa ima bar dve tačke (org.mozilla.firefox); poruka "No matches found" nema
            if (parts.Length < 2 || parts[0].Count(c => c == '.') < 2 || parts[0].Contains(' ')) continue;

            apps.Add(new FlatpakApp(parts[0].Trim(), parts[1].Trim(), parts.Length > 2 ? parts[2].Trim() : "",
                installed || installedIds?.Contains(parts[0].Trim()) == true));
        }

        return apps;
    }

    /// <summary>Oznaka programa sme da ima samo slova, cifre, tačke, crtice i donje crte (ide u naredbu).</summary>
    public static bool IsValidId(string id) => id.Length is > 2 and < 200 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') && id.Contains('.');

    public async Task<IReadOnlyList<FlatpakApp>> SearchAsync(string query)
    {
        if (!IsAvailable || query.Trim().Length < 2) return [];

        var installed = (await ListInstalledAsync()).Select(a => a.Id).ToHashSet();
        return Parse(await RunAsync(["search", "--columns=application,name,description", "--", query.Trim()]), false, installed);
    }

    public async Task<IReadOnlyList<FlatpakApp>> ListInstalledAsync() =>
        IsAvailable ? Parse(await RunAsync(["list", "--app", "--columns=application,name,description"]), true) : [];

    // izvor Flathub se dodaje za korisnika ako ga nema, pa instalacija; sve u jednom prozoru terminala
    public PackageCommand Install(string id) => new("Instalacija " + id, "/bin/sh",
    [
        "-c", $"{program} remote-add --user --if-not-exists flathub {FlathubUrl} && {program} install --user -y flathub \"$1\"", "flatpak-install",
        IsValidId(id) ? id : "",
    ]);

    public PackageCommand Remove(string id) => new("Uklanjanje " + id, program, ["uninstall", "--user", "-y", "--", IsValidId(id) ? id : ""]);

    private async Task<string> RunAsync(IReadOnlyList<string> arguments)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            await error;
            return process.ExitCode == 0 ? await output : "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return "";
        }
    }
}
