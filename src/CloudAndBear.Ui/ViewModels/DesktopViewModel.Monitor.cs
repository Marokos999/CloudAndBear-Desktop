using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Drugi monitor kao u Windows-u (Win+P): Proširi (nastavak radne površine), Dupliraj (ista slika) ili Samo glavni ekran
/// (monitor se gasi). Bira se u Podešavanjima ili sa Super+P, koji ide redom kroz načine i javlja koji važi.
/// </summary>
public sealed partial class DesktopViewModel
{
    public const int MonitorExtend = 0, MonitorDuplicate = 1, MonitorOff = 2, MonitorOnly = 3;

    /// <summary>
    /// "Samo drugi ekran": monitor prikazuje sliku, a ekran računara je crn dok monitor radi (čim se monitor isključi ili
    /// otkaže, ekran računara se vraća). Bira se samo u Podešavanjima; Super+P ide kroz prva tri načina.
    /// </summary>
    public static IReadOnlyList<string> MonitorUseTitles { get; } = ["Proširi", "Dupliraj", "Samo glavni ekran", "Samo drugi ekran"];

    public static int MonitorUseOf(DesktopSettings settings) =>
        settings.MonitorOff ? MonitorOff : settings.ExtendDesktop ? MonitorExtend : settings.PanelOff ? MonitorOnly : MonitorDuplicate;

    public static DesktopSettings WithMonitorUse(DesktopSettings settings, int use) => settings with
    {
        MonitorOff = use == MonitorOff,
        ExtendDesktop = use == MonitorOff ? settings.ExtendDesktop : use == MonitorExtend,
        PanelOff = use == MonitorOnly,
    };

    /// <summary>Super+P: sledeći način upotrebe drugog monitora.</summary>
    public void CycleMonitorUse()
    {
        // prečica ne ulazi u "Samo drugi ekran"; iz njega vraća na Proširi
        var use = MonitorUseOf(Services.Settings.Current);
        var next = use >= MonitorOnly ? MonitorExtend : (use + 1) % MonitorOnly;
        Services.Settings.Update(s => WithMonitorUse(s, next));
        Notify($"Drugi monitor: {MonitorUseTitles[next]}.");
    }
}
