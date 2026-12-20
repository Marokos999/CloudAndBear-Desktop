using CloudAndBear.Ui.Editing;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Pitanje koje uređivač trenutno postavlja na dnu prozora.</summary>
public enum EditorPrompt { None, OpenPath, SavePath, Overwrite, Unsaved }

/// <summary>Uređivač teksta: jedan dokument po prozoru.</summary>
public sealed class TextEditorViewModel : ViewModelBase, IWindowTitle, ICloseGuard, IClosableContent
{
    private readonly string _home;
    private readonly Action _newWindow;
    private readonly Func<string, string?> _openFile;
    private TextDocument _document = new("");
    private string? _path;
    private string? _overwritePath;
    private string _message = "", _problem = "", _pathInput = "", _findText = "", _replaceText = "", _question = "";
    private EditorPrompt _prompt;
    private bool _isLoading, _saving, _closing, _discarded, _isFindVisible;

    /// <param name="newWindow">Otvara nov prazan uređivač.</param>
    /// <param name="openFile">Otvara fajl u drugom prozoru; vraća poruku kad ne može.</param>
    public TextEditorViewModel(string home, Action newWindow, Func<string, string?> openFile, string? path = null, ISettingsService? settings = null)
    {
        _settings = settings;
        _wrap = settings?.Current.EditorWrap ?? false;
        ToggleWrap = new RelayCommand(() => Wrap = !Wrap);
        _home = home;
        _newWindow = newWindow;
        _openFile = openFile;

        New = new RelayCommand(() => _newWindow());
        Open = new RelayCommand(() => AskPath(EditorPrompt.OpenPath, "Otvori fajl:", Folder + System.IO.Path.DirectorySeparatorChar));
        Save = new AsyncRelayCommand(SaveAsync, () => CanEdit);
        SaveAs = new RelayCommand(AskSavePath);
        Accept = new AsyncRelayCommand(AcceptAsync);
        Discard = new RelayCommand(() =>
        {
            _discarded = true;
            Close();
            CloseRequested?.Invoke();
        });
        Cancel = new RelayCommand(() =>
        {
            _closing = false;
            Close();
        });
        Undo = new RelayCommand(() =>
        {
            if (CanEdit) Buffer.Undo();
        });
        Redo = new RelayCommand(() =>
        {
            if (CanEdit) Buffer.Redo();
        });
        ShowFind = new RelayCommand(() =>
        {
            // izabrana reč (u jednom redu) je početni upit
            if (Buffer.HasSelection && Buffer.Selection.Start.Line == Buffer.Selection.End.Line) FindText = Buffer.SelectedText;
            IsFindVisible = false;
            IsFindVisible = true;
        });
        HideFind = new RelayCommand(() => IsFindVisible = false);
        FindNext = new RelayCommand(() => Find(backwards: false));
        FindPrevious = new RelayCommand(() => Find(backwards: true));
        Replace = new RelayCommand(() =>
        {
            if (!CanEdit || FindText.Length == 0) return;
            Buffer.ReplaceCurrent(FindText, ReplaceText);
            Message = Buffer.HasSelection ? "" : "Nema više pogodaka.";
        });
        ReplaceAll = new RelayCommand(() =>
        {
            if (!CanEdit || FindText.Length == 0) return;
            var count = Buffer.ReplaceAll(FindText, ReplaceText);
            Message = count == 0 ? "Nema pogodaka." : $"Zamenjeno: {count}.";
        });

        Buffer.Changed += OnBufferChanged;
        _path = path;
        Ready = path is null ? Task.CompletedTask : LoadAsync(path);
    }

    /// <summary>Završeno učitavanje ili upis; služi testu.</summary>
    public Task Ready { get; private set; }

    public TextBuffer Buffer { get; } = new();

    public RelayCommand New { get; }
    public RelayCommand Open { get; }
    public AsyncRelayCommand Save { get; }
    public RelayCommand SaveAs { get; }
    public AsyncRelayCommand Accept { get; }
    public RelayCommand Discard { get; }
    public RelayCommand Cancel { get; }
    public RelayCommand Undo { get; }
    public RelayCommand Redo { get; }
    public RelayCommand ShowFind { get; }
    public RelayCommand HideFind { get; }
    public RelayCommand FindNext { get; }
    public RelayCommand FindPrevious { get; }
    public RelayCommand Replace { get; }
    public RelayCommand ReplaceAll { get; }

    public event Action? CloseRequested;

    /// <summary>Puna putanja fajla; null dok novi dokument nije sačuvan.</summary>
    public string? Path => _path;

