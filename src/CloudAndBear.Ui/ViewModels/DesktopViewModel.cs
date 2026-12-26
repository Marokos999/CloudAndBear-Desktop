using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Ceo desktop: prozori, pokretač i sat na traci (traka i ono iznad nje su u drugom delu klase).</summary>
public sealed partial class DesktopViewModel : ViewModelBase
{
    private const double KeyboardStep = 32;

    private List<AppEntryViewModel> _entries = [];
    private readonly List<AppEntryViewModel> _builtIn;
    private IReadOnlyList<ExternalProgram>? _programs;
    private int _zCounter;
    // radna površina glavnog ekrana: ono što ostaje između pilula (gore status, levo okruženja, dole programi); dok je pogled
    // ne izmeri, ceo ekran
    private double _workX;
    private double _workY;
    private double _workWidth = 1280;
    private double _workHeight = 720;
    private double _screenWidth = 1280;
    private double _screenHeight = 720;
    private ScreenLayout? _screens;
    private bool _onSecondScreen;
    private double _panelHeight = 48;   // traka drugog ekrana (ceo red, kao u Windows-u); javlja je pogled
    private bool _isLauncherOpen;
    private string _launcherQuery = "";
    private string _clockText = "";
    private string _dateText = "";
    private string _notice = "";
    private bool _isNoticeVisible;
    private readonly DispatcherTimer _noticeTimer = new();
    private string? _powerPending;
    private string _batteryText = "";
    private int _batteryPercent = 100;
    private bool _isCharging;
    private bool _onBattery;
    private NetworkStatus _networkStatus = NetworkStatus.Unknown("stanje se učitava");
    private bool _readingNetwork;
    private bool _readNetworkAgain;
    private AudioState _audio = AudioState.Unavailable("zvuk se učitava");
    private int? _wantedVolume;
    private Task _applyingVolume = Task.CompletedTask;
    private BrightnessState _brightness = BrightnessState.Unavailable("");
    private int _tick;
    private DateTime _lastActivity = DateTime.UtcNow;
    private string _clockDateText = "";

