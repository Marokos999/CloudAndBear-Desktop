namespace CloudAndBear.Ui.Services;

/// <summary>
/// Štampači preko naredbi CUPS-a: <c>lpstat -e</c> (svi, i oni koje je CUPS sam našao na mreži), <c>lpstat -p</c> (stanje
/// podešenih), <c>lpstat -d</c> (podrazumevani), <c>lpoptions -d</c> (izbor podrazumevanog za ovog korisnika, bez lozinke)
/// i <c>lp</c> sa probnom stranom CUPS-a.
/// </summary>
public sealed class LinuxPrinterService(string lpstat = "lpstat", string lpoptions = "lpoptions", string lp = "lp",
    string testPage = "/usr/share/cups/data/testprint", string lpinfo = "/usr/sbin/lpinfo", string lpadmin = "/usr/sbin/lpadmin",
    string scanimage = "scanimage") : IPrinterService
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
    /// <summary><c>lpinfo -v</c>: uređaji na mreži i USB-u; goli nazivi pozadinskih programa ("network ipp") se preskaču.</summary>
    public async Task<IReadOnlyList<FoundPrinter>> FindAsync()
    {
        var result = await ProcessRunner.RunAsync(lpinfo, ["-v"], timeoutSeconds: 40, env: English);
        return result.Ok ? ParseDevices(result.Output) : [];
    }

    public static IReadOnlyList<FoundPrinter> ParseDevices(string output) => output
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(line => line.Split(' ', 2))
        .Where(parts => parts.Length == 2 && parts[1].Contains("://") && !parts[1].EndsWith("://"))
        .Select(parts => new FoundPrinter(DeviceTitle(parts[0], parts[1]), parts[1]))
        .DistinctBy(p => p.Uri)
        .OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
        .ToList();

    // dnssd://Brother%20HL-L2350DW._ipp._tcp.local/?uuid=... -> "Brother HL-L2350DW (mreža)"; usb://HP/LaserJet%201020?serial=... -> "HP LaserJet 1020 (USB)"
    private static string DeviceTitle(string kind, string uri)
    {
        var rest = Uri.UnescapeDataString(uri[(uri.IndexOf("://", StringComparison.Ordinal) + 3)..]);
        var cut = rest.IndexOf('?');
        if (cut >= 0) rest = rest[..cut];
        var service = rest.IndexOf("._", StringComparison.Ordinal);
        if (service >= 0) rest = rest[..service];
        rest = rest.Trim('/').Replace('/', ' ');
        return $"{rest} ({(uri.StartsWith("usb:") ? "USB" : kind == "network" ? "mreža" : kind)})";
    }

    /// <summary><c>lpinfo --make-and-model UPIT -m</c>: "ppd-ime Opis"; bez upita samo IPP Everywhere.</summary>
    public async Task<IReadOnlyList<PrinterDriver>> DriversAsync(string query)
    {
        if (query.Trim().Length < 2) return [PrinterDriver.Everywhere];

        var result = await ProcessRunner.RunAsync(lpinfo, ["--make-and-model", query.Trim(), "-m"], timeoutSeconds: 40, env: English);
        return result.Ok ? ParseDrivers(result.Output) : [PrinterDriver.Everywhere];
    }

    public static IReadOnlyList<PrinterDriver> ParseDrivers(string output) =>
    [
        PrinterDriver.Everywhere,
        .. output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ', 2))
            .Where(parts => parts.Length == 2 && parts[0] != PrinterDriver.EverywhereId)
            .Select(parts => new PrinterDriver(parts[0], parts[1].Trim()))
            .Take(60),
    ];

    /// <summary>Ime reda u CUPS-u: slova, cifre, crta i donja crta.</summary>
    public static string QueueName(string title)
    {
        var name = new string(title.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray()).Trim('_');
        while (name.Contains("__")) name = name.Replace("__", "_");
        return name.Length == 0 ? "Stampac" : name;
    }

    public static IReadOnlyList<string> AddArguments(string name, string uri, string driver) => ["-p", name, "-E", "-v", uri, "-m", driver];

    public async Task<string?> AddAsync(string name, string uri, string driver)
    {
        var result = await ProcessRunner.RunAsync(lpadmin, AddArguments(name, uri, driver), timeoutSeconds: 90, env: English);
        return result.Ok ? null : "Štampač nije dodat: " + Reason(result);
    }

    public async Task<string?> RemoveAsync(string name)
    {
        var result = await ProcessRunner.RunAsync(lpadmin, ["-x", name], timeoutSeconds: 30, env: English);
        return result.Ok ? null : "Štampač nije uklonjen: " + Reason(result);
    }

    // CUPS pušta samo članove grupe lpadmin da menjaju štampače
    private static string Reason(CommandResult result) =>
        result.ExitCode == -1 ? "CUPS nije instaliran."
        : (result.Error + result.Output).Contains("Forbidden", StringComparison.OrdinalIgnoreCase) || (result.Error + result.Output).Contains("Unauthorized", StringComparison.OrdinalIgnoreCase)
            ? "nalog nema pravo da menja štampače (treba da bude u grupi lpadmin)."
            : ProcessRunner.FirstLine(result);

    public async Task<string?> ScanAsync(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var result = await ProcessRunner.RunAsync(scanimage, ["--format=png", "--resolution", "300", "-o", path], timeoutSeconds: 180, env: English);
        if (result.Ok && File.Exists(path)) return null;

        return "Skeniranje nije uspelo: " + (result.ExitCode == -1 ? "program scanimage nije instaliran (paket sane-utils)."
            : (result.Error + result.Output).Contains("no SANE devices", StringComparison.OrdinalIgnoreCase) ? "nijedan skener nije nađen."
            : ProcessRunner.FirstLine(result));
    }
}
