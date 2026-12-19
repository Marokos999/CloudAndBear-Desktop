using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku štampača.</summary>
public sealed class PrinterRowViewModel
{
    public PrinterRowViewModel(Printer printer, Func<Printer, Task> makeDefault, Func<Printer, Task> testPage)
    {
        Name = printer.Name.Replace('_', ' ');
        Status = printer.IsDefault ? $"{printer.Status}, podrazumevani" : printer.Status;
        IsDefault = printer.IsDefault;
        MakeDefault = new AsyncRelayCommand(() => makeDefault(printer));
        TestPage = new AsyncRelayCommand(() => testPage(printer));
    }

    public string Name { get; }

    public string Status { get; }

    public bool IsDefault { get; }

    public bool CanMakeDefault => !IsDefault;

    public AsyncRelayCommand MakeDefault { get; }

    public AsyncRelayCommand TestPage { get; }
}

/// <summary>
/// Odeljak Štampači (uzor: panel Printers u GNOME-u): štampači koje CUPS vidi, i oni koje sam nađe na mreži, izbor
/// podrazumevanog i probna strana. Dodavanje štampača sa posebnim drajverom ide kroz CUPS (http://localhost:631).
/// </summary>
public sealed partial class SettingsViewModel
{
    private IPrinterService _printerService = new FakePrinterService { Available = false };
    private IReadOnlyList<PrinterRowViewModel> _printers = [];
    private string _printersText = "";
    private string _printerMessage = "";

    public IReadOnlyList<PrinterRowViewModel> Printers
    {
        get => _printers;
        private set => Set(ref _printers, value);
    }

    /// <summary>Red ispod naslova: koliko ih je, ili zašto ih nema.</summary>
    public string PrintersText
    {
        get => _printersText;
        private set => Set(ref _printersText, value);
    }

    /// <summary>Ishod poslednje radnje (probna strana poslata, greška).</summary>
    public string PrinterMessage
    {
        get => _printerMessage;
        private set
        {
            if (Set(ref _printerMessage, value)) Raise(nameof(HasPrinterMessage));
        }
    }

    public bool HasPrinterMessage => _printerMessage.Length > 0;

    public ICommand RefreshPrintersCommand { get; private set; } = null!;

    private void InitPrinters(IPrinterService? service)
    {
        _printerService = service ?? _printerService;
        RefreshPrintersCommand = new AsyncRelayCommand(RefreshPrintersAsync);
        _ = RefreshPrintersAsync();
    }

    public async Task RefreshPrintersAsync()
    {
        var state = await _printerService.GetAsync();
        Printers = state.Printers.Select(p => new PrinterRowViewModel(p, MakeDefaultPrinterAsync, TestPrinterAsync)).ToList();
        PrintersText = !state.Available ? state.Problem
            : state.Printers.Count == 0 ? "Nema štampača. Mrežni štampač se pojavi sam kad je uključen i na istoj mreži."
            : $"Štampača: {state.Printers.Count}.";
    }

    private async Task MakeDefaultPrinterAsync(Printer printer)
    {
        PrinterMessage = await _printerService.SetDefaultAsync(printer.Name) ?? "";
        await RefreshPrintersAsync();
    }

    private async Task TestPrinterAsync(Printer printer) =>
        PrinterMessage = await _printerService.TestPageAsync(printer.Name) ?? $"Probna strana je poslata na {printer.Name.Replace('_', ' ')}.";
}