    private readonly ISettingsService? _settings;
    private bool _wrap;

    public RelayCommand ToggleWrap { get; }

    /// <summary>Dugi redovi se prelamaju na širinu prozora; izbor se pamti.</summary>
    public bool Wrap
    {
        get => _wrap;
        set
        {
            if (!Set(ref _wrap, value)) return;

            _settings?.Update(s => s with { EditorWrap = value });
        }
    }

    /// <summary>Jezik za bojenje sintakse (po nastavku imena fajla); null kad se fajl ne boji.</summary>
    public string? Language => Syntax.LanguageOf(_path);

    public string DocumentName => _path is null ? "Bez naslova" : System.IO.Path.GetFileName(_path);

    public string WindowTitle => (Buffer.IsModified ? "● " : "") + DocumentName;

    public bool HasUnsavedChanges => Buffer.IsModified;

    /// <summary>Dokument sme da se zatvori bez pitanja: nema izmena ili je korisnik rekao da se odbace.</summary>
    public bool CanCloseSilently => !Buffer.IsModified || _discarded;

    public string PathText => _path ?? "Novi dokument";

    public string PositionText =>
        $"Red {Buffer.Caret.Line + 1}, kolona {TextBuffer.VisualColumn(Buffer.Line(Buffer.Caret.Line), Buffer.Caret.Column) + 1}";

    public string FormatText =>
        (_document.NewLine == "\n" ? "LF" : "CRLF") + (_document.HasBom ? " · UTF-8 sa BOM" : " · UTF-8")
        + (Buffer.IndentUnit == "\t" ? " · tabulator" : $" · razmaci: {Buffer.IndentUnit.Length}");

    /// <summary>Zašto fajl nije otvoren (tada uređivanje i upis nisu mogući).</summary>
    public string Problem
    {
        get => _problem;
        private set
        {
            if (!Set(ref _problem, value)) return;
            Raise(nameof(HasProblem));
            Raise(nameof(CanEdit));
            Save.RaiseCanExecuteChanged();
        }
    }

