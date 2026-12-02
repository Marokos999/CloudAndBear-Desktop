using System.Text.Json;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Podešavanja u JSON fajlu (na uređaju settings.json u folderu stanja, vidi <see cref="UserState"/>). Bez fajla se
/// ništa ne pamti (pregled na PC-u). Pokvaren ili nepostojeći fajl daje podrazumevana podešavanja.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string? _file;
    private readonly DesktopSettings _defaults;
    private DesktopSettings _current;

    /// <param name="defaults">Podešavanja dok fajl ne postoji (kao korisnik računara: zaključan pri pokretanju).</param>
    public SettingsService(string? file = null, DesktopSettings? defaults = null)
    {
        _file = file;
        _defaults = defaults ?? new DesktopSettings();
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

    /// <summary>Gde uređaj pamti podešavanja.</summary>
    public static string DefaultFile() => Path.Combine(UserState.Folder(), "settings.json");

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

    private static DesktopSettings Normalize(DesktopSettings s) => s with
    {
        AutoLockMinutes = Math.Max(0, s.AutoLockMinutes),
        Mouse = s.Mouse is { } mouse ? InputLimits.Normalize(mouse) : null,
        Touchpad = s.Touchpad is { } pad ? InputLimits.Normalize(pad) : null,
        Keys = s.Keys is { } keys ? InputLimits.Normalize(keys) : null,
        Power = s.Power is { } power ? PowerSettings.Normalize(power) : null,
        Display = s.Display is { } display ? DisplaySettings.Normalize(display) : null,
        Formats = s.Formats is { } formats ? FormatSettings.Normalize(formats) : null,
        Accessibility = s.Accessibility is { } accessibility ? AccessibilitySettings.Normalize(accessibility) : null,
    };

    private DesktopSettings Load()
    {
        if (_file is null) return _defaults;

        try
        {
            return Normalize(JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(_file)) ?? _defaults);
        }
        catch
        {
            return _defaults;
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
