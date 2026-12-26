using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Terminal;

namespace CloudAndBear.Ui.Services;

/// <summary>Sve što desktop traži od sistema, na jednom mestu.</summary>
public sealed record DesktopServices(
    ISystemService System,
    INetworkService Network,
    ITerminalService Terminal,
    IContainerService Containers,
    IKubeService Kube,
    IKeyboardLayoutService Keyboard,
    IAuthService Auth,
    ISettingsService Settings,
    IAccountService Account,
    IAudioService Audio,
    IBrightnessService Brightness,
    IUsbService Usb,
    IBluetoothService Bluetooth,
    ISoftwareService Software,
    IFileService Files,
    IUnitService Units,
    ITimeService Time,
    IExternalApps External)
{
    /// <summary>Raspored ekrana; uređaj daje svoj kad se priključi monitor.</summary>
    public IScreenService Screens { get; init; } = new ScreenService();

    /// <summary>Rasporedi tastature koji se mogu uključiti (xkeyboard-config); prazno kad ih nema (pregled na PC-u).</summary>
    public IReadOnlyList<CloudAndBear.Ui.Input.LayoutEntry> LayoutCatalog { get; init; } = CloudAndBear.Ui.Input.LayoutCatalog.Load();

    /// <summary>Nalozi i SSH; na Linuxu pravi, drugde izmišljeni.</summary>
    public IUserAdminService Users { get; init; } = new FakeUserAdminService();

    /// <summary>Stanje zaštite za karticu "Bezbednost"; na Linuxu pravo, drugde izmišljeno.</summary>
    public ISecurityService Security { get; init; } = new FakeSecurityService();

    /// <summary>Pozadine koje se mogu izabrati (medved, generisane i slike iz foldera); na Linuxu se gledaju folderi.</summary>
    public WallpaperCatalog Wallpapers { get; init; } = new([]);

    /// <summary>Priključeni ekrani i njihovi načini rada; uređaj daje svoje.</summary>
    public IDisplayService Display { get; init; } = new NoDisplayService();

    /// <summary>Programi koji puštaju muziku (tasteri za muziku); na Linuxu MPRIS, drugde ništa.</summary>
    public IMediaPlayers Media { get; init; } = new NoMediaPlayers();

    public IWeatherService Weather { get; init; } = new FakeWeatherService();

    public ISpeechService Speech { get; init; } = new FakeSpeechService();

    public IVaultService Vault { get; init; } = new FakeVaultService();

    public IPdfService Pdf { get; init; } = new FakePdfService { IsAvailable = false };

    public IFlatpakService Flatpak { get; init; } = new FakeFlatpakService();

    public IPhoneService Phone { get; init; } = new FakePhoneService();

    /// <summary>Katalog programa (AppStream) za centar programa.</summary>
    public IAppCatalog AppCatalog { get; init; } = new FakeAppCatalog();

    /// <summary>Snimci ekrana programa iz kataloga (preuzimaju se kad se program izabere).</summary>
    public IAppScreenshots AppScreenshots { get; init; } = new NoAppScreenshots();

    /// <summary>Prelazak na drugi nalog.</summary>
    public IUserSwitchService Switch { get; init; } = new FakeUserSwitchService();

    /// <summary>Čitanje teksta sa snimka ekrana.</summary>
    public IOcrService Ocr { get; init; } = new FakeOcrService();

    /// <summary>Unos sa udaljenog desktopa; uređaj mu kasnije zadaje gde ide.</summary>
    public Remote.RemoteInputRelay RemoteInput { get; init; } = new();

    public Remote.RemotePassword RemotePassword { get; init; } = new(null);

    /// <summary>Obaveštenja spoljnih programa; na Linuxu D-Bus servis, drugde ništa.</summary>
    public IAppNotifications AppNotifications { get; init; } = new NoAppNotifications();

    /// <summary>Poklopac laptopa i tasteri za napajanje; uređaj daje svoje.</summary>
    public IPowerHooks Power { get; init; } = new NoPowerHooks();

    /// <summary>Profil napajanja (štednja, ravnoteža, puna snaga); na Linuxu tuned, drugde izmišljen.</summary>
    public IPowerProfileService Profiles { get; init; } = new FakePowerProfileService();

    /// <summary>Nadogradnja paketa pre gašenja; na Linuxu pomoćna skripta, drugde izmišljena.</summary>
    public IOfflineUpdateService OfflineUpdate { get; init; } = new FakeOfflineUpdateService();

    /// <summary>Video snimak ekrana; na Linuxu ffmpeg, drugde izmišljen.</summary>
    public IScreenRecorder Recorder { get; init; } = new FakeScreenRecorder();

    /// <summary>Blokada novih USB uređaja dok je ekran zaključan.</summary>
    public IUsbLockService UsbLock { get; init; } = new FakeUsbLockService();

    /// <summary>Portal preko kog programi traže snimak ekrana.</summary>
    public IScreenshotPortal ScreenshotPortal { get; init; } = new NoScreenshotPortal();

    /// <summary>Izvor slike za deljenje ekrana (na uređaju PipeWire tok iz kompozitora).</summary>
    public IScreenCaster ScreenCaster { get; init; } = new FakeScreenCaster();

    /// <summary>Čitanje gotove slike ekrana (uređaj); null = snimak ekrana se crta u bitmapu.</summary>
    public IScreenGrabber? ScreenGrabber { get; init; }

    /// <summary>Nadogradnje firmvera (fwupd).</summary>
    public IFirmwareService Firmware { get; init; } = new FakeFirmwareService();

    /// <summary>Štampači (CUPS).</summary>
    public IPrinterService Printers { get; init; } = new FakePrinterService();

    public ICameraService Camera { get; init; } = new FakeCameraService();

    /// <summary>
    /// Na Linuxu pravi servisi (uređaj), drugde izmišljeni (pregled na PC-u). Raspored tastature deli sa ulazom
    /// uređaja: <c>CloudAndBear.Device</c> daje svoj, a bez njega se raspored ne pamti. Isto važi za podešavanja.
    /// </summary>
    public static DesktopServices Create(IKeyboardLayoutService? keyboard = null, ISettingsService? settings = null, IExternalApps? external = null)
    {
        keyboard ??= new KeyboardLayoutService();
        settings ??= new SettingsService();
        external ??= new NoExternalApps();

        if (OperatingSystem.IsLinux())
            return new DesktopServices(new LinuxSystemService(), new NetworkManagerService(), new PtyTerminalService(() => settings.Current.Fetch),
                new DockerEngineService(), new KubectlService(), keyboard, new PamAuthService(), settings,
                new LinuxAccountService(), new PipeWireAudioService(new AlsaAudioService()), new LinuxBrightnessService(), new LinuxUsbService(),
                new LinuxBluetoothService(), new LinuxSoftwareService(),
                new FileService(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "/media/" + Environment.UserName),
                new LinuxUnitService(), new LinuxTimeService(), external) { Users = new LinuxUserAdminService(), Wallpapers = WallpaperCatalog.ForLinux(), Security = new LinuxSecurityService(), Profiles = new LinuxPowerProfileService(), UsbLock = new LinuxUsbLockService(), OfflineUpdate = new LinuxOfflineUpdateService(), Recorder = new FfmpegScreenRecorder(), Printers = new LinuxPrinterService(), Camera = new LinuxCameraService(), Firmware = new LinuxFirmwareService(), ScreenshotPortal = new DBusScreenshotPortal(), AppNotifications = new DBusNotificationServer(), Media = new MprisMediaPlayers(), Weather = new OpenMeteoWeatherService(), Speech = new LinuxSpeechService(), Vault = new LinuxVaultService(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), Pdf = new PopplerPdfService(), Flatpak = new LinuxFlatpakService(), Phone = new KdeConnectPhoneService(), AppCatalog = new LinuxAppCatalog(), AppScreenshots = new HttpAppScreenshots(), Switch = new LinuxUserSwitchService(), Ocr = new TesseractOcrService(), RemotePassword = new Remote.RemotePassword(Path.Combine(UserState.Folder(), "vnc-password")) };

        // pregled na PC-u: isti izmišljeni nalog proverava lozinku i postavlja je; pri prvom pokretanju je nalog bez lozinke
        var account = new FakeAuthService { HasPassword = !settings.IsFirstRun };
        var software = new FakeSoftwareService();
        var terminal = new FakeTerminalService();
        var units = new FakeUnitService();
        terminal.CommandDone += (program, arguments) =>
        {
            if (program == "systemctl") units.Apply(arguments);
            else software.Apply(arguments);
        };
        return new DesktopServices(new FakeSystemService(), new FakeNetworkService(), terminal,
            new FakeContainerService(), new FakeKubeService(), keyboard, account, settings, account, new FakeAudioService(),
            new FakeBrightnessService(), new FakeUsbService(), new FakeBluetoothService(), software, SampleFiles.Create(),
            units, new FakeTimeService(), external);
    }
}
