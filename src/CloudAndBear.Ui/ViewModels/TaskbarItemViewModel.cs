using System.Windows.Input;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedno dugme na traci: aplikacija (zakačena ili otvorena) i njeni prozori.</summary>
public sealed class TaskbarItemViewModel : ViewModelBase
{
    private string? _iconFile;

    public TaskbarItemViewModel(string key, Action<TaskbarItemViewModel> click)
    {
        Key = key;
        ClickCommand = new RelayCommand(() => click(this));
    }

    /// <summary>Pod čim se prozori spajaju i program kači (<see cref="AppInfo.Group"/>).</summary>
    public string Key { get; }

    /// <summary>Aplikacija iz pokretača; null kad se odavde ne može pokrenuti (prozor nepoznatog programa).</summary>
    public AppInfo? App { get; private set; }

    public string Title { get; private set; } = "";

    public string IconData { get; private set; } = Icons.Program;

    /// <summary>Ikona instaliranog programa; bez nje se crta <see cref="IconData"/>.</summary>
    public Bitmap? Image { get; private set; }

    public bool HasImage => Image is not null;

    public IReadOnlyList<WindowViewModel> Windows { get; private set; } = [];

    public bool IsPinned { get; private set; }

    public bool IsRunning => Windows.Count > 0;

    public bool IsMultiple => Windows.Count > 1;

    public bool IsActive => Windows.Any(w => w.IsActive);

    public bool IsMinimized => IsRunning && Windows.All(w => w.IsMinimized);

    /// <summary>Oblačić: naslov jedinog prozora, inače naziv aplikacije.</summary>
    public string Tooltip => Windows.Count == 1 ? Windows[0].Title : Title;

    public ICommand ClickCommand { get; }

    internal void Update(AppInfo? app, IReadOnlyList<WindowViewModel> windows, bool pinned)
    {
        // bez stavke u pokretaču (nepoznat program) izgled daje prvi prozor
        var look = app ?? windows[0].App;
        App = app;
        Windows = windows;
        IsPinned = pinned;
        Title = look.Title;
        IconData = look.IconData;
        if (look.IconFile != _iconFile)
        {
            _iconFile = look.IconFile;
            Image = IconImages.Load(_iconFile, 48);
            Raise(nameof(Image));
            Raise(nameof(HasImage));
        }

        foreach (var name in new[] { nameof(Title), nameof(IconData), nameof(Windows), nameof(IsPinned), nameof(IsRunning),
                     nameof(IsMultiple), nameof(IsActive), nameof(IsMinimized), nameof(Tooltip) })
            Raise(name);
    }
}
