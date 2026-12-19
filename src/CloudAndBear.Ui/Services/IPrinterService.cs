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
}
