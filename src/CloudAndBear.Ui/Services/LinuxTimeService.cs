namespace CloudAndBear.Ui.Services;

/// <summary>Datum i vreme preko <c>timedatectl</c>; korisniku desktopa promenu dozvoljava polkit pravilo.</summary>
public sealed class LinuxTimeService : ITimeService
{
    private static readonly Dictionary<string, string> Locale = new() { ["LC_ALL"] = "C.UTF-8" };

    private readonly string _timedatectl;

    public LinuxTimeService(string timedatectl = "timedatectl") => _timedatectl = timedatectl;

    public async Task<TimeStatus> GetAsync()
    {
        var result = await RunAsync(["show"]);
        if (!result.Ok) return TimeStatus.Unavailable(ProcessRunner.FirstLine(result));

        // redovi "Ime=vrednost"
        var values = result.Output.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0], p => p[1].Trim());
        return new TimeStatus(true, values.GetValueOrDefault("Timezone", ""),
            values.GetValueOrDefault("NTP") == "yes", values.GetValueOrDefault("NTPSynchronized") == "yes");
    }

    public async Task<IReadOnlyList<string>> ZonesAsync()
    {
        var result = await RunAsync(["list-timezones"]);
        return result.Ok ? result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
    }

    public async Task<string?> SetZoneAsync(string zone)
    {
        // samo zona sa spiska: ništa što bi program shvatio kao opciju
        if (!(await ZonesAsync()).Contains(zone)) return $"Nepoznata vremenska zona: {zone}.";

        var error = await ChangeAsync(["set-timezone", zone]);
        TimeZoneInfo.ClearCachedData();   // sat desktopa odmah pokazuje novo vreme
        return error;
    }

    public Task<string?> SetAutomaticAsync(bool automatic) => ChangeAsync(["set-ntp", automatic ? "true" : "false"]);

    private async Task<string?> ChangeAsync(string[] args)
    {
        var result = await RunAsync([.. args, "--no-ask-password"]);
        if (result.Ok) return null;

        var line = ProcessRunner.FirstLine(result);
        return line.Contains("authentication", StringComparison.OrdinalIgnoreCase) || line.Contains("Access denied", StringComparison.OrdinalIgnoreCase)
            ? "Nalog nema dozvolu da menja vreme."
            : line.Contains("NTP not supported") ? "Automatsko vreme nije dostupno (nema systemd-timesyncd)." : line;
    }

    private Task<CommandResult> RunAsync(string[] args) => ProcessRunner.RunAsync(_timedatectl, args, 20, Locale);
}
