using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class DesktopView : UserControl
{
    private readonly DesktopViewModel _desktop;
    private object? _cursorOwner;
    private ClientCursor _cursor;
    private WriteableBitmap? _cursorImage;
    private Point? _pointerAt;
    private bool _drawsCursor;
    private Action<string>? _externalCopy;
    private Action<string>? _storedCopy;
    private IReadOnlyList<Rect> _clip = [];

    // na PC-u izmišljeni podaci, na Linuxu pravi (vidi DesktopServices.Create)
    public DesktopView() : this(DesktopServices.Create())
    {
    }

    // ključevi koje boji akcenat: naši i oni koje Fluent kontrole traže pri crtanju
    private static readonly string[] AccentKeys =
    [
        "AccentBrush", "SystemControlFocusVisualPrimaryBrush", "SystemControlHighlightAccentBrush", "ProgressBarForeground",
        "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed",
        "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed",
        "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed",
        "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver",
        "AccentButtonBackground", "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
    ];

    // tamne površine koje okruženje oboji svojom nijansom (uzor ML4W: cela paleta prati pozadinu): ključ, udeo boje, providnost
    private static readonly (string Key, double Mix, byte Alpha)[] SurfaceKeys =
    [
        ("WindowGlassBrush", 0.08, 0xBC), ("CardGlassBrush", 0.16, 0x72), ("GlassTintBrush", 0.08, 0xB0),
        ("SurfaceBrush", 0.08, 0xFF), ("SurfaceRaisedBrush", 0.14, 0xFF), ("BorderBrush", 0.28, 0xFF),
    ];

    // boja se menja samo u ovom pogledu (resursi pogleda imaju prednost nad temom); null vraća boju teme
    // okruženje sa svojom bojom boji i površine; boja iz Podešavanja menja samo naglasak
    private void ApplyAccent(string? color, bool surfaces = true)
    {
        foreach (var key in AccentKeys) Resources.Remove(key);
        foreach (var surface in SurfaceKeys) Resources.Remove(surface.Key);
        if (color is null) return;

        var accent = Color.Parse(color);
        var brush = new SolidColorBrush(accent);
        foreach (var key in AccentKeys) Resources[key] = brush;
        if (!surfaces) return;

        byte Mix(byte dark, byte light, double weight) => (byte)Math.Round(dark + (light - dark) * weight);
        foreach (var (key, weight, alpha) in SurfaceKeys)
            Resources[key] = new SolidColorBrush(Color.FromArgb(alpha, Mix(0x0B, accent.R, weight), Mix(0x11, accent.G, weight), Mix(0x14, accent.B, weight)));
    }

    private void UpdateAccent()
    {
        if (_desktop.Dock.Selected.Accent is { } own) ApplyAccent(own);
        else ApplyAccent(AccentCatalog.Valid(_desktop.Services.Settings.Current.Accent), surfaces: false);
    }

    public DesktopView(DesktopServices services)
    {
        _desktop = new DesktopViewModel(services);
        InitializeComponent();
        InitEntryDrag();
        DataContext = _desktop;
        _desktop.CaptureScreen = CaptureScreen;
        _desktop.BeginRegionCapture = BeginSnip;
        _desktop.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DesktopViewModel.IsNamingGroup) && _desktop.IsNamingGroup)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => NewGroupBox.Focus());
            else if (e.PropertyName == nameof(DesktopViewModel.IsLauncherOpen) && !_desktop.IsLauncherOpen) _desktop.CancelNewGroup();
        };
        // čitač ekrana: kontrola koja dobije tastaturu se izgovara
        AddHandler(GotFocusEvent, (_, e) =>
        {
            if (_desktop.IsScreenReaderOn && e.Source is Control focused) _desktop.Say(ScreenReaderText.Describe(focused));
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _desktop.CaptureArea = CaptureArea;
        _desktop.GrabScreenFrame = GrabFrame;
        Snip.Selected += SaveSnip;
        Snip.Copied += CopySnip;
        Snip.TextRequested += ReadSnipText;
        Snip.Cancelled += EndSnip;

        // pilule crtaju zamućen isečak pozadine ispod sebe ("staklo"); izvor prati sliku pozadine glavnog ekrana
        Glass.SetSource(this, new GlassSource(this, Wallpaper));

        // boja akcenta prati okruženje izabrano u doku
        _desktop.Dock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DockViewModel.Selected)) UpdateAccent();
        };
        UpdateAccent();

        // veličina teksta i kursora iz Podešavanja (Pristupačnost) važi odmah
        AccessibilityTheme.Apply(Application.Current, services.Settings.Current.AccessibilityOrDefault().TextPercent);
        services.Settings.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            AccessibilityTheme.Apply(Application.Current, services.Settings.Current.AccessibilityOrDefault().TextPercent);
            UpdateCursor();
            UpdateAccent();
        });

        // maksimizovan prozor popunjava radnu površinu (sve iznad trake)
        LayoutUpdated += (_, _) => UpdateLayoutMetrics();
        ApplyScreens();

        // kad se pokretač otvori, kursor ide u polje za pretragu
        _desktop.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DesktopViewModel.WorkAreas) or nameof(DesktopViewModel.WindowAreas)
                or nameof(DesktopViewModel.IsCovered) or nameof(DesktopViewModel.OnSecondScreen)) ApplyScreens();
            if (e.PropertyName == nameof(DesktopViewModel.OnSecondScreen)) UpdateOverlayInsets();
            if (e.PropertyName == nameof(DesktopViewModel.IsCovered) && _desktop.IsCovered) EndSnip();   // zaključan ekran prekida biranje snimka
            if (e.PropertyName == nameof(DesktopViewModel.AutoHide)) UpdateLayoutMetrics();   // raspored se ne menja, pa ga niko drugi ne javlja
            if (e.PropertyName == nameof(DesktopViewModel.IsLauncherOpen) && _desktop.IsLauncherOpen)
                Dispatcher.UIThread.Post(() => SearchBox.Focus());
            if (e.PropertyName == nameof(DesktopViewModel.TaskMenu)) PlaceMenu();
            // meni na desni klik se postavlja po svojoj veličini, pa tek kad je vidljiv
            if (e.PropertyName == nameof(DesktopViewModel.IsMenuOpen) && _desktop is { IsMenuOpen: true, TaskMenu.AtPointer: true }) PlaceMenu();
            // tastatura ide u ono što se otvorilo iznad trake (Escape ga zatvara)
            if (e.PropertyName == nameof(DesktopViewModel.OpenFlyout) && _desktop.IsFlyoutOpen)
                Dispatcher.UIThread.Post(FocusFlyout, DispatcherPriority.Loaded);   // posle rasporeda: pogled tek tada postoji
        };

        Flyouts.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;

            _desktop.CloseFlyouts();
            e.Handled = true;
        };
    }

    private double _overlayTop;
    private double _overlayBottom;

    // radna površina prozora je ono što ostaje između statusne pilule, doka okruženja i doka programa
    private void UpdateLayoutMetrics()
    {
        if (Workspace.Bounds is { Width: > 0, Height: > 0 } work && PrimaryScreen.Bounds.Width > 0
            && Workspace.TranslatePoint(default, PrimaryScreen) is { } origin)
        {
            var area = new Rect(origin, work.Size);

            // sakrivena traka gore i dok levo ne zauzimaju mesto: prozori dobijaju ceo ekran, osim doka programa dole
            if (_desktop.AutoHide)
            {
                var bottom = DockHost.Bounds.Height + DockHost.Margin.Top + DockHost.Margin.Bottom;
                area = new Rect(0, 0, PrimaryScreen.Bounds.Width, Math.Max(0, PrimaryScreen.Bounds.Height - bottom));
            }

            _desktop.SetWorkArea(area, PrimaryScreen.Bounds.Size);
        }

        UpdateOverlayInsets();
    }

    private const double EdgeReveal = 3;

    // sakrivena traka i dok: pojavljuju se uz samu ivicu, a ostaju dok je miš na njima (ili u pojasu između ivice i njih)
    private void UpdateEdgeHover(Point point)
    {
        UpdateSecondDockHover(point);
        if (!_desktop.AutoHide) return;

        var screen = PrimaryScreen.Bounds;
        if (!screen.Contains(point))
        {
            _desktop.HoverEdges(false, false);
            return;
        }

        var local = new Point(point.X - screen.X, point.Y - screen.Y);
        var top = local.Y <= EdgeReveal;
        var left = local.X <= EdgeReveal;
        if (!top && _desktop.IsTopHover && StatusBar.TranslatePoint(default, PrimaryScreen) is { } bar)
            top = new Rect(bar.X - 8, 0, StatusBar.Bounds.Width + 16, bar.Y + StatusBar.Bounds.Height + 8).Contains(local);
        if (!left && _desktop.IsLeftHover && DockBar.TranslatePoint(default, PrimaryScreen) is { } dock)
            left = new Rect(0, dock.Y - 8, dock.X + DockBar.Bounds.Width + 8, DockBar.Bounds.Height + 16).Contains(local);

        _desktop.HoverEdges(top, left);
    }

    /// <summary>Dok okruženja na drugom ekranu je uz njegovu desnu ivicu (taj ekran je desno od glavnog, pa mu je desna ivica spoljna).</summary>
    internal bool IsSecondDockOnRight => _desktop.Services.Screens.Layout is { } screens && screens.Secondary.X >= screens.Primary.Right;

    // dok okruženja na drugom ekranu: pojavljuje se uz spoljnu bočnu ivicu tog ekrana (ne uz ivicu koju deli sa glavnim,
    // gde bi iskakao pri svakom prelasku miša sa ekrana na ekran) i ostaje dok je miš na njemu
    private void UpdateSecondDockHover(Point point)
    {
        if (_desktop.Services.Screens.Layout is not { } screens || !screens.Secondary.Contains(point))
        {
            _desktop.HoverSecondDock(false);
            return;
        }

        var screen = screens.Secondary;
        var local = new Point(point.X - screen.X, point.Y - screen.Y);
        var right = IsSecondDockOnRight;
        var over = right ? local.X >= screen.Width - 1 - EdgeReveal : local.X <= EdgeReveal;
        if (!over && _desktop.IsSecondDockHover && SecondDockBar.TranslatePoint(default, SecondScreen) is { } dock)
        {
            var (width, height) = (SecondDockBar.Bounds.Width, SecondDockBar.Bounds.Height);
            over = (right
                ? new Rect(dock.X - 8, dock.Y - 8, screen.Width - dock.X + 8, height + 16)
                : new Rect(0, dock.Y - 8, dock.X + width + 8, height + 16)).Contains(local);
        }

        _desktop.HoverSecondDock(over);
    }

    // pokretač, meniji i obaveštenja stoje između pilula: na drugom ekranu je samo traka dole
    private void UpdateOverlayInsets()
    {
        var second = _desktop.OnSecondScreen && SecondTaskbar is not null;
        // pilule imaju razmak od ivice (Margin) koji je deo mesta koje zauzimaju
        _overlayTop = second ? 0 : StatusHost.Bounds.Height + StatusHost.Margin.Top + StatusHost.Margin.Bottom;
        _overlayBottom = second ? SecondTaskbar!.Bounds.Height : DockHost.Bounds.Height + DockHost.Margin.Top + DockHost.Margin.Bottom;
        if (TopSpacer.Height != _overlayTop) TopSpacer.Height = _overlayTop;
        if (BottomSpacer.Height != _overlayBottom) BottomSpacer.Height = _overlayBottom;
    }

    private void FocusFlyout()
    {
        static void First(Control popup) =>
            popup.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible)?.Focus();

        switch (_desktop.OpenFlyout)
        {
            case PanelFlyout.Quick:
                Quick.FocusVolume();
                break;
            case PanelFlyout.Calendar:
                CalendarPopup.FocusCalendar();
                break;
            case PanelFlyout.Overflow:
                PlaceOverflow();
                First(OverflowPopup);
                break;
            case PanelFlyout.Usb:
                First(UsbPopup);
                break;
            case PanelFlyout.Clipboard:
                First(ClipboardPopup);
                break;
            case PanelFlyout.Power:
                First(PowerPopup);
                break;
            case PanelFlyout.Carousel:
                CarouselPopup.Focus();
                break;
            case PanelFlyout.Overview:
                if (_desktop.HasOverviewWindows) First(OverviewPopup);
                else OverviewPopup.Focus();
                break;
            case PanelFlyout.Wallpaper:
                First(WallpaperPopup);
                break;
            case PanelFlyout.Menu:
                First(TaskMenuPopup);
                break;
        }
    }

    // skrivene ikone stoje iznad strelice u traci dole
    private void PlaceOverflow()
    {
        if (Taskbar.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("overflow")) is not { } arrow
            || arrow.TranslatePoint(new Point(arrow.Bounds.Width / 2, 0), this) is not { } center) return;

        var screen = CurrentScreen;
        var right = screen.Right - center.X - OverflowPopup.Bounds.Width / 2;
        OverflowPopup.Margin = new Thickness(0, 0, Math.Max(8, right), 12);
    }

    // meni stoji iznad svog dugmeta na traci, a iz pokretača tamo gde je kliknuto
    private void PlaceMenu()
    {
        if (_desktop.TaskMenu is not { } menu) return;

        const double width = 280;
        double left = 0, bottom = 12;
        var screen = CurrentScreen;
        if (menu is { AtPointer: true, At: { } pointer })
        {
            if (_desktop.IsMenuOpen) PlaceAtPointer(pointer, width, screen);
            return;
        }

        TaskMenuPopup.VerticalAlignment = VerticalAlignment.Bottom;
        var bar = _desktop.OnSecondScreen ? SecondTaskbar : Taskbar;
        if (menu.Item is { } item && bar?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.DataContext == item) is { } button
            && button.TranslatePoint(new Point(button.Bounds.Width / 2, 0), this) is { } center)
            left = center.X - screen.X - width / 2;
        else if (menu.At is { } at)
        {
            var workspace = screen.Height - _overlayBottom;
            left = at.X;
            bottom = Math.Clamp(workspace - at.Y, 12, Math.Max(12, workspace - 160));
        }

        TaskMenuPopup.Margin = new Thickness(Math.Clamp(left, 8, Math.Max(8, screen.Width - width - 8)), 0, 0, bottom);
    }

    // od miša nadole i udesno; kad tako ne staje iznad trake, nagore ili ulevo
    private void PlaceAtPointer(Point at, double width, Rect screen)
    {
        TaskMenuPopup.VerticalAlignment = VerticalAlignment.Top;
        TaskMenuPopup.Margin = default;
        UpdateLayout();

        var height = TaskMenuPopup.Bounds.Height;
        var workspace = screen.Height - _overlayBottom;
        var left = at.X + width <= screen.Width ? at.X : at.X - width;
        var top = at.Y + height <= workspace ? at.Y : at.Y - height;
        // iskačući meni stoji u delu između pilula, pa se gornja ivica računa od njegovog početka
        TaskMenuPopup.Margin = new Thickness(Math.Clamp(left, 0, Math.Max(0, screen.Width - width)),
            Math.Clamp(top, _overlayTop, Math.Max(_overlayTop, workspace - height)) - _overlayTop, 0, 0);
    }

    /// <summary>Meni na desni klik iz neke aplikacije; tačka je u merama pogleda desktopa.</summary>
    internal void ShowContextMenu(IReadOnlyList<TaskMenuEntry> entries, Point at) =>
        _desktop.OpenContextMenu(entries, at - CurrentScreen.Position);

    // pregled prozora: umanjena živa slika prozora (prozor koji se sada ne crta ostaje sa ikonom)
    private void OnOverviewShotLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Avalonia.Controls.Shapes.Rectangle shot || shot.Tag is not WindowViewModel window) return;

        var frame = WindowHost.ContainerFromItem(window)?.GetVisualDescendants().OfType<WindowFrame>().FirstOrDefault();
        shot.Fill = frame is { IsEffectivelyVisible: true } ? new VisualBrush { Visual = frame, Stretch = Stretch.Uniform } : null;
    }

    private void OnDesktopIconDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is DesktopIconViewModel icon) icon.Open();
        e.Handled = true;
    }

    private void OnDesktopReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right) return;

        _desktop.OpenDesktopMenu(e.GetPosition(this) - CurrentScreen.Position);
        e.Handled = true;
    }

    // klik van onoga što je otvoreno ga zatvara; desni klik po praznom desktopu odmah otvara meni na tom mestu
    private bool OpenedDesktopMenu(PointerPressedEventArgs e)
    {
        var at = e.GetPosition(this);
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || !_desktop.IsDesktopAt(at)) return false;

        _desktop.OpenDesktopMenu(at - CurrentScreen.Position);
        e.Handled = true;
        return true;
    }

    // ---- prevlačenje programa iz spiska na grupu u levoj koloni ----
    private AppEntryViewModel? _dragEntry;
    private Point _dragFrom;
    private bool _dragging;

    private void InitEntryDrag()
    {
        // dugme samo troši pritisak i puštanje, pa se sluša pre njega
        LauncherList.AddHandler(PointerPressedEvent, (_, e) =>
        {
            _dragging = false;
            _dragEntry = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
                ? (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault()?.DataContext as AppEntryViewModel : null;
            _dragFrom = e.GetPosition(this);
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_dragEntry is null) return;

            var at = e.GetPosition(this);
            if (!_dragging && Math.Abs(at.X - _dragFrom.X) + Math.Abs(at.Y - _dragFrom.Y) < 10) return;

            _dragging = true;
            _desktop.MarkDropFolder(FolderAt(at)?.Title);
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            var entry = _dragEntry;
            _dragEntry = null;
            if (entry is null || !_dragging) return;

            _dragging = false;
            _desktop.MarkDropFolder(null);
            if (FolderAt(e.GetPosition(this)) is { } folder) _desktop.DropOnFolder(entry, folder.Title);
        }, RoutingStrategies.Tunnel);
    }

    private LauncherFolderViewModel? FolderAt(Point at) => FolderList.IsEffectivelyVisible
        ? FolderList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
            b.DataContext is LauncherFolderViewModel && b.TranslatePoint(default, this) is { } origin && new Rect(origin, b.Bounds.Size).Contains(at))?.DataContext as LauncherFolderViewModel
        : null;

    // desni klik na grupu u meniju: preimenovanje i brisanje sopstvene grupe
    private void OnFolderReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right || sender is not Control { DataContext: LauncherFolderViewModel folder }
            || !_desktop.IsOwnFolder(folder.Title)) return;

        _desktop.OpenFolderMenu(folder.Title, e.GetPosition(this) - CurrentScreen.Position);
        e.Handled = true;
    }

    private void OnEntryReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right || sender is not Control { DataContext: AppEntryViewModel entry }) return;

        var at = e.GetPosition(this) - CurrentScreen.Position;
        _desktop.OpenEntryMenu(entry, at);
        e.Handled = true;
    }

    // ekran na kom se radi (poslednji klik), u merama pogleda
    private Rect CurrentScreen => _desktop.Services.Screens.Layout is { } screens
        ? _desktop.OnSecondScreen ? screens.Secondary : screens.Primary
        : new Rect(Bounds.Size);

    private PanelView? SecondTaskbar => SecondTaskbarHost.Children.OfType<PanelView>().FirstOrDefault();

    // dva ekrana: svaki ima traku, a pokretač i prozori iz trake stoje na onom na kom se radi; zaključan ekran je na
    // glavnom. Prozori se vide iznad trake, a preko celog ekrana samo kad je program to tražio.
    private void ApplyScreens()
    {
        var screens = _desktop.Services.Screens.Layout;
        Place(PrimaryScreen, screens?.Primary);
        Place(PrimaryCover, screens?.Primary);
        Place(Overlay, screens is null ? null : CurrentScreen);
        Place(SecondScreen, screens?.Secondary);
        SecondScreen.IsVisible = screens is not null;
        SecondEnvHost.HorizontalAlignment = IsSecondDockOnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        SecondEnvHost.Classes.Set("right", IsSecondDockOnRight);
        if (screens is null) SecondTaskbarHost.Children.Clear();
        else if (SecondTaskbar is null)
        {
            var second = new PanelView { IsSecondary = true };
            second.SizeChanged += (_, e) => _desktop.SetPanelHeight(e.NewSize.Height);   // visina trake određuje radnu površinu drugog ekrana
            SecondTaskbarHost.Children.Add(second);
        }
        Place(Wallpaper, screens?.Primary);
        Place(SecondWallpaper, screens?.Secondary);
        Place(SecondCover, screens?.Secondary);
        SecondWallpaper.IsVisible = screens is not null;
        SecondCover.IsVisible = screens is not null && _desktop.IsCovered;

        // nova maska samo kad se promeni: pomeranje prozora ne sme da iscrtava sve ispočetka
        var areas = _desktop.WindowAreas;
        if (areas.SequenceEqual(_clip)) return;

        _clip = areas;
        var visible = new GeometryGroup { FillRule = FillRule.NonZero };
        foreach (var area in areas) visible.Children.Add(new RectangleGeometry(area));
        WindowArea.Clip = visible;
    }

    private static void Place(Control control, Rect? area)
    {
        control.HorizontalAlignment = area is null ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        control.VerticalAlignment = area is null ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        control.Margin = area is { } at ? new Thickness(at.X, at.Y, 0, 0) : default;
        control.Width = area?.Width ?? double.NaN;
        control.Height = area?.Height ?? double.NaN;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // prečice rade bez obzira gde je fokus (na uređaju nema prozora, koren je TopLevel)
        if (TopLevel.GetTopLevel(this) is not { } top) return;

        // spisak prečica je u DesktopShortcuts (terminal ga koristi da ih ne proguta)
        foreach (var shortcut in DesktopShortcuts.All)
        {
            var run = shortcut.Run;
            var whenLocked = shortcut.WhenLocked;
            top.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(shortcut.Key, shortcut.Modifiers),
                // zaključan ekran i prvo pokretanje ne smeju da otvaraju pokretač ni da menjaju prozore
                Command = new RelayCommand(() =>
                {
                    if (!_desktop.IsCovered || whenLocked) run(_desktop);
                }),
            });
        }

        // crn ekran: prvi taster ga samo vraća, a ne ukucava slovo u program ispod (miš hvata crni sloj)
        top.AddHandler(KeyDownEvent, (_, pressed) =>
        {
            if (!_desktop.IsScreenOff) return;

            _desktop.NotifyActivity();
            pressed.Handled = true;
        }, RoutingStrategies.Tunnel);

        // svaki unos odlaže mirovanje i automatsko zaključavanje (i kad ga neka kontrola obradi)
        void Activity(object? sender, RoutedEventArgs args) => _desktop.NotifyActivity();
        top.AddHandler(PointerMovedEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(PointerPressedEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(PointerWheelChangedEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(KeyDownEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);

        // prečica desktopa sa Alt: spoljni program ne sme da ostane u uverenju da je pritisnut samo Alt
        top.AddHandler(KeyDownEvent, (_, pressed) =>
        {
            if (pressed.Source is ClientSurfaceControl client && (pressed.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Meta)) != 0
                && DesktopShortcuts.IsReserved(pressed.Key, pressed.KeyModifiers)) client.Interrupt();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        // taster "meni" bez prozora: meni desktopa na sredini (prozor i program ga dobijaju sami)
        top.AddHandler(KeyDownEvent, (_, pressed) =>
        {
            if (pressed.Handled || !DesktopShortcuts.IsMenuKey(pressed) || _desktop.ActiveWindow is not null || _desktop.IsFlyoutOpen) return;

            var screen = CurrentScreen;
            _desktop.OpenDesktopMenu(new Point(screen.Width / 2, screen.Height / 3));
            pressed.Handled = true;
        });

        // klik van sadržaja spoljnog programa zatvara njegove menije
        top.AddHandler(PointerPressedEvent, (_, pressed) =>
        {
            if (pressed.Source is not (ClientSurfaceControl or ClientPopupLayer)) PopupLayer.DismissAll();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        // pokretač i prozori iz trake otvaraju se na ekranu na kom se klikće; klik na drugom ih zatvara i ide dalje
        top.AddHandler(PointerPressedEvent, (_, pressed) => _desktop.UseScreen(
                _desktop.Services.Screens.Layout is { } screens && screens.Secondary.Contains(pressed.GetPosition(this))),
            RoutingStrategies.Tunnel, handledEventsToo: true);

        // međuspremnik: kopirano u desktopu ide programima, a kopirano u programu pamti desktop
        var external = _desktop.Services.External;
        AppClipboard.Copied += external.SetClipboard;
        _externalCopy = text => Dispatcher.UIThread.Post(() => AppClipboard.Remember(this, text));
        external.Copied += _externalCopy;
        external.CopiedImage += png => Dispatcher.UIThread.Post(() => _desktop.RememberImage(png));
        // istorija međuspremnika (Super+V): pamti sve što se kopira, a izabrana stavka se vraća u međuspremnik
        _storedCopy = _desktop.RememberClipboard;
        AppClipboard.Stored += _storedCopy;
        _desktop.CopyText = text => AppClipboard.Set(this, text);

        // na uređaju (nije prozor) crtamo sopstveni kursor, jer ga Avalonia ne crta
        _drawsCursor = top is not Window;
        top.AddHandler(PointerMovedEvent, (_, moved) =>
        {
            _pointerAt = moved.GetPosition(this);
            UpdateCursor();
            UpdateEdgeHover(moved.GetPosition(this));
        }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        AppClipboard.Copied -= _desktop.Services.External.SetClipboard;
        if (_externalCopy is not null) _desktop.Services.External.Copied -= _externalCopy;
        _externalCopy = null;
        if (_storedCopy is not null) AppClipboard.Stored -= _storedCopy;
        _storedCopy = null;
    }

    // ---------- spoljni programi ----------

    internal ClientPopupLayer Popups => PopupLayer;

    /// <summary>Kursor koji se trenutno crta umesto našeg (spoljni program ispod miša).</summary>
    public ClientCursor PointerCursor => _desktop.IsCovered ? default : _cursor;

    internal void ShowCursor(object owner, ClientCursor cursor)
    {
        _cursorOwner = owner;
        if (cursor == _cursor) return;

        if (cursor.Image != _cursor.Image)
        {
            _cursorImage?.Dispose();
            _cursorImage = null;
            if (cursor is { Kind: CursorKind.Image, Image: { } image })
            {
                _cursorImage = ClientBitmaps.Create(image);
                ClientBitmaps.Copy(image, _cursorImage);
            }

            ClientCursorImage.Source = _cursorImage;
        }

        _cursor = cursor;
        UpdateCursor();
    }

    internal void ClearCursor(object owner)
    {
        if (_cursorOwner != owner) return;

        ShowCursor(owner, default);
        _cursorOwner = null;
    }

    private void UpdateCursor()
    {
        if (_pointerAt is not { } at) return;

        var cursor = PointerCursor;
        // veličina kursora iz Podešavanja (Pristupačnost)
        var size = _desktop.Services.Settings.Current.AccessibilityOrDefault().CursorPercent / 100.0;
        MouseCursor.IsVisible = _drawsCursor && cursor.Kind == CursorKind.Default;
        ClientCursorImage.IsVisible = _drawsCursor && cursor.Kind == CursorKind.Image;
        MouseCursor.RenderTransformOrigin = RelativePoint.TopLeft;
        MouseCursor.RenderTransform = new ScaleTransform(size, size);
        Canvas.SetLeft(MouseCursor, at.X);
        Canvas.SetTop(MouseCursor, at.Y);
        // slika kursora može biti veća od kursora (program crta za veću razmeru): prikazuje se u merama desktopa
        if (cursor is { Kind: CursorKind.Image, Image: { } cursorPixels })
        {
            var divisor = Math.Max(1, cursor.Scale);
            ClientCursorImage.Width = cursorPixels.Width / (double)divisor * size;
            ClientCursorImage.Height = cursorPixels.Height / (double)divisor * size;
        }

        Canvas.SetLeft(ClientCursorImage, at.X - cursor.HotspotX * size);
        Canvas.SetTop(ClientCursorImage, at.Y - cursor.HotspotY * size);
    }

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!OpenedDesktopMenu(e)) _desktop.CloseLauncher();
    }

    private void OnNoticePressed(object? sender, PointerPressedEventArgs e) =>
        _desktop.DismissNotice();

    private void OnFlyoutBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!OpenedDesktopMenu(e)) _desktop.CloseFlyouts();
    }

    // izabrana stavka dugačkog spiska ostaje vidljiva
    private void ShowSelected() => Dispatcher.UIThread.Post(() => LauncherList.GetVisualDescendants().OfType<Button>()
        .FirstOrDefault(b => b.DataContext is AppEntryViewModel { IsSelected: true })?.BringIntoView());

    // ime nove grupe u meniju: Enter potvrđuje, Escape odustaje (meni ostaje otvoren)
    private void OnNewGroupKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) _desktop.ConfirmNewGroup();
        else if (e.Key == Key.Escape) _desktop.CancelNewGroup();
        else return;

        e.Handled = true;
        SearchBox.Focus();
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _desktop.MoveSelection(1);
                ShowSelected();
                e.Handled = true;
                break;
            case Key.Up:
                _desktop.MoveSelection(-1);
                ShowSelected();
                e.Handled = true;
                break;
            case Key.Enter:
                // upisan račun: Enter kopira rezultat (i spoljnim programima), inače otvara izabrani program
                if (_desktop.TakeLauncherResult() is { } result) AppClipboard.Set(this, result);
                else _desktop.OpenSelected();
                e.Handled = true;
                break;
            case Key.Escape:
                _desktop.CloseLauncher();
                e.Handled = true;
                break;
        }
    }
}
