namespace CloudAndBear.Ui.Services;

/// <summary>
/// Profili napajanja preko <c>tuned</c>-a (dolazi sa paketom <c>cloudandbear-tools</c>): štednja je profil <c>powersave</c>,
/// ravnoteža <c>balanced</c>, a puna snaga <c>throughput-performance</c>. Promenu korisniku desktopa dozvoljava polkit pravilo
/// (<c>com.redhat.tuned.switch_profile</c>). Bez <c>tuned-adm</c> ili dok servis ne radi profila nema.
/// </summary>
public sealed class LinuxPowerProfileService : IPowerProfileService
{
    private static readonly Dictionary<string, string> Locale = new() { ["LC_ALL"] = "C.UTF-8" };

    private readonly string _tunedAdm;

    public LinuxPowerProfileService(string tunedAdm = "tuned-adm") => _tunedAdm = tunedAdm;

    /// <summary>Naziv profila u tuned-u.</summary>
    public static string TunedName(PowerProfile profile) => profile switch
    {
        PowerProfile.Saver => "powersave",
        PowerProfile.Performance => "throughput-performance",
        _ => "balanced",
    };

    /// <summary>
    /// Profil iz ispisa <c>tuned-adm active</c> ("Current active profile: balanced"). Profili koje desktop ne nudi (na primer
    /// <c>virtual-guest</c>) se prikazuju kao ravnoteža; null kad profila nema ("No current active profile.").
    /// </summary>
    public static PowerProfile? Parse(string output)
    {
        var line = output.Split('\n').FirstOrDefault(l => l.StartsWith("Current active profile:", StringComparison.Ordinal));
        if (line is null) return null;

        var name = line[(line.IndexOf(':') + 1)..].Trim();
        if (name.Length == 0) return null;
        if (name.Contains("powersave", StringComparison.Ordinal)) return PowerProfile.Saver;
        return name.Contains("performance", StringComparison.Ordinal) ? PowerProfile.Performance : PowerProfile.Balanced;
    }

    public async Task<PowerProfileStatus> GetAsync()
    {
        // bez tuned-a (ProcessRunner tada vraća grešku) ili dok servis ne radi profila nema
        var result = await ProcessRunner.RunAsync(_tunedAdm, ["active"], 10, Locale);
        return result.Ok && Parse(result.Output) is { } profile ? new PowerProfileStatus(true, profile) : new PowerProfileStatus(false);
    }

    public async Task<string?> SetAsync(PowerProfile profile)
    {
        var result = await ProcessRunner.RunAsync(_tunedAdm, ["profile", TunedName(profile)], 30, Locale);
        if (result.Ok) return null;

        var text = result.Output + "\n" + result.Error;
        return text.Contains("authoriz", StringComparison.OrdinalIgnoreCase) || text.Contains("denied", StringComparison.OrdinalIgnoreCase)
               || text.Contains("permission", StringComparison.OrdinalIgnoreCase)
            ? "Nalog nema dozvolu da menja profil napajanja."
            : ProcessRunner.FirstLine(result);
    }
}
