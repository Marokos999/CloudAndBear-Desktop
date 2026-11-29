using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Preuzet instalacioni fajl u spisku.</summary>
public sealed record InstallerFileRow(string Path, string Details)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public ICommand? Choose { get; init; }
}

/// <summary>Program koji je instalirani paket doneo.</summary>
public sealed record InstalledProgramRow(string Id, string Title, ICommand Open, ICommand Pin);

/// <summary>Program instaliran iz arhive ili AppImage fajla, u spisku za uklanjanje.</summary>
public sealed record ArchiveRow(InstalledArchive Program, ICommand Remove)
{
    public string Name => Program.Name;
    public string Folder => Program.Folder;
}

/// <summary>Šta instaler traži od desktopa.</summary>
/// <param name="Run">Pokreće naredbu u terminalu (tu se unosi lozinka) i zove povratnu radnju kad se završi.</param>
/// <param name="ProgramTitle">Naziv programa iz pokretača po imenu <c>.desktop</c> fajla; null ako se tamo ne vidi.</param>
public sealed record InstallerHost(
    Action<PackageCommand, Action> Run, Func<string, string?> ProgramTitle, Action<string> OpenProgram, Action<string> PinProgram,
    Action OpenSoftware, Action Refresh);

/// <summary>
/// Instaler programa koji nisu deo desktopa. <c>.deb</c> fajl: vidi se šta donosi i šta menja i instalira uz lozinku
/// administratora. Arhiva (<c>.tar.gz</c>...): raspakuje se u korisnikov folder (<see cref="ArchiveInstallViewModel"/>),
/// i odavde se uklanja. Posle instalacije program se otvara ili kači na traku.
/// </summary>
public sealed class InstallerViewModel : ViewModelBase, IWindowTitle
{
    private readonly ISoftwareService _software;
    private readonly InstallerHost _host;
    private readonly IReadOnlyList<string> _folders;
    private readonly ArchiveInstaller _archives;
    private ArchiveInstallViewModel? _archive;
    private IReadOnlyList<ArchiveRow> _installedArchives = [];
    private InstalledArchive? _removing;
    private IReadOnlyList<InstallerFileRow> _files = [];
    private IReadOnlyList<InstalledProgramRow> _programs = [];
    private PackageFile? _file;
    private string? _path;
    private string _problem = "";
    private string _status = "";
    private bool _busy;

    /// <param name="folders">Gde se traže preuzeti fajlovi.</param>
    /// <param name="path">Fajl koji je korisnik otvorio; bez njega se bira sa spiska.</param>
    public InstallerViewModel(ISoftwareService software, ArchiveInstaller archives, InstallerHost host, IReadOnlyList<string> folders,
        string? path = null)
    {
        _software = software;
        _archives = archives;
        _host = host;
        _folders = folders;
        ConfirmRemove = new RelayCommand(RemoveArchive);
        CancelRemove = new RelayCommand(() => Removing = null);
        Install = new AsyncRelayCommand(InstallAsync, () => CanInstall);
        Back = new RelayCommand(() => _ = ShowAsync(null));
        Refresh = new RelayCommand(ReadFiles);
        OpenSoftware = new RelayCommand(host.OpenSoftware);
        Ready = ShowAsync(path);
    }

    /// <summary>Završeno poslednje učitavanje; služi testu.</summary>
    public Task Ready { get; private set; }

    public AsyncRelayCommand Install { get; }
    public ICommand Back { get; }
    public ICommand Refresh { get; }
    public ICommand OpenSoftware { get; }
    public ICommand ConfirmRemove { get; }
    public ICommand CancelRemove { get; }

    /// <summary>Izabran fajl; null dok se bira.</summary>
    public string? Path
    {
        get => _path;
        private set
        {
            if (!Set(ref _path, value)) return;
            Raise(nameof(IsChoosing));
            Raise(nameof(IsShowing));
        }
    }

    public bool IsChoosing => Path is null;

    /// <summary>Prikazan je <c>.deb</c> fajl.</summary>
    public bool IsShowing => Path is not null && Archive is null;

