using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Napajanje: crn ekran, mirovanje, poklopac i taster za napajanje. Desktop ih čita iz podešavanja svake sekunde.
public sealed partial class SettingsViewModel
{
    public sealed record LidChoice(string Title, LidAction Value);

    public sealed record ButtonChoice(string Title, PowerButtonAction Value);

    private PowerSettings Power => _settings.Current.PowerOrDefault();

    private void SetPower(Func<PowerSettings, PowerSettings> change, string property)
    {
        _settings.Update(s => s with { Power = change(s.PowerOrDefault()) });
        Raise(property);
    }

    /// <summary>Računar ima poklopac (laptop): bez njega se podešavanje poklopca ne prikazuje.</summary>
    public bool HasLid => _power.HasLid;

    // minuti za crn ekran i mirovanje (isti oblik kao za zaključavanje)
    public IReadOnlyList<LockChoice> ScreenOffChoices { get; } =
    [
        new("Nikad", 0),
        new("Posle 1 minuta", 1),
        new("Posle 2 minuta", 2),
        new("Posle 5 minuta", 5),
        new("Posle 10 minuta", 10),
        new("Posle 15 minuta", 15),
        new("Posle 30 minuta", 30),
    ];

    public IReadOnlyList<LockChoice> SuspendChoices { get; } =
    [
        new("Nikad", 0),
        new("Posle 5 minuta", 5),
        new("Posle 10 minuta", 10),
        new("Posle 15 minuta", 15),
        new("Posle 30 minuta", 30),
        new("Posle 1 sat", 60),
        new("Posle 2 sata", 120),
    ];

    public IReadOnlyList<LidChoice> LidChoices { get; } =
    [
        new("Mirovanje", LidAction.Suspend),
        new("Samo zaključaj ekran", LidAction.Lock),
        new("Ništa", LidAction.Nothing),
    ];

    public IReadOnlyList<ButtonChoice> ButtonChoices { get; } =
    [
        new("Pitaj da li da isključi", PowerButtonAction.Ask),
        new("Mirovanje", PowerButtonAction.Suspend),
        new("Ništa", PowerButtonAction.Nothing),
    ];

    public sealed record ProfileChoice(string Title, PowerProfile Value);

    private IPowerProfileService _profiles = new FakePowerProfileService { Available = false };
    private bool _hasProfile;
    private PowerProfile _profile = PowerProfile.Balanced;
    private string _profileProblem = "";

    /// <summary>Računar ima profile napajanja (tuned): bez njih se izbor ne prikazuje.</summary>
    public bool HasPowerProfile
    {
        get => _hasProfile;
        private set => Set(ref _hasProfile, value);
    }

    public IReadOnlyList<ProfileChoice> ProfileChoices { get; } =
    [
        new("Štednja", PowerProfile.Saver),
        new("Ravnoteža", PowerProfile.Balanced),
        new("Performanse", PowerProfile.Performance),
    ];

    /// <summary>Zašto profil nije promenjen (na primer nalog nema dozvolu); prazno kad je sve u redu.</summary>
    public string ProfileProblem
    {
        get => _profileProblem;
        private set
        {
            if (Set(ref _profileProblem, value)) Raise(nameof(HasProfileProblem));
        }
    }

    public bool HasProfileProblem => _profileProblem.Length > 0;

    public ProfileChoice SelectedProfile
    {
        get => ProfileChoices.First(c => c.Value == _profile);
        set
        {
            // posle povratka iz ovog upisa: izbor koji se odbije mora da se vrati, a vezivanje ne čita vrednost dok samo upisuje
            if (value is not null && value.Value != _profile) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = SetProfileAsync(value.Value));
        }
    }

    /// <summary>Čita profil iz sistema (i kad ga je promenilo nešto drugo, na primer brza podešavanja).</summary>
    public async Task RefreshProfileAsync()
    {
        var status = await _profiles.GetAsync();
        HasPowerProfile = status.Available;
        _profile = status.Profile;
        Raise(nameof(SelectedProfile));
    }

    private async Task SetProfileAsync(PowerProfile profile)
    {
        // izbor se prvo prihvati, pa ga odbijena promena vraća: vezivanje primećuje samo vrednost koja se razlikuje od prethodne
        _profile = profile;
        Raise(nameof(SelectedProfile));
        ProfileProblem = await _profiles.SetAsync(profile) ?? "";
        await RefreshProfileAsync();   // posle odbijene promene izbor se vraća na ono što stvarno važi
    }

    private static LockChoice Pick(IReadOnlyList<LockChoice> choices, int minutes) =>
        choices.FirstOrDefault(c => c.Minutes == minutes) ?? choices[0];

    public LockChoice SelectedScreenOff
    {
        get => Pick(ScreenOffChoices, Power.ScreenOffMinutes);
        set
        {
            if (value is not null) SetPower(p => p with { ScreenOffMinutes = value.Minutes }, nameof(SelectedScreenOff));
        }
    }

    public LockChoice SelectedSuspendOnBattery
    {
        get => Pick(SuspendChoices, Power.SuspendOnBatteryMinutes);
        set
        {
            if (value is not null) SetPower(p => p with { SuspendOnBatteryMinutes = value.Minutes }, nameof(SelectedSuspendOnBattery));
        }
    }

    public LockChoice SelectedSuspendOnPower
    {
        get => Pick(SuspendChoices, Power.SuspendOnPowerMinutes);
        set
        {
            if (value is not null) SetPower(p => p with { SuspendOnPowerMinutes = value.Minutes }, nameof(SelectedSuspendOnPower));
        }
    }

    public LidChoice SelectedLid
    {
        get => LidChoices.First(c => c.Value == Power.Lid);
        set
        {
            if (value is not null) SetPower(p => p with { Lid = value.Value }, nameof(SelectedLid));
        }
    }

    public ButtonChoice SelectedPowerButton
    {
        get => ButtonChoices.First(c => c.Value == Power.Button);
        set
        {
            if (value is not null) SetPower(p => p with { Button = value.Value }, nameof(SelectedPowerButton));
        }
    }
}
