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
