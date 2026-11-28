namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljen Bluetooth za pregled na PC-u i za proveru: miš koji je uparen i tri uređaja koja se nađu traženjem.</summary>
public sealed class FakeBluetoothService : IBluetoothService
{
    public const string Mouse = "C0:00:00:00:00:01", Keyboard = "C0:00:00:00:00:02", Phone = "C0:00:00:00:00:03", Old = "C0:00:00:00:00:04";

    private readonly List<BluetoothDevice> _devices = [new(Mouse, "MX Anywhere", true, true)];

    public bool Available { get; set; } = true;

    public bool Powered { get; private set; } = true;

    /// <summary>Koliko traje traženje.</summary>
    public TimeSpan ScanTime { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Poslednji PIN koji je korisnik ukucao pri uparivanju.</summary>
    public string? LastPin { get; private set; }

    public Task<BluetoothState> GetAsync() => Task.FromResult(Available
        ? new BluetoothState(true, Powered, [.. _devices.OrderByDescending(d => d.Connected).ThenByDescending(d => d.Paired).ThenBy(d => d.Name)])
        : BluetoothState.Unavailable("ovaj računar nema Bluetooth ili ga sistem ne vidi"));

    public Task<BluetoothResult> SetPowerAsync(bool on)
    {
        Powered = on;
        if (!on)
            for (var i = 0; i < _devices.Count; i++) _devices[i] = _devices[i] with { Connected = false };
        return Done();
    }

    public async Task<BluetoothResult> ScanAsync(int seconds)
    {
        if (!Powered) return new BluetoothResult(false, "Bluetooth je isključen");

        await Task.Delay(ScanTime);
        foreach (var (address, name) in new[] { (Keyboard, "Tastatura K380"), (Phone, "Telefon"), (Old, "Stari miš") })
            if (_devices.All(d => d.Address != address)) _devices.Add(new BluetoothDevice(address, name, false, false));
        return new BluetoothResult(true);
    }

    public async Task<BluetoothResult> PairAsync(string address, IBluetoothPrompt prompt, CancellationToken cancel = default)
    {
        switch (address)
        {
            case Keyboard:
                prompt.ShowCode("482913");
                break;
            case Phone:
                if (!await prompt.ConfirmAsync("135790")) return new BluetoothResult(false, "uparivanje odbijeno ili pogrešan kod");
                break;
            case Old:
                LastPin = await prompt.AskPinAsync();
                if (LastPin is null) return new BluetoothResult(false, "uparivanje otkazano");
                if (LastPin != "0000") return new BluetoothResult(false, "uparivanje odbijeno ili pogrešan kod");
                break;
        }

        Change(address, d => d with { Paired = true, Connected = true });
        return new BluetoothResult(true);
    }

    public Task<BluetoothResult> ConnectAsync(string address)
    {
        if (!Powered) return Task.FromResult(new BluetoothResult(false, "Bluetooth je isključen"));

        Change(address, d => d with { Connected = true });
        return Done();
    }

    public Task<BluetoothResult> DisconnectAsync(string address)
    {
        Change(address, d => d with { Connected = false });
        return Done();
    }

    public Task<BluetoothResult> ForgetAsync(string address)
    {
        _devices.RemoveAll(d => d.Address == address);
        return Done();
    }

    private void Change(string address, Func<BluetoothDevice, BluetoothDevice> change)
    {
        var i = _devices.FindIndex(d => d.Address == address);
        if (i >= 0) _devices[i] = change(_devices[i]);
    }

    private static Task<BluetoothResult> Done() => Task.FromResult(new BluetoothResult(true));
}
