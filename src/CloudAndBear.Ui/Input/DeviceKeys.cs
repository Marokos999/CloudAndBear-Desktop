using Avalonia.Input;

namespace CloudAndBear.Ui.Input;

/// <summary>
/// Tasteri uređaja za koje Avalonia nema svoj <see cref="Key"/>: domaćin uređaja ih šalje kao ove, inače nekorišćene,
/// pa rade kao i ostale prečice (<c>DesktopShortcuts</c>).
/// </summary>
public static class DeviceKeys
{
    public const Key BrightnessDown = Key.LaunchApplication1;

    public const Key BrightnessUp = Key.LaunchApplication2;
}