    public DesktopViewModel(DesktopServices services)
    {
        Services = services;
        Lock = new LockViewModel(services.Auth);
        Lock.Unlocked += () => ActiveWindow?.RequestFocus();
        Lock.Unlocked += () => IsSwitchOpen = false;
        LockCommand = new AsyncRelayCommand(LockAsync);

        FirstRun = new FirstRunViewModel(services.Account, services.Keyboard, services.Settings, () => OpenApp("Mreža"));
        FirstRun.Finished += () =>
        {
            ActiveWindow?.RequestFocus();
            // "zaključan pri pokretanju" važi i posle prvog pokretanja: prvi ulazak traži lozinku
            if (services.Settings.Current.LockOnStart) _ = LockAsync();
        };

        // prozori i traka se sakrivaju dok je ekran zaključan ili traje prvo pokretanje
        Lock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LockViewModel.IsLocked)) RaiseCovered();
            if (e.PropertyName == nameof(LockViewModel.IsLocked)) _ = Services.UsbLock.SetAsync(Lock.IsLocked && Services.Settings.Current.UsbBlockWhenLocked);   // novi USB uređaji čekaju otključavanje
        };
        FirstRun.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FirstRunViewModel.IsActive)) RaiseCovered();
        };

        _noticeTimer.Tick += (_, _) => DismissNotice();

        // obaveštenja spoljnih programa (Firefox, pošta) postaju obaveštenja desktopa; stižu sa pozadinske niti
        services.AppNotifications.Received += notification => Dispatcher.UIThread.Post(() =>
        {
            if (notification.ToText() is { Length: > 0 } text) Notify(text, background: true);
        });
        services.AppNotifications.Start();
        StartScreenShare(services);   // pre portala: deljenje ide preko iste veze
        // programi traže snimak ekrana preko portala; pravi ga nit prikaza
        services.ScreenshotPortal.Start((app, interactive) => Dispatcher.UIThread.InvokeAsync(() => PortalScreenshotAsync(app, interactive)));
        RestartCommand = new RelayCommand(() => PowerPending = "restart");
        ShutdownCommand = new RelayCommand(() => PowerPending = "shutdown");
        ConsoleCommand = new RelayCommand(() => PowerPending = "console");
        CancelPowerCommand = new RelayCommand(() => PowerPending = null);
        ConfirmPowerCommand = new AsyncRelayCommand(ConfirmPowerAsync);
        OpenNetworkCommand = new RelayCommand(() => OpenFromFlyout("Mreža"));
        OpenSystemCommand = new RelayCommand(() => OpenFromFlyout("Sistem"));
        Usb = new UsbViewModel(services.Usb, () => !IsCovered, UsbNotify, OpenFolder);
        Usb.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(UsbViewModel.HasDrives)) return;
            if (!Usb.HasDrives) IsUsbOpen = false;
            Raise(nameof(HasOverflow));
        };
        MuteCommand = new AsyncRelayCommand(ToggleMuteAsync);
        CreateTaskbar();

        // terminal kao korisnik sa sudo: "su" pita za njegovu lozinku, pa je u njemu sve što i u konzoli
        var admin = services.Account.AdminUser;
        AppInfo[] asAdmin = admin is null ? [] :
        [
            // ime naloga nije u nazivu, da pretraga pokretača po slovima ne nalazi i njega
            new("Terminal (sudo)", Icons.Terminal, () => new TerminalViewModel(services.Terminal, "su", ["-l", admin], 90, 26,
                    intro: $"Prijava kao korisnik {admin} (ima sudo). Unesi njegovu lozinku."),
                Width: 820, Height: 520, AllowMultiple: true),
        ];

        AppInfo[] apps =
        [
            new("Terminal", Icons.Terminal, () => new TerminalTabsViewModel(() => new TerminalViewModel(services.Terminal, 90, 26)), Width: 820, Height: 520,
                AllowMultiple: true),
            new("Mreža", Icons.Network, () =>
            {
                var network = new NetworkViewModel(services.Network);
                network.ConnectionChanged += () => _ = RefreshNetworkAsync();
                return network;
            }, Width: 780, Height: 620),
            FilesApp(),
            TextApp(),
            ImageApp(),
            new("Kalkulator", Icons.Calculator, () => new CalculatorViewModel(), Width: 340, Height: 480),
            new("Zauzeće diska", Icons.Computer, () => new DiskUsageViewModel(services.Files.Home, OpenFolder), Width: 760, Height: 600),
            new("Kamera", Icons.Camera, () => new CameraViewModel(services.Camera, services.Files.Home, services.Settings), Width: 900, Height: 600),
            new("Bluetooth", Icons.Bluetooth, () =>
            {
                var bluetooth = new BluetoothViewModel(services.Bluetooth);
                bluetooth.Changed += () => _ = RefreshBluetoothAsync();
                return bluetooth;
            }, Width: 720, Height: 620),
            new("Programi", Icons.Software, () => new SoftwareViewModel(services.Software, RunPackageCommand, services.Firmware) { Flatpak = services.Flatpak, Catalog = services.AppCatalog, Screenshots = services.AppScreenshots }, Width: 960, Height: 680),
            InstallerApp(),
            .. asAdmin,
            new("Kontejneri", Icons.Containers, () => new ContainersViewModel(services.Containers), Width: 860, Height: 540),
            new("Kubernetes", Icons.Kubernetes, () => new KubernetesViewModel(services.Kube), Width: 960, Height: 580),
            new("Sistem", Icons.System, () => new SystemViewModel(services.System, () => UnsavedWarning), Width: 720, Height: 620),
            new("Servisi", Icons.Services, () => new ServicesViewModel(services.Units, RunPackageCommand), Width: 980, Height: 620),
            new("Podešavanja", Icons.Settings, () => new SettingsViewModel(services.Settings, services.Keyboard, () => _ = LockAsync(), services.Time, services.Power,
                services.Display, services.System.RestartDesktop, () => UnsavedWarning, services.LayoutCatalog, services.Users,
                RunPackageCommand, services.System.Hostname, services.Security, services.Profiles, services.Printers, services.Audio) { Vault = services.Vault, OpenFolder = OpenFolder, Phone = services.Phone,
                    RemoteSecret = services.RemotePassword, RemoteChanged = () => ApplyRemote(restart: true) },
                Width: 920, Height: 640),
            new("Stil",Icons.Style, () => new StyleGuideViewModel(), Width: 760, Height: 520),
        ];

        _builtIn = apps.Select(a => new AppEntryViewModel(a, Open)).ToList();
        RefreshPrograms();
        CreateDock();
        StartEnvironments();
        StartRemote();
        CreateMediaCommands();
        CreateWallpaperPicker();
        CreateTiling();
        CreateAutoHide();
        services.External.Opened += window => Dispatcher.UIThread.Post(() => OpenClientWindow(window));
        services.External.OpenRequested += path => Dispatcher.UIThread.Post(() => OpenRequest(path));
        services.External.LaunchFailed += failure => Dispatcher.UIThread.Post(() => _ = ReportLaunchFailureAsync(failure));
        ReportScreens();
        SelectFirst();

        ToggleLauncherCommand = new RelayCommand(ToggleLauncher);
        CloseLauncherCommand = new RelayCommand(() => CloseLauncher());
        NextLayoutCommand = new RelayCommand(services.Keyboard.Next);

        // raspored menja ulaz na svojoj niti: oznaka u traci se osvežava na UI niti
        services.Keyboard.Changed += () => Dispatcher.UIThread.Post(() => Raise(nameof(LayoutName)));

        // pozadina, zakačeni i "Ne uznemiravaj" prate podešavanja (menjaju se na UI niti)
        services.Settings.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            ReportScreens();   // razmera ekrana je možda drugačija: programi je dobijaju od desktopa
            UpdateClock();     // oblik sata i datuma je možda drugačiji
            Raise(nameof(CurrentWallpaper));
            WallpaperPicker.SyncSelection();
            Notifications.Refresh();
            UpdateTiles();
            RefreshTaskbar();
        });

        _screens = services.Screens.Layout;
        services.Screens.Changed += ApplyScreens;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IsLauncherOpen) or nameof(OpenFlyout) or nameof(IsCovered) or nameof(WorkAreas)
                or nameof(OnSecondScreen)) RefreshCovered();
        };

        UpdateClock();
        InitPower();
        InitProfile();
        InitClipboard();
        _ = services.UsbLock.SetAsync(false);   // oznaka zaostala ako je desktop pao dok je ekran bio zaključan
        RefreshBattery();
        RefreshBrightness();
        _ = RefreshNetworkAsync();
        _ = RefreshAudioAsync();
        // pojačanje preko 100 % (Podešavanja): klizač dobija novi kraj, a isključeno pojačanje vraća jačinu na 100 %
        Services.Settings.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            Raise(nameof(MaxVolume));
            if (HasAudio && Volume > MaxVolume) _ = SetVolumeAsync(MaxVolume);
        });
        _ = RefreshBluetoothAsync();
        OpenBluetoothCommand = new RelayCommand(() => OpenFromFlyout("Bluetooth"));
        RefreshTaskbar();
        UpdateTiles();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            UpdateClock();
            Notifications.Tick();
            CheckResume();
            CheckIdle(DateTime.UtcNow);
            CheckSoftware(DateTime.UtcNow);
            CheckWeather(DateTime.UtcNow);
            SayActiveWindow();
            _tick++;
            if (IsQuickOpen && _tick % 2 == 0) _ = RefreshMediaAsync();   // naslov pesme dok su brza podešavanja otvorena
            if (_tick % 5 == 0) _ = RefreshDesktopIconsAsync();   // folder Desktop se menja i van desktopa
            if (_tick % 5 == 0) RefreshBattery();             // baterija se čita ređe od sata
            if (_tick % 5 == 0) RefreshBrightness();          // svetlina promenjena van desktopa
            if (_tick % 2 == 0) _ = Usb.RefreshAsync();       // priključen ili izvučen disk (jeftino dok nema promene)
            if (_tick % 10 == 0) _ = RefreshNetworkAsync();   // mreža još ređe (pokreće nmcli)
            if (_tick % 10 == 5) _ = RefreshAudioAsync();     // jačina promenjena van desktopa (alsamixer u terminalu)
            if (_tick % 15 == 7) _ = RefreshBluetoothAsync();
        };
        timer.Start();

        // prelazak sa drugog naloga: uvek zaključan (ispred svega, i ispred prvog pokretanja)
        if (services.Switch.MustStartLocked)
            LockAfterSwitch();
        // prvo pokretanje ima prednost; inače "zaključan pri pokretanju" (ista provera kao pri ručnom zaključavanju)
        else if (services.Settings.IsFirstRun)
            _ = FirstRun.StartAsync();
        else if (services.Settings.Current.LockOnStart)
            _ = LockAtStartAsync();
    }

    // zaključava odmah, da se pri pokretanju ništa ne vidi ni ne prima dok se ne proveri da li nalog ima lozinku
    private async Task LockAtStartAsync()
    {
        Lock.Show();
        var check = await Services.Auth.CheckAsync();
        if (check.Allowed) return;

        Lock.Release();
        Notify(check.Message);
    }

    public DesktopServices Services { get; }

    public ObservableCollection<WindowViewModel> Windows { get; } = new();

    public LockViewModel Lock { get; }

    public FirstRunViewModel FirstRun { get; }

    /// <summary>Preko desktopa je zaključani ekran ili ekran prvog pokretanja: prečice ne rade, prozori se ne vide.</summary>
    public bool IsCovered => Lock.IsLocked || FirstRun.IsActive;

    /// <summary>Prozori i traka se ne vide dok je desktop prekriven (sadržaj ne sme da se čita kroz ekran preko njega).</summary>
    public double ShellOpacity => IsCovered ? 0 : 1;

    private void RaiseCovered()
    {
        Raise(nameof(IsCovered));
        Raise(nameof(ShellOpacity));
    }

    public AsyncRelayCommand LockCommand { get; }

    /// <summary>Poslednje obaveštenje za korisnika (na primer zašto se ekran nije zaključao).</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>Obaveštenje se vidi dok ne istekne <see cref="NoticeDuration"/> ili dok se ne klikne na njega.</summary>
    public bool IsNoticeVisible
    {
        get => _isNoticeVisible;
        private set => Set(ref _isNoticeVisible, value);
    }

    public TimeSpan NoticeDuration { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>Prikazuje obaveštenje iznad trake (ponovni poziv produžava prikaz).</summary>
    /// <param name="record">Ostaje u spisku iznad sata (ne za poruke o jačini i svetlini).</param>
    /// <param name="background">Niko ga nije tražio: uz "Ne uznemiravaj" ide samo u spisak.</param>
    public void Notify(string text, bool record = true, bool background = false)
    {
        Say(text, repeat: true);
        if (record)
        {
            Notifications.Add(text);
            if (IsCalendarOpen)
            {
                Notifications.MarkRead();   // vidi se u otvorenom spisku
                return;
            }

            if (background && Notifications.IsDoNotDisturb) return;
        }

        Notice = text;
        IsNoticeVisible = true;
        _noticeTimer.Stop();
        _noticeTimer.Interval = NoticeDuration;
        _noticeTimer.Start();
    }

    public void DismissNotice()
    {
        _noticeTimer.Stop();
        IsNoticeVisible = false;
    }

    // ---- napajanje (red u pokretaču) ----

    public ICommand RestartCommand { get; }
    public ICommand ShutdownCommand { get; }

    /// <summary>Odjava: izlaz u konzolu (zatvara desktop i sve otvorene programe), uz potvrdu.</summary>
    public ICommand ConsoleCommand { get; }
    public ICommand CancelPowerCommand { get; }
    public AsyncRelayCommand ConfirmPowerCommand { get; }

    /// <summary>Radnja koja čeka potvrdu ("restart", "shutdown" ili "console"), inače null.</summary>
    public string? PowerPending
    {
        get => _powerPending;
        private set
        {
            if (!Set(ref _powerPending, value)) return;
            Raise(nameof(IsPowerPending));
            Raise(nameof(PowerQuestion));
        }
    }

    public bool IsPowerPending => PowerPending is not null;

    public string PowerQuestion =>
        $"{UnsavedWarning} {PowerPending switch { "restart" => "Restartovati računar?", "console" => "Izaći u konzolu? Otvoreni programi se zatvaraju.", _ => "Isključiti računar?" }}{UpdateNote}".TrimStart();

    /// <summary>Koji prozori imaju nesačuvane izmene; prazno kad nijedan.</summary>
    public string UnsavedWarning
    {
        get
        {
            var names = Windows.Select(w => w.Content).OfType<ICloseGuard>().Where(g => g.HasUnsavedChanges).Select(g => g.DocumentName).ToList();
            return names.Count == 0 ? "" : $"Nesačuvane izmene: {string.Join(", ", names)}.";
        }
    }

    private async Task ConfirmPowerAsync()
    {
        var restart = PowerPending == "restart";
        var console = PowerPending == "console";
        PowerPending = null;
        if (console)
        {
            CloseLauncher(restoreFocus: false);
            CloseFlyouts(restoreFocus: false);
            Services.System.ExitToConsole();
            return;
        }

        CloseLauncher(restoreFocus: false);
        CloseFlyouts(restoreFocus: false);
        if (await UpdateThenPowerAsync(restart)) return;

        var error = await (restart ? Services.System.RestartAsync() : Services.System.ShutdownAsync());
        if (!string.IsNullOrEmpty(error)) Notify(error);
    }

    // ---- sistemska oblast ----

    public ICommand OpenNetworkCommand { get; }
    public ICommand OpenSystemCommand { get; }

    // ---- zvuk ----

    public AsyncRelayCommand MuteCommand { get; }

    // ---- Bluetooth ----

    private BluetoothState _bluetooth = BluetoothState.Unavailable("");
    private bool _readingBluetooth;

    public ICommand OpenBluetoothCommand { get; }

    /// <summary>Računar ima Bluetooth: tada je u traci ikona (bleda kad je isključen).</summary>
    public bool HasBluetooth => _bluetooth.Available;

    public bool IsBluetoothOff => !_bluetooth.Powered;

    public string BluetoothTooltip
    {
        get
        {
            if (!_bluetooth.Powered) return "Bluetooth je isključen";

            var connected = _bluetooth.Devices.Where(d => d.Connected).Select(d => d.Name).ToList();
            return connected.Count == 0 ? "Bluetooth: nema povezanih uređaja" : "Bluetooth: " + string.Join(", ", connected);
        }
    }

    public async Task RefreshBluetoothAsync()
    {
        if (_readingBluetooth) return;
        _readingBluetooth = true;
        try
        {
            _bluetooth = await Services.Bluetooth.GetAsync();
        }
        catch (Exception e)
        {
            _bluetooth = BluetoothState.Unavailable(e.Message);
        }
        finally
        {
            _readingBluetooth = false;
        }

        Raise(nameof(HasBluetooth));
        Raise(nameof(IsBluetoothOff));
        Raise(nameof(BluetoothTooltip));
        Raise(nameof(HasOverflow));
        UpdateTiles();
    }

    // ---- prenosivi diskovi ----

    public UsbViewModel Usb { get; }

    // ishod radnje se vidi u prozoru sa diskovima dok je otvoren, inače kao obaveštenje
    private void UsbNotify(string text)
    {
        if (IsUsbOpen) Usb.Message = text;
        else Notify(text, background: true);
    }

    public AudioState Audio => _audio;
    public bool HasAudio => _audio.Available;
    public bool CanMute => _audio.CanMute;
    public bool IsMuted => _audio.Muted;
    public string AudioProblem => _audio.Available ? "" : $"Zvuk nije dostupan: {_audio.Problem}.";

    /// <summary>Kraj klizača jačine: 100 %, a sa uključenim pojačanjem (Podešavanja, Zvuk) 150 %.</summary>
    public int MaxVolume => Services.Settings.Current.AudioBoost ? IAudioService.MaxBoost : 100;

    /// <summary>Jačina za klizač; dok se nova vrednost primenjuje, vidi se ona koju je korisnik tražio.</summary>
    public double Volume
    {
        get => _wantedVolume ?? _audio.Volume;
        set
        {
            var percent = (int)Math.Round(value);
            if (percent == (int)Volume || !HasAudio) return;
            _ = SetVolumeAsync(percent);
        }
    }

    public string VolumeText => !HasAudio ? "—" : IsMuted ? "isključen" : $"{(int)Volume} %";

    public string AudioIconData => !HasAudio || IsMuted || (int)Volume == 0 ? Icons.SoundOff
        : Volume < 34 ? Icons.SoundLow
        : Volume < 67 ? Icons.SoundMedium
        : Icons.SoundHigh;

    public string AudioTooltip => !HasAudio ? AudioProblem : IsMuted ? "Zvuk je isključen" : $"Zvuk: {(int)Volume} %";

    public async Task RefreshAudioAsync()
    {
        if (_wantedVolume is not null) return;   // promena je u toku: njen odgovor je noviji

        AudioState state;
        try
        {
            state = await Services.Audio.GetAsync();
        }
        catch (Exception e)
        {
            state = AudioState.Unavailable(e.Message);
        }

        if (_wantedVolume is null) SetAudio(state);
    }

    /// <summary>
    /// Postavlja jačinu. Brze promene (prevlačenje klizača) se spajaju: dok jedna traje, pamti se samo poslednja tražena.
    /// </summary>
    public Task SetVolumeAsync(int percent)
    {
        _wantedVolume = Math.Clamp(percent, 0, MaxVolume);
        RaiseAudio();

        if (_applyingVolume.IsCompleted) _applyingVolume = ApplyVolumeAsync();
        return _applyingVolume;
    }

    private async Task ApplyVolumeAsync()
    {
        while (_wantedVolume is { } wanted)
        {
            AudioState state;
            try
            {
                state = await Services.Audio.SetVolumeAsync(wanted);
            }
            catch (Exception e)
            {
                state = AudioState.Unavailable(e.Message);
            }

            if (_wantedVolume == wanted) _wantedVolume = null;
            SetAudio(state);
        }
    }

    /// <summary>Tasteri za jačinu: korak od 5 % i kratko obaveštenje.</summary>
    public async Task VolumeStepAsync(int step)
    {
        if (HasAudio) await SetVolumeAsync((int)Volume + step);
        NotifyVolume();
    }

    // kad su brza podešavanja otvorena, ona već pokazuju stanje, a obaveštenje bi ih prekrilo
    private void NotifyVolume()
    {
        if (!IsQuickOpen) Notify(AudioTooltip, record: false);
    }

    public async Task ToggleMuteAsync()
    {
        try
        {
            SetAudio(await Services.Audio.ToggleMuteAsync());
        }
        catch (Exception e)
        {
            SetAudio(AudioState.Unavailable(e.Message));
        }

        NotifyVolume();
    }

    private IReadOnlyList<AudioOutputViewModel> _audioOutputs = [];

    /// <summary>Izlazi zvuka za izbor (zvučnici, slušalice, HDMI).</summary>
    public IReadOnlyList<AudioOutputViewModel> AudioOutputs => _audioOutputs;

    /// <summary>Izbor se nudi tek kad ih ima više.</summary>
    public bool HasOutputChoice => HasAudio && _audioOutputs.Count > 1;

    public async Task SelectOutputAsync(int id)
    {
        try
        {
            SetAudio(await Services.Audio.SelectOutputAsync(id));
        }
        catch (Exception e)
        {
            SetAudio(AudioState.Unavailable(e.Message));
        }
    }

    private void SetAudio(AudioState state)
    {
        // dugmad se prave ponovo samo kad se spisak promeni, da izabrano ne izgubi tastaturu pri osvežavanju
        var changed = !state.Outputs.SequenceEqual(_audio.Outputs);
        _audio = state;
        if (changed)
        {
            _audioOutputs = state.Outputs
                .Select(o => new AudioOutputViewModel(o.Name, o.Selected, new AsyncRelayCommand(() => SelectOutputAsync(o.Id)))).ToList();
            Raise(nameof(AudioOutputs));
        }

        RaiseAudio();
    }

    private void RaiseAudio()
    {
        Raise(nameof(Audio));
        Raise(nameof(HasAudio));
        Raise(nameof(MaxVolume));
        Raise(nameof(CanMute));
        Raise(nameof(IsMuted));
        Raise(nameof(AudioProblem));
        Raise(nameof(Volume));
        Raise(nameof(VolumeText));
        Raise(nameof(AudioIconData));
        Raise(nameof(AudioTooltip));
        Raise(nameof(HasOutputChoice));
        Raise(nameof(QuickTooltip));
    }

    // ---- svetlina ----

    /// <summary>Svetlina postoji (laptop): tada se u traci i prozoru vide dugme i klizač.</summary>
    public bool HasBrightness => _brightness.Available;

    /// <summary>Vrednost klizača; promena se odmah primenjuje.</summary>
    public double Brightness
    {
        get => _brightness.Percent;
        set
        {
            var percent = (int)Math.Round(value);
            if (percent == _brightness.Percent || !HasBrightness) return;
            ApplyBrightness(percent);
        }
    }

    public string BrightnessText => HasBrightness ? $"{_brightness.Percent} %" : "—";

    public string BrightnessProblem => _brightness.Problem;

    public bool HasBrightnessProblem => _brightness.Problem.Length > 0;

    public string BrightnessTooltip => HasBrightness ? $"Svetlina: {_brightness.Percent} %" : "Svetlina";

    public void RefreshBrightness() => SetBrightness(Services.Brightness.Get());

    /// <summary>Taster za svetlinu: pomera za dati broj procenata i javlja novu vrednost.</summary>
    public void BrightnessStep(int step)
    {
        RefreshBrightness();
        if (!HasBrightness) return;

        ApplyBrightness(_brightness.Percent + step);
        if (!IsQuickOpen) Notify(HasBrightnessProblem ? $"Svetlina nije promenjena: {BrightnessProblem}." : BrightnessTooltip, record: HasBrightnessProblem);
    }

    private void ApplyBrightness(int percent) => SetBrightness(Services.Brightness.Set(percent));

    private void SetBrightness(BrightnessState state)
    {
        if (state == _brightness) return;

        _brightness = state;
        Raise(nameof(HasBrightness));
        Raise(nameof(Brightness));
        Raise(nameof(BrightnessText));
        Raise(nameof(BrightnessProblem));
        Raise(nameof(HasBrightnessProblem));
        Raise(nameof(BrightnessTooltip));
    }

    /// <summary>Stanje veze za ikonu mreže u traci.</summary>
    public NetworkStatus Network => _networkStatus;

    /// <summary>Čita stanje mreže; zahtev koji stigne dok čitanje traje ponavlja ga posle (ne gubi se).</summary>
    public async Task RefreshNetworkAsync()
    {
        if (_readingNetwork)
        {
            _readNetworkAgain = true;
            return;
        }

        _readingNetwork = true;
        try
        {
            do
            {
                _readNetworkAgain = false;
                NetworkStatus status;
                try
                {
                    status = await NetworkStatus.ReadAsync(Services.Network);
                }
                catch (Exception e)
                {
                    status = NetworkStatus.Unknown(e.Message);
                }

                SetNetwork(status);
            }
            while (_readNetworkAgain);
        }
        finally
        {
            _readingNetwork = false;
        }
    }

    private void SetNetwork(NetworkStatus status)
    {
        if (!Set(ref _networkStatus, status, nameof(Network))) return;

        Raise(nameof(NetworkIconData));
        Raise(nameof(HasNetworkIcon));
        Raise(nameof(HasNetworkBase));
        Raise(nameof(IsNetworkWarning));
        Raise(nameof(NetworkTooltip));
        Raise(nameof(QuickTooltip));
        UpdateTiles();
    }

    /// <summary>Obojeni deo ikone: utikač za žičnu vezu, lukovi po jačini Wi-Fi signala, precrtano kad nema veze.</summary>
    public string NetworkIconData => _networkStatus.Kind switch
    {
        LinkKind.Wired => Icons.Wired,
        LinkKind.Wifi => _networkStatus.Signal is < 0 or >= 67 ? Icons.Network
            : _networkStatus.Signal >= 34 ? Icons.WifiMedium
            : Icons.WifiWeak,
        LinkKind.Offline => Icons.Slash,
        _ => Icons.Network,
    };

    /// <summary>Kad se veza uspostavlja ili stanje nije poznato, vidi se samo bleda ikona.</summary>
    public bool HasNetworkIcon => _networkStatus.Kind is LinkKind.Wired or LinkKind.Wifi or LinkKind.Offline;

    /// <summary>Bledi lukovi iza (ceo Wi-Fi znak), da se vidi koliko signala nedostaje.</summary>
    public bool HasNetworkBase => _networkStatus.Kind != LinkKind.Wired;

    public bool IsNetworkWarning => _networkStatus.Kind == LinkKind.Offline || _networkStatus.Limited;

    public string NetworkTooltip
    {
        get
        {
            var n = _networkStatus;
            var text = n.Kind switch
            {
                LinkKind.Wired => $"Žična veza: {n.Name}",
                LinkKind.Wifi => n.Signal < 0 ? $"Wi-Fi: {n.Name}" : $"Wi-Fi: {n.Name} ({n.Signal} %)",
                LinkKind.Offline => "Nema mrežne veze",
                LinkKind.Connecting => "Povezivanje na mrežu…",
                _ => $"Stanje mreže nije poznato: {n.Problem}",
            };
            return n.Limited ? text + " (bez pristupa internetu)" : text;
        }
    }

    public bool HasBattery => _batteryText.Length > 0;

    /// <summary>Na primer "78 %"; prazno kad računar nema bateriju.</summary>
    public string BatteryText
    {
        get => _batteryText;
        private set
        {
            if (!Set(ref _batteryText, value)) return;
            Raise(nameof(HasBattery));
            Raise(nameof(QuickTooltip));
        }
    }

    /// <summary>Računar je na punjaču (u traci se vidi munja).</summary>
    public bool IsCharging
    {
        get => _isCharging;
        private set => Set(ref _isCharging, value);
    }

    public bool IsBatteryLow => HasBattery && _batteryPercent <= 20;

    public bool IsBatteryCritical => HasBattery && _batteryPercent <= 10;

    public ICommand ToggleLauncherCommand { get; }
    public ICommand CloseLauncherCommand { get; }
    public ICommand NextLayoutCommand { get; }

    /// <summary>Oznaka rasporeda tastature u traci (US, SR, SR-US).</summary>
    public string LayoutName => Services.Keyboard.Current.Label;

    public WindowViewModel? ActiveWindow => Windows.FirstOrDefault(w => w.IsActive);

    /// <summary>Površina iznad trake na glavnom ekranu (maksimizovan prozor na njemu popunjava baš nju).</summary>
    public double WorkWidth => _workWidth;

    public double WorkHeight => _workHeight;

    /// <summary>Radne površine ekrana (sve iznad trake) u merama pogleda: prvo glavni, pa drugi kad je radna površina proširena.</summary>
    public IReadOnlyList<Rect> WorkAreas => _screens is null ? [PrimaryWork] : [PrimaryWork, SecondaryWork];

    private Rect PrimaryWork => new((_screens?.Primary.X ?? 0) + _workX, (_screens?.Primary.Y ?? 0) + _workY, _workWidth, _workHeight);

    private Rect SecondaryWork => _screens is { Secondary: var screen }
        ? screen.WithHeight(Math.Max(0, screen.Height - _panelHeight))
        : PrimaryWork;

    // celi ekrani, istim redom kao radne površine
    private IReadOnlyList<Rect> ScreenAreas => _screens is { } screens
        ? [screens.Primary, screens.Secondary]
        : [new Rect(0, 0, _screenWidth, _screenHeight)];

    /// <summary>Ceo ekran (sa trakom) na kom je tačka.</summary>
    public Rect ScreenAreaAt(Point point) => ScreenAreas[WorkAreas.ToList().IndexOf(WorkAreaAt(point))];

    /// <summary>Radi se na drugom ekranu (poslednji klik): tamo se otvaraju pokretač, prozori iz trake i novi prozori.</summary>
    public bool OnSecondScreen => _onSecondScreen;

    private Rect CurrentWork => _onSecondScreen ? SecondaryWork : PrimaryWork;

    /// <summary>Klik je na ovom ekranu; ono što je otvoreno iznad trake na drugom se zatvara.</summary>
    public void UseScreen(bool second)
    {
        second &= _screens is not null;
        if (second == _onSecondScreen) return;

        CloseLauncher(restoreFocus: false);
        CloseFlyouts();
        SetScreen(second);
    }

    private void SetScreen(bool second)
    {
        if (second == _onSecondScreen) return;

        _onSecondScreen = second;
        Raise(nameof(OnSecondScreen));
        Raise(nameof(LauncherListHeight));
        Raise(nameof(LauncherListMinHeight));
        Raise(nameof(NotificationListHeight));
    }

    /// <summary>Visina trake (javlja je pogled); traka na drugom ekranu je ista.</summary>
    public void SetPanelHeight(double height)
    {
        if (height <= 0 || height == _panelHeight) return;

        _panelHeight = height;
        Raise(nameof(WorkAreas));
        ReportScreens();
        foreach (var window in Windows) window.RefreshBounds();
    }

    // ---- program preko celog ekrana ----

    /// <summary>Traku glavnog ekrana prekriva program preko celog ekrana.</summary>
    public bool IsPrimaryTaskbarCovered => IsTaskbarCovered(second: false);

    public bool IsSecondTaskbarCovered => _screens is not null && IsTaskbarCovered(second: true);

    /// <summary>Gde se prozori vide: iznad trake, a na ekranu sa prekrivenom trakom ceo ekran.</summary>
    public IReadOnlyList<Rect> WindowAreas => WorkAreas.Select((area, i) =>
        (i == 0 ? IsPrimaryTaskbarCovered : IsSecondTaskbarCovered) ? ScreenAreas[i] : area).ToList();

    // prekriva je kad je najgornji prozor tog ekrana preko celog; pokretač i prozori iz trake je vraćaju
    private bool IsTaskbarCovered(bool second)
    {
        if (IsCovered || (IsLauncherOpen || IsFlyoutOpen) && _onSecondScreen == second) return false;

        var area = second ? SecondaryWork : PrimaryWork;
        return Windows.Where(w => !w.IsMinimized && WorkAreaAt(w.Center) == area).MaxBy(w => w.ZIndex) is { IsFullscreen: true };
    }

    private void RefreshCovered()
    {
        Raise(nameof(IsPrimaryTaskbarCovered));
        Raise(nameof(IsSecondTaskbarCovered));
        Raise(nameof(WindowAreas));
    }

    /// <summary>Radna površina ekrana na kom je tačka; tačka van svih pripada najbližem (ekrani su jedan pored drugog).</summary>
    public Rect WorkAreaAt(Point point) => WorkAreas.MinBy(a =>
        (Math.Max(0, Math.Max(a.Left - point.X, point.X - a.Right)), Math.Max(0, Math.Max(a.Top - point.Y, point.Y - a.Bottom))));

    // priključen, isključen ili premešten monitor: prozori ostaju na svom ekranu, a sa nestalog prelaze na preostali
    private void ApplyScreens()
    {
        var oldPrimary = PrimaryWork;
        var oldSecondary = _screens?.Secondary;
        var onSecondary = oldSecondary is { } was ? Windows.Where(w => w.IsOn(was)).ToList() : [];
        _screens = Services.Screens.Layout;
        if (_screens is null) SetScreen(false);

        var shift = PrimaryWork.Position - oldPrimary.Position;
        foreach (var window in Windows)
        {
            if (onSecondary.Contains(window)) window.MoveToScreen(oldSecondary!.Value, _screens is null ? PrimaryWork : SecondaryWork);
            else window.Shift(shift);
        }

        Raise(nameof(WorkAreas));
        ReportScreens();
    }

    // spoljni programi vide iste ekrane: radne površine, glavna prva
    private void ReportScreens() => Services.External.SetScreens(
        WorkAreas.Select(a => new ScreenArea((int)a.X, (int)a.Y, (int)a.Width, (int)a.Height, Services.Display.Scale)).ToList());

    public string ClockText
    {
        get => _clockText;
        private set => Set(ref _clockText, value);
    }

    /// <summary>Datum ispod sata na traci, na primer "29.11.2026.".</summary>
    public string ClockDateText
    {
        get => _clockDateText;
        private set => Set(ref _clockDateText, value);
    }

    /// <summary>Oblačić dugmeta za brza podešavanja: mreža, zvuk i baterija.</summary>
    public string QuickTooltip => string.Join(Environment.NewLine,
        new[] { NetworkTooltip, AudioTooltip, HasBattery ? $"Baterija: {BatteryText}" : "" }.Where(t => t.Length > 0));

    /// <summary>Datum na zaključanom ekranu, na primer "ponedeljak, 22. novembar".</summary>
    public string DateText
    {
        get => _dateText;
        private set => Set(ref _dateText, value);
    }

    public bool IsLauncherOpen
    {
        get => _isLauncherOpen;
        set
        {
            if (!Set(ref _isLauncherOpen, value)) return;
            if (!value) return;

            RefreshPrograms();   // možda je nešto instalirano ili uklonjeno

            CloseFlyouts(restoreFocus: false);
            PowerPending = null;
            LauncherFolder = AllFolder;   // svako otvaranje počinje od svih programa
            LauncherQuery = "";
            SelectFirst();
        }
    }

    public string LauncherQuery
    {
        get => _launcherQuery;
        set
        {
            if (!Set(ref _launcherQuery, value)) return;
            Raise(nameof(FilteredApps));
            Raise(nameof(HasLauncherResult));
            Raise(nameof(ShowLauncherFolders));
            Raise(nameof(LauncherResultText));
            Raise(nameof(IsLauncherGrid));
            Raise(nameof(IsFolderPanel));
            Raise(nameof(CanRenameFolder));
            SelectFirst();
            RefreshFinds();
        }
    }

    public IEnumerable<AppEntryViewModel> FilteredApps =>
        string.IsNullOrWhiteSpace(_launcherQuery)
            ? _launcherFolder == AllFolder ? _entries : _entries.Where(e => FolderOf(e) == _launcherFolder)
            : _entries.Where(e => TextSearch.Matches(e.Title, _launcherQuery));

    /// <summary>Omiljeni programi se u meniju vide kao mreža velikih ikona (kao u KDE meniju); ostalo je spisak.</summary>
    public bool IsLauncherGrid => string.IsNullOrWhiteSpace(_launcherQuery) && _launcherFolder != AllFolder;

    /// <summary>Izabrana grupa se vidi kao ploča (uzor: folder programa u GNOME-u): naziv, olovka i ikone.</summary>
    public bool IsFolderPanel => IsLauncherGrid;

    public string FolderPanelTitle => _launcherFolder;

    /// <summary>Olovka uz naziv: samo grupa koju je korisnik napravio može da se preimenuje.</summary>
    public bool CanRenameFolder => IsFolderPanel && IsOwnFolder(_launcherFolder);

    public System.Windows.Input.ICommand RenameFolderCommand => new RelayCommand(() => StartRenameGroup(_launcherFolder));

    /// <summary>Ime korisnika u zaglavlju menija.</summary>
    public string LauncherUser => Services.Account.UserName;

    public string LauncherUserInitial => LauncherUser.Length > 0 ? LauncherUser[..1].ToUpperInvariant() : "?";

    /// <summary>Najveća visina spiska u pokretaču (sa instaliranim programima se skroluje).</summary>
    public double LauncherListHeight => Math.Max(120, CurrentWork.Height - 150);

    /// <summary>Meni ne skače po visini kad grupa ima malo programa: spisak je bar toliko visok.</summary>
    public double LauncherListMinHeight => Math.Min(LauncherListHeight, 380);

    /// <summary>Najveća visina spiska obaveštenja: ispod njega mora da stane i kalendar.</summary>
    public double NotificationListHeight => Math.Max(80, CurrentWork.Height - 490);

    // instalirani programi dolaze posle naših aplikacija, a "Stil" ostaje poslednji
    private void RefreshPrograms()
    {
        var programs = Services.External.Programs;
        if (_programs is not null && programs.SequenceEqual(_programs)) return;

        _programs = programs;
        var installed = programs.Select(p => new AppEntryViewModel(new AppInfo(p.Name, p.Terminal ? Icons.Terminal : Icons.Program,
            () => throw new InvalidOperationException(), Launch: () => RunProgram(p), IconFile: p.Icon, Key: p.Id), Open));
        _entries = [.. _builtIn.SkipLast(1), .. installed, _builtIn[^1]];
        _programFolders.Clear();
        foreach (var program in programs) _programFolders[program.Id ?? program.Name] = FolderFor(program.Categories);
        RefreshFolders();
        Raise(nameof(FilteredApps));
        RefreshTaskbar();
        Dock?.Refresh();   // još ne postoji pri prvom pozivu iz konstruktora
    }

    /// <summary>
    /// Radna površina glavnog ekrana (meri je pogled): prostor između statusne pilule gore, doka okruženja levo i doka
    /// programa dole, u merama ekrana; <paramref name="screen"/> je ceo ekran (sa pilulama).
    /// </summary>
    public void SetWorkArea(Rect work, Size screen)
    {
        if (work.Width < 0 || work.Height < 0 || (work == new Rect(_workX, _workY, _workWidth, _workHeight)
                                                  && screen == new Size(_screenWidth, _screenHeight))) return;

        _workX = work.X;
        _workY = work.Y;
        _workWidth = work.Width;
        _workHeight = work.Height;
        _screenWidth = screen.Width;
        _screenHeight = screen.Height;
        Raise(nameof(LauncherListHeight));
        Raise(nameof(LauncherListMinHeight));
        Raise(nameof(NotificationListHeight));
        Raise(nameof(WorkAreas));
        ReportScreens();
        foreach (var window in Windows) window.RefreshBounds();
    }

    // ---- pokretač ----

    private void ToggleLauncher()
    {
        if (IsLauncherOpen) CloseLauncher();
        else IsLauncherOpen = true;
    }

    /// <summary>Zatvara pokretač i vraća tastaturu aktivnom prozoru (osim kad se odmah aktivira drugi).</summary>
    public void CloseLauncher(bool restoreFocus = true)
    {
        if (!IsLauncherOpen) return;

        IsLauncherOpen = false;
        if (restoreFocus) ActiveWindow?.RequestFocus();
    }

    /// <summary>Strelica gore/dole u pokretaču (kruži).</summary>
    public void MoveSelection(int step)
    {
        var list = FilteredApps.ToList();
        if (list.Count == 0) return;

        var index = list.FindIndex(e => e.IsSelected);
        Select(list[((index < 0 ? 0 : index + step) % list.Count + list.Count) % list.Count]);
    }

    /// <summary>Enter u pokretaču: otvara izabranu aplikaciju.</summary>
    public void OpenSelected()
    {
        var entry = FilteredApps.FirstOrDefault(e => e.IsSelected) ?? FilteredApps.FirstOrDefault();
        if (entry is not null) Open(entry.App);
        else LauncherFinds.FirstOrDefault()?.OpenCommand.Execute(null);   // nema takvog programa: prvi nalaz (podešavanje ili fajl)
    }

    private void SelectFirst() => Select(FilteredApps.FirstOrDefault());

    private void Select(AppEntryViewModel? selected)
    {
        foreach (var entry in _entries) entry.IsSelected = entry == selected;
    }

    // ---- prozori ----

    /// <summary>Otvara aplikaciju po nazivu (traka: mreža, baterija).</summary>
    public void OpenApp(string title)
    {
        var entry = _entries.FirstOrDefault(e => e.Title == title);
        if (entry is not null) Open(entry.App);
    }

    // kopirano u jednom prozoru Fajlova lepi se i u drugom
    private readonly FileClipboard _fileClipboard = new();

    private AppInfo FilesApp(string? folder = null) =>
        new("Fajlovi", Icons.Folder, () => new FilesViewModel(Services.Files, _fileClipboard, folder, OpenFile, Services.Settings),
            Width: 900, Height: 580, AllowMultiple: true);

    private AppInfo TextApp(string? path = null) =>
        new("Uređivač teksta", Icons.Edit,
            () => new EditorTabsViewModel((tabs, file) => new TextEditorViewModel(Services.Files.Home, () => tabs.OpenTab(null), OpenFile, file, Services.Settings), path),
            Width: 900, Height: 600, AllowMultiple: true);

    private AppInfo ImageApp(string? path = null) =>
        new("Slike", Icons.Image, () => new ImageViewModel(Services.Files.Home, OpenFolder, path), Width: 900, Height: 600, AllowMultiple: true);

    private AppInfo InstallerApp(string? path = null) =>
        new("Instaler", Icons.Installer, () => new InstallerViewModel(Services.Software,
                new ArchiveInstaller(Services.Files.Home, Environment.GetEnvironmentVariable("XDG_DATA_HOME")),
                new InstallerHost(RunPackageCommand, id => FindProgram(id)?.Title,
                    id =>
                    {
                        if (FindProgram(id) is { } app) Open(app);
                    },
                    id =>
                    {
                        RefreshPrograms();   // pre kačenja: spisak mora da zna program
                        SetPinned(id, true);
                    },
                    () => OpenApp("Programi"), RefreshPrograms),
                [Path.Combine(Services.Files.Home, "Downloads"), Services.Files.Home], path),
            Width: 680, Height: 600, AllowMultiple: true);

    // program iz pokretača po imenu .desktop fajla (spisak se prvo osveži: možda je upravo instaliran)
    private AppInfo? FindProgram(string id)
    {
        RefreshPrograms();
        return EntryFor(id);
    }

    /// <summary>
    /// Otvara fajl: slike u prikazu slika, instalacione fajlove u instaleru, ostalo u uređivaču teksta (koji sam javi ako
    /// nije tekst). Već otvoren fajl samo dolazi u prvi plan. Vraća poruku za vrste koje desktop ne otvara.
    /// </summary>
    public string? OpenFile(string path)
    {
        // instalacioni fajl (.deb, AppImage ili arhiva programa) otvara instaler (već otvoren samo dolazi napred)
        if (path.EndsWith(".deb", StringComparison.OrdinalIgnoreCase) || ArchiveInstaller.CanInstall(path))
        {
            var installer = Windows.FirstOrDefault(w => (w.Content as InstallerViewModel)?.Path == path);
            if (installer is not null) Activate(installer);
            else Open(InstallerApp(path));
            return null;
        }

        // PDF otvara naš čitač kad je poppler-utils instaliran; inače program koji je za to prijavljen (pregledač)
        if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && Services.Pdf.IsAvailable)
        {
            var reader = Windows.FirstOrDefault(w => (w.Content as PdfViewModel)?.Path == path);
            if (reader is not null) Activate(reader);
            else Open(new AppInfo("Dokumenti", Icons.File, () => new PdfViewModel(Services.Pdf, path, OpenFolder), Width: 820, Height: 720, AllowMultiple: true));
            return null;
        }

        if (ImageFiles.IsUnsupported(path))
        {
            _ = OpenWithProgramAsync(path);
            return null;
        }

        var open = Windows.FirstOrDefault(w => (w.Content as EditorTabsViewModel)?.Find(path) is not null || (w.Content as ImageViewModel)?.Path == path);
        if (open is not null)
        {
            (open.Content as EditorTabsViewModel)?.OpenTab(path);   // kartica sa tim fajlom dolazi napred
            Activate(open);
        }
        else if (ImageFiles.IsImage(path)) Open(ImageApp(path));
        // tekst ide kao nova kartica u Uređivač koji je već otvoren u ovom okruženju (poslednji korišćen)
        else if (Windows.Where(w => w.Content is EditorTabsViewModel && w.IsOnDesktop).MaxBy(w => w.ZIndex) is { } editor)
        {
            ((EditorTabsViewModel)editor.Content).OpenTab(path);
            Activate(editor);
        }
        else Open(TextApp(path));

        return null;
    }

    // fajl koji naše aplikacije ne otvaraju (PDF, video...): instaliran program za tu vrstu
    private async Task OpenWithProgramAsync(string path)
    {
        var (program, problem) = await Services.External.FindHandlerAsync(path);
        if (program is not null) RunProgram(program);
        else Notify(problem ?? "Nema programa za ovu vrstu fajla.");
    }

    // xdg-open i drugi programi traže otvaranje: folder u Fajlovima, fajl u odgovarajućoj aplikaciji
    private void OpenRequest(string path)
    {
        if (Directory.Exists(path)) OpenFolder(path);
        else if (OpenFile(path) is { } problem) Notify(problem);
    }

    private void RunProgram(ExternalProgram program)
    {
        if (program.Terminal)
            Open(new AppInfo(program.Name, Icons.Terminal,
                () => new TerminalViewModel(Services.Terminal, program.Command[0], program.Command.Skip(1).ToList(), 90, 26),
                Width: 820, Height: 520, AllowMultiple: true, IconFile: program.Icon, Key: program.Id));
        else if (Services.External.Launch(program) is { } error) Notify(error);
    }

    // program je otvorio prozor: dobija naš okvir, veličine koju je sam izabrao
    private void OpenClientWindow(IClientWindow client)
    {
        if (client.IsClosed) return;

        var program = Services.External.Identify(client.AppId);
        var title = program.Name ?? (client.Title.Length > 0 ? client.Title : "Program");
        Open(new AppInfo(title, Icons.Program, () => new ClientWindowViewModel(client),
            Width: Math.Min(client.Width + WindowViewModel.ChromeWidth, CurrentWork.Width),
            Height: Math.Min(client.Height + WindowViewModel.ChromeWidth, CurrentWork.Height), AllowMultiple: true,   // samo ivica
            IconFile: program.Icon, Key: program.Id));
    }

    /// <summary>Otvara Fajlove u datom folderu (na primer disk iz trake).</summary>
    public void OpenFolder(string folder)
    {
        IsUsbOpen = false;
        Open(FilesApp(folder));
    }

    // izmene paketa idu u svoj prozor terminala: tu se unosi lozinka i vidi ispis
    private void RunPackageCommand(PackageCommand command, Action finished)
    {
        // nadogradnja desktopa ga ponovo pokreće
        if (UnsavedWarning is { Length: > 0 } unsaved) Notify($"{unsaved} Sačuvaj ih pre izmena sistema.");
        Open(new AppInfo(command.Title, Icons.Software, () =>
        {
            var terminal = new TerminalViewModel(Services.Terminal, command.Program, command.Arguments);
            terminal.Finished += _ =>
            {
                RefreshPrograms();   // instaliran ili uklonjen program
                finished();
            };
            return terminal;
        }, Width: 860, Height: 520, AllowMultiple: true));
    }

    public void Open(AppInfo app)
    {
        if (app.Launch is { } launch)
        {
            CloseLauncher();
            launch();
            return;
        }

        var existing = Windows.FirstOrDefault(w => w.App == app);
        if (existing is not null && !app.AllowMultiple)
        {
            Activate(existing);
            return;
        }

        // novi prozori se kaskadno pomeraju da se ne poklope, ali ostaju na ekranu
        var offset = 32 * (Windows.Count % 8);
        var screen = CurrentWork;   // novi prozori se otvaraju na ekranu na kom se radi, gde je i pokretač
        var window = new WindowViewModel(this, app, screen.X + Math.Min(60 + offset, Math.Max(0, screen.Width - app.Width)),
            screen.Y + Math.Min(40 + offset, Math.Max(0, screen.Height - app.Height)));
        window.Environment = Dock.Selected.Key;
        Windows.Add(window);
        Activate(window);
    }

    public void Activate(WindowViewModel window)
    {
        CloseLauncher(restoreFocus: false);
        CloseFlyouts(restoreFocus: false);
        // prozor iz drugog okruženja: prelazi se u njegovo
        if (window.IsElsewhere && Dock.Environments.FirstOrDefault(e => e.Key == window.Environment) is { } home) Dock.Select(home);
        if (window.IsActive && !window.IsMinimized) return;

        foreach (var w in Windows) w.IsActive = w == window;
        window.IsMinimized = false;
        window.ZIndex = ++_zCounter;
        window.RequestFocus();
    }

    public void Minimize(WindowViewModel window)
    {
        window.IsMinimized = true;
        window.IsActive = false;
        ActivateTopmost();
    }

    public void Close(WindowViewModel window)
    {
        // nesačuvan rad: prozor dolazi u prvi plan i sadržaj prvo pita
        if (window.Content is ICloseGuard guard && !guard.TryClose())
        {
            Activate(window);
            return;
        }

        Windows.Remove(window);
        (window.Content as IDisposable)?.Dispose();   // zaustavlja časovnike aplikacije
        ActivateTopmost();
    }

    /// <summary>Klik na dugme prozora na traci: aktivan se minimizuje, ostali dolaze u prvi plan.</summary>
    public void ToggleFromPanel(WindowViewModel window)
    {
        if (window.IsActive && !window.IsMinimized) Minimize(window);
        else Activate(window);
    }

    // ---- tastatura ----

    /// <summary>Alt+Tab: sledeći (1) ili prethodni (-1) prozor po redu otvaranja; minimizovan se vraća.</summary>
    public void ActivateNext(int step)
    {
        if (Windows.Count == 0) return;

        // samo prozori izabranog okruženja
        var here = Windows.Where(w => !w.IsElsewhere).ToList();
        if (here.Count == 0) return;

        var index = here.IndexOf(ActiveWindow!);
        var next = ((index < 0 ? 0 : index + step) % here.Count + here.Count) % here.Count;
        Activate(here[next]);
    }

    public void CloseActive()
    {
        if (ActiveWindow is { } window) Close(window);
    }

    public void MaximizeActive()
    {
        if (ActiveWindow is { IsFullscreen: false } window) window.IsMaximized = true;
    }

    /// <summary>Alt+Dole: sa celog ekrana ili maksimizovan se vraća, a običan se minimizuje.</summary>
    public void RestoreOrMinimizeActive()
    {
        if (ActiveWindow is not { } window) return;

        if (window.IsFullscreen) window.IsFullscreen = false;
        else if (window.IsMaximized) window.IsMaximized = false;
        else Minimize(window);
    }

    public void MoveActive(int dx, int dy) => ActiveWindow?.MoveBy(dx * KeyboardStep, dy * KeyboardStep);

    public void ResizeActive(int dw, int dh) => ActiveWindow?.ResizeBy(dw * KeyboardStep, dh * KeyboardStep);

    /// <summary>Super+Shift+N: aktivni prozor prelazi na drugi ekran (kao Win+Shift+strelica u Windows-u).</summary>
    public void MoveActiveToOtherScreen()
    {
        if (ActiveWindow is not { } window) return;

        var areas = WorkAreas;
        if (areas.Count < 2)
        {
            Notify("Drugi ekran nije priključen ili radna površina nije proširena.");
            return;
        }

        var from = WorkAreaAt(window.Center);
        var to = areas[from == areas[0] ? 1 : 0];
        window.MoveToArea(from, to);
        SetScreen(to == areas[1]);
        RefreshCovered();
    }

    private void ActivateTopmost()
    {
        var top = Windows.Where(w => w.IsOnDesktop).OrderByDescending(w => w.ZIndex).FirstOrDefault();
        if (top is not null) Activate(top);
    }

    // ---- zaključavanje ----

    /// <summary>Zaključava ekran, ali samo ako nalog ima lozinku (inače bi ostao zaključan zauvek).</summary>
    public Task LockAsync() => LockCoreAsync(quiet: false);

    /// <param name="quiet">Bez poruke kad nalog nema lozinku (mirovanje i poklopac rade i bez zaključavanja).</param>
    private async Task LockCoreAsync(bool quiet)
    {
        if (IsCovered) return;

        var check = await Services.Auth.CheckAsync();
        if (!check.Allowed)
        {
            if (!quiet) Notify(check.Message);
            return;
        }

        DismissNotice();
        CloseLauncher(restoreFocus: false);
        CloseFlyouts(restoreFocus: false);
        Lock.Show();
    }

    // Unos, mirovanje, crn ekran i poklopac: DesktopViewModel.Power.cs

    /// <summary>Čita bateriju: oznaku u traci i da li se radi na bateriji (ušteda napajanja).</summary>
    public void RefreshBattery()
    {
        var onBattery = Services.System.OnBattery();
        if (onBattery != _onBattery)
        {
            _onBattery = onBattery;
        }

        if (Services.System.Battery() is { } battery)
        {
            _batteryPercent = battery.Percent;
            IsCharging = battery.Status == "puni se";
            BatteryText = $"{battery.Percent} %";
        }
        else
        {
            IsCharging = false;
            BatteryText = "";
        }

        Raise(nameof(IsBatteryLow));
        Raise(nameof(IsBatteryCritical));
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var formats = Services.Settings.Current.FormatsOrDefault();
        ClockText = formats.Time(now);
        ClockDateText = formats.ShortDate(now);
        DateText = CalendarViewModel.LongDate(DateOnly.FromDateTime(now));
        Calendar.Refresh();
    }
}
