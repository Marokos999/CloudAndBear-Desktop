using Avalonia.Input;
using Avalonia.Platform;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Podešavanja dodira koja Avalonia čita od platforme: koliko najviše sme da prođe između dva klika da bi bili dvoklik.
/// Uzima se iz Podešavanja (Miš) svaki put kad Avalonia pita, pa promena važi odmah.
/// </summary>
internal sealed class TapSettings(ISettingsService settings) : DefaultPlatformSettings
{
    public override TimeSpan GetDoubleTapTime(PointerType type) =>
        TimeSpan.FromMilliseconds(settings.Current.MouseOrDefault().DoubleClickMs);
}
