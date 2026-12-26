using Avalonia.Media.Imaging;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Stavka u levoj koloni centra programa: Početna, Sve aplikacije ili jedna kategorija.</summary>
/// <param name="Keys">Freedesktop kategorije koje joj pripadaju; null = Početna, prazno = sve.</param>
public sealed record CatalogCategory(string Title, string Icon, IReadOnlyList<string>? Keys, int Count)
{
    public Avalonia.Media.Geometry IconData { get; } = Avalonia.Media.Geometry.Parse(Icon);

    public bool IsHome => Keys is null;

    public string CountText => IsHome ? "" : Number(Count);

    /// <summary>Broj sa tačkom između hiljada (1.136), nezavisno od jezika sistema.</summary>
    public static string Number(int value) => value.ToString("#,0", new System.Globalization.NumberFormatInfo { NumberGroupSeparator = "." });

    // "Sve aplikacije" su programi; fontovi su samo u svojoj kategoriji
    public bool Contains(CatalogApp app) =>
        Keys is { } keys && (keys.Count == 0 ? !app.Categories.Contains(AppCatalogParser.FontCategory) : app.Categories.Any(keys.Contains));
}

/// <summary>Program u spisku kategorije: ikona, ime, opis i dugme koje ga instalira ili uklanja.</summary>
public sealed class CatalogRow(CatalogApp app, bool installed, Action<CatalogRow> act)
{
    private Bitmap? _icon;
    private bool _iconRead;

    public CatalogApp App { get; } = app;

    public string Name => App.Name;

    public string Summary => App.Summary;

    public string Package => App.Package;

    public bool Installed { get; } = installed;

    public string StateText => Installed ? "instaliran" : "";

    /// <summary>Ikona iz kataloga; čita se tek kad red dođe na ekran. Null kad je nema ili ne može da se pročita.</summary>
    public Bitmap? IconImage
    {
        get
        {
            if (_iconRead) return _icon;

            _iconRead = true;
            try
            {
                if (App.IconPath is { } path && File.Exists(path)) _icon = new Bitmap(path);
            }
            catch (Exception)
            {
                _icon = null;   // oštećena slika: ostaje opšta ikona
            }

            return _icon;
        }
    }

    public bool HasIcon => IconImage is not null;

    public string ActionIcon => Installed ? Icons.Trash : Icons.Download;

    public string ActionTip => Installed ? "Ukloni" : "Instaliraj";

    public System.Windows.Input.ICommand ActCommand => new RelayCommand(() => act(this));
}

// Katalog programa po kategorijama (uzor: Discover u Fedori): leva kolona sa kategorijama i brojem programa, desno spisak
// sa ikonom, imenom, opisom i dugmetom. Podaci su AppStream; bez njih ostaje pretraga paketa i uputstvo kako se preuzimaju.
public sealed partial class SoftwareViewModel
{
    private static readonly (string Title, string Icon, string[] Keys)[] CategoryMap =
    [
        ("Pristupačnost", Icons.User, ["Accessibility"]),
        ("Razvoj", Icons.Terminal, ["Development"]),
        ("Obrazovanje", Icons.Edit, ["Education"]),
        ("Igre", Icons.Star, ["Game"]),
        ("Grafika", Icons.Image, ["Graphics"]),
        ("Internet", Icons.Globe, ["Network"]),
        ("Multimedija", Icons.Play, ["AudioVideo", "Audio", "Video"]),
        ("Kancelarija", Icons.File, ["Office"]),
        ("Nauka", Icons.Calculator, ["Science"]),
        ("Sistem", Icons.Settings, ["System", "Settings"]),
        ("Alati", Icons.Services, ["Utility"]),
        ("Fontovi", Icons.Style, [AppCatalogParser.FontCategory]),
    ];

    private static readonly CatalogCategory HomeCategory = new("Početna", Icons.Home, null, 0);

    private IReadOnlyList<CatalogApp> _catalogApps = [];
    private IReadOnlySet<string> _catalogInstalled = new HashSet<string>();
    private IReadOnlyList<CatalogCategory> _catalogCategories = [HomeCategory];
    private IReadOnlyList<CatalogRow>? _catalogRows;
    private CatalogCategory _category = HomeCategory;
    private CatalogRow? _selectedCatalogRow;
    private Task? _catalogLoad;
    private bool _catalogLoaded;
    private int _catalogSort;

    public IAppCatalog Catalog { get; init; } = new NoCatalog();

    /// <summary>Učitan katalog (prvo čitanje počinje kad pogled zatraži kategorije); služi testu.</summary>
    public Task CatalogReady => _catalogLoad ??= LoadCatalogAsync();

    /// <summary>Leva kolona: Početna, Sve aplikacije i kategorije koje imaju bar jedan program.</summary>
    public IReadOnlyList<CatalogCategory> CatalogCategories
    {
        get
        {
            _ = CatalogReady;
            return _catalogCategories;
        }
    }

    public bool HasCatalog => _catalogApps.Count > 0;

