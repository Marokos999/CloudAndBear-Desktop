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

    /// <summary>
    /// Raspored za široki ekran (odnos strana bar 2:1) sa tri ili više prozora, po uzoru na pločice 25/50/25: prvi prozor
    /// dobija srednju polovinu, ostali se redom dele na levu i desnu četvrtinu (više njih u koloni jedan ispod drugog).
    /// Null kad ekran nije širok ili prozora ima manje od tri.
    /// </summary>
    public static IReadOnlyList<Rect>? CenteredPlaces(Rect area, int count)
    {
        if (count < 3 || area.Height <= 0 || area.Width / area.Height < 2) return null;

        var side = Math.Floor((area.Width - 2 * TileGap) / 4);
        var middle = area.Width - 2 * side - 2 * TileGap;
        var places = new Rect[count];
        places[0] = new Rect(area.X + side + TileGap, area.Y, middle, area.Height);
        var left = (count - 1 + 1) / 2;    // drugi prozor ide levo, treći desno, četvrti opet levo…
        var right = count - 1 - left;
        for (var i = 1; i < count; i++)
        {
            var onLeft = i % 2 == 1;
            var rows = onLeft ? left : right;
            var row = (i - 1) / 2;
            var height = Math.Floor((area.Height - (rows - 1) * TileGap) / rows);
            var y = area.Y + row * (height + TileGap);
            // poslednji u koloni uzima ostatak visine (zaokruživanje)
            if (row == rows - 1) height = area.Bottom - y;
            places[i] = new Rect(onLeft ? area.X : area.Right - side, y, side, height);
        }

        return places;
    }

    /// <summary>
    /// Najmanje polje pri slaganju. Manje od ovoga programi nisu upotrebljivi (nađeno u VM 2026-12-25: sa pet prozora
    /// polja su bila 315 × 180, pa su Podešavanja i Sistem bili isečeni).
    /// </summary>
    public const double MinTileWidth = 420, MinTileHeight = 240;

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
            if (CenteredPlaces(rest, windows.Count) is { } places)
            {
                for (var i = 0; i < windows.Count; i++) windows[i].Place(places[i]);
                continue;
            }

            for (var i = 0; i < windows.Count; i++)
            {
                var place = rest;
                // ostatak se deli samo dok obe polovine ostaju upotrebljive; kad više ne može, preostali prozori dele
                // poslednje polje (jedan preko drugog, do njih se stiže iz trake ili sa Alt+Tab)
                var byWidth = (rest.Width - TileGap) / 2 >= MinTileWidth;
                var byHeight = (rest.Height - TileGap) / 2 >= MinTileHeight;
                if (i < windows.Count - 1 && (byWidth || byHeight))
                {
                    if (byWidth && (rest.Width >= rest.Height || !byHeight))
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
