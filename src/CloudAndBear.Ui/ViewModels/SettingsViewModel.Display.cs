using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Ekran: razmera celog desktopa (odmah), rezolucija i osvežavanje ekrana računara (posle ponovnog pokretanja desktopa)
// i spoljnog monitora (odmah). Spisak ekrana se čita kad se prozor otvori.
public sealed partial class SettingsViewModel
{
    public sealed record ScaleChoice(string Title, int Percent);

    /// <param name="Key">Ključ načina (<see cref="DisplayMode.Key"/>), a null je "preporučeni".</param>
    public sealed record ModeChoice(string Title, string? Key);

    private DisplayOutput? _panel;
    private DisplayOutput? _monitor;
    private readonly Action? _restartDesktop;
    private readonly Func<string>? _unsavedWarning;
    private bool _restartPending;

    private DisplaySettings Display => _settings.Current.DisplayOrDefault();

    private void SetDisplay(Func<DisplaySettings, DisplaySettings> change, string property)
    {
        _settings.Update(s => s with { Display = change(s.DisplayOrDefault()) });
        Raise(property);
    }

    public IReadOnlyList<ScaleChoice> ScaleChoices { get; } =
        [.. Enumerable.Range(0, (DisplaySettings.MaxScale - DisplaySettings.MinScale) / DisplaySettings.ScaleStep + 1)
            .Select(i => DisplaySettings.MinScale + i * DisplaySettings.ScaleStep)
            .Select(percent => new ScaleChoice($"{percent} %", percent))];

    public ScaleChoice SelectedScale
    {
        get => ScaleChoices.FirstOrDefault(c => c.Percent == Display.ScalePercent) ?? ScaleChoices[0];
        set
        {
            if (value is not null) SetDisplay(d => d with { ScalePercent = value.Percent }, nameof(SelectedScale));
        }
    }

    // ---- ekran računara ----

    /// <summary>Ekran računara nudi više od jednog načina rada.</summary>
    public bool HasPanelModes => _panel is { Modes.Count: > 1 };

    public string PanelName => _panel?.Name ?? "";

    public IReadOnlyList<ModeChoice> PanelModeChoices { get; private set; } = [];

    public ModeChoice SelectedPanelMode
    {
        get => PickMode(PanelModeChoices, Display.PanelMode);
        set
        {
            if (value is null) return;

            SetDisplay(d => d with { PanelMode = value.Key }, nameof(SelectedPanelMode));
            Raise(nameof(PanelRestartNeeded));
            if (!PanelRestartNeeded) RestartPending = false;
        }
    }

    /// <summary>Izabran je drugi način nego što sada radi: važi tek posle ponovnog pokretanja desktopa.</summary>
    public bool PanelRestartNeeded =>
        _panel is { Current: { } current } panel && (Display.PanelMode ?? Preferred(panel)?.Key ?? current) != current;

    public string PanelNow => _panel?.Current is { } current && DisplayMode.TryParse(current, out var mode) ? $"Sada: {mode.Title}" : "";

    public bool RestartPending
    {
        get => _restartPending;
        private set
        {
            if (Set(ref _restartPending, value)) Raise(nameof(RestartQuestion));
        }
    }

    public string RestartQuestion =>
        $"{_unsavedWarning?.Invoke()} Ponovo pokrenuti desktop? Otvoreni prozori se zatvaraju.".TrimStart();

    public ICommand AskRestartCommand => new RelayCommand(() => RestartPending = true);

    public ICommand CancelRestartCommand => new RelayCommand(() => RestartPending = false);

    public ICommand ConfirmRestartCommand => new RelayCommand(() =>
    {
        RestartPending = false;
        _restartDesktop?.Invoke();
    });

    // ---- spoljni monitor ----

    public bool HasMonitor => _monitor is not null;

    public string MonitorName => _monitor?.Name ?? "";

    public IReadOnlyList<ModeChoice> MonitorModeChoices { get; private set; } = [];

    public ModeChoice SelectedMonitorMode
    {
        get => PickMode(MonitorModeChoices, Display.MonitorMode);
        set
        {
            if (value is not null) SetDisplay(d => d with { MonitorMode = value.Key }, nameof(SelectedMonitorMode));
        }
    }

    private static DisplayMode? Preferred(DisplayOutput output) =>
        output.Modes.Count == 0 ? null : output.Modes.FirstOrDefault(m => m.Preferred) is { Width: > 0 } preferred ? preferred : output.Modes[0];

    private static ModeChoice PickMode(IReadOnlyList<ModeChoice> choices, string? key) =>
        choices.FirstOrDefault(c => c.Key == key) ?? (choices.Count > 0 ? choices[0] : new ModeChoice("", null));

    // preporučeni način prvi (bez ključa), pa ostali od najveće rezolucije i najvećeg osvežavanja
    private static IReadOnlyList<ModeChoice> ModeChoicesOf(DisplayOutput? output)
    {
        if (output is null || Preferred(output) is not { } preferred) return [];

        var others = output.Modes
            .Where(m => m.Key != preferred.Key)
            .OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.Hz)
            .Select(m => new ModeChoice(m.Title, m.Key));
        return [new ModeChoice($"{preferred.Title} (preporučeno)", null), .. others];
    }

    private void LoadDisplays(IDisplayService display)
    {
        var outputs = display.Outputs();
        var panel = outputs.FirstOrDefault(o => o.IsInternal);
        var monitor = outputs.FirstOrDefault(o => !o.IsInternal);
        PanelModeChoices = ModeChoicesOf(panel);
        MonitorModeChoices = ModeChoicesOf(monitor);
        (_panel, _monitor) = (panel, monitor);
    }
}
