using System.Windows.Input;
using Avalonia;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Slaganje prozora (uzor ML4W): prozori jednog ekrana popunjavaju radnu površinu bez preklapanja. Prvi otvoren dobija
/// polovinu, a svaki sledeći polovinu onoga što je ostalo, po dužoj strani. Maksimizovani, minimizovani i prozori preko
/// celog ekrana ne ulaze u raspored.
/// </summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Razmak među složenim prozorima.</summary>
    public const double TileGap = 10;

    private bool _isTiling;

    public bool IsTiling
    {
        get => _isTiling;
        set
        {
            if (!Set(ref _isTiling, value)) return;
            Services.Settings.Update(s => s with { Tiling = value });
            Raise(nameof(TilingText));
            Tile();
        }
    }

    public string TilingText => IsTiling ? "složeni" : "slobodni";

    /// <summary>Terminal pri otvaranju ispisuje logo i podatke o računaru (fastfetch).</summary>
    public bool ShowFetch
    {
        get => Services.Settings.Current.Fetch;
        set
        {
            if (value == ShowFetch) return;
            Services.Settings.Update(s => s with { Fetch = value });
            Raise(nameof(ShowFetch));
        }
    }

    public ICommand ToggleTilingCommand => new RelayCommand(() => IsTiling = !IsTiling);

    private void CreateTiling()
    {
        _isTiling = Services.Settings.Current.Tiling;

        // raspored se računa iznova kad se prozor otvori, zatvori, minimizuje, vrati ili se promeni radna površina
        Windows.CollectionChanged += (_, e) =>
        {
            foreach (var window in e.NewItems?.OfType<WindowViewModel>() ?? [])
                window.PropertyChanged += (_, changed) =>
                {
                    if (changed.PropertyName is nameof(WindowViewModel.IsMinimized) or nameof(WindowViewModel.IsMaximized)
                        or nameof(WindowViewModel.IsFullscreen)) Tile();
                };
            Tile();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WorkAreas)) Tile();
        };
    }

    /// <summary>Slaže prozore po ekranima; kad slaganje nije uključeno ne radi ništa.</summary>
    public void Tile()
    {
        if (!IsTiling) return;

        var screens = Windows.Where(w => w is { IsMinimized: false, IsElsewhere: false, IsMaximized: false, IsFullscreen: false })
            .GroupBy(w => WorkAreaAt(w.Center));
        foreach (var screen in screens)
        {
            var windows = screen.ToList();
            var rest = screen.Key;
            for (var i = 0; i < windows.Count; i++)
            {
                var place = rest;
                if (i < windows.Count - 1)
                {
                    if (rest.Width >= rest.Height)
                    {
                        var width = Math.Floor((rest.Width - TileGap) / 2);
                        place = new Rect(rest.X, rest.Y, width, rest.Height);
                        rest = new Rect(rest.X + width + TileGap, rest.Y, rest.Width - width - TileGap, rest.Height);
                    }
                    else
                    {
                        var height = Math.Floor((rest.Height - TileGap) / 2);
                        place = new Rect(rest.X, rest.Y, rest.Width, height);
                        rest = new Rect(rest.X, rest.Y + height + TileGap, rest.Width, rest.Height - height - TileGap);
                    }
                }

                windows[i].Place(place);
            }
        }
    }
}
