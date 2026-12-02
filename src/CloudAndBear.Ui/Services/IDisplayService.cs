namespace CloudAndBear.Ui.Services;

/// <summary>
/// Priključeni ekrani i njihovi načini rada. Na uređaju ih čita DRM (<c>CloudAndBear.Device</c>), u pregledu na PC-u
/// su izmišljeni. Biranje načina je u podešavanjima (<see cref="DisplaySettings"/>), a primenjuje ga uređaj.
/// </summary>
public interface IDisplayService
{
    /// <summary>Priključeni ekrani, unutrašnji prvi.</summary>
    IReadOnlyList<DisplayOutput> Outputs();

    /// <summary>Razmera koja sada važi (1 = 100 %).</summary>
    double Scale { get; }
}

/// <summary>Bez ekrana za podešavanje (pregled na PC-u bez izmišljenih podataka, i uređaj dok ih ne pročita).</summary>
public sealed class NoDisplayService : IDisplayService
{
    public IReadOnlyList<DisplayOutput> Outputs() => [];

    public double Scale => 1;
}

/// <summary>Izmišljeni ekrani za pregled i provere: laptop sa dva načina rada i, po želji, spoljni monitor.</summary>
public sealed class FakeDisplayService : IDisplayService
{
    public bool HasMonitor { get; set; } = true;

    public string? PanelCurrent { get; set; } = "1920x1080@144";

    public string? MonitorCurrent { get; set; } = "2560x1440@60";

    public double Scale { get; set; } = 1;

    public IReadOnlyList<DisplayOutput> Outputs()
    {
        List<DisplayOutput> outputs =
        [
            new("eDP-1", true,
            [
                new DisplayMode(1920, 1080, 144, Preferred: true), new DisplayMode(1920, 1080, 60), new DisplayMode(1280, 720, 60),
            ], PanelCurrent),
        ];
        if (HasMonitor)
            outputs.Add(new DisplayOutput("HDMI-A-1", false,
            [
                new DisplayMode(2560, 1440, 60, Preferred: true), new DisplayMode(1920, 1080, 60), new DisplayMode(1920, 1080, 50),
            ], MonitorCurrent));
        return outputs;
    }
}
