using System.Text.Json;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Gde desktop pamti stanje (podešavanja, raspored tastature). Radi na dva načina: kao <b>korisnik računara</b> (stanje u
/// <c>~/.config/cloudandbear</c>, uređaj sa nalogom iz grupe sudo) ili kao sistemski nalog <c>cloudandbear</c> (živi sistem;
/// stanje u <c>/var/lib/cloudandbear</c>, folder koji javlja systemd).
/// </summary>
public static class UserState
{
    public const string ServiceDirectory = "/var/lib/cloudandbear";

    /// <summary>Da li desktop radi kao korisnik računara, a ne kao sistemski nalog.</summary>
    public static bool IsUserSession(Func<string, string?> env) =>
        string.IsNullOrEmpty(env("STATE_DIRECTORY")) && env("HOME") is { Length: > 0 } home && home != ServiceDirectory;

    public static string Folder(Func<string, string?> env)
    {
        // systemd (StateDirectory=) javlja folder sistemskog naloga
        if (env("STATE_DIRECTORY") is { Length: > 0 } state) return state.Split(':')[0];
        if (!IsUserSession(env)) return ServiceDirectory;

        var config = env("XDG_CONFIG_HOME") is { Length: > 0 } xdg ? xdg : env("HOME") + "/.config";
        return config + "/cloudandbear";
    }

    public static string Folder() => Folder(Environment.GetEnvironmentVariable);

    /// <summary>
    /// Prvi put kao korisnik: preuzima podešavanja i raspored tastature iz ranijeg sistemskog naloga, uz "zaključan pri
    /// pokretanju" (od sada se na ekranu vide korisnikovi fajlovi, pa se pri dizanju traži njegova lozinka).
    /// </summary>
    public static void Adopt(string userFolder, string serviceFolder)
    {
        try
        {
            var target = Path.Combine(userFolder, "settings.json");
            var source = Path.Combine(serviceFolder, "settings.json");
            if (File.Exists(target) || !File.Exists(source)) return;

            var settings = JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(source)) ?? new DesktopSettings();
            Directory.CreateDirectory(userFolder);

            var layout = Path.Combine(serviceFolder, "layout");
            if (File.Exists(layout) && !File.Exists(Path.Combine(userFolder, "layout")))
                File.WriteAllText(Path.Combine(userFolder, "layout"), File.ReadAllText(layout));

            File.WriteAllText(target, JsonSerializer.Serialize(settings with { LockOnStart = true }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // bez prenosa: prikazuje se ekran prvog pokretanja
        }
    }
}
