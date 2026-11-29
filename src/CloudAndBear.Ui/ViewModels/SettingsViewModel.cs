using System.Windows.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Podešavanja: pozadina, miš, dodirna tabla, tastatura, zaključavanje ekrana, datum i vreme. Svaka promena se odmah primenjuje.</summary>
public sealed partial class SettingsViewModel : ViewModelBase, IDisposable
{
    public sealed record LockChoice(string Title, int Minutes);

    public sealed record LayoutChoice(string Title, KeyboardLayout Layout);

    private readonly ISettingsService _settings;
    private readonly IKeyboardLayoutService _keyboard;

    public SettingsViewModel(ISettingsService settings, IKeyboardLayoutService keyboard, Action lockNow, ITimeService time)
    {
        _settings = settings;
        _keyboard = keyboard;
        LockNowCommand = new RelayCommand(lockNow);
        Time = new TimeViewModel(time);

        // raspored može da se promeni i sa tastature (Alt+Shift), na niti ulaza
        _keyboard.Changed += OnKeyboardChanged;
    }

    public IReadOnlyList<LockChoice> LockChoices { get; } =
    [
        new("Nikad", 0),
        new("Posle 5 minuta", 5),
        new("Posle 10 minuta", 10),
        new("Posle 15 minuta", 15),
        new("Posle 30 minuta", 30),
    ];

    /// <summary>Rasporedi tastature sa nazivima (isti spisak koristi i ekran prvog pokretanja).</summary>
    public static IReadOnlyList<LayoutChoice> AllLayoutChoices { get; } =
    [
        new("Američka (US)", KeyboardLayout.Us),
        new("Srpska latinica (SR)", KeyboardLayout.Serbian),
        new("Američka sa srpskim slovima (SR-US)", KeyboardLayout.SerbianUs),
    ];

    public IReadOnlyList<LayoutChoice> LayoutChoices => AllLayoutChoices;

    public ICommand LockNowCommand { get; }

    public TimeViewModel Time { get; }

    public bool AnimatedWallpaper
    {
        get => _settings.Current.AnimatedWallpaper;
        set
        {
            _settings.Update(s => s with { AnimatedWallpaper = value });
            Raise();
        }
    }

    /// <summary>Animacija stoji dok računar radi na bateriji.</summary>
    public bool PauseOnBattery
    {
        get => _settings.Current.PauseWallpaperOnBattery;
        set
        {
            _settings.Update(s => s with { PauseWallpaperOnBattery = value });
            Raise();
        }
    }

    /// <summary>Spoljni monitor proširuje radnu površinu (inače prikazuje istu sliku).</summary>
    public bool ExtendDesktop
    {
        get => _settings.Current.ExtendDesktop;
        set
        {
            _settings.Update(s => s with { ExtendDesktop = value });
            Raise();
        }
    }

    public bool MonitorOnLeft
    {
        get => _settings.Current.MonitorOnLeft;
        set
        {
            _settings.Update(s => s with { MonitorOnLeft = value });
            Raise();
        }
    }

    public bool LockOnStart
    {
        get => _settings.Current.LockOnStart;
        set
        {
            _settings.Update(s => s with { LockOnStart = value });
            Raise();
        }
    }

    public LockChoice SelectedLock
    {
        get => LockChoices.FirstOrDefault(c => c.Minutes == _settings.Current.AutoLockMinutes) ?? LockChoices[0];
        set
        {
            if (value is null) return;
            _settings.Update(s => s with { AutoLockMinutes = value.Minutes });
            Raise();
        }
    }

    public LayoutChoice SelectedLayout
    {
        get => LayoutChoices.First(c => ReferenceEquals(c.Layout, _keyboard.Current));
        set
        {
            if (value is null) return;
            _keyboard.Select(value.Layout);
            Raise();
        }
    }

    public void Dispose() => _keyboard.Changed -= OnKeyboardChanged;

    private void OnKeyboardChanged() => Dispatcher.UIThread.Post(() => Raise(nameof(SelectedLayout)));
}
