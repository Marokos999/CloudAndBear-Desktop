namespace CloudAndBear.Device;

/// <summary>
/// Po jedan red u dnevniku za svako dugme miša (i taster koji desktop ne prenosi) koje prvi put stigne od pokretanja:
/// tako se vidi šta neki miš zaista šalje (<c>journalctl -b | grep "Unos:"</c>). Slova i drugi poznati tasteri se ne
/// beleže.
/// </summary>
internal static class InputLog
{
    private static readonly HashSet<string> Written = [];

    public static void Once(string what)
    {
        lock (Written)
            if (!Written.Add(what))
                return;

        Console.WriteLine("Unos: " + what);
    }
}
