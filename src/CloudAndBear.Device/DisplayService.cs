using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Priključeni ekrani za Podešavanja: koji priključci su na karticama (sysfs) i koje načine rada nude (DRM). Šta sada radi
/// ekran računara i spoljni monitor javlja desktop (<see cref="PanelCurrent"/>, <see cref="MonitorCurrent"/>), jer to
/// ne može da se pročita bez dodirivanja ekrana.
/// </summary>
internal sealed class DisplayService(string sysfs = "/sys/class/drm") : IDisplayService
{
    private volatile string? _panelCurrent;
    private volatile string? _monitorCurrent;
    private double _scale = 1;

    /// <summary><see cref="DisplayMode.Key"/> načina koji sada radi na ekranu računara.</summary>
    public string? PanelCurrent
    {
        get => _panelCurrent;
        set => _panelCurrent = value;
    }

    public string? MonitorCurrent
    {
        get => _monitorCurrent;
        set => _monitorCurrent = value;
    }

    public double Scale
    {
        get => Volatile.Read(ref _scale);
        set => Volatile.Write(ref _scale, value);
    }

    /// <summary>
    /// Kartica na kojoj je ekran računara (npr. <c>card1</c>). Njen priključak je ekran računara (unutrašnji ima prednost),
    /// a priključci na drugim karticama su spoljni monitori, kao u <see cref="MonitorTracker"/>. Bez nje se unutrašnji
    /// ekran prepoznaje po vrsti priključka.
    /// </summary>
    public string? PrimaryCard { get; set; }

    public IReadOnlyList<DisplayOutput> Outputs()
    {
        var found = new List<(string Card, string Connector, List<DisplayMode> Modes)>();
        try
        {
            foreach (var folder in Directory.GetDirectories(sysfs, "card*-*").Order(StringComparer.Ordinal))
            {
                if (File.ReadAllText(Path.Combine(folder, "status")).Trim() != "connected") continue;

                var name = Path.GetFileName(folder).Split('-', 2);
                var modes = DisplayModes.Read("/dev/dri/" + name[0], name[1]);
                if (modes is { Count: > 0 }) found.Add((name[0], name[1], Unique(modes)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        // ekran računara: jedan priključak glavne kartice (unutrašnji prvi); ostali priključci te kartice se ne koriste
        var panel = PrimaryCard is null
            ? found.FirstOrDefault(f => DisplayModes.IsInternal(f.Connector))
            : found.Where(f => f.Card == PrimaryCard).OrderBy(f => DisplayModes.IsInternal(f.Connector) ? 0 : 1).FirstOrDefault();
        var outputs = new List<DisplayOutput>();
        if (panel.Modes is not null) outputs.Add(new DisplayOutput(panel.Connector, true, panel.Modes, PanelCurrent));
        foreach (var monitor in found.Where(f => f != panel && (PrimaryCard is null ? !DisplayModes.IsInternal(f.Connector) : f.Card != PrimaryCard)))
            outputs.Add(new DisplayOutput(monitor.Connector, false, monitor.Modes, MonitorCurrent));
        return outputs;
    }

    // isti način navode ponekad dvaput (različiti taktovi): za izbor je bitan jednom
    private static List<DisplayMode> Unique(List<DisplayMode> modes) =>
        modes.GroupBy(m => m.Key).Select(g => g.First() with { Preferred = g.Any(m => m.Preferred) }).ToList();
}
