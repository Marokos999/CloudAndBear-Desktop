namespace CloudAndBear.Ui.ViewModels;

/// <summary>Dok uz levu ivicu: okruženja i njihovi programi (za sada samo izgled: boja po okruženju).</summary>
public sealed partial class DesktopViewModel
{
    public DockViewModel Dock { get; private set; } = null!;

    private void CreateDock()
    {
        Dock = new DockViewModel(EntryFor, Open);
    }
}
