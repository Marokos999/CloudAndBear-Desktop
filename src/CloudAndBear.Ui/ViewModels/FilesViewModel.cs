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
            if (_selectedRows is [var row]) AskName("Novo ime", row.Name, n => _files.RenameAsync(row.Entry.FullPath, n));
        });
        AcceptName = new AsyncRelayCommand(AcceptNameAsync);
        Copy = new RelayCommand(() => Remember(move: false));
        Cut = new RelayCommand(() => Remember(move: true));
        Paste = new AsyncRelayCommand(PasteAsync, () => !Busy && !IsTrash && _clipboard.Paths.Count > 0);
        Trash = new AsyncRelayCommand(() => OnSelected(rows => ActAsync(() => EachAsync(rows, _files.TrashAsync),
                rows is [var row] ? $"U korpi: {row.Name}." : $"U korpi: {Items(rows.Count)}.")),
            () => !Busy && !IsTrash && HasSelection);
        Delete = new RelayCommand(() =>
        {
            if (Busy || _selectedRows.Count == 0) return;

            var rows = _selectedRows;
            if (rows is [var row])
                Ask($"Trajno obrisati \"{row.Name}\"? Ne može se vratiti.", () => ActAsync(() => _files.DeleteAsync(row.Entry.FullPath), $"Obrisano: {row.Name}."));
            else
                Ask($"Trajno obrisati izabrano ({Items(rows.Count)})? Ne može se vratiti.",
                    () => ActAsync(() => EachAsync(rows, _files.DeleteAsync), $"Obrisano: {Items(rows.Count)}."));
        });
        Restore = new AsyncRelayCommand(() => OnSelected(rows => ActAsync(() => EachAsync(rows, _files.RestoreAsync),
                rows is [var row] ? $"Vraćeno: {row.Name}." : $"Vraćeno: {Items(rows.Count)}.")),
            () => !Busy && IsTrash && HasSelection);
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

    public bool IsTrash => IsTrashPath(Path);

    /// <summary>Putanja je folder korpe.</summary>
    public bool IsTrashPath(string path) => string.Equals(path, _files.Trash, StringComparison.Ordinal);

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

            // red van dosadašnjeg izbora (ili nijedan) postaje ceo izbor; red iz izbora više redova ga ne menja
            if (value is null) _selectedRows = [];
            else if (!_selectedRows.Contains(value)) _selectedRows = [value];
            RaiseSelection();
        }
    }

    private IReadOnlyList<FileRow> _selectedRows = [];

    /// <summary>
    /// Svi izabrani redovi (Ctrl ili Shift uz klik, Ctrl+A). Radnje (kopiraj, iseci, u korpu, obriši, prevlačenje) važe
    /// za sve njih, a <see cref="Selected"/> je red na kom je tastatura (njega otvara Enter).
    /// </summary>
    public IReadOnlyList<FileRow> SelectedRows => _selectedRows;

    /// <summary>Pogled javlja šta je izabrano u spisku.</summary>
    public void SelectRows(IReadOnlyList<FileRow> rows)
    {
        if (rows.SequenceEqual(_selectedRows)) return;

        _selectedRows = rows;
        RaiseSelection();
    }

    /// <summary>Spisak je ponovo iscrtan, a izabrano je bilo više redova: pogled ih ponovo bira (<see cref="SelectedRows"/>).</summary>
    public event Action? SelectionRestored;

    private void RaiseSelection()
    {
        Raise(nameof(SelectedRows));
        Raise(nameof(HasSelection));
        Raise(nameof(HasOneSelected));
        RaiseCommands();
    }

    public bool HasSelection => _selectedRows.Count > 0;

    /// <summary>Izabran je tačno jedan red (preimenovanje radi samo tada).</summary>
    public bool HasOneSelected => _selectedRows.Count == 1;

    // "3 stavke" u porukama o više izabranih redova
    private static string Items(int count) => (count % 10, count % 100) switch
    {
        (1, not 11) => $"{count} stavka",
        ( >= 2 and <= 4, < 12 or > 14) => $"{count} stavke",
        _ => $"{count} stavki",
    };

    // radnja nad svakim izabranim redom, redom; staje na prvoj grešci i vraća je
    private static async Task<string?> EachAsync(IReadOnlyList<FileRow> rows, Func<string, Task<string?>> action)
    {
        foreach (var row in rows)
            if (await action(row.Entry.FullPath) is { } error)
                return error;

        return null;
    }

    /// <summary>Meni na desni klik: za izabrani red, ili za prazan prostor spiska.</summary>
    public IReadOnlyList<TaskMenuEntry> ContextMenu(bool onItem)
    {
        if (IsTrash)
            return onItem
                ? [new("Vrati", Restore), new("Obriši trajno", Delete), new("Isprazni korpu", EmptyTrash, StartsGroup: true)]
                : [new("Isprazni korpu", EmptyTrash)];

        // više izabranih redova: radnje koje važe za sve (otvaranje i preimenovanje su za jedan)
        if (onItem && _selectedRows.Count > 1)
            return [new("Iseci", Cut), new("Kopiraj", Copy), new("U korpu", Trash, StartsGroup: true), new("Obriši trajno", Delete)];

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
        var chosen = _selectedRows.Count > 1 ? _selectedRows.Select(r => r.Entry.FullPath).ToHashSet() : null;
        Rows = (_entries ?? []).Where(e => ShowHidden || !e.IsHidden || IsTrash).Select(e => new FileRow(e)).ToList();
        Selected = Rows.FirstOrDefault(r => r.Entry.FullPath == selected);
        if (chosen is null) return;

        // izabrano je bilo više redova: oni koji i dalje postoje ostaju izabrani i posle novog iscrtavanja
        var still = Rows.Where(r => chosen.Contains(r.Entry.FullPath)).ToList();
        if (still.Count < 2) return;

        SelectRows(still);
        SelectionRestored?.Invoke();
    }

    // ---- radnje ----

    private void Remember(bool move)
    {
        if (_selectedRows.Count == 0 || IsTrash) return;

        var rows = _selectedRows;
        _clipboard.Set([.. rows.Select(r => r.Entry.FullPath)], move);
        Status = $"{(move ? "Isečeno" : "Kopirano")}: {(rows is [var row] ? row.Name : Items(rows.Count))}. Otvori fasciklu i pritisni \"Nalepi\".";
    }

    private async Task PasteAsync()
    {
        var move = _clipboard.Move;
        await TransferAsync(_clipboard.Paths, move, move ? "Premešteno." : "Kopirano.");
        if (move) _clipboard.Set([], move: false);
    }

    // kopira ili premešta u folder koji se prikazuje (ili u zadati); dok traje, "Otkaži" ga prekida
    private async Task TransferAsync(IReadOnlyList<string> paths, bool move, string done, string? folder = null)
    {
        _transfer = new CancellationTokenSource();
        Raise(nameof(IsTransferring));
        Status = move ? "Premeštam..." : "Kopiram...";
        try
        {
            await ActAsync(() => _files.TransferAsync(paths, folder ?? Path, move, _transfer.Token), done);
        }
        finally
        {
            _transfer.Dispose();
            _transfer = null;
            Raise(nameof(IsTransferring));
        }
    }

    // ---- fajlovi koje drugi program prevuče na ovaj prozor ----

    /// <summary>Ime foldera za natpise: poslednji deo putanje (koren ostaje ceo).</summary>
    public string FolderName => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;

    /// <summary>Folder može da primi fajlove koje program prevlači (korpa i folder koji se ne čita ne primaju).</summary>
    public bool AcceptsDrop => !IsTrash && !Busy && !HasProblem;

    /// <summary>
    /// Fajlovi su spušteni na ovaj prozor (iz programa, ili prevučeni iz Fajlova): kopiraju se ili premeštaju u folder
    /// koji se prikazuje, ili u <paramref name="folder"/> kad su spušteni na red foldera u spisku. Fajl koji je već u
    /// tom folderu ostaje gde je, bez kopije "ime (2)".
    /// </summary>
    public async Task ReceiveAsync(IReadOnlyList<string> paths, bool move, string? folder = null)
    {
        if (!AcceptsDrop) return;

        var into = folder ?? Path;
        var incoming = paths.Where(p => !string.Equals(System.IO.Path.GetDirectoryName(p), into, StringComparison.Ordinal)).ToList();
        if (incoming.Count == 0)
        {
            // veza ka strani na mreži (prevučena iz pregledača) nije fajl: ovde se spuštaju samo fajlovi sa ovog računara
            Status = paths.Count == 0 ? "Ovde se spuštaju samo fajlovi sa ovog računara." : "To je već u ovoj fascikli.";
            return;
        }

        var first = System.IO.Path.GetFileName(incoming[0]);
        var what = incoming.Count == 1 ? first : Items(incoming.Count);
        var done = into == Path
            ? $"{(move ? "Premešteno" : "Primljeno")}: {what}."
            : $"{(move ? "Premešteno" : "Kopirano")} u {System.IO.Path.GetFileName(into)}: {what}.";
        await TransferAsync(incoming, move, done, into);
        if (into == Path && Rows.FirstOrDefault(r => r.Name == first) is { } row) Selected = row;
    }

    /// <summary>Redovi prevučeni na korpu u bočnoj traci idu u korpu (isto što i "U korpu" za izabrane).</summary>
    public Task TrashPathsAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || Busy) return Task.CompletedTask;

        return ActAsync(async () =>
        {
            foreach (var path in paths)
                if (await _files.TrashAsync(path) is { } error)
                    return error;

            return null;
        }, paths.Count == 1 ? $"U korpi: {System.IO.Path.GetFileName(paths[0])}." : $"U korpi: {Items(paths.Count)}.");
    }

    /// <summary>
    /// Može li se ovo prevući u <paramref name="folder"/>: ne u folder u kom već jeste, ne folder u samog sebe (ni u
    /// svoj podfolder).
    /// </summary>
    public static bool CanDropInto(IReadOnlyList<string> paths, string folder) =>
        paths.Count > 0 && paths.All(p =>
            !string.Equals(System.IO.Path.GetDirectoryName(p), folder, StringComparison.Ordinal)
            && !string.Equals(p, folder, StringComparison.Ordinal)
            && !folder.StartsWith(p + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal));

    public bool IsTransferring => _transfer is not null;

    private Task OnSelected(Func<IReadOnlyList<FileRow>, Task> action) => _selectedRows.Count > 0 ? action(_selectedRows) : Task.CompletedTask;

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
