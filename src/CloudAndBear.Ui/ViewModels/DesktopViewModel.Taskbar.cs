using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Šta je otvoreno iznad trake (najviše jedno).</summary>
public enum PanelFlyout
{
    None,
    Quick,
    Calendar,
    Overflow,
    Usb,
    Menu,
    Power,
    Wallpaper,
    Carousel,
    Clipboard,
    Overview,
}

/// <summary>Traka po uzoru na Windows: dugmad aplikacija, brza podešavanja, kalendar i obaveštenja.</summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Zakačeni dok korisnik ne promeni (nazivi naših aplikacija i imena <c>.desktop</c> fajlova).</summary>
    public static readonly IReadOnlyList<string> DefaultPins = ["Fajlovi", "firefox-esr", "Terminal", "Uređivač teksta", "Podešavanja"];

    private PanelFlyout _flyout;
    private TaskMenuViewModel? _taskMenu;
    private bool? _wifi;
    private bool _switchingWifi;
    private QuickTileViewModel _wifiTile = null!;
    private QuickTileViewModel _bluetoothTile = null!;
    private QuickTileViewModel _quietTile = null!;

    public NotificationsViewModel Notifications { get; private set; } = null!;

    public CalendarViewModel Calendar { get; } = new();

    /// <summary>Dugmad na traci: zakačene aplikacije, pa ostale otvorene redom otvaranja.</summary>
    public ObservableCollection<TaskbarItemViewModel> TaskbarItems { get; } = [];

    /// <summary>Pločice u brzim podešavanjima.</summary>
    public IReadOnlyList<QuickTileViewModel> Tiles { get; private set; } = [];

    public ICommand ToggleQuickCommand { get; private set; } = null!;
    public ICommand ToggleCalendarCommand { get; private set; } = null!;
    public ICommand ToggleOverflowCommand { get; private set; } = null!;
    public ICommand ToggleUsbCommand { get; private set; } = null!;
    public ICommand TogglePowerMenuCommand { get; private set; } = null!;
    public ICommand OpenSettingsCommand { get; private set; } = null!;

    private void CreateTaskbar()
    {
        Notifications = new NotificationsViewModel(Services.Settings);
        Notifications.FocusFinished += () => Notify("Fokus je završen.", background: true);
        Notifications.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NotificationsViewModel.IsDoNotDisturb)) UpdateTiles();
        };

        ToggleQuickCommand = new RelayCommand(() => Toggle(PanelFlyout.Quick));
        ToggleCalendarCommand = new RelayCommand(() => Toggle(PanelFlyout.Calendar));
        ToggleOverflowCommand = new RelayCommand(() => Toggle(PanelFlyout.Overflow));
        ToggleUsbCommand = new RelayCommand(() => IsUsbOpen = !IsUsbOpen);
        TogglePowerMenuCommand = new RelayCommand(() => Toggle(PanelFlyout.Power));
        OpenSettingsCommand = new RelayCommand(() => OpenFromFlyout("Podešavanja"));
        ShortcutsCommand = new RelayCommand(OpenShortcuts);

        _wifiTile = new QuickTileViewModel("network", "Mreža", Icons.Network, ToggleWifi, () => OpenFromFlyout("Mreža"));
        _bluetoothTile = new QuickTileViewModel("bluetooth", "Bluetooth", Icons.Bluetooth, () => _ = ToggleBluetoothAsync(),
            () => OpenFromFlyout("Bluetooth"));
        _quietTile = new QuickTileViewModel("quiet", "Ne uznemiravaj", Icons.BellOff,
            () => Notifications.ToggleDoNotDisturb.Execute(null));
        Tiles = [_wifiTile, _bluetoothTile, _quietTile];   // zaključavanje je dugme u gornjem redu

        Windows.CollectionChanged += (_, e) =>
        {
            if (IsMenuOpen) CloseFlyouts(restoreFocus: false);   // spisak prozora u meniju više ne važi

            foreach (var window in e.NewItems?.OfType<WindowViewModel>() ?? [])
                window.PropertyChanged += (_, changed) =>
                {
                    if (changed.PropertyName is nameof(WindowViewModel.IsActive) or nameof(WindowViewModel.IsMinimized)
                        or nameof(WindowViewModel.Title)) RefreshTaskbar();
                    // šta prekriva traku: ceo ekran, redosled i ekran na kom je prozor
                    if (changed.PropertyName is nameof(WindowViewModel.IsFullscreen) or nameof(WindowViewModel.IsMinimized)
                        or nameof(WindowViewModel.ZIndex) or nameof(WindowViewModel.Left) or nameof(WindowViewModel.Top)) RefreshCovered();
                };
            RefreshTaskbar();
            RefreshCovered();
        };
    }

    // ---- šta je otvoreno iznad trake ----

    public PanelFlyout OpenFlyout => _flyout;

    public bool IsFlyoutOpen => _flyout != PanelFlyout.None;

    /// <summary>Brza podešavanja: pločice i klizači.</summary>
    public bool IsQuickOpen
    {
        get => _flyout == PanelFlyout.Quick;
        set => SetOpen(PanelFlyout.Quick, value);
    }

    /// <summary>Obaveštenja i kalendar.</summary>
    public bool IsCalendarOpen
    {
        get => _flyout == PanelFlyout.Calendar;
        set => SetOpen(PanelFlyout.Calendar, value);
    }

    /// <summary>Skrivene ikone.</summary>
    public bool IsOverflowOpen
    {
        get => _flyout == PanelFlyout.Overflow;
        set => SetOpen(PanelFlyout.Overflow, value);
    }

    /// <summary>Prozor sa prenosivim diskovima (bez diska se ne otvara).</summary>
    public bool IsUsbOpen
    {
        get => _flyout == PanelFlyout.Usb;
        set => SetOpen(PanelFlyout.Usb, value && Usb.HasDrives);
    }

    public bool IsMenuOpen => _flyout == PanelFlyout.Menu;

    /// <summary>Meni napajanja (zaključaj, mirovanje, odjava, restart, isključi): fioka sa desne ivice.</summary>
    public bool IsPowerMenuOpen
    {
        get => _flyout == PanelFlyout.Power;
        set => SetOpen(PanelFlyout.Power, value);
    }

    /// <summary>Meni iznad dugmeta na traci (ili stavke pokretača).</summary>
    public TaskMenuViewModel? TaskMenu
    {
        get => _taskMenu;
        private set => Set(ref _taskMenu, value);
    }

    /// <summary>U traci ima skrivenih ikona (diskovi, Bluetooth).</summary>
    public bool HasOverflow => Usb.HasDrives || HasBluetooth;

    private void SetOpen(PanelFlyout flyout, bool open)
    {
        if (open) SetFlyout(flyout);
        else if (_flyout == flyout) SetFlyout(PanelFlyout.None);
    }

    private void Toggle(PanelFlyout flyout) => SetOpen(flyout, _flyout != flyout);

    /// <summary>Zatvara ono iznad trake; tastatura se vraća aktivnom prozoru (osim kad se odmah daje drugom).</summary>
    public void CloseFlyouts(bool restoreFocus = true) => SetFlyout(PanelFlyout.None, restoreFocus);

    private void SetFlyout(PanelFlyout next, bool restoreFocus = true)
    {
        if (next == _flyout) return;

        _flyout = next;
        PowerPending = null;   // pitanje "restartovati?" ne ostaje otvoreno kad se meni zatvori
        if (next != PanelFlyout.None)
        {
            CloseLauncher(restoreFocus: false);
            DismissNotice();   // obaveštenje bi prekrilo ono što se otvara
        }

        foreach (var name in new[] { nameof(OpenFlyout), nameof(IsFlyoutOpen), nameof(IsQuickOpen), nameof(IsCalendarOpen),
                     nameof(IsOverflowOpen), nameof(IsUsbOpen), nameof(IsMenuOpen), nameof(IsPowerMenuOpen), nameof(IsWallpaperOpen), nameof(IsCarouselOpen), nameof(IsClipboardOpen), nameof(IsOverviewOpen) })
            Raise(name);

        switch (next)
        {
            case PanelFlyout.Carousel:
            case PanelFlyout.Wallpaper:
                WallpaperPicker.Refresh();
                break;
            case PanelFlyout.Quick:
                RefreshBrightness();
                _ = RefreshAudioAsync();
                _ = RefreshWifiAsync();
                _ = RefreshBluetoothAsync();
                break;
            case PanelFlyout.Calendar:
                Calendar.GoToday();
                Notifications.MarkRead();
                break;
            case PanelFlyout.Usb:
                Usb.Message = "";
                _ = Usb.RefreshAsync();
                break;
            case PanelFlyout.None:
                if (restoreFocus && !IsLauncherOpen) ActiveWindow?.RequestFocus();   // pokretač zadržava tastaturu
                break;
        }
    }

    /// <summary>Taster za muziku: radnja ide programu koji pušta; ako takvog nema, kratka poruka.</summary>
    public void MediaKey(MediaAction action) => _ = MediaKeyAsync(action);

    public async Task MediaKeyAsync(MediaAction action)
    {
        if (!await Services.Media.SendAsync(action)) Notify("Nijedan program ne pušta muziku.", record: false);
    }

    private static readonly AppInfo ShortcutsApp =
        new("Prečice", Icons.Keyboard, () => new ShortcutsViewModel(), Width: 880, Height: 600);

    public ICommand ShortcutsCommand { get; private set; } = null!;

    /// <summary>Otvara prozor sa spiskom prečica (jedan; ako je već otvoren, dolazi napred).</summary>
    public void OpenShortcuts()
    {
        CloseFlyouts(restoreFocus: false);
        Open(ShortcutsApp);
        ActiveWindow?.RequestFocus();
    }

    private void OpenFromFlyout(string app)
    {
        CloseFlyouts(restoreFocus: false);
        OpenApp(app);
        ActiveWindow?.RequestFocus();   // i kad je već bio otvoren i aktivan
    }

    // ---- pločice ----

    private void UpdateTiles()
    {
        if (_wifi is { } wifi)
        {
            _wifiTile.Title = "Wi-Fi";
            _wifiTile.IsOn = wifi;
            _wifiTile.Detail = wifi ? NetworkTooltip : "Wi-Fi je isključen";
        }
        else
        {
            _wifiTile.Title = "Mreža";
            _wifiTile.IsOn = Network.Kind is LinkKind.Wired or LinkKind.Wifi;
            _wifiTile.Detail = NetworkTooltip;
        }

        _bluetoothTile.IsVisible = HasBluetooth;
        _bluetoothTile.IsOn = HasBluetooth && !IsBluetoothOff;
        _bluetoothTile.Detail = BluetoothTooltip;
        _quietTile.IsOn = Notifications.IsDoNotDisturb;
        _quietTile.Detail = _quietTile.IsOn ? "Ne uznemiravaj: uključeno" : "Ne uznemiravaj: isključeno";
    }

    /// <summary>Čita da li je Wi-Fi uključen (pri otvaranju brzih podešavanja).</summary>
    public async Task RefreshWifiAsync()
    {
        try
        {
            _wifi = await Services.Network.WifiEnabledAsync();
        }
        catch (Exception)
        {
            _wifi = null;
        }

        UpdateTiles();
    }

    // sa Wi-Fi adapterom pločica ga uključuje i isključuje, a bez njega otvara Mrežu
    private void ToggleWifi()
    {
        if (_wifi is null) OpenFromFlyout("Mreža");
        else _ = SwitchWifiAsync(!_wifi.Value);
    }

    private async Task SwitchWifiAsync(bool on)
    {
        if (_switchingWifi) return;
        _switchingWifi = true;
        try
        {
            var result = await Services.Network.SetWifiAsync(on);
            if (!result.Ok) Notify($"Wi-Fi nije promenjen: {Services.Network.Explain(result)}");
        }
        catch (Exception e)
        {
            Notify($"Wi-Fi nije promenjen: {e.Message}");
        }
        finally
        {
            _switchingWifi = false;
        }

        await RefreshWifiAsync();
        await RefreshNetworkAsync();
    }

    private async Task ToggleBluetoothAsync()
    {
        var result = await Services.Bluetooth.SetPowerAsync(IsBluetoothOff);
        if (!result.Ok) Notify(result.Message);
        await RefreshBluetoothAsync();
    }

    // ---- dugmad aplikacija ----

    public IReadOnlyList<string> PinnedApps => Services.Settings.Current.PinnedApps ?? DefaultPins;

    private AppInfo? EntryFor(string key) => _entries.FirstOrDefault(e => e.App.Group == key)?.App;

    /// <summary>Usklađuje dugmad na traci sa zakačenim aplikacijama i prozorima; postojeća ostaju ista.</summary>
    private void RefreshTaskbar()
    {
        var open = Windows.GroupBy(w => w.App.Group).ToDictionary(g => g.Key, g => (IReadOnlyList<WindowViewModel>)g.ToList());
        var pins = PinnedApps;
        // zakačen program koji nije instaliran se ne prikazuje (ostaje zakačen za kasnije)
        var keys = pins.Where(p => open.ContainsKey(p) || EntryFor(p) is not null)
            .Concat(Windows.Select(w => w.App.Group)).Distinct().ToList();

        for (var i = TaskbarItems.Count - 1; i >= 0; i--)
            if (!keys.Contains(TaskbarItems[i].Key)) TaskbarItems.RemoveAt(i);

        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            var item = TaskbarItems.FirstOrDefault(t => t.Key == key);
            if (item is null) TaskbarItems.Insert(i, item = new TaskbarItemViewModel(key, ClickTask));
            else if (TaskbarItems.IndexOf(item) != i) TaskbarItems.Move(TaskbarItems.IndexOf(item), i);

            item.Update(EntryFor(key), open.GetValueOrDefault(key) ?? [], pins.Contains(key));
        }
    }

    /// <summary>
    /// Klik na dugme aplikacije: bez prozora je pokreće, jedan prozor umanji ili vrati, a između više njih se bira.
    /// </summary>
    public void ClickTask(TaskbarItemViewModel item)
    {
        if (item.Windows.Count == 1)
        {
            CloseFlyouts(restoreFocus: false);
            ToggleFromPanel(item.Windows[0]);
        }
        else if (item.IsMultiple)
        {
            if (IsMenuOpen && TaskMenu?.Item == item) CloseFlyouts();
            else ShowMenu(new TaskMenuViewModel(item.Title, WindowEntries(item), [], item));
        }
        else if (item.App is { } app)
        {
            CloseFlyouts(restoreFocus: false);
            Open(app);
        }
    }

    /// <summary>Srednji klik: još jedan prozor.</summary>
    public void OpenAnother(TaskbarItemViewModel item)
    {
        if (item.App is not { } app) return;

        CloseFlyouts(restoreFocus: false);
        Open(app);
    }

    /// <summary>Desni klik na dugme aplikacije: njeni prozori, novi prozor, kačenje i zatvaranje.</summary>
    public void OpenTaskMenu(TaskbarItemViewModel item)
    {
        var actions = new List<TaskMenuEntry>();
        if (item.App is { } app && (!item.IsRunning || app.AllowMultiple || app.Launch is not null))
            actions.Add(Action(item.IsRunning ? "Otvori novi prozor" : "Otvori", () => Open(app)));
        if (item.IsPinned) actions.Add(Action("Otkači sa trake", () => SetPinned(item.Key, false)));
        else if (item.App is not null) actions.Add(Action("Zakači na traku", () => SetPinned(item.Key, true)));
        if (item.IsRunning)
        {
            var windows = item.Windows;
            actions.Add(Action(item.IsMultiple ? "Zatvori sve prozore" : "Zatvori prozor", () =>
            {
                foreach (var window in windows) Close(window);
            }));
        }

        ShowMenu(new TaskMenuViewModel(item.Title, item.IsMultiple ? WindowEntries(item) : [], actions, item));
    }

    /// <summary>Desni klik na stavku pokretača: otvaranje i kačenje na traku.</summary>
    public void OpenEntryMenu(AppEntryViewModel entry, Point at)
    {
        var key = entry.App.Group;
        var pinned = PinnedApps.Contains(key);
        ShowMenu(new TaskMenuViewModel(entry.Title, [],
        [
            Action("Otvori", () => Open(entry.App)),
            Action(pinned ? "Otkači sa trake" : "Zakači na traku", () => SetPinned(key, !pinned)),
            Action(IsInDock(key) ? $"Otkači iz okruženja {Dock.Selected.Title}" : $"Zakači u okruženje {Dock.Selected.Title}", () => SetDockApp(key, !IsInDock(key))),
            // grupe pokretača: program se premešta u grupu po izboru, a izbor se pamti
            .. FolderChoices(entry).Select(folder => Action($"U grupu {folder}", () => MoveToFolder(entry, folder))),
            Action("U novu grupu…", () => StartNewGroup(entry)),
            .. IsMovedByUser(entry) ? new[] { Action("Vrati u podrazumevanu grupu", () => MoveToFolder(entry, null)) } : [],
        ], At: at));
    }

    /// <summary>Kači aplikaciju na traku (na kraj zakačenih) ili je otkači.</summary>
    public void SetPinned(string key, bool pinned)
    {
        var pins = PinnedApps.Where(p => p != key).ToList();
        if (pinned) pins.Add(key);
        Services.Settings.Update(s => s with { PinnedApps = pins });
        RefreshTaskbar();
    }

    /// <summary>
    /// Prevlačenje dugmeta na traci: zakačen program staje na mesto dugmeta na koje je spušten (redosled se pamti).
    /// Nezakačen otvoren program se ne pomera: njegovo mesto je iza zakačenih.
    /// </summary>
    public void ReorderTask(TaskbarItemViewModel item, TaskbarItemViewModel target)
    {
        var pins = PinnedApps.ToList();
        var from = pins.IndexOf(item.Key);
        if (from < 0 || item == target) return;

        var to = pins.IndexOf(target.Key);
        if (to < 0) to = pins.Count - 1;   // spušten na nezakačen program: ide na kraj zakačenih
        pins.RemoveAt(from);
        pins.Insert(to, item.Key);
        Services.Settings.Update(s => s with { PinnedApps = pins });
        RefreshTaskbar();
    }

    // ---- desni klik ----

    /// <summary>Da li je tačka (u merama pogleda) na praznom desktopu, a ne na nekom prozoru.</summary>
    public bool IsDesktopAt(Point point) =>
        !Windows.Any(w => w.IsOnDesktop && new Rect(w.Left, w.Top, w.Width, w.Height).Contains(point));

    /// <summary>Desni klik po praznom desktopu.</summary>
    public void OpenDesktopMenu(Point at)
    {
        if (IsCovered) return;

        TaskMenuEntry Item(string text, Action run, bool group = false) => new(text, new RelayCommand(run), StartsGroup: group);
        OpenContextMenu(
        [
            Item("Otvori Terminal", () => OpenApp("Terminal")),
            Item("Fajlovi", () => OpenApp("Fajlovi")),
            Item("Pregled prozora", ToggleOverview, group: true),
            Item("Izaberi pozadinu", () => ToggleCarouselCommand.Execute(null)),
            Item(ShowDesktopIcons ? "Sakrij ikone na desktopu" : "Prikaži ikone na desktopu", ToggleDesktopIcons),
            Item("Podešavanja", () => OpenApp("Podešavanja")),
            Item("Zaključaj", () => LockCommand.Execute(null), group: true),
        ], at);
    }

    /// <summary>
    /// Meni na desni klik, na mestu miša (tačka od ugla ekrana na kom se radi). Stavka prvo zatvara meni, a ona koja
    /// sada ne može da se izvrši je siva.
    /// </summary>
    public void OpenContextMenu(IReadOnlyList<TaskMenuEntry> entries, Point at)
    {
        var wrapped = entries.Select(entry => entry with
        {
            Command = new RelayCommand(() =>
            {
                CloseFlyouts(restoreFocus: false);
                ActiveWindow?.RequestFocus();   // pre radnje: ono što radnja otvori sme da uzme tastaturu
                entry.Command.Execute(null);
            }, () => entry.Command.CanExecute(null)),
        }).ToList();
        ShowMenu(new TaskMenuViewModel("", [], wrapped, At: at, AtPointer: true));
    }

    private void ShowMenu(TaskMenuViewModel menu)
    {
        if (IsMenuOpen) CloseFlyouts(restoreFocus: false);
        TaskMenu = menu;
        SetFlyout(PanelFlyout.Menu);
    }

    private List<TaskMenuEntry> WindowEntries(TaskbarItemViewModel item) => item.Windows.Select(window => new TaskMenuEntry(
        window.Title,
        new RelayCommand(() =>
        {
            CloseFlyouts(restoreFocus: false);
            Activate(window);
            window.RequestFocus();
        }),
        Close: new RelayCommand(() =>
        {
            CloseFlyouts(restoreFocus: false);
            Close(window);
            ActiveWindow?.RequestFocus();
        }),
        IsActive: window.IsActive)).ToList();

    private TaskMenuEntry Action(string text, Action run) => new(text, new RelayCommand(() =>
    {
        CloseFlyouts(restoreFocus: false);
        run();
        ActiveWindow?.RequestFocus();
    }));
}
