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

    private bool _isDropTarget;

    /// <summary>Program se upravo prevlači preko ove grupe.</summary>
    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => Set(ref _isDropTarget, value);
    }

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
        ["Fajlovi"] = "Alati", ["Slike"] = "Alati", ["Kalkulator"] = "Alati", ["Zauzeće diska"] = "Sistem", ["Kamera"] = "Alati", ["Prečice"] = "Alati", ["Stil"] = "Alati",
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
            Raise(nameof(IsFolderPanel));
            Raise(nameof(FolderPanelTitle));
            Raise(nameof(CanRenameFolder));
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

    public string FolderOf(AppEntryViewModel entry) =>
        Services.Settings.Current.LauncherGroups?.GetValueOrDefault(entry.App.Group) ?? DefaultFolderOf(entry);

    private string DefaultFolderOf(AppEntryViewModel entry) =>
        BuiltInFolders.GetValueOrDefault(entry.App.Group) ?? _programFolders.GetValueOrDefault(entry.App.Group) ?? OtherFolder;

    /// <summary>Grupe u koje se program može premestiti iz menija (sve osim one u kojoj je).</summary>
    public IReadOnlyList<string> FolderChoices(AppEntryViewModel entry) =>
        AllFolderNames().Where(f => f != OtherFolder && f != FolderOf(entry)).ToList();

    // stalne grupe po redu, pa grupe koje je korisnik sam napravio (po abecedi), pa Ostalo
    private IEnumerable<string> AllFolderNames()
    {
        var own = (Services.Settings.Current.LauncherGroups?.Values ?? []).Distinct().Where(f => !FolderOrder.Contains(f))
            .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase);
        return FolderOrder.Where(f => f != OtherFolder).Concat(own).Append(OtherFolder);
    }

    // ---- sopstvene grupe: desni klik na program, "U novu grupu…", pa ime ----

    private AppEntryViewModel? _groupEntry;
    private string _newGroupName = "";

    /// <summary>U meniju je otvoreno polje za ime nove grupe.</summary>
    public bool IsNamingGroup => _groupEntry is not null || _renamedGroup is not null;

    private string? _renamedGroup;

    /// <summary>Grupa koju je korisnik sam napravio (može da se preimenuje i obriše); stalne grupe ne mogu.</summary>
    public bool IsOwnFolder(string folder) => folder != AllFolder && !FolderOrder.Contains(folder);

    /// <summary>Otvara polje za novo ime sopstvene grupe (olovka iz uzora).</summary>
    public void StartRenameGroup(string folder)
    {
        if (!IsOwnFolder(folder)) return;

        _groupEntry = null;
        _renamedGroup = folder;
        NewGroupName = folder;
        IsLauncherOpen = true;
        Raise(nameof(IsNamingGroup));
        Raise(nameof(NamingGroupText));
    }

    /// <summary>Briše sopstvenu grupu: programi se vraćaju u grupe koje im daje sistem.</summary>
    public void RemoveGroup(string folder) => ReplaceGroup(folder, null);

    private void ReplaceGroup(string folder, string? name)
    {
        if (!IsOwnFolder(folder) || Services.Settings.Current.LauncherGroups is not { } current) return;

        var groups = new Dictionary<string, string>();
        foreach (var (program, group) in current)
        {
            if (group != folder) groups[program] = group;
            else if (name is not null) groups[program] = name;
        }

        Services.Settings.Update(s => s with { LauncherGroups = groups.Count == 0 ? null : groups });
        RefreshFolders();
        if (name is not null) LauncherFolder = name;   // preimenovana grupa ostaje pred korisnikom
        Raise(nameof(FilteredApps));
    }

    /// <summary>Desni klik na grupu u meniju: preimenovanje i brisanje (samo za sopstvene grupe).</summary>
    public void OpenFolderMenu(string folder, Avalonia.Point at)
    {
        if (!IsOwnFolder(folder)) return;

        OpenContextMenu(
        [
            new TaskMenuEntry("Preimenuj grupu", new RelayCommand(() => StartRenameGroup(folder))),
            new TaskMenuEntry("Obriši grupu", new RelayCommand(() =>
            {
                RemoveGroup(folder);
                IsLauncherOpen = true;
            })),
        ], at);
    }

    public string NewGroupName
    {
        get => _newGroupName;
        set => Set(ref _newGroupName, value);
    }

    public string NamingGroupText => _renamedGroup is not null ? $"Novo ime grupe {_renamedGroup}"
        : _groupEntry is null ? "" : $"Nova grupa za {_groupEntry.Title}";

    /// <summary>Otvara polje za ime grupe u koju ide program.</summary>
    public void StartNewGroup(AppEntryViewModel entry)
    {
        _groupEntry = entry;
        _renamedGroup = null;
        NewGroupName = "";
        IsLauncherOpen = true;
        Raise(nameof(IsNamingGroup));
        Raise(nameof(NamingGroupText));
    }

    public void CancelNewGroup()
    {
        if (_groupEntry is null && _renamedGroup is null) return;

        _groupEntry = null;
        _renamedGroup = null;
        Raise(nameof(IsNamingGroup));
    }

    /// <summary>Potvrda imena: program ide u tu grupu (nova ili postojeća istog imena); prazno ime samo zatvara polje.</summary>
    public void ConfirmNewGroup()
    {
        var entry = _groupEntry;
        var renamed = _renamedGroup;
        var name = NewGroupName.Trim();
        CancelNewGroup();
        if (renamed is not null)
        {
            if (name.Length > 24) name = name[..24];
            if (name.Length > 0 && name != renamed && name != AllFolder) ReplaceGroup(renamed, name);
            return;
        }

        if (entry is null || name.Length == 0) return;
        if (name.Length > 24) name = name[..24];
        if (name == AllFolder) return;   // "Sve" nije grupa

        MoveToFolder(entry, name);
        LauncherFolder = name;
    }

    /// <summary>Program prevučen mišem na grupu u levoj koloni: ide u nju; na "Sve" se vraća u grupu koju mu daje sistem.</summary>
    public void DropOnFolder(AppEntryViewModel entry, string folder)
    {
        foreach (var other in LauncherFolders) other.IsDropTarget = false;
        if (folder != AllFolder && folder == FolderOf(entry)) return;

        MoveToFolder(entry, folder == AllFolder ? null : folder);
    }

    /// <summary>Tokom prevlačenja: grupa pod mišem se ističe (null = nijedna).</summary>
    public void MarkDropFolder(string? folder)
    {
        foreach (var other in LauncherFolders) other.IsDropTarget = other.Title == folder;
    }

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
        var titles = new[] { AllFolder }.Concat(AllFolderNames().Where(used.Contains)).ToList();
        if (!titles.Contains(_launcherFolder)) _launcherFolder = AllFolder;
        if (!titles.SequenceEqual(_launcherFolders.Select(f => f.Title)))
            LauncherFolders = titles.Select(t => new LauncherFolderViewModel(t, f => LauncherFolder = f.Title) { IsSelected = t == _launcherFolder }).ToList();
        Raise(nameof(ShowLauncherFolders));
    }
}
