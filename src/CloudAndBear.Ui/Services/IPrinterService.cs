namespace CloudAndBear.Ui.Services;

/// <summary>Štampač koji CUPS vidi: podešen na računaru ili nađen na mreži.</summary>
/// <param name="Status">Stanje rečima ("spreman", "štampa", "zaustavljen", "na mreži").</param>
public sealed record Printer(string Name, bool IsDefault, string Status);

public sealed record PrinterState(bool Available, IReadOnlyList<Printer> Printers, string Problem = "")
{
    public static PrinterState Unavailable(string problem) => new(false, [], problem);
}

/// <summary>Štampači preko CUPS-a: spisak, podrazumevani i probna strana. Greška je tekst, null znači da je uspelo.</summary>
public interface IPrinterService
{
    Task<PrinterState> GetAsync();

    Task<string?> SetDefaultAsync(string name);

    Task<string?> TestPageAsync(string name);

    /// <summary>Uređaji koje CUPS vidi, a još nisu dodati (mreža i USB).</summary>
    Task<IReadOnlyList<FoundPrinter>> FindAsync();

    /// <summary>Drajveri čiji naziv sadrži upit; prvi je uvek "bez drajvera" (IPP Everywhere).</summary>
    Task<IReadOnlyList<PrinterDriver>> DriversAsync(string query);

    Task<string?> AddAsync(string name, string uri, string driver);

    Task<string?> RemoveAsync(string name);

    /// <summary>Skenira jednu stranu sa podrazumevanog skenera u PNG fajl.</summary>
    Task<string?> ScanAsync(string path);
}

/// <summary>Uređaj koji se može dodati kao štampač.</summary>
public sealed record FoundPrinter(string Title, string Uri);

/// <summary>Drajver (PPD) kako ga zove CUPS, i naziv za prikaz.</summary>
public sealed record PrinterDriver(string Id, string Title)
{
    public const string EverywhereId = "everywhere";

    public static PrinterDriver Everywhere { get; } = new(EverywhereId, "Bez drajvera (IPP Everywhere)");
}

/// <summary>Za pregled na PC-u i provere.</summary>
public sealed class FakePrinterService : IPrinterService
{
    public bool Available { get; set; } = true;

    public List<Printer> Printers { get; } =
    [
        new("HP_LaserJet_M110w", true, "spreman"),
        new("Canon_TS3300_series", false, "na mreži"),
    ];

    public List<string> TestPages { get; } = [];

    public string? Problem { get; set; }

    public Task<PrinterState> GetAsync() =>
        Task.FromResult(Available ? new PrinterState(true, Printers.ToList()) : PrinterState.Unavailable("Štampa nije instalirana (CUPS)."));

    public Task<string?> SetDefaultAsync(string name)
    {
        if (Problem is null)
            for (var i = 0; i < Printers.Count; i++) Printers[i] = Printers[i] with { IsDefault = Printers[i].Name == name };
        return Task.FromResult(Problem);
    }

    public Task<string?> TestPageAsync(string name)
    {
        if (Problem is null) TestPages.Add(name);
        return Task.FromResult(Problem);
    }

    public List<FoundPrinter> Found { get; } = [new("Brother HL-L2350DW (mreža)", "dnssd://Brother%20HL-L2350DW._ipp._tcp.local/")];

    public List<(string Name, string Uri, string Driver)> Added { get; } = [];

    public List<string> Scans { get; } = [];

    public Task<IReadOnlyList<FoundPrinter>> FindAsync() => Task.FromResult<IReadOnlyList<FoundPrinter>>(Available ? Found.ToList() : []);

    public Task<IReadOnlyList<PrinterDriver>> DriversAsync(string query) => Task.FromResult<IReadOnlyList<PrinterDriver>>(
        query.Trim().Length == 0 ? [PrinterDriver.Everywhere] : [PrinterDriver.Everywhere, new("drv:///brlaser.drv/brl2350.ppd", "Brother HL-L2350DW, using brlaser")]);

    public Task<string?> AddAsync(string name, string uri, string driver)
    {
        if (Problem is null)
        {
            Added.Add((name, uri, driver));
            Printers.Add(new Printer(name, false, "spreman"));
        }

        return Task.FromResult(Problem);
    }

    public Task<string?> RemoveAsync(string name)
    {
        if (Problem is null) Printers.RemoveAll(p => p.Name == name);
        return Task.FromResult(Problem);
    }

    public Task<string?> ScanAsync(string path)
    {
        if (Problem is null) Scans.Add(path);
        return Task.FromResult(Problem);
    }
}
