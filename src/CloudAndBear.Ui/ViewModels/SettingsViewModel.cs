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
    private readonly IPowerHooks _power;

    public SettingsViewModel(ISettingsService settings, IKeyboardLayoutService keyboard, Action lockNow, ITimeService time,
        IPowerHooks? power = null, IDisplayService? display = null, Action? restartDesktop = null, Func<string>? unsavedWarning = null,
        IReadOnlyList<LayoutEntry>? layoutCatalog = null, IUserAdminService? users = null,
        Action<PackageCommand, Action>? runCommand = null, string hostname = "", ISecurityService? security = null,
        IPowerProfileService? profiles = null, IPrinterService? printers = null, IAudioService? audio = null)
    {
        InitPrinters(printers);
        InitSound(audio);
        _settings = settings;
        // način upotrebe monitora menja i Super+P
        settings.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Raise(nameof(MonitorUse));
            Raise(nameof(ScreenReader));   // menja ga i prečica Super+Alt+S
            RefreshPermissions();          // program je upravo tražio deljenje ili snimak
        });
        _profiles = profiles ?? _profiles;
        _ = RefreshProfileAsync();
        _settings = settings;
        _keyboard = keyboard;
        _catalog = layoutCatalog ?? [];
        RefreshLayouts();
        _users = users ?? _users;
        _runCommand = runCommand;
        _hostname = hostname;
        RefreshUsers();
        _security = security ?? _security;
        _ = RefreshSecurityAsync();
        _power = power ?? new NoPowerHooks();
        _restartDesktop = restartDesktop;
        _unsavedWarning = unsavedWarning;
        LoadDisplays(display ?? new NoDisplayService());
        LockNowCommand = new RelayCommand(lockNow);
        Time = new TimeViewModel(time);

        // raspored može da se promeni i sa tastature (Alt+Shift), na niti ulaza
        _keyboard.Changed += OnKeyboardChanged;
        _keyboard.LayoutsChanged += OnLayoutsChanged;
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

    /// <summary>Uključeni rasporedi (među njima se bira, a menja ih i Alt+Shift).</summary>
    public IReadOnlyList<LayoutChoice> LayoutChoices { get; private set; } = [];

    public ICommand LockNowCommand { get; }

    public TimeViewModel Time { get; }

    /// <summary>Spoljni monitor proširuje radnu površinu (inače prikazuje istu sliku).</summary>
    public bool ExtendDesktop
    {
        get => _settings.Current.ExtendDesktop;
        set
        {
            _settings.Update(s => s with { ExtendDesktop = value });
            Raise();
            Raise(nameof(MonitorUse));
        }
    }

    /// <summary>Programi crtaju preko grafičke kartice; isključuje se ako neki program posle toga ne pokazuje sliku.</summary>
    public bool AppGpu
    {
        get => _settings.Current.AppGpu;
        set
        {
            _settings.Update(s => s with { AppGpu = value });
            Raise();
        }
    }

    /// <summary>Boje naglaska, redom kao u izboru.</summary>
    public IReadOnlyList<string> AccentChoices { get; } = [.. AccentCatalog.Choices.Select(c => c.Title)];

    public int Accent
    {
        get => AccentCatalog.IndexOf(_settings.Current.Accent);
        set
        {
            if (value < 0 || value >= AccentCatalog.Choices.Count || value == Accent) return;

            _settings.Update(s => s with { Accent = AccentCatalog.Choices[value].Color });
            Raise();
        }
    }

    /// <summary>Načini upotrebe drugog monitora, redom kao u izboru (i na Super+P).</summary>
    public IReadOnlyList<string> MonitorUseChoices { get; } = DesktopViewModel.MonitorUseTitles;

    /// <summary>0 proširi, 1 dupliraj, 2 samo glavni ekran.</summary>
    public int MonitorUse
    {
        get => DesktopViewModel.MonitorUseOf(_settings.Current);
        set
        {
            if (value < 0 || value == MonitorUse) return;   // -1 stiže dok se izbor puni

            _settings.Update(s => DesktopViewModel.WithMonitorUse(s, value));
            Raise();
            Raise(nameof(ExtendDesktop));
        }
    }

    /// <summary>Monitor je iznad ili ispod ekrana računara (ne pored); "pre" (levo) tada znači iznad.</summary>
    public bool MonitorVertical
    {
        get => _settings.Current.MonitorVertical;
        set
        {
            _settings.Update(s => s with { MonitorVertical = value });
            Raise();
            Raise(nameof(MonitorSideText));
        }
    }

    public string MonitorSideText => MonitorVertical ? "Monitor je iznad ekrana računara (isključeno: ispod)" : "Monitor je levo od ekrana računara (isključeno: desno)";

    /// <summary>Mesto za vreme u kalendaru; prazno isključuje (tada se ništa ne šalje na internet).</summary>
    public string WeatherPlace
    {
        get => _settings.Current.WeatherPlace;
        set
        {
            var place = (value ?? "").Trim();
            if (place.Length > 60) place = place[..60];
            if (place == _settings.Current.WeatherPlace) return;

            _settings.Update(s => s with { WeatherPlace = place });
            Raise();
        }
    }

    /// <summary>Čitač ekrana: izgovara ono što dobije tastaturu, aktivni prozor i obaveštenja (traži paket espeak-ng).</summary>
    public bool ScreenReader
    {
        get => _settings.Current.ScreenReader;
        set
        {
            if (value == _settings.Current.ScreenReader) return;

            _settings.Update(s => s with { ScreenReader = value });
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

    /// <summary>Novi USB uređaji (osim tastature i miša) čekaju otključavanje dok je ekran zaključan.</summary>
    /// <summary>Pre gašenja i restarta se instaliraju nadogradnje koje čekaju (kao u RHEL-u i Windowsu).</summary>
    public bool UpdateOnShutdown
    {
        get => _settings.Current.UpdateOnShutdown;
        set
        {
            if (value == _settings.Current.UpdateOnShutdown) return;

            _settings.Update(s => s with { UpdateOnShutdown = value });
            Raise();
        }
    }

    /// <summary>Prozor se vidi samo u okruženju u kom je otvoren (kao radni prostori).</summary>
    public bool WindowsPerEnvironment
    {
        get => _settings.Current.WindowsPerEnvironment;
        set
        {
            if (value == _settings.Current.WindowsPerEnvironment) return;

            _settings.Update(s => s with { WindowsPerEnvironment = value });
            Raise();
        }
    }

    public bool UsbBlockWhenLocked
    {
        get => _settings.Current.UsbBlockWhenLocked;
        set
        {
            _settings.Update(s => s with { UsbBlockWhenLocked = value });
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
        get => LayoutChoices.FirstOrDefault(c => ReferenceEquals(c.Layout, _keyboard.Current)) ?? LayoutChoices[0];
        set
        {
            if (value is null) return;
            _keyboard.Select(value.Layout);
            Raise();
        }
    }

    public void Dispose()
    {
        _keyboard.Changed -= OnKeyboardChanged;
        _keyboard.LayoutsChanged -= OnLayoutsChanged;
    }

    private void OnKeyboardChanged() => Dispatcher.UIThread.Post(() => Raise(nameof(SelectedLayout)));

    private void OnLayoutsChanged() => Dispatcher.UIThread.Post(RefreshLayouts);
}