    /// <summary>Katalog je pročitan i prazan: pokazuje se uputstvo kako se preuzima.</summary>
    public bool ShowCatalogHint => _catalogLoaded && !HasCatalog;

    /// <summary>Katalog se još čita (prvo čitanje nekoliko hiljada programa traje koju sekundu).</summary>
    public bool IsCatalogLoading => !_catalogLoaded;

    /// <summary>Katalog postoji, ali nijedan program nema ikonu: arhive ikona još nisu preuzete.</summary>
    public bool ShowIconsHint => HasCatalog && _catalogApps.All(a => a.IconPath is null);

    public CatalogCategory SelectedCatalogCategory
    {
        get => _category;
        set
        {
            // spisak pri osvežavanju na trenutak nema izbor: izbor ostaje kakav je bio
            if (value is null || ReferenceEquals(value, _category)) return;

            _category = value;
            _selectedCatalogRow = null;
            Selected = null;
            Query = "";
            if (value.IsHome) Results = [];
            RaiseCatalog();
        }
    }

    /// <summary>Vidi se spisak programa kategorije (umesto naslovne strane i rezultata pretrage paketa).</summary>
    public bool ShowCatalog => !_category.IsHome;

    /// <summary>Vide se rezultati pretrage paketa.</summary>
    public bool ShowPackages => !ShowFeatured && !ShowCatalog;

    /// <summary>"Alati – 1.136 programa".</summary>
    public string CatalogTitle => $"{_category.Title} – {CatalogCategory.Number(CatalogRows.Count)} {Noun(CatalogRows.Count)}";

    private string Noun(int count) => _category.Keys is [AppCatalogParser.FontCategory]
        ? (count % 10 == 1 && count % 100 != 11 ? "font" : count % 10 is >= 2 and <= 4 && count % 100 is < 12 or > 14 ? "fonta" : "fontova")
        : count % 10 == 1 && count % 100 != 11 ? "program" : "programa";

    public IReadOnlyList<string> CatalogSorts { get; } = ["Po imenu", "Instalirani prvo"];

    public int CatalogSort
    {
        get => _catalogSort;
        set
        {
            if (value < 0 || value >= CatalogSorts.Count || !Set(ref _catalogSort, value)) return;

            RaiseCatalog();
        }
    }

    /// <summary>Programi izabrane kategorije; tekst u polju pretrage ih sužava dok se kuca.</summary>
    public IReadOnlyList<CatalogRow> CatalogRows => _catalogRows ??= BuildCatalogRows();

    public CatalogRow? SelectedCatalogRow
    {
        get => _selectedCatalogRow;
        set
        {
            if (!Set(ref _selectedCatalogRow, value)) return;

            // isti opis, ista proba i ista dugmad kao za paket iz pretrage
            if (value is not null) Selected = new PackageRow(new PackageInfo(value.Package, value.Summary, value.Installed));
            _ = ShowScreenshotAsync(value);
        }
    }

    // ---- snimak ekrana izabranog programa ----

    public IAppScreenshots Screenshots { get; init; } = new NoAppScreenshots();

    private Bitmap? _screenshot;
    private CatalogRow? _screenshotFor;

    /// <summary>Snimak ekrana izabranog programa iz kataloga; null dok se preuzima i kad ga nema.</summary>
    public Bitmap? Screenshot => _screenshot;

    public bool HasScreenshot => _screenshot is not null;

    /// <summary>Preuzimanje snimka koje je u toku; služi testu.</summary>
    public Task ScreenshotReady { get; private set; } = Task.CompletedTask;

    private Task ShowScreenshotAsync(CatalogRow? row) => ScreenshotReady = LoadScreenshotAsync(row);

    private async Task LoadScreenshotAsync(CatalogRow? row)
    {
        _screenshotFor = row;
        SetScreenshot(null);
        if (row?.App.ScreenshotUrl is not { } url) return;

        var path = await Screenshots.GetAsync(url);
        // u međuvremenu je izabran drugi program
        if (path is null || !ReferenceEquals(_screenshotFor, row)) return;

        try
        {
            SetScreenshot(new Bitmap(path));
        }
        catch (Exception)
        {
            // oštećena slika: ostaje bez snimka
        }
    }

    // izabran je paket koji nije taj program iz kataloga (iz pretrage ili spiska instaliranog): snimak se sklanja
    private void ForgetScreenshot(PackageRow? selected)
    {
        if (_screenshotFor is not { } row || selected?.Name == row.Package) return;

        _screenshotFor = null;
        SetScreenshot(null);
    }

    private void SetScreenshot(Bitmap? image)
    {
        var old = _screenshot;
        _screenshot = image;
        Raise(nameof(Screenshot));
        Raise(nameof(HasScreenshot));
        old?.Dispose();
    }

    /// <summary>Uputstvo bez kataloga: traži paket koji ga preuzima.</summary>
    public System.Windows.Input.ICommand FindCatalogPackage => new RelayCommand(() => ShowQuery("appstream"));

