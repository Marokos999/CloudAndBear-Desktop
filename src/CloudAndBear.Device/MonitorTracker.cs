namespace CloudAndBear.Device;

/// <summary>
/// Koji spoljni monitor treba prikazivati, po <c>/sys/class/drm</c>: prvi priključen na kartici koja nije glavna
/// (monitori na glavnoj kartici još nisu podržani). Monitor kod kog je nastala greška se ne pokušava ponovo dok se ne
/// isključi i ponovo priključi.
/// </summary>
public sealed class MonitorTracker(string sysfs, string primaryCard)
{
    /// <summary>Priključak, npr. kartica "card1" i priključak "HDMI-A-1".</summary>
    public sealed record Port(string Card, string Connector)
    {
        public string Device => "/dev/dri/" + Card;
        public override string ToString() => $"{Card}-{Connector}";
    }

    private readonly HashSet<Port> _failed = [];

    /// <summary>Monitor koji treba prikazivati (trenutni ostaje dok je priključen); null kad takvog nema.</summary>
    public Port? Choose(Port? current)
    {
        var connected = Connected();
        _failed.IntersectWith(connected);
        if (current is not null && connected.Contains(current)) return current;
        return connected.FirstOrDefault(port => !_failed.Contains(port));
    }

    public void Failed(Port port) => _failed.Add(port);

    private List<Port> Connected()
    {
        try
        {
            return Directory.GetDirectories(sysfs, "card*-*")
                .OrderBy(path => path, StringComparer.Ordinal)
                .Where(IsConnected)
                .Select(path => Path.GetFileName(path).Split('-', 2))
                .Where(parts => parts[0] != primaryCard)
                .Select(parts => new Port(parts[0], parts[1]))
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // čita se samo zapamćeno stanje: ne budi grafiku koja spava
    private static bool IsConnected(string folder)
    {
        try
        {
            return File.ReadAllText(Path.Combine(folder, "status")).Trim() == "connected";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
