namespace CloudAndBear.Ui.ViewModels;

/// <summary>Dok uz levu ivicu: okruženja i njihovi programi (za sada samo izgled).</summary>
public sealed partial class DesktopViewModel
{
    private double _dockWidth;

    public DockViewModel Dock { get; private set; } = null!;

    private void CreateDock() => Dock = new DockViewModel(EntryFor, Open);

    /// <summary>Širina doka (javlja je pogled): radna površina glavnog ekrana počinje desno od njega.</summary>
    public void SetDockWidth(double width)
    {
        if (width < 0 || width == _dockWidth) return;

        _dockWidth = width;
        Raise(nameof(WorkAreas));
        ReportScreens();
        foreach (var window in Windows) window.RefreshBounds();
    }
}