    /// <summary>Prikazana je arhiva; null dok nije izabrana.</summary>
    public ArchiveInstallViewModel? Archive
    {
        get => _archive;
        private set
        {
            if (_archive is not null) _archive.PropertyChanged -= OnArchiveChanged;
            _archive = value;
            if (_archive is not null) _archive.PropertyChanged += OnArchiveChanged;
            foreach (var name in new[] { nameof(Archive), nameof(IsArchive), nameof(IsShowing), nameof(WindowTitle) })
                Raise(name);
        }
    }

    public bool IsArchive => Archive is not null;

    public string WindowTitle => Archive?.WindowTitle ?? (File is { } file ? $"Instalacija: {file.Name}" : "Instaler");

    private void OnArchiveChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ArchiveInstallViewModel.WindowTitle)) Raise(nameof(WindowTitle));
    }

    // ---- instalirano iz arhiva ----

    public IReadOnlyList<ArchiveRow> InstalledArchives
    {
        get => _installedArchives;
        private set
        {
            _installedArchives = value;
            Raise(nameof(InstalledArchives));
            Raise(nameof(HasInstalledArchives));
        }
    }

    public bool HasInstalledArchives => InstalledArchives.Count > 0;

    /// <summary>Program čije uklanjanje čeka potvrdu.</summary>
    public InstalledArchive? Removing
    {
        get => _removing;
        private set
        {
            if (!Set(ref _removing, value)) return;
            Raise(nameof(IsRemoving));
            Raise(nameof(RemoveQuestion));
        }
    }

    public bool IsRemoving => Removing is not null;

    public string RemoveQuestion => Removing is { } program ? $"Ukloniti {program.Name} i folder {program.Folder}?" : "";

    // ---- spisak preuzetih ----

    public IReadOnlyList<InstallerFileRow> Files
    {
        get => _files;
        private set
        {
            _files = value;
            Raise(nameof(Files));
            Raise(nameof(HasFiles));
        }
    }

    public bool HasFiles => Files.Count > 0;

    // ---- izabrani fajl ----

    public PackageFile? File
    {
        get => _file;
        private set
        {
            _file = value;
            foreach (var name in new[] { nameof(File), nameof(HasFile), nameof(Name), nameof(Summary), nameof(Description), nameof(Facts),
                         nameof(InstalledText), nameof(IsInstalled), nameof(Plan), nameof(WhyNot), nameof(HasWhyNot), nameof(CanOffer),
                         nameof(InstallLabel), nameof(WindowTitle) })
                Raise(name);
            Install.RaiseCanExecuteChanged();
        }
    }

    public bool HasFile => File is not null;

    public string Name => File is { } file ? $"{file.Name} {file.Version}" : "";

    /// <summary>Prvi red opisa.</summary>
    public string Summary => File?.Description.Split('\n')[0] ?? "";

    public string Description => File is { } file && file.Description.IndexOf('\n') is > 0 and var end ? file.Description[(end + 1)..].Trim() : "";

    /// <summary>Veličina i ko je paket napravio.</summary>
    public string Facts => File is not { } file ? "" : string.Join("   ", new[]
    {
        file.InstalledKb > 0 ? $"Na disku {SoftwareViewModel.Size(file.InstalledKb * 1024)}" : "",
        file.Maintainer.Length > 0 ? $"Napravio: {file.Maintainer}" : "",
    }.Where(t => t.Length > 0));

    /// <summary>Instalirana je baš ova verzija.</summary>
    public bool IsInstalled => File is { } file && file.InstalledVersion == file.Version;

    public string InstalledText => File switch
    {
        null or { InstalledVersion: "" } => "",
        _ when IsInstalled => "Instalirano.",
        var file => $"Instalirana je verzija {file.InstalledVersion}.",
    };

    public string InstallLabel => File is { InstalledVersion.Length: > 0 } && !IsInstalled ? "Ažuriraj" : "Instaliraj";

    /// <summary>Instalacija ima šta da uradi (ili da kaže zašto ne može).</summary>
    public bool CanOffer => File is not null && !IsInstalled;

    public string Plan
    {
        get
        {
            if (!CanOffer || File!.Plan.Error is not null) return "";

            var parts = new List<string>();
            if (File.Plan.Install.Count > 0) parts.Add($"Instalira se ({File.Plan.Install.Count}): {string.Join(", ", File.Plan.Install)}");
            if (File.Plan.Remove.Count > 0) parts.Add($"Uklanja se ({File.Plan.Remove.Count}): {string.Join(", ", File.Plan.Remove)}");
            return string.Join("\n", parts);
        }
    }

    public string WhyNot => CanOffer && File!.Plan.Error is { } error ? $"Ne može da se instalira: {error}." : "";

    public bool HasWhyNot => WhyNot.Length > 0;

    private bool CanInstall => !Busy && CanOffer && File!.Plan.Error is null;

    /// <summary>Zašto fajl ne može da se pročita.</summary>
    public string Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>Šta se dešava (instalacija u toku, ishod).</summary>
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

    /// <summary>Programi iz instaliranog paketa: otvaranje i kačenje.</summary>
    public IReadOnlyList<InstalledProgramRow> Programs
    {
        get => _programs;
        private set
        {
            _programs = value;
            Raise(nameof(Programs));
        }
    }

    private async Task ShowAsync(string? path)
    {
        Path = path;
        File = null;
        Archive = null;
        Removing = null;
        Problem = Status = "";
        Programs = [];
        if (path is null)
        {
            ReadFiles();
            return;
        }

        if (ArchiveInstaller.CanInstall(path))
        {
            Archive = new ArchiveInstallViewModel(_archives, _host, path);
            await Archive.Ready;
            return;
        }

        await InspectAsync(path);
    }

    private void RemoveArchive()
    {
        if (Removing is not { } program) return;

        Removing = null;
        Status = _archives.Remove(program) ?? $"{program.Name} je uklonjen.";
        _host.Refresh();
        ReadFiles();
    }

    private async Task InspectAsync(string path)
    {
        Busy = true;
        try
        {
            var (file, problem) = await _software.InspectFileAsync(path);
            if (Path != path) return;   // u međuvremenu je izabran drugi

            Problem = problem ?? "";
            File = file;
            if (file is { InstalledVersion.Length: > 0 }) await ReadProgramsAsync(file.Name);
        }
        catch (Exception e)
        {
            Problem = $"Fajl nije pročitan: {e.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ReadProgramsAsync(string package)
    {
        var ids = await _software.ProgramsOfAsync(package);
        Programs = ids.Select(id => (Id: id, Title: _host.ProgramTitle(id))).Where(p => p.Title is not null)
            .Select(p => new InstalledProgramRow(p.Id, p.Title!, new RelayCommand(() => _host.OpenProgram(p.Id)),
                new RelayCommand(() => _host.PinProgram(p.Id))))
            .ToList();
    }

    private Task InstallAsync()
    {
        if (File is not { } file) return Task.CompletedTask;

        Status = "Instalacija je otvorena u prozoru terminala: tamo upiši lozinku.";
        _host.Run(_software.InstallFile(file.Path), () => Ready = AfterAsync(file));
        return Task.CompletedTask;
    }

    private async Task AfterAsync(PackageFile installed)
    {
        await InspectAsync(installed.Path);
        Status = IsInstalled ? "Gotovo." : "Nije instalirano; razlog piše u prozoru terminala.";
    }

    // najnoviji prvo; folder koji ne postoji ili ne može da se čita se preskače
    private void ReadFiles()
    {
        InstalledArchives = _archives.Installed().Select(p => new ArchiveRow(p, new RelayCommand(() => Removing = p))).ToList();
        Files = _folders.SelectMany(folder =>
        {
            try
            {
                return Directory.Exists(folder)
                    ? new DirectoryInfo(folder).EnumerateFiles()
                        .Where(f => f.Extension.Equals(".deb", StringComparison.OrdinalIgnoreCase) || ArchiveInstaller.CanInstall(f.Name))
                        .ToList()
                    : [];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        })
        .OrderByDescending(f => f.LastWriteTime)
        .Select(f => new InstallerFileRow(f.FullName,
            $"{SoftwareViewModel.Size(f.Length)}, {f.LastWriteTime.Day}.{f.LastWriteTime.Month}.{f.LastWriteTime.Year}.")
        {
            Choose = new RelayCommand(() => Ready = ShowAsync(f.FullName)),
        })
        .ToList();
    }
}
