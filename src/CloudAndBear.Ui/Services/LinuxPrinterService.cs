namespace CloudAndBear.Ui.Services;

/// <summary>
/// Štampači preko naredbi CUPS-a: <c>lpstat -e</c> (svi, i oni koje je CUPS sam našao na mreži), <c>lpstat -p</c> (stanje
/// podešenih), <c>lpstat -d</c> (podrazumevani), <c>lpoptions -d</c> (izbor podrazumevanog za ovog korisnika, bez lozinke)
/// i <c>lp</c> sa probnom stranom CUPS-a.
/// </summary>
public sealed class LinuxPrinterService(string lpstat = "lpstat", string lpoptions = "lpoptions", string lp = "lp",
    string testPage = "/usr/share/cups/data/testprint") : IPrinterService
{
    // poruke na engleskom, da se stanje može pročitati bez obzira na jezik sistema
    private static readonly Dictionary<string, string> English = new() { ["LC_ALL"] = "C" };

    public async Task<PrinterState> GetAsync()
    {
        var names = await ProcessRunner.RunAsync(lpstat, ["-e"], timeoutSeconds: 15, env: English);
        if (names.ExitCode == -1) return PrinterState.Unavailable("Štampa nije instalirana (CUPS).");
        if (!names.Ok && names.Output.Trim().Length == 0)
            return names.Error.Contains("No destinations", StringComparison.OrdinalIgnoreCase)
                ? new PrinterState(true, [])
                : PrinterState.Unavailable("Servis za štampu ne radi: " + ProcessRunner.FirstLine(names));

        var status = await ProcessRunner.RunAsync(lpstat, ["-p"], timeoutSeconds: 15, env: English);
        var standard = await ProcessRunner.RunAsync(lpstat, ["-d"], timeoutSeconds: 15, env: English);
        return new PrinterState(true, Parse(names.Output, status.Output, standard.Output));
    }

    /// <summary>Spaja izlaze <c>lpstat -e</c>, <c>lpstat -p</c> i <c>lpstat -d</c>.</summary>
    public static IReadOnlyList<Printer> Parse(string names, string status, string standard)
    {
        var defaultName = standard.Split(':', 2) is [_, var value] ? value.Trim() : "";
        var states = new Dictionary<string, string>();
        foreach (var line in status.Split('\n'))
        {
            // printer HP_LaserJet is idle.  enabled since ... | printer X now printing X-12. | printer X disabled since ...
            var parts = line.Trim().Split(' ', 3);
            if (parts.Length < 3 || parts[0] != "printer") continue;

            states[parts[1]] = parts[2] switch
            {
                var rest when rest.StartsWith("is idle") => "spreman",
                var rest when rest.StartsWith("now printing") => "štampa",
                var rest when rest.StartsWith("disabled") => "zaustavljen",
                _ => "nepoznato stanje",
            };
        }

        return names.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => new Printer(name, name == defaultName, states.GetValueOrDefault(name, "na mreži")))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<string?> SetDefaultAsync(string name)
    {
        var result = await ProcessRunner.RunAsync(lpoptions, ["-d", name], timeoutSeconds: 15, env: English);
        return result.Ok ? null : "Podrazumevani štampač nije promenjen: " + ProcessRunner.FirstLine(result);
    }

    public async Task<string?> TestPageAsync(string name)
    {
        var result = await ProcessRunner.RunAsync(lp, ["-d", name, testPage], timeoutSeconds: 30, env: English);
        return result.Ok ? null : "Probna strana nije poslata: " + ProcessRunner.FirstLine(result);
    }
}
