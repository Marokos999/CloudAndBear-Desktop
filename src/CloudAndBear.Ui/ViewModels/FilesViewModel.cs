using System.Globalization;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Kopirano ili isečeno u aplikaciji Fajlovi; zajedničko za sve njene prozore.</summary>
public sealed class FileClipboard
{
    public IReadOnlyList<string> Paths { get; private set; } = [];

    public bool Move { get; private set; }

    public event Action? Changed;

    public void Set(IReadOnlyList<string> paths, bool move)
    {
        Paths = paths;
        Move = move;
        Changed?.Invoke();
    }
}

/// <summary>Red u spisku fajlova.</summary>
public sealed record FileRow(FileEntry Entry)
{
    public string Name => Entry.Name;
    public bool IsDirectory => Entry.IsDirectory;
    public string IconData => Entry.IsDirectory ? Icons.Folder : Icons.File;
    public string SizeText => Entry.IsDirectory ? (Entry.IsLink ? "veza" : "") : Size(Entry.Size);
    public string ModifiedText => Entry.Modified == DateTime.MinValue ? "" : Entry.Modified.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string Size(long bytes) => bytes switch
    {
        >= 1_000_000_000 => (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB",
        >= 1_000_000 => (bytes / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
        >= 1_000 => (bytes / 1e3).ToString("0", CultureInfo.InvariantCulture) + " kB",
        _ => bytes + " B",
    };
}

/// <summary>Fajlovi: kretanje po folderima, nova fascikla, preimenovanje, kopiranje i premeštanje, korpa.</summary>
public sealed class FilesViewModel : ViewModelBase, IDisposable
{
    private readonly IFileService _files;
    private readonly FileClipboard _clipboard;
    private readonly Func<string, string?>? _openFile;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private IReadOnlyList<Place> _places = [];
    private IReadOnlyList<FileRow> _rows = [];
    private FileRow? _selected;
    private IReadOnlyList<FileEntry>? _entries;
    private string _path, _status = "", _problem = "", _name = "", _question = "";
    private bool _busy, _showHidden, _isNaming;
    private Func<Task>? _confirmed;
    private Func<string, Task<string?>>? _named;
    private CancellationTokenSource? _transfer;

    /// <param name="openFile">Otvara fajl odgovarajućom aplikacijom; vraća poruku kad ne može.</param>
    public FilesViewModel(IFileService files, FileClipboard clipboard, string? start = null, Func<string, string?>? openFile = null,
        ISettingsService? settings = null)
    {
        _settings = settings;
        _iconView = settings?.Current.FilesIconView ?? false;
        ToggleView = new RelayCommand(() => IconView = !IconView);
        _openFile = openFile;
        _files = files;
        _clipboard = clipboard;
        _path = start ?? files.Home;

        Up = new AsyncRelayCommand(() => GoAsync(Parent!, select: Path), () => Parent is not null);
        Open = new AsyncRelayCommand(OpenAsync, () => Selected is not null);
        NewFolder = new RelayCommand(() => AskName("Nova fascikla", "", n => _files.CreateFolderAsync(Path, n)));
        Rename = new RelayCommand(() =>
        {
            if (Selected is { } row) AskName("Novo ime", row.Name, n => _files.RenameAsync(row.Entry.FullPath, n));
        });
        AcceptName = new AsyncRelayCommand(AcceptNameAsync);
        Copy = new RelayCommand(() => Remember(move: false));
        Cut = new RelayCommand(() => Remember(move: true));
        Paste = new AsyncRelayCommand(PasteAsync, () => !Busy && !IsTrash && _clipboard.Paths.Count > 0);
        Trash = new AsyncRelayCommand(() => OnSelected(row => ActAsync(() => _files.TrashAsync(row.Entry.FullPath), $"U korpi: {row.Name}.")),
            () => !Busy && !IsTrash && Selected is not null);
        Delete = new RelayCommand(() =>
        {
            if (Selected is { } row && !Busy)
                Ask($"Trajno obrisati \"{row.Name}\"? Ne može se vratiti.", () => ActAsync(() => _files.DeleteAsync(row.Entry.FullPath), $"Obrisano: {row.Name}."));
        });
        Restore = new AsyncRelayCommand(() => OnSelected(row => ActAsync(() => _files.RestoreAsync(row.Entry.FullPath), $"Vraćeno: {row.Name}.")),
            () => !Busy && IsTrash && Selected is not null);
        EmptyTrash = new RelayCommand(() =>
            Ask("Isprazniti korpu? Fajlovi iz nje ne mogu da se vrate.", () => ActAsync(_files.EmptyTrashAsync, "Korpa je prazna.")));
        Confirm = new AsyncRelayCommand(async () =>
        {
            var action = _confirmed;
            Cancel!.Execute(null);
            if (action is not null) await action();
        });
        Cancel = new RelayCommand(() =>
        {
            _confirmed = null;
            _named = null;
            Question = "";
            IsNaming = false;
            _transfer?.Cancel();
        });

        _clipboard.Changed += OnClipboardChanged;
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        Ready = GoAsync(_path);
    }

    /// <summary>Završeno prvo učitavanje; služi testu.</summary>
    public Task Ready { get; }

    private readonly ISettingsService? _settings;
    private bool _iconView;

    /// <summary>Mreža ikona (kao u Dolphin-u) umesto spiska; pamti se u podešavanjima.</summary>
    public bool IconView
    {
        get => _iconView;
        set
        {
            if (!Set(ref _iconView, value)) return;

            Raise(nameof(ViewLabel));
            Raise(nameof(ViewIcon));
            _settings?.Update(s => s with { FilesIconView = value });
        }
    }

    /// <summary>Natpis dugmeta: prikaz na koji se prelazi.</summary>
    public string ViewLabel => _iconView ? "Spisak" : "Ikone";

    public string ViewIcon => _iconView ? Icons.Services : Icons.Apps;

    public RelayCommand ToggleView { get; }

    public AsyncRelayCommand Up { get; }
    public AsyncRelayCommand Open { get; }
    public RelayCommand NewFolder { get; }
    public RelayCommand Rename { get; }
    public AsyncRelayCommand AcceptName { get; }
    public RelayCommand Copy { get; }
    public RelayCommand Cut { get; }
    public AsyncRelayCommand Paste { get; }
    public AsyncRelayCommand Trash { get; }
    public RelayCommand Delete { get; }
    public AsyncRelayCommand Restore { get; }
    public RelayCommand EmptyTrash { get; }
    public AsyncRelayCommand Confirm { get; }
    public RelayCommand Cancel { get; }

    public IReadOnlyList<Place> Places { get => _places; private set => Set(ref _places, value); }

    /// <summary>Izbor mesta u bočnoj traci otvara ga.</summary>
    public Place? SelectedPlace
    {
        get => Places.FirstOrDefault(p => p.Path == Path);
        set
        {
            if (value is not null && value.Path != Path) _ = GoAsync(value.Path);
        }
    }

    public string Path { get => _path; private set => Set(ref _path, value); }

    private string? Parent => System.IO.Path.GetDirectoryName(Path);

    public bool IsTrash => string.Equals(Path, _files.Trash, StringComparison.Ordinal);

    public bool IsNotTrash => !IsTrash;

    public IReadOnlyList<FileRow> Rows
    {
        get => _rows;
        private set
        {
            if (Set(ref _rows, value)) Raise(nameof(IsEmptyFolder));
        }
    }

    /// <summary>Folder je pročitan i u njemu nema ničega (prazno stanje umesto praznog spiska).</summary>
    public bool IsEmptyFolder => _rows.Count == 0 && Problem.Length == 0;

    public string EmptyTitle => IsTrash ? "Korpa je prazna" : "Fascikla je prazna";

    public string EmptyText => IsTrash ? "Obrisani fajlovi se pojavljuju ovde." : "Nova fascikla se pravi dugmetom gore ili desnim klikom.";

    public FileRow? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Raise(nameof(HasSelection));
            RaiseCommands();
        }
    }

