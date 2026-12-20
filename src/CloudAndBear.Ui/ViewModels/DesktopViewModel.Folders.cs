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

    /// <summary>Ikona grupe u levoj koloni menija.</summary>
    public string Icon => Title switch
    {
        "Sve" => Icons.Apps,
        "Omiljeno" => Icons.Star,
        "Razvoj" => Icons.Terminal,
        "Sistem" => Icons.Settings,
        "Alati" => Icons.Calculator,
        "Internet" => Icons.Globe,
        "Mediji" => Icons.Play,
        "Kancelarija" => Icons.File,
        "Igre" => Icons.Program,
        _ => Icons.Folder,
    };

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

    /// <summary>Grupa koju korisnik sam puni (desni klik na program u pokretaču).</summary>
    public const string FavoritesFolder = "Omiljeno";

    // redosled dugmadi; grupe bez programa se ne prikazuju
    private static readonly string[] FolderOrder = [FavoritesFolder, "Razvoj", "Sistem", "Alati", "Internet", "Mediji", "Kancelarija", "Igre", OtherFolder];

    private static readonly Dictionary<string, string> BuiltInFolders = new()
    {
        ["Terminal"] = "Razvoj", ["Terminal (sudo)"] = "Razvoj", ["Kontejneri"] = "Razvoj", ["Kubernetes"] = "Razvoj", ["Uređivač teksta"] = "Razvoj",
        ["Sistem"] = "Sistem", ["Servisi"] = "Sistem", ["Mreža"] = "Sistem", ["Bluetooth"] = "Sistem", ["Podešavanja"] = "Sistem",
        ["Programi"] = "Sistem", ["Instaler"] = "Sistem",
        ["Fajlovi"] = "Alati", ["Slike"] = "Alati", ["Kalkulator"] = "Alati", ["Kamera"] = "Alati", ["Prečice"] = "Alati", ["Stil"] = "Alati",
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
            Raise(nameof(IsLauncherGrid));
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
        Services.Settings.Current.LauncherGroups?.GetValueOrDefault(entry.App.Group) ?? DefaultFolderOf(entry);

    private string DefaultFolderOf(AppEntryViewModel entry) =>
        BuiltInFolders.GetValueOrDefault(entry.App.Group) ?? _programFolders.GetValueOrDefault(entry.App.Group) ?? OtherFolder;

    /// <summary>Grupe u koje se program može premestiti iz menija (sve osim one u kojoj je).</summary>
    public IReadOnlyList<string> FolderChoices(AppEntryViewModel entry) =>
        FolderOrder.Where(f => f != OtherFolder && f != FolderOf(entry)).ToList();

    /// <summary>Program je premešten rukom (ne stoji u grupi koju mu daje sistem).</summary>
    public bool IsMovedByUser(AppEntryViewModel entry) => Services.Settings.Current.LauncherGroups?.ContainsKey(entry.App.Group) == true;

    /// <summary>Premešta program u grupu i pamti to; null ga vraća u grupu koju mu daje sistem.</summary>
    public void MoveToFolder(AppEntryViewModel entry, string? folder)
    {
        var groups = new Dictionary<string, string>(Services.Settings.Current.LauncherGroups ?? new Dictionary<string, string>());
        if (folder is null || folder == DefaultFolderOf(entry)) groups.Remove(entry.App.Group);
        else groups[entry.App.Group] = folder;
        Services.Settings.Update(s => s with { LauncherGroups = groups.Count == 0 ? null : groups });
        RefreshFolders();
        Raise(nameof(FilteredApps));
    }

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
