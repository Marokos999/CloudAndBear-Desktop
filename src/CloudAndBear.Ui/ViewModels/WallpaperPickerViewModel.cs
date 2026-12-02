using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedna pozadina u biraču: sličica, naziv i da li je izabrana.</summary>
public sealed class WallpaperItemViewModel : ViewModelBase
{
    private Bitmap? _thumbnail;
    private bool _isSelected;

    public WallpaperItemViewModel(WallpaperChoice choice, Action<WallpaperChoice> select)
    {
        Choice = choice;
        SelectCommand = new RelayCommand(() => select(choice));
    }

    public WallpaperChoice Choice { get; }
    public string Id => Choice.Id;
    public string Title => Choice.Title;

    public string Kind => Choice.Kind switch
    {
        WallpaperKind.Bear => "animirana",
        WallpaperKind.Generated => "preliv",
        _ => "slika",
    };

    public ICommand SelectCommand { get; }

    /// <summary>Sličica; dok se slika iz foldera čita, prazno.</summary>
    public Bitmap? Thumbnail
    {
        get => _thumbnail;
        set
        {
            if (Set(ref _thumbnail, value)) Raise(nameof(HasThumbnail));
        }
    }

    public bool HasThumbnail => _thumbnail is not null;

    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }
}

/// <summary>Birač pozadine (fioka sa mrežom sličica): izbor se odmah primenjuje i pamti.</summary>
public sealed class WallpaperPickerViewModel : ViewModelBase
{
    public const int ThumbnailWidth = 240;

    private readonly WallpaperCatalog _catalog;
    private readonly ISettingsService _settings;
    private int _generation;

    public WallpaperPickerViewModel(WallpaperCatalog catalog, ISettingsService settings)
    {
        _catalog = catalog;
        _settings = settings;
        RefreshCommand = new RelayCommand(Refresh);
    }

    public ObservableCollection<WallpaperItemViewModel> Items { get; } = [];

    public ICommand RefreshCommand { get; }

    /// <summary>Gde se traže slike (za natpis u biraču).</summary>
    public string FolderHint => _catalog.Folders.Count == 0
        ? "Ovde se nude medved i pozadine iz preliva boja."
        : $"Svoje slike stavi u {_catalog.Folders[^1]}.";

    /// <summary>Spisak iznova (pri otvaranju): medved i generisane odmah, a slike iz foldera čitaju se u pozadini.</summary>
    public void Refresh()
    {
        var generation = ++_generation;
        Items.Clear();
        foreach (var choice in _catalog.List())
        {
            var item = new WallpaperItemViewModel(choice, Select);
            Items.Add(item);
            if (choice.Kind != WallpaperKind.File)
            {
                item.Thumbnail = WallpaperImages.Thumbnail(choice, ThumbnailWidth);
                continue;
            }

            // slike iz foldera mogu biti velike: čitaju se van niti prozora, a spisak se već vidi
            _ = Task.Run(() =>
            {
                try
                {
                    var thumbnail = WallpaperImages.Thumbnail(choice, ThumbnailWidth);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (generation == _generation) item.Thumbnail = thumbnail;
                        else thumbnail.Dispose();
                    });
                }
                catch (Exception)
                {
                    // slika koja se ne čita ostaje bez sličice
                }
            });
        }

        SyncSelection();
    }

    /// <summary>Označava izabranu (poziva se i kad se podešavanja promene van birača).</summary>
    public void SyncSelection()
    {
        var current = _catalog.Find(_settings.Current.Wallpaper).Id;
        foreach (var item in Items) item.IsSelected = item.Id == current;
    }

    private void Select(WallpaperChoice choice)
    {
        _settings.Update(s => s with { Wallpaper = choice.Id == WallpaperCatalog.BearId ? null : choice.Id });
        SyncSelection();
    }
}
