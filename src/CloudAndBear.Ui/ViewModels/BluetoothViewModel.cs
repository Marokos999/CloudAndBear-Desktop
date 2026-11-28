using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku Bluetooth uređaja.</summary>
public sealed record BluetoothRow(BluetoothDevice Device)
{
    public string Name => Device.Name;
    public string Address => Device.Address;
    public string StateText => Device.Connected ? "povezan" : Device.Paired ? "uparen" : "pronađen";
}

/// <summary>Bluetooth: uključivanje, traženje, uparivanje (sa pitanjima za kod ili PIN), povezivanje i zaboravljanje.</summary>
public sealed class BluetoothViewModel : ViewModelBase, IBluetoothPrompt, IDisposable
{
    public const int ScanSeconds = 12;

    private readonly IBluetoothService _bluetooth;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private IReadOnlyList<BluetoothRow> _devices = [];
    private BluetoothRow? _selected;
    private BluetoothState _state = BluetoothState.Unavailable("");
    // pronađeni, a neupareni uređaji ostaju na spisku do sledećeg traženja (sistem ih zaboravi posle pola minuta)
    private readonly Dictionary<string, BluetoothDevice> _found = [];
    private bool _loaded, _busy, _reading, _restoring;
    private string _status = "", _prompt = "", _pin = "";
    private bool _isConfirm, _isPin;
    private TaskCompletionSource<bool>? _confirm;
    private TaskCompletionSource<string?>? _pinAnswer;
    private CancellationTokenSource? _pairing;

    public BluetoothViewModel(IBluetoothService bluetooth)
    {
        _bluetooth = bluetooth;

        TogglePower = new AsyncRelayCommand(() => ActAsync(() => _bluetooth.SetPowerAsync(!Powered),
            Powered ? "Isključujem..." : "Uključujem...", ""), () => !Busy && Available);
        Scan = new AsyncRelayCommand(ScanAsync, () => !Busy && Powered);
        Pair = new AsyncRelayCommand(PairAsync, () => !Busy && Powered && Selected is { Device.Paired: false });
        Connect = new AsyncRelayCommand(() => OnSelected(d => _bluetooth.ConnectAsync(d.Address), "Povezujem", "Povezan"),
            () => !Busy && Powered && Selected is { Device: { Paired: true, Connected: false } });
        Disconnect = new AsyncRelayCommand(() => OnSelected(d => _bluetooth.DisconnectAsync(d.Address), "Prekidam vezu sa", "Veza prekinuta"),
            () => !Busy && Selected is { Device.Connected: true });
        Forget = new AsyncRelayCommand(() => OnSelected(d =>
            {
                _found.Remove(d.Address);
                return _bluetooth.ForgetAsync(d.Address);
            }, "Zaboravljam", "Zaboravljen"),
            () => !Busy && Selected is { Device.Paired: true });
        AnswerYes = new RelayCommand(() => _confirm?.TrySetResult(true));
        AnswerNo = new RelayCommand(() => _confirm?.TrySetResult(false));
        SendPin = new RelayCommand(() => _pinAnswer?.TrySetResult(Pin.Trim().Length > 0 ? Pin.Trim() : null));
        CancelPairing = new RelayCommand(() => _pairing?.Cancel());

        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        Ready = RefreshAsync();
    }

    /// <summary>Promenjeno stanje (uključen, povezani uređaji): traka odmah osvežava ikonu.</summary>
    public event Action? Changed;

    /// <summary>Završeno prvo učitavanje; služi testu.</summary>
    public Task Ready { get; }

    public AsyncRelayCommand TogglePower { get; }
    public AsyncRelayCommand Scan { get; }
    public AsyncRelayCommand Pair { get; }
    public AsyncRelayCommand Connect { get; }
    public AsyncRelayCommand Disconnect { get; }
    public AsyncRelayCommand Forget { get; }
    public RelayCommand AnswerYes { get; }
    public RelayCommand AnswerNo { get; }
    public RelayCommand SendPin { get; }
    public RelayCommand CancelPairing { get; }

    public bool Available => _state.Available;
    public bool Powered => _state.Powered;
    public string Problem => _loaded && !Available ? $"Bluetooth nije dostupan: {_state.Problem}." : "";
    public bool HasProblem => Problem.Length > 0;
    public string PowerText => !Available ? "Bluetooth" : Powered ? "Bluetooth je uključen" : "Bluetooth je isključen";
    public string PowerAction => Powered ? "Isključi" : "Uključi";

    public IReadOnlyList<BluetoothRow> Devices { get => _devices; private set => Set(ref _devices, value); }

    /// <summary>Izabrani uređaj; prazna vrednost od liste dok se ona osvežava se ignoriše (izbor se vraća po adresi).</summary>
    public BluetoothRow? Selected
    {
        get => _selected;
        set
        {
            if (value is null && _restoring) return;
            if (!Set(ref _selected, value)) return;
            Raise(nameof(HasSelection));
            RaiseCommands();
        }
    }

