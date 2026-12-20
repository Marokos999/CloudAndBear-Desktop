using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku instaliranog: paket koji je korisnik sam instalirao.</summary>
public sealed record InstalledRow(InstalledPackage Package)
{
    public string Name => Package.Name;
    public string Description => Package.Description;
    public string SizeText => SoftwareViewModel.Size(Package.InstalledKb * 1024);

    /// <summary>Paket drži sistem: ne uklanja se.</summary>
    public bool IsProtected => ProtectedPackages.Names.Contains(Package.Name);
}

// Tri kartice (uzor: GNOME Software u RHEL-u): Istraži (pretraga), Instalirano (ručno instalirani paketi, sa uklanjanjem) i
// Ažuriranja (šta čeka, kad je poslednji put provereno).
public sealed partial class SoftwareViewModel
{
    public const int ExploreTab = 0, InstalledTab = 1, UpdatesTab = 2;

    private int _tab;
    private IReadOnlyList<InstalledRow> _installed = [];
    private InstalledRow? _selectedInstalled;
    private string _installedFilter = "", _lastCheckText = "";

    /// <summary>Menja karticu; parametar je njen broj ("0", "1", "2").</summary>
    public RelayCommand ShowTab { get; private set; } = null!;

    public int Tab
    {
        get => _tab;
        set
        {
            if (!Set(ref _tab, Math.Clamp(value, ExploreTab, FlatpakTab))) return;

            Raise(nameof(IsFlatpak));
            if (_tab == FlatpakTab) _ = SearchFlatpakAsync();

            Raise(nameof(IsExplore));
            Raise(nameof(IsInstalled));
            Raise(nameof(IsUpdates));
            Raise(nameof(ShowSelection));
            // izbor pripada kartici na kojoj je napravljen
            Selected = null;
            SelectedInstalled = null;
            SelectedCatalogRow = null;
        }
    }

    public bool IsExplore => _tab == ExploreTab;

    public bool IsInstalled => _tab == InstalledTab;

    public bool IsUpdates => _tab == UpdatesTab;

    /// <summary>Naslov treće kartice nosi broj nadogradnji koje čekaju.</summary>
    public string UpdatesTabTitle => Updates.Count + Firmware.Count > 0 ? $"Ažuriranja ({Updates.Count + Firmware.Count})" : "Ažuriranja";

    private readonly IFirmwareService _firmwareService;
    private IReadOnlyList<UpdateRow> _firmware = [];

    /// <summary>Firmver uređaja za koji postoji novija verzija (fwupd).</summary>
    public IReadOnlyList<UpdateRow> Firmware
    {
        get => _firmware;
        private set
        {
            if (!Set(ref _firmware, value)) return;
            Raise(nameof(HasFirmware));
            Raise(nameof(FirmwareText));
        }
    }

    public bool HasFirmware => _firmware.Count > 0;

    public string FirmwareText => $"Firmver uređaja: {_firmware.Count}. Nadogradnja traži struju i ponekad restart.";

    public AsyncRelayCommand UpgradeFirmware { get; }

    /// <summary>Opis izabranog paketa i dugmad se vide na karticama Istraži i Instalirano.</summary>
    public bool ShowSelection => HasSelection && !IsUpdates;

    public string InstalledFilter
    {
        get => _installedFilter;
        set
        {
            if (!Set(ref _installedFilter, value ?? "")) return;

            Raise(nameof(FilteredInstalled));
        }
    }

    public IReadOnlyList<InstalledRow> FilteredInstalled => _installedFilter.Trim() is { Length: > 0 } filter
        ? _installed.Where(r => r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                || r.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList()
        : _installed;

    /// <summary>"Instalirano: 34 paketa, 1.2 GB".</summary>
    public string InstalledText => _installed.Count == 0
        ? "Spisak instaliranog je prazan."
        : $"Instalirano: {_installed.Count}, ukupno {Size(_installed.Sum(r => r.Package.InstalledKb) * 1024)}. Zavisnosti se ne prikazuju.";

    /// <summary>Izbor u spisku instaliranog postaje izabrani paket (isti opis i isto uklanjanje kao iz pretrage).</summary>
    public InstalledRow? SelectedInstalled
    {
        get => _selectedInstalled;
        set
        {
            if (!Set(ref _selectedInstalled, value)) return;

            if (value is not null) Selected = new PackageRow(new PackageInfo(value.Name, value.Description, true));
        }
    }

    /// <summary>"Poslednja provera: pre 12 min."</summary>
    public string LastCheckText { get => _lastCheckText; private set => Set(ref _lastCheckText, value); }

    /// <summary>Koliko je prošlo od provere, rečima.</summary>
    public static string Ago(TimeSpan span) => span switch
    {
        { TotalMinutes: < 1 } => "upravo sada",
        { TotalHours: < 1 } => $"pre {(int)span.TotalMinutes} min",
        { TotalDays: < 1 } => $"pre {(int)span.TotalHours} h",
        _ => $"pre {(int)span.TotalDays} d",
    };

    private async Task LoadInstalledAsync()
    {
        var selected = _selectedInstalled?.Name;
        _installed = (await _software.ListInstalledAsync()).Select(p => new InstalledRow(p)).ToList();
        Raise(nameof(FilteredInstalled));
        Raise(nameof(InstalledText));
        _selectedInstalled = _installed.FirstOrDefault(r => r.Name == selected);
        Raise(nameof(SelectedInstalled));
        if (IsInstalled && _selectedInstalled is null) Selected = null;   // izabrani paket je uklonjen

        LastCheckText = await _software.LastRefreshAsync() is { } last
            ? $"Poslednja provera: {Ago(DateTime.UtcNow - last)}."
            : "Spisak još nije proveravan.";
    }
}
