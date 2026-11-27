namespace CloudAndBear.Ui.Services;

/// <summary>Kakva je veza računara (za ikonu mreže u traci).</summary>
public enum LinkKind
{
    /// <summary>Ne zna se (nema nmcli-ja, NetworkManager ne radi ili ne vodi nijedan adapter).</summary>
    Unknown,
    Offline,
    Connecting,
    Wired,
    Wifi,
}

/// <param name="Name">Ime veze ili Wi-Fi mreže.</param>
/// <param name="Signal">Jačina Wi-Fi signala 0..100; -1 kad nije poznata.</param>
/// <param name="Limited">Povezano, ali bez pristupa internetu.</param>
/// <param name="Problem">Zašto se stanje ne zna.</param>
public sealed record NetworkStatus(LinkKind Kind, string Name = "", int Signal = -1, bool Limited = false, string Problem = "")
{
    public static NetworkStatus Unknown(string problem) => new(LinkKind.Unknown, Problem: problem);

    /// <summary>Pita servis za adaptere, a kad je veza Wi-Fi i za spisak mreža (zbog jačine signala, bez novog skeniranja).</summary>
    public static async Task<NetworkStatus> ReadAsync(INetworkService network)
    {
        var (devices, error) = await network.DevicesAsync();
        if (error is not null) return Unknown(error);

        var status = From(devices);
        if (status.Kind != LinkKind.Wifi) return status;

        var (networks, scanError) = await network.ScanAsync(rescan: false);
        return scanError is null ? From(devices, networks) : status;
    }

    /// <summary>
    /// Zbir stanja iz spiska adaptera (stanja kako ih javlja nmcli: "connected", "connected (local only)",
    /// "connecting (...)", "disconnected", "unavailable"). Žična veza ima prednost nad Wi-Fi-jem.
    /// </summary>
    public static NetworkStatus From(IReadOnlyList<NetDevice> devices, IReadOnlyList<WifiNetwork>? networks = null)
    {
        // adapteri koje NetworkManager ne vodi ("unmanaged") su već izbačeni: kad nijedan ne ostane, stanje se ne zna
        if (devices.Count == 0) return Unknown("NetworkManager ne vodi nijedan adapter");

        var link = devices.Where(d => IsConnected(d.State)).OrderBy(d => d.Type == "ethernet" ? 0 : 1).FirstOrDefault();
        if (link is null)
            return devices.Any(d => d.State.StartsWith("connecting", StringComparison.Ordinal))
                ? new NetworkStatus(LinkKind.Connecting)
                : new NetworkStatus(LinkKind.Offline);

        var limited = link.State.Contains("local only") || link.State.Contains("site only");
        if (link.Type == "ethernet") return new NetworkStatus(LinkKind.Wired, link.Connection, Limited: limited);

        var active = networks?.FirstOrDefault(n => n.Active);
        return new NetworkStatus(LinkKind.Wifi, active?.Ssid ?? link.Connection, active?.Signal ?? -1, limited);
    }

    private static bool IsConnected(string state) => state == "connected" || state.StartsWith("connected (", StringComparison.Ordinal);
}
