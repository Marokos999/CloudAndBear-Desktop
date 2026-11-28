using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Deo Podešavanja za datum i vreme.</summary>
public sealed class TimeViewModel : ViewModelBase
{
    private const int Shown = 6;

    private readonly ITimeService _time;
    private IReadOnlyList<string> _zones = [];
    private IReadOnlyList<string> _matches = [];
    private TimeStatus _status = TimeStatus.Unavailable("");
    private string _filter = "", _message = "";
    private string? _selected;
    private bool _loaded;

    public TimeViewModel(ITimeService time)
    {
        _time = time;
        Apply = new AsyncRelayCommand(ApplyAsync, () => Selected is not null && Selected != _status.Zone);
        Ready = LoadAsync();
    }

    /// <summary>Završeno učitavanje; služi testu.</summary>
    public Task Ready { get; private set; }

    public AsyncRelayCommand Apply { get; }

    public bool Available => _status.Available;

    public string Zone => _status.Zone;

    public string StateText => !_loaded ? "Čitam..."
        : !Available ? $"Nije dostupno: {_status.Problem}."
        // prvo prekidač: kernel javlja "usklađen" još neko vreme i posle isključivanja
        : !_status.Automatic ? "Sat se ne usklađuje sam."
        : _status.Synchronized ? "Sat je usklađen preko mreže."
        : "Čeka se mreža da uskladi sat.";

    /// <summary>Podešavanje vremena preko mreže (NTP).</summary>
    public bool Automatic
    {
        get => _status.Automatic;
        set
        {
            if (value != _status.Automatic && Available) Ready = ChangeAsync(() => _time.SetAutomaticAsync(value));
        }
    }

    /// <summary>Deo imena zone ("beograd" ne postoji, "belgr" ili "Europe/" nalazi).</summary>
    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value ?? "")) ShowMatches();
        }
    }

    public IReadOnlyList<string> Matches { get => _matches; private set => Set(ref _matches, value); }

    public bool HasMatches => Matches.Count > 0;

    public string? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value)) Apply.RaiseCanExecuteChanged();
        }
    }

    public string Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value)) Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => Message.Length > 0;

    private async Task LoadAsync()
    {
        _status = await _time.GetAsync();
        _zones = _status.Available ? await _time.ZonesAsync() : [];
        _loaded = true;
        RaiseStatus();
    }

    private void ShowMatches()
    {
        var text = Filter.Trim().Replace(' ', '_');
        Matches = text.Length < 2 ? [] : _zones.Where(z => z.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(Shown).ToList();
        Selected = Matches.Count == 1 ? Matches[0] : null;
        Raise(nameof(HasMatches));
    }

    private Task ApplyAsync() => Selected is { } zone
        ? ChangeAsync(async () =>
        {
            var error = await _time.SetZoneAsync(zone);
            if (error is null) Filter = "";
            return error;
        })
        : Task.CompletedTask;

    private async Task ChangeAsync(Func<Task<string?>> change)
    {
        Message = "";
        var error = await change();
        _status = await _time.GetAsync();
        Message = error ?? "";
        RaiseStatus();
    }

    private void RaiseStatus()
    {
        foreach (var name in new[] { nameof(Available), nameof(Zone), nameof(StateText), nameof(Automatic) }) Raise(name);
        Apply.RaiseCanExecuteChanged();
    }
}
