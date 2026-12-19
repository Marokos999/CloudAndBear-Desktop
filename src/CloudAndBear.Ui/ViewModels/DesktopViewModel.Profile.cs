using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Profil napajanja u brzim podešavanjima (uzor: GNOME i Plasma): dugme u podnožju pokazuje profil koji važi, a klik prelazi
/// na sledeći (štednja, ravnoteža, performanse). Isti izbor je u Podešavanjima, kartica Napajanje.
/// </summary>
public sealed partial class DesktopViewModel
{
    private bool _hasPowerProfile;
    private PowerProfile _powerProfile = PowerProfile.Balanced;

    public ICommand CyclePowerProfileCommand { get; private set; } = null!;

    /// <summary>Računar ima profile napajanja (tuned); bez njih dugmeta nema.</summary>
    public bool HasPowerProfile
    {
        get => _hasPowerProfile;
        private set => Set(ref _hasPowerProfile, value);
    }

    public PowerProfile PowerProfile
    {
        get => _powerProfile;
        private set
        {
            if (!Set(ref _powerProfile, value)) return;

            Raise(nameof(PowerProfileTitle));
            Raise(nameof(IsProfileSaver));
            Raise(nameof(IsProfilePerformance));
        }
    }

    public string PowerProfileTitle => ProfileTitle(_powerProfile);

    public bool IsProfileSaver => _powerProfile == PowerProfile.Saver;

    public bool IsProfilePerformance => _powerProfile == PowerProfile.Performance;

    public static string ProfileTitle(PowerProfile profile) => profile switch
    {
        PowerProfile.Saver => "Štednja",
        PowerProfile.Performance => "Performanse",
        _ => "Ravnoteža",
    };

    private void InitProfile()
    {
        CyclePowerProfileCommand = new AsyncRelayCommand(CyclePowerProfileAsync);
        // profil može da promeni i nešto drugo (Podešavanja, tuned-adm u terminalu): čita se kad se brza podešavanja otvore
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OpenFlyout) && OpenFlyout == PanelFlyout.Quick) _ = RefreshPowerProfileAsync();
        };
        _ = RefreshPowerProfileAsync();
    }

    public async Task RefreshPowerProfileAsync()
    {
        var status = await Services.Profiles.GetAsync();
        HasPowerProfile = status.Available;
        PowerProfile = status.Profile;
    }

    /// <summary>Sledeći profil: štednja, ravnoteža, performanse, pa opet štednja. Odbijena promena se javlja obaveštenjem.</summary>
    public async Task CyclePowerProfileAsync()
    {
        var next = _powerProfile switch
        {
            PowerProfile.Saver => PowerProfile.Balanced,
            PowerProfile.Balanced => PowerProfile.Performance,
            _ => PowerProfile.Saver,
        };
        var error = await Services.Profiles.SetAsync(next);
        if (!string.IsNullOrEmpty(error)) Notify(error);
        await RefreshPowerProfileAsync();
    }
}
