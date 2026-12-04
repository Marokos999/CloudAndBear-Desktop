namespace CloudAndBear.Ui.ViewModels;

/// <summary>Dok uz levu ivicu: okruženja i njihovi programi (za sada samo izgled: boja i pozadina po okruženju).</summary>
public sealed partial class DesktopViewModel
{
    public DockViewModel Dock { get; private set; } = null!;

    private void CreateDock()
    {
        Dock = new DockViewModel(EntryFor, Open);
        Dock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(DockViewModel.Selected)) return;
            Raise(nameof(CurrentWallpaper));
            WallpaperPicker?.SyncSelection();
        };
    }
}
