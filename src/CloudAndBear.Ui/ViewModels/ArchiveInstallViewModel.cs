using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Instalacija programa iz arhive (<c>.tar.gz</c>, <c>.zip</c>...) ili AppImage fajla: šta se pokreće, pod kojim nazivom i da li je to komanda za
/// terminal. Raspakuje se u korisnikov folder, pa lozinka ne treba.
/// </summary>
public sealed class ArchiveInstallViewModel : ViewModelBase
{
    private readonly ArchiveInstaller _installer;
    private readonly InstallerHost _host;
    private ArchiveInfo? _info;
    private ArchiveProgram? _selected;
    private IReadOnlyList<InstalledProgramRow> _programs = [];
    private string _programName = "";
    private string _problem = "";
    private string _status = "";
    private bool _asTerminal;
    private bool _busy;

    public ArchiveInstallViewModel(ArchiveInstaller installer, InstallerHost host, string path)
    {
        _installer = installer;
        _host = host;
        File = path;
        Install = new AsyncRelayCommand(InstallAsync, () => CanInstall);
        Ready = InspectAsync();
    }

    /// <summary>Završeno poslednje učitavanje ili instalacija; služi testu.</summary>
    public Task Ready { get; private set; }

    public string File { get; }

    public string FileName => Path.GetFileName(File);

    public AsyncRelayCommand Install { get; }

    public ArchiveInfo? Info
    {
        get => _info;
        private set
        {
            _info = value;
            foreach (var name in new[] { nameof(Info), nameof(HasInfo), nameof(Choices), nameof(HasChoice), nameof(Facts), nameof(WindowTitle) })
                Raise(name);
        }
    }

    public bool HasInfo => Info is not null;

    public string WindowTitle => Info is { } info ? $"Instalacija: {info.Name}" : "Instaler";

    /// <summary>Naziv pod kojim se instalira (i po njemu folder).</summary>
    public string ProgramName
    {
        get => _programName;
        set
        {
            if (!Set(ref _programName, value ?? "")) return;
            Raise(nameof(Target));
            Raise(nameof(InstallLabel));
            Install.RaiseCanExecuteChanged();
        }
    }

    public IReadOnlyList<ArchiveProgram> Choices => Info?.Programs ?? [];

    /// <summary>U arhivi ima više stvari koje se mogu pokrenuti: korisnik bira.</summary>
    public bool HasChoice => Choices.Count > 1;

    public ArchiveProgram? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Raise(nameof(Warning));
            Raise(nameof(HasWarning));
            Install.RaiseCanExecuteChanged();
        }
    }

    public bool AsTerminal
    {
        get => _asTerminal;
        set => Set(ref _asTerminal, value);
    }

    public string Facts => Info is { } info ? $"{FileName}   Raspakovano {SoftwareViewModel.Size(info.Size)}" : "";

    public string Target => Info is null || ProgramName.Trim().Length == 0 ? "" : $"Instalira se u {_installer.FolderFor(ProgramName.Trim())}";

    public string Warning => Selected?.Machine is { } machine && machine != LinuxSoftwareService.Architecture
        ? $"Ovaj program je za {machine}, a računar je {LinuxSoftwareService.Architecture}: verovatno neće raditi."
        : "";

    public bool HasWarning => Warning.Length > 0;

    public string InstallLabel => Info is not null && Directory.Exists(_installer.FolderFor(ProgramName.Trim())) ? "Zameni" : "Instaliraj";

    private bool CanInstall => !Busy && Info is not null && Selected is not null && ProgramName.Trim().Length > 0;

    public string Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value)) Install.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Posle instalacije: otvaranje i kačenje na traku.</summary>
    public IReadOnlyList<InstalledProgramRow> Programs
    {
        get => _programs;
        private set
        {
            _programs = value;
            Raise(nameof(Programs));
        }
    }

    private async Task InspectAsync()
    {
        Busy = true;
        Status = ArchiveInstaller.IsAppImage(File) ? "Čitam AppImage…" : "Čitam arhivu…";
        var (info, problem) = await _installer.InspectAsync(File);
        Problem = problem ?? "";
        Status = "";
        Info = info;
        if (info is not null)
        {
            ProgramName = info.Name;
            Selected = info.Programs[0];
            AsTerminal = info.Terminal;
            Raise(nameof(InstallLabel));
            Raise(nameof(Target));
        }

        Busy = false;
    }

    private Task InstallAsync() => Ready = RunAsync();

    private async Task RunAsync()
    {
        if (Info is not { } info || Selected is not { } program) return;

        Busy = true;
        Status = "Raspakujem…";
        Programs = [];
        var name = ProgramName.Trim();
        var (id, problem) = await _installer.InstallAsync(info, name, program, AsTerminal);
        Busy = false;
        Raise(nameof(InstallLabel));
        if (id is null)
        {
            Status = problem ?? "Instalacija nije uspela.";
            return;
        }

        _host.Refresh();
        Status = AsTerminal
            ? $"Instalirano. U Terminalu radi komanda {ArchiveInstaller.CommandName(program, name)} (u novom prozoru)."
            : "Instalirano. Program je u Start meniju.";
        Programs =
        [
            new InstalledProgramRow(id, _host.ProgramTitle(id) ?? name, new RelayCommand(() => _host.OpenProgram(id)),
                new RelayCommand(() => _host.PinProgram(id))),
        ];
    }
}
