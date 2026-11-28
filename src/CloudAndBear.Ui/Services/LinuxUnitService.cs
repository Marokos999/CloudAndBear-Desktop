using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Servisi preko <c>systemctl</c> (spisak u JSON-u) i dnevnici preko <c>journalctl</c> (korisnik desktopa je u grupi
/// <c>systemd-journal</c> preko dodatka servisu). Izmene idu u terminalu kroz <c>pkexec</c>, koji traži lozinku.
/// </summary>
public sealed partial class LinuxUnitService : IUnitService
{
    public const int LogLines = 300;

    private static readonly Dictionary<string, string> Locale = new() { ["LC_ALL"] = "C.UTF-8" };
    private static readonly string[] Verbs = ["start", "stop", "restart", "enable", "disable"];

    private readonly string _systemctl;
    private readonly string _journalctl;

    public LinuxUnitService(string systemctl = "systemctl", string journalctl = "journalctl")
    {
        _systemctl = systemctl;
        _journalctl = journalctl;
    }

    public async Task<(IReadOnlyList<ServiceUnit> Units, string? Error)> ListAsync()
    {
        var loaded = await ProcessRunner.RunAsync(_systemctl, ["list-units", "--type=service", "--all", "--output=json", "--no-pager"], env: Locale);
        if (!loaded.Ok) return ([], ProcessRunner.FirstLine(loaded));
        var files = await ProcessRunner.RunAsync(_systemctl, ["list-unit-files", "--type=service", "--output=json", "--no-pager"], env: Locale);

        try
        {
            var enabled = new Dictionary<string, string>();
            if (files.Ok)
                foreach (var file in Items(files.Output))
                    enabled[Path.GetFileName(Text(file, "unit_file"))] = Text(file, "state");

            var units = new Dictionary<string, ServiceUnit>();
            foreach (var unit in Items(loaded.Output))
            {
                var name = Text(unit, "unit");
                if (Text(unit, "load") == "not-found") continue;   // pomenut negde, a ne postoji
                units[name] = new ServiceUnit(name, Text(unit, "description"), Text(unit, "active"), Text(unit, "sub"),
                    enabled.GetValueOrDefault(name) ?? enabled.GetValueOrDefault(Template(name), ""));
            }

            // instalirani, a neučitani servisi (nisu pokretani); šabloni ("ime@.service") ne mogu sami da se pokrenu
            foreach (var (name, state) in enabled)
                if (!units.ContainsKey(name) && !name.Contains("@.", StringComparison.Ordinal) && state != "alias")
                    units[name] = new ServiceUnit(name, "", "inactive", "dead", state);

            return (units.Values.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList(), null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return ([], "izlaz programa systemctl nije razumljiv");
        }
    }

    public async Task<(string Text, string? Error)> LogAsync(string unit)
    {
        var result = await ProcessRunner.RunAsync(_journalctl,
            ["-u", Checked(unit), "-b", "-n", LogLines.ToString(), "--no-pager", "--no-hostname", "-o", "short"], env: Locale);
        if (result.Error.Contains("insufficient permissions") || result.Error.Contains("not seeing messages"))
            return ("", "nemaš pristup dnevniku (grupa systemd-journal)");
        if (!result.Ok) return ("", ProcessRunner.FirstLine(result));

        return result.Output is "" or "-- No entries --" ? ("", "nema zapisa od pokretanja računara") : (result.Output, null);
    }

    public PackageCommand Control(string verb, string unit)
    {
        if (!Verbs.Contains(verb)) throw new ArgumentException($"nepoznata radnja: {verb}", nameof(verb));
        if (verb is "stop" or "restart" or "disable" && ProtectedUnits.Contains(unit))
            throw new ArgumentException($"{unit} se ne dira iz desktopa", nameof(unit));

        // argumenti idu kao $1 i $2, ljuska ih ne tumači; posle uspeha se pokaže stanje.
        // Preko pkexec jer systemctl sam odustaje posle 25 s, i dok se lozinka još kuca.
        return new PackageCommand($"Servisi: {verb} {unit}", "/bin/sh",
            ["-c", "pkexec /usr/bin/systemctl \"$1\" \"$2\" && echo Gotovo. && systemctl --no-pager --lines=5 status \"$2\"", "sh", verb, Checked(unit)]);
    }

    private static string Checked(string unit) =>
        UnitName().IsMatch(unit) ? unit : throw new ArgumentException($"neispravno ime servisa: {unit}", nameof(unit));

    // "getty@tty1.service" -> "getty@.service"
    private static string Template(string unit)
    {
        var at = unit.IndexOf('@');
        return at < 0 ? unit : unit[..(at + 1)] + ".service";
    }

    private static List<JsonElement> Items(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9@_.:\\-]*\.service$")]
    private static partial Regex UnitName();
}
