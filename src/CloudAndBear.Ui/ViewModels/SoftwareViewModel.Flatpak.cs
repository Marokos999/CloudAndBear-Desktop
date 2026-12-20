using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku Flatpak programa.</summary>
public sealed record FlatpakRow(FlatpakApp App)
{
    public string Name => App.Name;
    public string Id => App.Id;
    public string Description => App.Description;
    public string StateText => App.Installed ? "instaliran" : "";
}

// Četvrta kartica: Flatpak (Flathub). Bez pretrage pokazuje instalirane programe; pretraga traži na Flathub-u.
public sealed partial class SoftwareViewModel
{
    public const int FlatpakTab = 3;

    private IReadOnlyList<FlatpakRow> _flatpakRows = [];
    private FlatpakRow? _selectedFlatpak;
    private string _flatpakQuery = "", _flatpakStatus = "";
    private AsyncRelayCommand? _searchFlatpak, _installFlatpak, _removeFlatpak;

    public IFlatpakService Flatpak { get; init; } = new FakeFlatpakService();

    public bool IsFlatpak => _tab == FlatpakTab;

    public bool HasFlatpak => Flatpak.IsAvailable;

    public string FlatpakQuery
    {
        get => _flatpakQuery;
        set => Set(ref _flatpakQuery, value);
    }

    public string FlatpakStatus
    {
        get => _flatpakStatus;
        private set => Set(ref _flatpakStatus, value);
    }

    public IReadOnlyList<FlatpakRow> FlatpakRows
    {
        get => _flatpakRows;
        private set => Set(ref _flatpakRows, value);
    }

    public FlatpakRow? SelectedFlatpak
    {
        get => _selectedFlatpak;
        set
        {
            if (!Set(ref _selectedFlatpak, value)) return;

            _installFlatpak?.RaiseCanExecuteChanged();
            _removeFlatpak?.RaiseCanExecuteChanged();
        }
    }

    public AsyncRelayCommand SearchFlatpak => _searchFlatpak ??= new AsyncRelayCommand(SearchFlatpakAsync);

    public AsyncRelayCommand InstallFlatpak => _installFlatpak ??=
        new AsyncRelayCommand(() => StartFlatpak(Flatpak.Install(SelectedFlatpak!.Id)), () => SelectedFlatpak is { App.Installed: false });

    public AsyncRelayCommand RemoveFlatpak => _removeFlatpak ??=
        new AsyncRelayCommand(() => StartFlatpak(Flatpak.Remove(SelectedFlatpak!.Id)), () => SelectedFlatpak is { App.Installed: true });

    /// <summary>Pretraga na Flathub-u; prazna pretraga pokazuje instalirane programe.</summary>
    public async Task SearchFlatpakAsync()
    {
        if (!Flatpak.IsAvailable)
        {
            FlatpakStatus = "Flatpak nije instaliran. Paket flatpak se instalira na kartici Istraži.";
            FlatpakRows = [];
            return;
        }

        var query = FlatpakQuery.Trim();
        FlatpakStatus = query.Length == 0 ? "Čitam instalirane programe…" : "Tražim na Flathub-u…";
        var apps = query.Length == 0 ? await Flatpak.ListInstalledAsync() : await Flatpak.SearchAsync(query);
        FlatpakRows = apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Select(a => new FlatpakRow(a)).ToList();
        SelectedFlatpak = null;
        FlatpakStatus = FlatpakRows.Count > 0 ? (query.Length == 0 ? $"Instalirano: {FlatpakRows.Count}" : $"Nađeno: {FlatpakRows.Count}")
            : query.Length == 0 ? "Nijedan Flatpak program nije instaliran. Upiši ime programa i traži." : "Ništa nije nađeno.";
    }

    private Task StartFlatpak(PackageCommand command)
    {
        FlatpakStatus = "Radnja je otvorena u prozoru terminala.";
        _run(command, () => Ready = SearchFlatpakAsync());
        return Task.CompletedTask;
    }
}

/// <summary>Preporučen program na kartici Istraži: klik ga traži u paketima.</summary>
public sealed record FeaturedApp(string Title, string Package, string Description, string Icon, System.Windows.Input.ICommand ShowCommand)
{
    public Avalonia.Media.Geometry IconData { get; } = Avalonia.Media.Geometry.Parse(Icon);
}

// Naslovna strana kartice Istraži (uzor: GNOME Software): baner i tri preporučena programa dok ništa nije traženo.
public sealed partial class SoftwareViewModel
{
    private IReadOnlyList<FeaturedApp>? _featured;

    public IReadOnlyList<FeaturedApp> Featured => _featured ??=
    [
        Feature("Firefox", "firefox-esr", "Pregledač interneta", Icons.Globe),
        Feature("LibreOffice", "libreoffice", "Tekst, tabele i prezentacije", Icons.File),
        Feature("GIMP", "gimp", "Obrada slika i fotografija", Icons.Image),
    ];

    /// <summary>Baner i preporuke stoje dok nema ni upita ni rezultata.</summary>
    public bool ShowFeatured => _query.Trim().Length == 0 && Results.Count == 0;

    private FeaturedApp Feature(string title, string package, string description, string icon) =>
        new(title, package, description, icon, new RelayCommand(() =>
        {
            Query = package;
            Ready = SearchAsync();
        }));
}
