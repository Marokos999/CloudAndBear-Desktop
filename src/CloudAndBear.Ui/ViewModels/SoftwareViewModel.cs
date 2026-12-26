using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku nadogradnji.</summary>
public sealed record UpdateRow(PackageUpdate Update)
{
    public string Name => Update.Name;
    public string Versions => Update.OldVersion.Length > 0 ? $"{Update.OldVersion} → {Update.NewVersion}" : $"novo: {Update.NewVersion}";
}

/// <summary>Red u rezultatima pretrage.</summary>
public sealed record PackageRow(PackageInfo Package)
{
    public string Name => Package.Name;
    public string Description => Package.Description;
    public string StateText => Package.Installed ? "instaliran" : "";
}

/// <summary>
/// Programi: nadogradnje i pretraga paketa. Svaka izmena se prvo pokaže (šta se dodaje i uklanja), pa se izvršava u
/// prozoru terminala, gde se unosi lozinka administratora.
/// </summary>
public sealed partial class SoftwareViewModel : ViewModelBase
{
    private readonly ISoftwareService _software;
    private readonly Action<PackageCommand, Action> _run;
    private IReadOnlyList<UpdateRow> _updates = [];
    private IReadOnlyList<PackageRow> _results = [];
    private PackageRow? _selected;
    private PackageDetails? _details;
    private PackageCommand? _pending;
    private string _query = "", _status = "", _updatesText = "Čitam spisak...", _plan = "";
    private bool _busy;

    /// <param name="run">Pokreće naredbu u terminalu i zove povratnu radnju kad naredba završi.</param>
    public SoftwareViewModel(ISoftwareService software, Action<PackageCommand, Action> run, IFirmwareService? firmware = null)
    {
        _software = software;
        _run = run;
        _firmwareService = firmware ?? new FakeFirmwareService();
        UpgradeFirmware = new AsyncRelayCommand(() => Start(_firmwareService.Upgrade()), () => !Busy && Firmware.Count > 0);

        CheckUpdates = new AsyncRelayCommand(() => Start(_software.Refresh()), () => !Busy);
        UpgradeAll = new AsyncRelayCommand(() => Start(_software.Upgrade()), () => !Busy && Updates.Count > 0);
        // "Traži" pretražuje sve pakete, pa izlazi iz kategorije (u kategoriji tekst samo sužava njen spisak)
        Search = new AsyncRelayCommand(() =>
        {
            LeaveCatalog();
            return SearchAsync();
        }, () => !Busy && Query.Trim().Length > 0);
        Install = new AsyncRelayCommand(() => PrepareAsync(remove: false), () => !Busy && Selected is { Package.Installed: false });
        Remove = new AsyncRelayCommand(() => PrepareAsync(remove: true), () => !Busy && Selected is { Package.Installed: true } && !IsProtected);
        Confirm = new AsyncRelayCommand(async () =>
        {
            if (_pending is not { } command) return;
            ClearPlan();
            await Start(command);
        });
        Cancel = new RelayCommand(ClearPlan);
        ShowTab = new RelayCommand(tab => Tab = tab is string text && int.TryParse(text, out var index) ? index : 0);

        Ready = RefreshAsync();
    }

    /// <summary>Završeno prvo učitavanje; služi testu.</summary>
    public Task Ready { get; private set; }

    public AsyncRelayCommand CheckUpdates { get; }
    public AsyncRelayCommand UpgradeAll { get; }
    public AsyncRelayCommand Search { get; }
    public AsyncRelayCommand Install { get; }
    public AsyncRelayCommand Remove { get; }
    public AsyncRelayCommand Confirm { get; }
    public RelayCommand Cancel { get; }

    public IReadOnlyList<UpdateRow> Updates { get => _updates; private set => Set(ref _updates, value); }
    public bool HasUpdates => Updates.Count > 0;
    public string UpdatesText { get => _updatesText; private set => Set(ref _updatesText, value); }

    public string Query
    {
        get => _query;
        set
        {
            if (!Set(ref _query, value ?? "")) return;

            Search.RaiseCanExecuteChanged();
            Raise(nameof(ShowFeatured));
            Raise(nameof(ShowPackages));
            if (ShowCatalog) RaiseCatalog();   // u kategoriji tekst sužava spisak dok se kuca
        }
    }

    public IReadOnlyList<PackageRow> Results
    {
        get => _results;
        private set
        {
            if (!Set(ref _results, value)) return;

            Raise(nameof(ShowFeatured));
            Raise(nameof(ShowPackages));
        }
    }

    public PackageRow? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;

