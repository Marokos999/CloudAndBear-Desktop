namespace CloudAndBear.Ui.Services;

/// <summary>
/// Izmišljena mreža za pregled na PC-u: jedan žični adapter bez kabla i jedan Wi-Fi sa nekoliko mreža.
/// "Kuca-5G" je sačuvana (povezuje se bez lozinke), a lozinka "pogresna" uvek daje grešku.
/// </summary>
public sealed class FakeNetworkService : INetworkService
{
    private string? _active = "Kuca-5G";
    private readonly HashSet<string> _home = [];   // veze označene kao kućne

    private readonly (string Ssid, int Signal, string Security)[] _air =
    [
        ("Kuca-5G", 82, "WPA2"),
        ("Komsija", 61, "WPA2"),
        ("Kafic Free WiFi", 44, ""),
        ("Lab-DevOps", 38, "WPA2"),
        ("Telekom_A1B2", 29, "WPA2"),
    ];

    /// <summary>Koliko traje svaka radnja (da se vidi stanje "povezujem se"); u testu nula.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(700);

    /// <summary>Wi-Fi radio je uključen.</summary>
    public bool WifiOn { get; private set; } = true;

    /// <summary>false glumi računar bez Wi-Fi adaptera.</summary>
    public bool HasWifi { get; set; } = true;

    public async Task<(IReadOnlyList<NetDevice> Devices, string? Error)> DevicesAsync()
    {
        await Task.Delay(Delay / 4);
        IReadOnlyList<NetDevice> devices =
        [
            new("eth0", "ethernet", "unavailable", ""),
            !WifiOn ? new("wlan0", "wifi", "unavailable", "")
            : _active is null
                ? new("wlan0", "wifi", "disconnected", "")
                : new("wlan0", "wifi", "connected", _active),
        ];
        return (HasWifi ? devices : devices.Take(1).ToList(), null);
    }

    public async Task<bool?> WifiEnabledAsync()
    {
        await Task.Delay(Delay / 4);
        return HasWifi ? WifiOn : null;
    }

    public async Task<CommandResult> SetWifiAsync(bool on)
    {
        await Task.Delay(Delay / 2);
        WifiOn = on;
        return new CommandResult(0, "", "");
    }

    public async Task<(IReadOnlyList<WifiNetwork> Networks, string? Error)> ScanAsync(bool rescan)
    {
        await Task.Delay(rescan ? Delay : Delay / 4);
        IReadOnlyList<WifiNetwork> networks = _air
            .Select(n => new WifiNetwork(n.Ssid, n.Signal, n.Security, n.Ssid == _active))
            .OrderByDescending(n => n.Active)
            .ThenByDescending(n => n.Signal)
            .ToList();
        return (networks, null);
    }

    public async Task<CommandResult> ConnectAsync(string ssid, string? password)
    {
        await Task.Delay(Delay);

        var net = _air.FirstOrDefault(n => n.Ssid == ssid);
        if (net.Ssid is null) return new CommandResult(10, "", $"Error: No network with SSID '{ssid}' found.");

        var needsPassword = net.Security.Length > 0 && ssid != "Kuca-5G";
        if ((needsPassword && string.IsNullOrEmpty(password)) || password == "pogresna")
            return new CommandResult(4, "", "Error: Connection activation failed: Secrets were required, but not provided.");

        _active = ssid;
        return new CommandResult(0, $"Device 'wlan0' successfully activated with '{ssid}'.", "");
    }

    public async Task<CommandResult> DisconnectAsync(string device)
    {
        await Task.Delay(Delay / 2);
        _active = null;
        return new CommandResult(0, $"Device '{device}' successfully disconnected.", "");
    }

    public Task<bool?> HomeAsync(string device) =>
        Task.FromResult<bool?>(device == "wlan0" && WifiOn && _active is { } name ? _home.Contains(name) : null);

    public async Task<CommandResult> SetHomeAsync(string device, bool home)
    {
        await Task.Delay(Delay / 2);
        if (device != "wlan0" || _active is null) return new CommandResult(1, "", "Error: Adapter nije povezan.");

        if (home) _home.Add(_active);
        else _home.Remove(_active);
        return new CommandResult(0, "", "");
    }

    public string Ipv4(string device) => device switch
    {
        "wlan0" when _active is not null => "192.168.1.5",
        _ => "—",
    };

    public string Explain(CommandResult r)
    {
        var all = r.Error + "\n" + r.Output;
        if (all.Contains("Secrets were required")) return "Lozinka nedostaje ili nije tačna.";
        if (all.Contains("No network with SSID")) return "Mreža nije u dometu.";
        return r.Error.Length > 0 ? r.Error : "nepoznata greška";
    }
}
