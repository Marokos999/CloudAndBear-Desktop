using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Kartica prozora u pregledu.</summary>
public sealed class OverviewItemViewModel(WindowViewModel window, string place, Action<WindowViewModel> choose, Action<WindowViewModel> close)
{
    public WindowViewModel Window { get; } = window;

    public string Title => Window.Title;

    public string IconData => Window.IconData;

    /// <summary>Okruženje u kom je prozor, kad nije u izabranom; inače prazno.</summary>
    public string Place { get; } = place;

    public bool HasPlace => Place.Length > 0;

    public ICommand ChooseCommand { get; } = new RelayCommand(() => choose(window));

    public ICommand CloseCommand { get; } = new RelayCommand(() => close(window));
}

/// <summary>
/// Pregled svih prozora (uzor: pregled u Plasmi i GNOME-u): Super+O ili desni klik po desktopu otvara mrežu kartica sa
/// umanjenom slikom svakog prozora; klik bira prozor (i prelazi u njegovo okruženje), dugme na kartici ga zatvara.
/// </summary>
public sealed partial class DesktopViewModel
{
    private IReadOnlyList<OverviewItemViewModel> _overview = [];

    public bool IsOverviewOpen
    {
        get => _flyout == PanelFlyout.Overview;
        set
        {
            if (value) FillOverview();
            SetOpen(PanelFlyout.Overview, value);
        }
    }

    public IReadOnlyList<OverviewItemViewModel> OverviewWindows => _overview;

    public bool HasOverviewWindows => _overview.Count > 0;

    public void ToggleOverview()
    {
        if (IsCovered) return;

        IsOverviewOpen = !IsOverviewOpen;
    }

    // prozori izabranog okruženja prvi (poslednje korišćeni napred), pa ostali sa nazivom svog okruženja
    private void FillOverview()
    {
        _overview = Windows.OrderBy(w => w.IsElsewhere).ThenByDescending(w => w.ZIndex)
            .Select(w => new OverviewItemViewModel(w,
                w.IsElsewhere ? Dock.Environments.FirstOrDefault(e => e.Key == w.Environment)?.Title ?? "" : "",
                ChooseFromOverview, CloseFromOverview))
            .ToList();
        Raise(nameof(OverviewWindows));
        Raise(nameof(HasOverviewWindows));
    }

    private void ChooseFromOverview(WindowViewModel window)
    {
        CloseFlyouts(restoreFocus: false);
        Activate(window);
    }

    private void CloseFromOverview(WindowViewModel window)
    {
        Close(window);
        IsOverviewOpen = true;   // zatvaranje aktivira sledeći prozor, što zatvara pregled; ostaje se u njemu (spisak se puni iznova)
    }
}
