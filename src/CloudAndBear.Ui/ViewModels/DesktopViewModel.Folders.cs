using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Grupa programa u pokretaču ("folder"): dugme iznad spiska.</summary>
public sealed class LauncherFolderViewModel : ViewModelBase
{
    private bool _isSelected;

    public LauncherFolderViewModel(string title, Action<LauncherFolderViewModel> select)
    {
        Title = title;
        SelectCommand = new RelayCommand(() => select(this));
    }

    public string Title { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

/// <summary>
/// Grupe u pokretaču (uzor: folderi u pregledu programa GNOME-a): red dugmadi ispod pretrage sužava spisak na jednu grupu.
/// Naše aplikacije imaju stalnu grupu, a instalirani programi je dobijaju iz kategorija svog <c>.desktop</c> fajla. "Sve" je
/// podrazumevano; pretraga uvek traži u svemu.
/// </summary>
public sealed partial class DesktopViewModel
{
    public const string AllFolder = "Sve";

    private const string OtherFolder = "Ostalo";

    // redosled dugmadi; grupe bez programa se ne prikazuju
    private static readonly string[] FolderOrder = ["Razvoj", "Sistem", "Alati", "Internet", "Mediji", "Kancelarija", "Igre", OtherFolder];

    private static readonly Dictionary<string, string> BuiltInFolders = new()
    {
        ["Terminal"] = "Razvoj", ["Terminal (sudo)"] = "Razvoj", ["Kontejneri"] = "Razvoj", ["Kubernetes"] = "Razvoj", ["Uređivač teksta"] = "Razvoj",
        ["Sistem"] = "Sistem", ["Servisi"] = "Sistem", ["Mreža"] = "Sistem", ["Bluetooth"] = "Sistem", ["Podešavanja"] = "Sistem",
        ["Programi"] = "Sistem", ["Instaler"] = "Sistem",
        ["Fajlovi"] = "Alati", ["Slike"] = "Alati", ["Kalkulator"] = "Alati", ["Prečice"] = "Alati", ["Stil"] = "Alati",
    };

    private readonly Dictionary<string, string> _programFolders = [];
    private IReadOnlyList<LauncherFolderViewModel> _launcherFolders = [];
    private string _launcherFolder = AllFolder;

    /// <summary>Dugmad grupa: "Sve", pa grupe koje imaju bar jedan program.</summary>
    public IReadOnlyList<LauncherFolderViewModel> LauncherFolders
    {
        get => _launcherFolders;
        private set => Set(ref _launcherFolders, value);
    }

    /// <summary>Izabrana grupa; <see cref="AllFolder"/> pokazuje sve.</summary>
    public string LauncherFolder
    {
        get => _launcherFolder;
        set
        {
            if (!Set(ref _launcherFolder, value)) return;

            foreach (var folder in _launcherFolders) folder.IsSelected = folder.Title == value;
            Raise(nameof(FilteredApps));
            SelectFirst();
        }
    }

    /// <summary>Dugmad grupa se vide dok se ne kuca pretraga (pretraga traži u svemu).</summary>
    public bool ShowLauncherFolders => string.IsNullOrWhiteSpace(_launcherQuery) && _launcherFolders.Count > 2;

    /// <summary>Grupa po kategorijama iz <c>.desktop</c> fajla (prva poznata glavna kategorija).</summary>
    public static string FolderFor(IReadOnlyList<string>? categories)
    {
        foreach (var category in categories ?? [])
        {
            switch (category)
            {
                case "Development": return "Razvoj";
                case "System" or "Settings": return "Sistem";
                case "Utility" or "Accessories": return "Alati";
                case "Network": return "Internet";
                case "AudioVideo" or "Audio" or "Video" or "Graphics": return "Mediji";
                case "Office": return "Kancelarija";
                case "Game": return "Igre";
            }
        }

        return OtherFolder;
    }

    private string FolderOf(AppEntryViewModel entry) =>
        BuiltInFolders.GetValueOrDefault(entry.App.Group) ?? _programFolders.GetValueOrDefault(entry.App.Group) ?? OtherFolder;

    // posle svake promene spiska programa: koje grupe postoje
    private void RefreshFolders()
    {
        var used = _entries.Select(FolderOf).ToHashSet();
        var titles = new[] { AllFolder }.Concat(FolderOrder.Where(used.Contains)).ToList();
        if (!titles.Contains(_launcherFolder)) _launcherFolder = AllFolder;
        if (!titles.SequenceEqual(_launcherFolders.Select(f => f.Title)))
            LauncherFolders = titles.Select(t => new LauncherFolderViewModel(t, f => LauncherFolder = f.Title) { IsSelected = t == _launcherFolder }).ToList();
        Raise(nameof(ShowLauncherFolders));
    }
}
