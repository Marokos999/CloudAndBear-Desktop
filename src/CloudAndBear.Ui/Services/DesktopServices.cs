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
    ISettingsService Settings)
{
    /// <summary>
    /// Na Linuxu pravi servisi (uređaj), drugde izmišljeni (pregled na PC-u). Raspored tastature deli sa ulazom
    /// uređaja: <c>CloudAndBear.Device</c> daje svoj, a bez njega se raspored ne pamti. Isto važi za podešavanja.
    /// </summary>
    public static DesktopServices Create(IKeyboardLayoutService? keyboard = null, ISettingsService? settings = null)
    {
        keyboard ??= new KeyboardLayoutService();
        settings ??= new SettingsService();

        return OperatingSystem.IsLinux()
            ? new DesktopServices(new LinuxSystemService(), new NetworkManagerService(), new PtyTerminalService(),
                new DockerEngineService(), new KubectlService(), keyboard, new PamAuthService(), settings)
            : new DesktopServices(new FakeSystemService(), new FakeNetworkService(), new FakeTerminalService(),
                new FakeContainerService(), new FakeKubeService(), keyboard, new FakeAuthService(), settings);
    }
}
