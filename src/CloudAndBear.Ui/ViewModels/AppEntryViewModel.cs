using System.Windows.Input;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Stavka u pokretaču: aplikacija i komanda koja je otvara.</summary>
public sealed class AppEntryViewModel : ViewModelBase
{
    private bool _isSelected;

    public AppEntryViewModel(AppInfo app, Action<AppInfo> open)
    {
        App = app;
        Image = Load(app.IconFile);
        OpenCommand = new RelayCommand(() => open(app));
    }

    public AppInfo App { get; }
    public string Title => App.Title;
    public string IconData => App.IconData;

    /// <summary>Ikona instaliranog programa; bez nje se crta <see cref="IconData"/>.</summary>
    public Bitmap? Image { get; }

    public bool HasImage => Image is not null;

    public ICommand OpenCommand { get; }

    /// <summary>Izabrana strelicama; Enter otvara izabranu.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }

    private static Bitmap? Load(string? file)
    {
        if (file is null) return null;

        try
        {
            using var stream = File.OpenRead(file);
            return Bitmap.DecodeToWidth(stream, 32);
        }
        catch (Exception)
        {
            return null;   // pokvarena ili nestala ikona: ostaje naša
        }
    }
}
