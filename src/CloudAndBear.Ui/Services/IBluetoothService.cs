namespace CloudAndBear.Ui.Services;

public sealed record BluetoothDevice(string Address, string Name, bool Paired, bool Connected);

/// <param name="Available">Računar ima Bluetooth i servis radi.</param>
public sealed record BluetoothState(bool Available, bool Powered, IReadOnlyList<BluetoothDevice> Devices, string Problem = "")
{
    public static BluetoothState Unavailable(string problem) => new(false, false, [], problem);
}

public sealed record BluetoothResult(bool Ok, string Message = "");

/// <summary>Pitanja koja uparivanje postavlja korisniku (zovu se sa bilo koje niti).</summary>
public interface IBluetoothPrompt
{
    /// <summary>Kod koji treba ukucati na uređaju koji se uparuje (tastatura), pa Enter.</summary>
    void ShowCode(string code);

    /// <summary>Da li uređaj prikazuje isti kod (telefon).</summary>
    Task<bool> ConfirmAsync(string code);

    /// <summary>PIN koji uređaj traži (stariji uređaji, često 0000); null odustaje.</summary>
    Task<string?> AskPinAsync();
}

/// <summary>Bluetooth: uključivanje, traženje uređaja, uparivanje, povezivanje i zaboravljanje.</summary>
public interface IBluetoothService
{
    Task<BluetoothState> GetAsync();

    Task<BluetoothResult> SetPowerAsync(bool on);

    /// <summary>Traži uređaje u okolini; vraća se kad traženje prođe. Pronađeni se vide kroz <see cref="GetAsync"/>.</summary>
    Task<BluetoothResult> ScanAsync(int seconds);

    /// <summary>Uparuje, pamti kao pouzdan (sam se povezuje) i povezuje.</summary>
    Task<BluetoothResult> PairAsync(string address, IBluetoothPrompt prompt, CancellationToken cancel = default);

    Task<BluetoothResult> ConnectAsync(string address);

    Task<BluetoothResult> DisconnectAsync(string address);

    Task<BluetoothResult> ForgetAsync(string address);
}
