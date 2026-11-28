using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku servisa.</summary>
public sealed record ServiceRow(ServiceUnit Unit) : StatusRow
{
    public string Name => Unit.Name.EndsWith(".service", StringComparison.Ordinal) ? Unit.Name[..^8] : Unit.Name;

    public string StateText => Unit.Active switch
    {
        "active" => Unit.Sub == "exited" ? "izvršen" : "radi",
        "failed" => "neuspeo",
        "activating" => "pokreće se",
        "deactivating" => "zaustavlja se",
        "inactive" => "ne radi",
        var other => other,
    };

    public override StatusKind Kind => Unit.Active switch
    {
        "active" => StatusKind.Good,
        "failed" => StatusKind.Bad,
        "activating" or "deactivating" or "reloading" => StatusKind.Warn,
        _ => StatusKind.Off,
    };

    public string EnabledText => Unit.Enabled switch
    {
        "enabled" or "enabled-runtime" => "pokreće se sa sistemom",
        "disabled" => "ne pokreće se sa sistemom",
        "masked" or "masked-runtime" => "zabranjen",
        "static" or "indirect" or "generated" or "transient" => "pokreće ga drugi servis",
        "" => "",
        var other => other,
    };
}

/// <summary>Servisi: spisak sa stanjem, dnevnik izabranog i pokretanje, zaustavljanje i uključivanje (uz lozinku).</summary>
public sealed class ServicesViewModel : ViewModelBase
{
    private readonly IUnitService _units;
    private readonly Action<PackageCommand, Action> _run;
    private IReadOnlyList<ServiceUnit> _all = [];
    private IReadOnlyList<ServiceRow> _rows = [];
    private ServiceRow? _selected;
    private string _filter = "", _log = "", _problem = "", _summary = "";
    private bool _onlyRelevant = true;

    public ServicesViewModel(IUnitService units, Action<PackageCommand, Action> run)
    {
        _units = units;
        _run = run;

        Refresh = new AsyncRelayCommand(RefreshAsync);
        Start = Control("start", row => row.Unit.Active != "active");
        Stop = Control("stop", row => row.Unit.Active is "active" or "activating" && !Protected(row));
        Restart = Control("restart", row => !Protected(row));
        Enable = Control("enable", row => row.Unit.Enabled is "disabled");
        Disable = Control("disable", row => row.Unit.Enabled is "enabled" && !Protected(row));

        Ready = RefreshAsync();
    }

    /// <summary>Završeno poslednje učitavanje; služi testu.</summary>
    public Task Ready { get; private set; }

    public AsyncRelayCommand Refresh { get; }
    public AsyncRelayCommand Start { get; }
    public AsyncRelayCommand Stop { get; }
    public AsyncRelayCommand Restart { get; }
    public AsyncRelayCommand Enable { get; }
    public AsyncRelayCommand Disable { get; }

    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value ?? "")) ShowRows();
        }
    }

    /// <summary>Samo oni koji rade, nisu uspeli ili se pokreću sa sistemom (inače svi instalirani).</summary>
    public bool OnlyRelevant
    {
        get => _onlyRelevant;
        set
        {
            if (Set(ref _onlyRelevant, value)) ShowRows();
        }
    }

    public IReadOnlyList<ServiceRow> Rows { get => _rows; private set => Set(ref _rows, value); }

    public ServiceRow? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            var sameUnit = value?.Unit.Name == _selected?.Unit.Name;
            Set(ref _selected, value);
            Raise(nameof(HasSelection));
            Raise(nameof(IsProtected));
            RaiseCommands();
            if (!sameUnit)
            {
                Log = "";
                if (value is not null) Ready = LoadLogAsync(value.Unit.Name);
            }
        }
    }

    public bool HasSelection => Selected is not null;

    public bool IsProtected => Selected is { } row && Protected(row);

    public string Log { get => _log; private set => Set(ref _log, value); }

    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    public string Problem
    {
        get => _problem;
        private set
        {
            if (Set(ref _problem, value)) Raise(nameof(HasProblem));
        }
    }

    public bool HasProblem => Problem.Length > 0;

    public async Task RefreshAsync()
    {
        var (units, error) = await _units.ListAsync();
        Problem = error is null ? "" : $"Servisi nisu pročitani: {error}.";
        _all = units;
        var failed = units.Count(u => u.Active == "failed");
        Summary = error is not null ? "" : $"Radi: {units.Count(u => u.Active == "active")}, neuspelih: {failed}.";
        ShowRows();
        if (Selected is { } row) await LoadLogAsync(row.Unit.Name);
    }

    private void ShowRows()
    {
        var selected = Selected?.Unit.Name;
        Rows = _all
            .Where(u => !OnlyRelevant || u.Active != "inactive" || u.Enabled == "enabled")
            .Where(u => Filter.Trim().Length == 0 || u.Name.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase)
                        || u.Description.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))
            // neuspeli prvi, da se odmah vide
            .OrderBy(u => u.Active == "failed" ? 0 : 1)
            .Select(u => new ServiceRow(u)).ToList();
        Selected = Rows.FirstOrDefault(r => r.Unit.Name == selected);
    }

    private async Task LoadLogAsync(string unit)
    {
        var (text, error) = await _units.LogAsync(unit);
        if (Selected?.Unit.Name == unit) Log = error is null ? text : $"({error})";
    }

    private static bool Protected(ServiceRow row) => ProtectedUnits.Contains(row.Unit.Name);

    private AsyncRelayCommand Control(string verb, Func<ServiceRow, bool> allowed) => new(() =>
    {
        if (Selected is { } row) _run(_units.Control(verb, row.Unit.Name), () => Ready = RefreshAsync());
        return Task.CompletedTask;
    }, () => Selected is { } row && allowed(row));

    private void RaiseCommands()
    {
        foreach (var command in new[] { Start, Stop, Restart, Enable, Disable })
            command?.RaiseCanExecuteChanged();
    }
}