    /// <summary>Čita katalog i spisak instaliranog; zove se i posle svake radnje, da dugmad pokažu novo stanje.</summary>
    public async Task LoadCatalogAsync()
    {
        var apps = await Catalog.AppsAsync();
        var installed = await Catalog.InstalledAsync();
        _catalogApps = [.. apps.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)];
        _catalogInstalled = installed;
        _catalogLoaded = true;

        var categories = new List<CatalogCategory> { HomeCategory };
        if (apps.Count > 0)
        {
            categories.Add(new CatalogCategory("Sve aplikacije", Icons.Apps, [], apps.Count(a => !a.Categories.Contains(AppCatalogParser.FontCategory))));
            categories.AddRange(CategoryMap.Select(c => new CatalogCategory(c.Title, c.Icon, c.Keys, apps.Count(a => a.Categories.Any(c.Keys.Contains)))).Where(c => c.Count > 0));
        }

        var current = _category.Title;
        var chosen = _selectedCatalogRow?.App.Id;
        _catalogCategories = categories;
        _category = categories.FirstOrDefault(c => c.Title == current) ?? HomeCategory;
        Raise(nameof(CatalogCategories));
        Raise(nameof(HasCatalog));
        Raise(nameof(ShowCatalogHint));
        Raise(nameof(IsCatalogLoading));
        Raise(nameof(ShowIconsHint));
        Raise(nameof(Companion));
        Raise(nameof(HasCompanionHint));
        Raise(nameof(CompanionText));
        RaiseCatalog();

        _selectedCatalogRow = chosen is null ? null : CatalogRows.FirstOrDefault(r => r.App.Id == chosen);
        Raise(nameof(SelectedCatalogRow));
        if (_selectedCatalogRow is { } row && ShowCatalog && IsExplore) Selected = new PackageRow(new PackageInfo(row.Package, row.Summary, row.Installed));
    }

    /// <summary>
    /// Paket bez kog instaliran program ne može da se otvori na ovom desktopu. LibreOffice bez dodatka za GTK ume samo X11,
    /// kog ovde nema, pa se gasi čim se pokrene.
    /// </summary>
    public static string? MissingCompanion(IReadOnlySet<string> installed) => ProgramCompanions.Missing(installed).FirstOrDefault()?.Package;

    /// <summary>Paket koji fali nekom instaliranom programu (prvi, ako ih je više); null kad ništa ne fali.</summary>
    public string? Companion => MissingCompanion(_catalogInstalled);

    public bool HasCompanionHint => Companion is not null;

    public string CompanionText => ProgramCompanions.Missing(_catalogInstalled).FirstOrDefault()?.Text ?? "";

    /// <summary>Nalazi paket koji fali i bira ga, da ostane samo Instaliraj.</summary>
    public AsyncRelayCommand FindCompanion => new(async () =>
    {
        if (Companion is not { } package) return;

        LeaveCatalog();
        Query = package;
        await SearchAsync();
        Selected = Results.FirstOrDefault(r => r.Name == package);
    });

    private void LeaveCatalog()
    {
        if (_category.IsHome) return;

        _category = HomeCategory;
        _selectedCatalogRow = null;
        RaiseCatalog();
    }

    private List<CatalogRow> BuildCatalogRows()
    {
        var filter = _query.Trim();
        var apps = _catalogApps.Where(_category.Contains);
        if (filter.Length > 0)
            apps = apps.Where(a => TextSearch.Matches(a.Name, filter) || TextSearch.Matches(a.Summary, filter)
                                   || a.Package.Contains(filter, StringComparison.OrdinalIgnoreCase));
        var rows = apps.Select(a => new CatalogRow(a, _catalogInstalled.Contains(a.Package), ActOnCatalog));
        return _catalogSort == 1 ? [.. rows.OrderBy(r => r.Installed ? 0 : 1)] : [.. rows];   // katalog je već po imenu; sortiranje je stabilno
    }

    // dugme u redu: bira program i odmah priprema radnju (probu), kao dugme ispod opisa
    private void ActOnCatalog(CatalogRow row)
    {
        SelectedCatalogRow = row;
        var command = row.Installed ? Remove : Install;
        if (command.CanExecute(null)) command.Execute(null);
    }

    private void RaiseCatalog()
    {
        _catalogRows = null;
        Raise(nameof(SelectedCatalogCategory));
        Raise(nameof(ShowCatalog));
        Raise(nameof(ShowFeatured));
        Raise(nameof(ShowPackages));
        Raise(nameof(CatalogRows));
        Raise(nameof(CatalogTitle));
        Raise(nameof(SelectedCatalogRow));
    }

    private sealed class NoCatalog : IAppCatalog
    {
        public Task<IReadOnlyList<CatalogApp>> AppsAsync() => Task.FromResult<IReadOnlyList<CatalogApp>>([]);

        public Task<IReadOnlySet<string>> InstalledAsync() => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }
}
