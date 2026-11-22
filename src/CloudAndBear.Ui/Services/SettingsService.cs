using System.Text.Json;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Podešavanja u JSON fajlu (na uređaju /var/lib/cloudandbear/settings.json). Bez fajla se ništa ne pamti
/// (pregled na PC-u). Pokvaren ili nepostojeći fajl daje podrazumevana podešavanja.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string? _file;
    private DesktopSettings _current;

    public SettingsService(string? file = null)
    {
        _file = file;
        IsFirstRun = Environment.GetEnvironmentVariable("CLOUDANDBEAR_FIRSTRUN") == "1"
                     || (file is not null && !File.Exists(file));
        _current = Load();
    }

    public bool IsFirstRun { get; private set; }

    public void CompleteFirstRun()
    {
        IsFirstRun = false;
        Save();   // fajl postoji pa se ekran više ne prikazuje
    }

    /// <summary>Gde uređaj pamti podešavanja: systemd (StateDirectory=) javlja folder u STATE_DIRECTORY, inače /var/lib/cloudandbear.</summary>
    public static string DefaultFile() =>
        Path.Combine(Environment.GetEnvironmentVariable("STATE_DIRECTORY")?.Split(':')[0] ?? "/var/lib/cloudandbear", "settings.json");

    public DesktopSettings Current => _current;

    public event Action? Changed;

    public void Update(Func<DesktopSettings, DesktopSettings> change)
    {
        var next = Normalize(change(_current));
        if (next == _current) return;

        _current = next;
        Save();
        Changed?.Invoke();
    }

    private static DesktopSettings Normalize(DesktopSettings s) => s with { AutoLockMinutes = Math.Max(0, s.AutoLockMinutes) };

    private DesktopSettings Load()
    {
        if (_file is null) return new DesktopSettings();

        try
        {
            return Normalize(JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(_file)) ?? new DesktopSettings());
        }
        catch
        {
            return new DesktopSettings();
        }
    }

    private void Save()
    {
        if (_file is null) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_current, Json));
        }
        catch
        {
            // nema prava ili mesta: podešavanja važe do izlaska iz aplikacije
        }
    }
}
