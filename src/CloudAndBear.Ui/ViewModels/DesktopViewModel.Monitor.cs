using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Drugi monitor kao u Windows-u (Win+P): Proširi (nastavak radne površine), Dupliraj (ista slika) ili Samo glavni ekran
/// (monitor se gasi). Bira se u Podešavanjima ili sa Super+P, koji ide redom kroz načine i javlja koji važi.
/// </summary>
public sealed partial class DesktopViewModel
{
    public const int MonitorExtend = 0, MonitorDuplicate = 1, MonitorOff = 2;

    public static IReadOnlyList<string> MonitorUseTitles { get; } = ["Proširi", "Dupliraj", "Samo glavni ekran"];

    public static int MonitorUseOf(DesktopSettings settings) =>
        settings.MonitorOff ? MonitorOff : settings.ExtendDesktop ? MonitorExtend : MonitorDuplicate;

    public static DesktopSettings WithMonitorUse(DesktopSettings settings, int use) =>
        settings with { MonitorOff = use == MonitorOff, ExtendDesktop = use == MonitorOff ? settings.ExtendDesktop : use == MonitorExtend };

    /// <summary>Super+P: sledeći način upotrebe drugog monitora.</summary>
    public void CycleMonitorUse()
    {
        var next = (MonitorUseOf(Services.Settings.Current) + 1) % MonitorUseTitles.Count;
        Services.Settings.Update(s => WithMonitorUse(s, next));
        Notify($"Drugi monitor: {MonitorUseTitles[next]}.");
    }
}