    public bool HasSelection => Selected is not null;

    /// <summary>Meni na desni klik: za izabrani red, ili za prazan prostor spiska.</summary>
    public IReadOnlyList<TaskMenuEntry> ContextMenu(bool onItem)
    {
        if (IsTrash)
            return onItem
                ? [new("Vrati", Restore), new("Obriši trajno", Delete), new("Isprazni korpu", EmptyTrash, StartsGroup: true)]
                : [new("Isprazni korpu", EmptyTrash)];

        return onItem
            ?
            [
                new("Otvori", Open), new("Iseci", Cut, StartsGroup: true), new("Kopiraj", Copy),
                new("Preimenuj", Rename, StartsGroup: true), new("U korpu", Trash), new("Obriši trajno", Delete),
            ]
            :
            [
                new("Nova fascikla", NewFolder), new("Nalepi", Paste),
                new(ShowHidden ? "Sakrij skrivene fajlove" : "Prikaži skrivene fajlove",
                    new RelayCommand(() => ShowHidden = !ShowHidden), StartsGroup: true),
            ];
    }

    public bool ShowHidden
    {
        get => _showHidden;
        set
        {
            if (Set(ref _showHidden, value)) ShowEntries();
        }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

    /// <summary>Zašto folder ne može da se prikaže.</summary>
    public string Problem
    {
        get => _problem;
        private set
        {
            if (!Set(ref _problem, value)) return;

            Raise(nameof(HasProblem));
            Raise(nameof(IsEmptyFolder));
        }
    }

    public bool HasProblem => Problem.Length > 0;

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value)) RaiseCommands();
        }
    }

    // ---- unos imena i potvrda ----

    public bool IsNaming { get => _isNaming; private set => Set(ref _isNaming, value); }

    public string NameTitle { get; private set; } = "";

    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    public string Question
    {
        get => _question;
        private set
        {
            if (Set(ref _question, value)) Raise(nameof(HasQuestion));
        }
    }

    public bool HasQuestion => Question.Length > 0;

    private void AskName(string title, string current, Func<string, Task<string?>> action)
    {
        Cancel.Execute(null);
        NameTitle = title;
        Raise(nameof(NameTitle));
        Name = current;
        _named = action;
        IsNaming = true;
    }

    private async Task AcceptNameAsync()
    {
        if (_named is not { } action) return;

        var name = Name.Trim();
        _named = null;
        IsNaming = false;
        await ActAsync(() => action(name), "", select: System.IO.Path.Combine(Path, name));
    }

    private void Ask(string question, Func<Task> action)
    {
        Cancel.Execute(null);
        _confirmed = action;
        Question = question;
    }

    // ---- kretanje ----

    public async Task GoAsync(string path, string? select = null)
    {
        Cancel.Execute(null);
        Path = path;
        Selected = null;
        Status = "";
        _entries = null;   // novi folder se uvek ponovo iscrtava, i kad je prazan
        await RefreshAsync();
        // prvi red (ili folder iz kog se došlo) je izabran, pa tastatura odmah radi
        Selected = Rows.FirstOrDefault(r => r.Entry.FullPath == select) ?? Rows.FirstOrDefault();
    }

    private async Task OpenAsync()
    {
        if (Selected is not { } row) return;

        if (row.IsDirectory) await GoAsync(row.Entry.FullPath);
        else Status = _openFile is null ? "Ovde se fajlovi ne otvaraju." : _openFile(row.Entry.FullPath) ?? "";
    }

    private Task _reading = Task.CompletedTask;

    /// <summary>Ponovo čita folder; dok čitanje traje, novi poziv čeka njegov kraj pa čita još jednom.</summary>
    public async Task RefreshAsync()
    {
        while (!_reading.IsCompleted) await _reading;
        await (_reading = ReadAsync());
    }

    // ---- praćenje izmena foldera (i onih koje napravi drugi program) ----

    /// <summary>Koliko se čeka posle prve izmene pre čitanja: kopiranje javlja mnogo izmena zaredom, a čita se jednom.</summary>
    private static readonly TimeSpan WatchDelay = TimeSpan.FromMilliseconds(150);

    private IDisposable? _watch;
    private string? _watched;
    private int _watchPending;
    private bool _disposed;

    /// <summary>
    /// Prati folder koji se prikazuje. Poziva se pre čitanja, da izmena tokom čitanja ne promakne. Kad praćenje ne uspe
    /// (folder još ne postoji), pokušava ponovo pri sledećem čitanju; do tada važi čitanje na 3 sekunde.
    /// </summary>
    private void WatchFolder(string path)
    {
        if (_watch is not null && _watched == path) return;

        _watch?.Dispose();
        _watched = path;
        _watch = _files.Watch(path, OnFolderChanged);
    }

    // stiže sa pozadinske niti, često više puta zaredom: prva izmena zakazuje jedno čitanje, ostale ga samo čekaju
    private void OnFolderChanged()
    {
        if (Interlocked.Exchange(ref _watchPending, 1) == 1) return;

        Dispatcher.UIThread.Post(async () =>
        {
            await Task.Delay(WatchDelay);
            Interlocked.Exchange(ref _watchPending, 0);
            if (!_disposed) await RefreshAsync();
        });
    }

    private async Task ReadAsync()
    {
        try
        {
            var places = _files.Places();
            if (!places.SequenceEqual(Places))
            {
                Places = places;
                Raise(nameof(SelectedPlace));
            }

            var path = Path;
            WatchFolder(path);
            var listing = await _files.ListAsync(path);
            if (path != Path) return;   // u međuvremenu se prešlo u drugi folder

            Problem = listing.Error ?? "";
            if (listing.Error is not null)
            {
                // folder je nestao: staro praćenje ne važi, a novo se pravi kad se folder ponovo pojavi
                _watch?.Dispose();
                _watch = null;
            }
            var changed = _entries is null || !listing.Entries.SequenceEqual(_entries);
            _entries = listing.Entries;
            if (changed) ShowEntries();
        }
        finally
        {
            Raise(nameof(SelectedPlace));
            Raise(nameof(IsTrash));
            Raise(nameof(IsNotTrash));
            RaiseCommands();
        }
    }

    private void ShowEntries()
    {
        var selected = Selected?.Entry.FullPath;
        Rows = (_entries ?? []).Where(e => ShowHidden || !e.IsHidden || IsTrash).Select(e => new FileRow(e)).ToList();
        Selected = Rows.FirstOrDefault(r => r.Entry.FullPath == selected);
    }

    // ---- radnje ----

    private void Remember(bool move)
    {
        if (Selected is not { } row || IsTrash) return;

        _clipboard.Set([row.Entry.FullPath], move);
        Status = $"{(move ? "Isečeno" : "Kopirano")}: {row.Name}. Otvori fasciklu i pritisni \"Nalepi\".";
    }

    private async Task PasteAsync()
    {
        var paths = _clipboard.Paths;
        var move = _clipboard.Move;
        _transfer = new CancellationTokenSource();
        Raise(nameof(IsTransferring));
        Status = move ? "Premeštam..." : "Kopiram...";
        try
        {
            await ActAsync(() => _files.TransferAsync(paths, Path, move, _transfer.Token), move ? "Premešteno." : "Kopirano.");
            if (move) _clipboard.Set([], move: false);
        }
        finally
        {
            _transfer.Dispose();
            _transfer = null;
            Raise(nameof(IsTransferring));
        }
    }

    public bool IsTransferring => _transfer is not null;

    private Task OnSelected(Func<FileRow, Task> action) => Selected is { } row ? action(row) : Task.CompletedTask;

    private async Task ActAsync(Func<Task<string?>> action, string done, string? select = null)
    {
        Busy = true;
        try
        {
            var error = await action();
            await RefreshAsync();
            Status = error ?? done;
            if (error is null && select is not null) Selected = Rows.FirstOrDefault(r => r.Entry.FullPath == select);
        }
        finally
        {
            Busy = false;
        }
    }

    private void OnClipboardChanged() => Paste.RaiseCanExecuteChanged();

    private void RaiseCommands()
    {
        foreach (var command in new[] { Up, Open, Paste, Trash, Restore })
            command.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _watch?.Dispose();
        _watch = null;
        _clipboard.Changed -= OnClipboardChanged;
    }
}