    public bool HasSelection => Selected is not null;

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value)) RaiseCommands();
        }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

    // ---- pitanja pri uparivanju ----

    public string Prompt
    {
        get => _prompt;
        private set
        {
            if (Set(ref _prompt, value)) Raise(nameof(HasPrompt));
        }
    }

    public bool HasPrompt => Prompt.Length > 0;
    public bool IsConfirm { get => _isConfirm; private set => Set(ref _isConfirm, value); }
    public bool IsPin { get => _isPin; private set => Set(ref _isPin, value); }
    public string Pin { get => _pin; set => Set(ref _pin, value); }
    public bool IsPairing => _pairing is not null;

    public void ShowCode(string code) =>
        OnUi(() => Prompt = $"Na uređaju koji uparuješ ukucaj {code} i pritisni Enter.");

    public Task<bool> ConfirmAsync(string code)
    {
        var answer = new TaskCompletionSource<bool>();
        OnUi(() =>
        {
            _confirm = answer;
            Prompt = $"Da li uređaj prikazuje kod {code}?";
            IsConfirm = true;
        });
        return answer.Task;
    }

    public Task<string?> AskPinAsync()
    {
        var answer = new TaskCompletionSource<string?>();
        OnUi(() =>
        {
            _pinAnswer = answer;
            Pin = "";
            Prompt = "Ukucaj PIN uređaja (često 0000 ili 1234).";
            IsPin = true;
        });
        return answer.Task;
    }

    private static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    private void ClearPrompt()
    {
        _confirm?.TrySetResult(false);
        _pinAnswer?.TrySetResult(null);
        _confirm = null;
        _pinAnswer = null;
        IsConfirm = false;
        IsPin = false;
        Prompt = "";
    }

    // ---- radnje ----

    public async Task RefreshAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            BluetoothState state;
            try
            {
                state = await _bluetooth.GetAsync();
            }
            catch (Exception e)
            {
                state = BluetoothState.Unavailable(e.Message);
            }

            Show(state);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Show(BluetoothState state)
    {
        if (!state.Powered) _found.Clear();
        foreach (var device in state.Devices)
        {
            if (device.Paired) _found.Remove(device.Address);
            else _found[device.Address] = device;
        }

        var gone = _found.Values.Where(f => state.Devices.All(d => d.Address != f.Address)).OrderBy(d => d.Name).ToList();
        if (gone.Count > 0) state = state with { Devices = [.. state.Devices, .. gone] };

        var changed =!_loaded || state.Available != _state.Available || state.Powered != _state.Powered
                      || !state.Devices.SequenceEqual(_state.Devices);
        _loaded = true;
        _state = state;
        if (!changed) return;

        var selected = Selected?.Address;
        _restoring = true;
        Devices = state.Devices.Select(d => new BluetoothRow(d)).ToList();
        _restoring = false;
        Selected = Devices.FirstOrDefault(d => d.Address == selected);

        foreach (var name in new[] { nameof(Available), nameof(Powered), nameof(Problem), nameof(HasProblem), nameof(PowerText), nameof(PowerAction) })
            Raise(name);
        RaiseCommands();
        Changed?.Invoke();
    }

    private async Task ScanAsync()
    {
        Busy = true;
        Status = $"Tražim uređaje ({ScanSeconds} s). Uređaj koji uparuješ stavi u režim uparivanja.";
        _found.Clear();
        try
        {
            var result = await _bluetooth.ScanAsync(ScanSeconds);
            await RefreshAsync();
            Status = result.Ok ? $"Traženje je gotovo. Uređaja na spisku: {Devices.Count}." : $"Traženje nije uspelo: {result.Message}.";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task PairAsync()
    {
        if (Selected is not { } row) return;

        Busy = true;
        _pairing = new CancellationTokenSource();
        Raise(nameof(IsPairing));
        Status = $"Uparujem {row.Name}...";
        try
        {
            var result = await _bluetooth.PairAsync(row.Address, this, _pairing.Token);
            ClearPrompt();
            await RefreshAsync();
            Status = !result.Ok ? $"Uparivanje nije uspelo: {result.Message}."
                : result.Message.Length > 0 ? result.Message : $"{row.Name} je uparen i povezan.";
        }
        catch (Exception e)
        {
            Status = $"Uparivanje nije uspelo: {e.Message}";
        }
        finally
        {
            ClearPrompt();
            _pairing.Dispose();
            _pairing = null;
            Raise(nameof(IsPairing));
            Busy = false;
        }
    }

    private Task OnSelected(Func<BluetoothRow, Task<BluetoothResult>> action, string doing, string done) =>
        Selected is { } row ? ActAsync(() => action(row), $"{doing} {row.Name}...", $"{done}: {row.Name}.") : Task.CompletedTask;

    private async Task ActAsync(Func<Task<BluetoothResult>> action, string doing, string done)
    {
        Busy = true;
        Status = doing;
        try
        {
            var result = await action();
            await RefreshAsync();
            Status = result.Ok ? done : $"Nije uspelo: {result.Message}.";
        }
        catch (Exception e)
        {
            Status = $"Nije uspelo: {e.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private void RaiseCommands()
    {
        foreach (var command in new[] { TogglePower, Scan, Pair, Connect, Disconnect, Forget })
            command.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        _timer.Stop();
        _pairing?.Cancel();
        _confirm?.TrySetResult(false);
        _pinAnswer?.TrySetResult(null);
    }
}