    public bool HasProblem => Problem.Length > 0;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (!Set(ref _isLoading, value)) return;
            Raise(nameof(CanEdit));
            Save.RaiseCanExecuteChanged();
        }
    }

    public bool CanEdit => !IsLoading && !HasProblem;

    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    // ---- pretraga ----

    public bool IsFindVisible
    {
        get => _isFindVisible;
        private set => Set(ref _isFindVisible, value);
    }

    public string FindText
    {
        get => _findText;
        set => Set(ref _findText, value ?? "");
    }

    public string ReplaceText
    {
        get => _replaceText;
        set => Set(ref _replaceText, value ?? "");
    }

    private void Find(bool backwards)
    {
        if (FindText.Length == 0) return;
        Message = Buffer.Find(FindText, backwards) ? "" : $"Nema teksta \"{FindText}\".";
    }

    // ---- pitanja na dnu prozora ----

    public EditorPrompt Prompt
    {
        get => _prompt;
        private set
        {
            Set(ref _prompt, value);
            Raise(nameof(HasPrompt));
            Raise(nameof(IsAskingPath));
            Raise(nameof(IsAskingOverwrite));
            Raise(nameof(IsAskingUnsaved));
        }
    }

    public bool HasPrompt => Prompt != EditorPrompt.None;
    public bool IsAskingPath => Prompt is EditorPrompt.OpenPath or EditorPrompt.SavePath;
    public bool IsAskingOverwrite => Prompt == EditorPrompt.Overwrite;
    public bool IsAskingUnsaved => Prompt == EditorPrompt.Unsaved;

    public string Question
    {
        get => _question;
        private set => Set(ref _question, value);
    }

    public string PathInput
    {
        get => _pathInput;
        set => Set(ref _pathInput, value ?? "");
    }

    private string Folder => (_path is null ? null : System.IO.Path.GetDirectoryName(_path)) ?? _home;

    private void AskPath(EditorPrompt prompt, string question, string suggestion)
    {
        _closing = _closing && prompt == EditorPrompt.SavePath;
        PathInput = suggestion;
        Question = question;
        Message = "";
        Prompt = prompt;
    }

    private void AskSavePath()
    {
        if (CanEdit) AskPath(EditorPrompt.SavePath, "Sačuvaj kao:", _path ?? System.IO.Path.Combine(_home, "bez-naslova.txt"));
    }

    private void Close()
    {
        Prompt = EditorPrompt.None;
        _overwritePath = null;
    }

    /// <summary>"~/x" je u kućnom folderu, a relativna putanja u folderu trenutnog fajla.</summary>
    public string? Resolve(string input)
    {
        input = input.Trim();
        if (input.Length == 0) return null;

        if (input == "~") input = _home;
        else if (input.StartsWith("~/", StringComparison.Ordinal)) input = System.IO.Path.Combine(_home, input[2..]);

        try
        {
            return System.IO.Path.GetFullPath(input, Folder);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private async Task AcceptAsync()
    {
        switch (Prompt)
        {
            case EditorPrompt.OpenPath:
                if (Resolve(PathInput) is not { } open || Directory.Exists(open)) Message = "Upiši ime fajla.";
                // prazan prozor učitava tekst u sebe; slike i ostale vrste idu svojim putem
                else if (_path is null && !Buffer.IsModified && CanEdit && !ImageFiles.IsImage(open) && !ImageFiles.IsUnsupported(open))
                {
                    Close();
                    await (Ready = LoadAsync(open));
                }
                else
                {
                    Close();
                    Message = _openFile(open) ?? "";
                }

                break;

            case EditorPrompt.SavePath:
                if (Resolve(PathInput) is not { } target || Directory.Exists(target)) Message = "Upiši ime fajla.";
                else await (Ready = WriteAsync(target, overwrite: false));
                break;

            case EditorPrompt.Overwrite:
                if (_overwritePath is { } path) await (Ready = WriteAsync(path, overwrite: true));
                break;

            case EditorPrompt.Unsaved:
                _closing = true;
                await SaveAsync();
                break;
        }
    }

    // ---- fajl ----

    private async Task LoadAsync(string path)
    {
        _path = path;
        IsLoading = true;
        Message = "Otvaram...";
        RaiseFile();

        var (document, error) = await TextFiles.LoadAsync(path);

        _document = document ?? new TextDocument("");
        Problem = error ?? "";
        Buffer.Reset(_document.Text, DefaultIndent(path));
        Message = document is { Stamp: null } ? "Novi fajl: nastaje kad ga sačuvaš." : "";
        IsLoading = false;
        RaiseFile();
    }

    private async Task SaveAsync()
    {
        if (!CanEdit) return;

        if (_path is null) AskSavePath();
        else await (Ready = WriteAsync(_path, overwrite: false));
    }

    private async Task WriteAsync(string path, bool overwrite)
    {
        if (_saving) return;

        _saving = true;
        try
        {
            var state = Buffer.State;
            // za drugi fajl nema očekivanog stanja: postojeći se ne prepisuje bez pitanja
            var document = _document with { Text = Buffer.Text, Stamp = path == _path ? _document.Stamp : null };
            var result = await TextFiles.SaveAsync(path, document, overwrite);

            if (result.Changed)
            {
                _overwritePath = path;
                Question = path == _path
                    ? "Fajl je u međuvremenu promenjen na disku. Prepisati ga?"
                    : $"\"{System.IO.Path.GetFileName(path)}\" već postoji. Prepisati ga?";
                Message = "";
                Prompt = EditorPrompt.Overwrite;
                return;
            }

            Close();
            if (result.Error is { } error)
            {
                _closing = false;
                Message = "Nije sačuvano: " + error;
                return;
            }

            _path = path;
            _document = document with { Stamp = result.Stamp };
            Buffer.MarkSaved(state);
            Message = "Sačuvano.";
            RaiseFile();

            if (_closing && !Buffer.IsModified) CloseRequested?.Invoke();
        }
        finally
        {
            _saving = false;
        }
    }

    public bool TryClose()
    {
        if (!Buffer.IsModified || _discarded) return true;

        _closing = false;
        _overwritePath = null;
        Question = $"Sačuvati izmene u \"{DocumentName}\"?";
        Prompt = EditorPrompt.Unsaved;
        return false;
    }

    private static string DefaultIndent(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".yml" or ".yaml" or ".json" or ".js" or ".ts" or ".html" or ".xml" or ".axaml" or ".tf"
            ? "  " : "    ";

    private void OnBufferChanged()
    {
        if (Buffer.IsModified && Message == "Sačuvano.") Message = "";
        Raise(nameof(PositionText));
        Raise(nameof(WindowTitle));
        Raise(nameof(HasUnsavedChanges));
    }

    private void RaiseFile()
    {
        foreach (var name in new[] { nameof(Path), nameof(PathText), nameof(DocumentName), nameof(WindowTitle), nameof(FormatText), nameof(PositionText) })
            Raise(name);
    }
}