            ClearPlan();
            Details = null;
            Raise(nameof(HasSelection));
            Raise(nameof(ShowSelection));
            Raise(nameof(IsProtected));
            RaiseCommands();
            ForgetScreenshot(value);
            if (value is not null) _ = LoadDetailsAsync(value.Name);
        }
    }

    public bool HasSelection => Selected is not null;

    /// <summary>Paket bez kog sistem ne radi: ne uklanja se.</summary>
    public bool IsProtected => Selected is { Package.Installed: true } row && ProtectedPackages.Names.Contains(row.Name);

    public PackageDetails? Details
    {
        get => _details;
        private set
        {
            if (!Set(ref _details, value)) return;
            Raise(nameof(DetailsHeader));
            Raise(nameof(DetailsText));
        }
    }

    public string DetailsHeader => Details is not { } d ? Selected?.Name ?? ""
        : d.InstalledVersion.Length > 0 ? $"{d.Name} {d.InstalledVersion} (instaliran)"
        : $"{d.Name} {d.Version}, preuzimanje {Size(d.DownloadBytes)}, na disku {Size(d.InstalledKb * 1024)}";

    public string DetailsText => Details?.Description ?? "";

    /// <summary>Šta će izabrana radnja promeniti; prazno kad nema radnje koja čeka potvrdu.</summary>
    public string Plan
    {
        get => _plan;
        private set
        {
            if (Set(ref _plan, value)) Raise(nameof(HasPlan));
        }
    }

    public bool HasPlan => Plan.Length > 0;

    public string Status { get => _status; private set => Set(ref _status, value); }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value)) RaiseCommands();
        }
    }

    public static string Size(long bytes) => bytes >= 1_000_000
        ? (bytes / 1e6).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB"
        : Math.Max(1, bytes / 1000) + " kB";

    /// <summary>Ponovo čita nadogradnje i, ako je bilo pretrage, rezultate (stanje "instaliran").</summary>
    public async Task RefreshAsync()
    {
        var (updates, error) = await _software.UpdatesAsync();
        Updates = updates.Select(u => new UpdateRow(u)).ToList();
        UpdatesText = error is not null ? $"Spisak nadogradnji nije pročitan: {error}"
            : updates.Count == 0 ? "Nema nadogradnji prema poslednjem spisku. \"Proveri\" preuzima nov spisak."
            : $"Za nadogradnju: {updates.Count}.";
        Firmware = (await _firmwareService.UpdatesAsync()).Select(u => new UpdateRow(u)).ToList();
        Raise(nameof(HasUpdates));
        Raise(nameof(UpdatesTabTitle));
        RaiseCommands();
        await LoadInstalledAsync();

        if (Results.Count > 0) await SearchAsync();
    }

    private async Task SearchAsync()
    {
        var selected = Selected?.Name;
        var (results, error) = await _software.SearchAsync(Query);
        Results = results.Select(p => new PackageRow(p)).ToList();
        Status = error is not null ? $"Pretraga nije uspela: {error}"
            : results.Count == 0 ? "Nema pogodaka."
            : results.Count >= LinuxSoftwareService.ResultLimit ? $"Prikazano prvih {results.Count}; dodaj reč da suziš pretragu."
            : $"Pogodaka: {results.Count}.";
        if (IsExplore) Selected = Results.FirstOrDefault(r => r.Name == selected);   // na drugim karticama izbor nije iz pretrage
    }

    private async Task LoadDetailsAsync(string name)
    {
        var details = await _software.DetailsAsync(name);
        if (Selected?.Name == name) Details = details;   // izbor se u međuvremenu mogao promeniti
    }

    // proba radnje: korisnik vidi šta se dodaje i uklanja pre nego što unese lozinku
    private async Task PrepareAsync(bool remove)
    {
        if (Selected is not { } row) return;

        Busy = true;
        try
        {
            var plan = await _software.PlanAsync(row.Name, remove);
            if (Selected?.Name != row.Name) return;

            if (plan.Error is not null)
            {
                Status = $"Nije moguće: {plan.Error}";
                return;
            }

            var blocked = plan.Remove.Where(ProtectedPackages.Names.Contains).ToList();
            if (blocked.Count > 0)
            {
                Status = $"Nije dozvoljeno: uklonili bi se i {string.Join(", ", blocked)}.";
                return;
            }

            _pending = remove ? _software.Remove(row.Name) : _software.Install(row.Name);
            var parts = new List<string>();
            if (plan.Install.Count > 0) parts.Add($"Instalira se ({plan.Install.Count}): {string.Join(", ", plan.Install)}");
            if (plan.Remove.Count > 0) parts.Add($"Uklanja se ({plan.Remove.Count}): {string.Join(", ", plan.Remove)}");
            Plan = parts.Count > 0 ? string.Join("\n", parts) : "Nema izmena.";
        }
        finally
        {
            Busy = false;
        }
    }

    private void ClearPlan()
    {
        _pending = null;
        Plan = "";
    }

    private Task Start(PackageCommand command)
    {
        Status = "Radnja je otvorena u prozoru terminala.";
        _run(command, () => Ready = AfterAsync());
        return Task.CompletedTask;
    }

    private async Task AfterAsync()
    {
        await RefreshAsync();
        await LoadCatalogAsync();
        Status = "Radnja je završena; spisak je osvežen.";
    }

    private void RaiseCommands()
    {
        foreach (var command in new[] { CheckUpdates, UpgradeAll, UpgradeFirmware, Search, Install, Remove })
            command.RaiseCanExecuteChanged();
    }
}
