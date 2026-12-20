using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u spisku štampača.</summary>
public sealed class PrinterRowViewModel
{
    public PrinterRowViewModel(Printer printer, Func<Printer, Task> makeDefault, Func<Printer, Task> testPage, Func<Printer, Task>? remove = null)
    {
        QueueName = printer.Name;
        Remove = new AsyncRelayCommand(() => remove?.Invoke(printer) ?? Task.CompletedTask);
        Name = printer.Name.Replace('_', ' ');
        Status = printer.IsDefault ? $"{printer.Status}, podrazumevani" : printer.Status;
        IsDefault = printer.IsDefault;
        MakeDefault = new AsyncRelayCommand(() => makeDefault(printer));
        TestPage = new AsyncRelayCommand(() => testPage(printer));
    }

    public string Name { get; }

    /// <summary>Ime reda u CUPS-u (sa donjim crtama).</summary>
    public string QueueName { get; }

    public AsyncRelayCommand Remove { get; }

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
        InitAddPrinter();
        _ = RefreshPrintersAsync();
    }

    public async Task RefreshPrintersAsync()
    {
        var state = await _printerService.GetAsync();
        Printers = state.Printers.Select(p => new PrinterRowViewModel(p, MakeDefaultPrinterAsync, TestPrinterAsync, RemovePrinterAsync)).ToList();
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
    // ---- dodavanje štampača (uzor: "Add Printer" u GNOME-u i KDE-u) i skeniranje ----

    private IReadOnlyList<FoundPrinter> _foundPrinters = [];
    private FoundPrinter? _selectedFound;
    private IReadOnlyList<PrinterDriver> _drivers = [PrinterDriver.Everywhere];
    private PrinterDriver? _selectedDriver = PrinterDriver.Everywhere;
    private string _newPrinterName = "", _driverQuery = "";
    private bool _isAddingPrinter, _printerBusy;

    /// <summary>Otvoren je deo za dodavanje (spisak nađenih uređaja, ime i drajver).</summary>
    public bool IsAddingPrinter
    {
        get => _isAddingPrinter;
        private set => Set(ref _isAddingPrinter, value);
    }

    public bool PrinterBusy
    {
        get => _printerBusy;
        private set => Set(ref _printerBusy, value);
    }

    public IReadOnlyList<FoundPrinter> FoundPrinters
    {
        get => _foundPrinters;
        private set => Set(ref _foundPrinters, value);
    }

    public FoundPrinter? SelectedFound
    {
        get => _selectedFound;
        set
        {
            if (!Set(ref _selectedFound, value) || value is null) return;

            // ime i pretraga drajvera po nazivu uređaja, bez "(mreža)" na kraju
            var model = value.Title.LastIndexOf(" (", StringComparison.Ordinal) is var cut and > 0 ? value.Title[..cut] : value.Title;
            NewPrinterName = LinuxPrinterService.QueueName(model);
            DriverQuery = model;
        }
    }

    public string NewPrinterName
    {
        get => _newPrinterName;
        set => Set(ref _newPrinterName, value);
    }

    /// <summary>Deo naziva modela po kom se traže drajveri; prazan ostavlja samo "bez drajvera".</summary>
    public string DriverQuery
    {
        get => _driverQuery;
        set
        {
            if (Set(ref _driverQuery, value)) _ = FindDriversAsync();
        }
    }

    public IReadOnlyList<PrinterDriver> Drivers
    {
        get => _drivers;
        private set => Set(ref _drivers, value);
    }

    public PrinterDriver? SelectedDriver
    {
        get => _selectedDriver;
        set => Set(ref _selectedDriver, value ?? _selectedDriver);   // spisak koji se menja ne briše izbor
    }

    public AsyncRelayCommand AddPrinterCommand { get; private set; } = null!;

    public AsyncRelayCommand ConfirmAddPrinterCommand { get; private set; } = null!;

    public ICommand CancelAddPrinterCommand { get; private set; } = null!;

    public AsyncRelayCommand ScanCommand { get; private set; } = null!;

    /// <summary>Fascikla u koju idu skenirane strane.</summary>
    public string ScanFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures", "Skenirano");

    private void InitAddPrinter()
    {
        AddPrinterCommand = new AsyncRelayCommand(StartAddPrinterAsync);
        ConfirmAddPrinterCommand = new AsyncRelayCommand(ConfirmAddPrinterAsync);
        CancelAddPrinterCommand = new RelayCommand(() => IsAddingPrinter = false);
        ScanCommand = new AsyncRelayCommand(ScanAsync);
    }

    public async Task StartAddPrinterAsync()
    {
        IsAddingPrinter = true;
        PrinterBusy = true;
        PrinterMessage = "Tražim štampače na mreži i USB-u...";
        var found = await _printerService.FindAsync();
        var known = Printers.Select(p => p.QueueName).ToHashSet();
        FoundPrinters = found.Where(f => !known.Contains(LinuxPrinterService.QueueName(f.Title))).ToList();
        _selectedFound = null;
        SelectedFound = FoundPrinters.FirstOrDefault();
        Raise(nameof(SelectedFound));
        PrinterMessage = FoundPrinters.Count == 0 ? "Nijedan nov štampač nije nađen. Proveri da je uključen i na istoj mreži ili priključen na USB." : "";
        PrinterBusy = false;
    }

    private async Task FindDriversAsync()
    {
        var query = _driverQuery;
        var drivers = await _printerService.DriversAsync(query);
        if (query != _driverQuery) return;   // u međuvremenu je upit promenjen

        var chosen = _selectedDriver?.Id;
        Drivers = drivers;
        _selectedDriver = drivers.FirstOrDefault(d => d.Id == chosen) ?? drivers.FirstOrDefault();
        Raise(nameof(SelectedDriver));
    }

    public async Task ConfirmAddPrinterAsync()
    {
        if (SelectedFound is not { } device || PrinterBusy) return;

        var name = LinuxPrinterService.QueueName(NewPrinterName);
        PrinterBusy = true;
        PrinterMessage = "Dodajem štampač...";
        var problem = await _printerService.AddAsync(name, device.Uri, (SelectedDriver ?? PrinterDriver.Everywhere).Id);
        PrinterBusy = false;
        if (problem is null) IsAddingPrinter = false;
        await RefreshPrintersAsync();
        PrinterMessage = problem ?? $"Štampač {name.Replace('_', ' ')} je dodat.";
    }

    private async Task RemovePrinterAsync(Printer printer)
    {
        var problem = await _printerService.RemoveAsync(printer.Name);
        await RefreshPrintersAsync();
        PrinterMessage = problem ?? $"Štampač {printer.Name.Replace('_', ' ')} je uklonjen.";
    }

    public async Task ScanAsync()
    {
        if (PrinterBusy) return;

        var path = Path.Combine(ScanFolder, $"Sken {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
        PrinterBusy = true;
        PrinterMessage = "Skeniram...";
        var problem = await _printerService.ScanAsync(path);
        PrinterBusy = false;
        PrinterMessage = problem ?? $"Skenirano: Pictures/Skenirano/{Path.GetFileName(path)}";
    }
}
