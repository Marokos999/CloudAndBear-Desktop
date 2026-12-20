using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedna kartica Uređivača: jedan dokument.</summary>
public sealed class EditorTabViewModel : ViewModelBase
{
    private bool _isSelected;

    public EditorTabViewModel(TextEditorViewModel editor, Action<EditorTabViewModel> select, Action<EditorTabViewModel> close)
    {
        Editor = editor;
        SelectCommand = new RelayCommand(() => select(this));
        CloseCommand = new RelayCommand(() => close(this));
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TextEditorViewModel.WindowTitle)) Raise(nameof(Title));
        };
    }

    public TextEditorViewModel Editor { get; }

    public ICommand SelectCommand { get; }

    public ICommand CloseCommand { get; }

    /// <summary>Ime dokumenta, sa tačkom ispred kad ima nesačuvanih izmena.</summary>
    public string Title => Editor.WindowTitle;

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

/// <summary>
/// Uređivač teksta sa karticama (uzor: Kate): više dokumenata u jednom prozoru. Traka sa karticama se vidi tek kad ih
/// ima više od jedne. Ctrl+N ili Ctrl+T otvara novu, Ctrl+W zatvara, Ctrl+Page Up/Down prelazi na susednu. Fajl otvoren iz
/// Fajlova ili sa "Otvori" dolazi kao nova kartica. Zatvaranje kartice ili prozora pita za svaki nesačuvan dokument.
/// </summary>
public sealed class EditorTabsViewModel : ViewModelBase, IWindowTitle, ICloseGuard, IClosableContent
{
    private readonly Func<EditorTabsViewModel, string?, TextEditorViewModel> _create;
    private EditorTabViewModel _active = null!;
    private bool _closingAll;

    /// <param name="create">Pravi dokument (sa putanjom ili prazan) za ovaj prozor.</param>
    public EditorTabsViewModel(Func<EditorTabsViewModel, string?, TextEditorViewModel> create, string? path = null)
    {
        _create = create;
        NewTabCommand = new RelayCommand(() => OpenTab(null));
        CloseActiveCommand = new RelayCommand(() => Close(_active));
        NextCommand = new RelayCommand(() => Move(1));
        PreviousCommand = new RelayCommand(() => Move(-1));
        OpenTab(path);
    }

    public event Action? CloseRequested;

    public ObservableCollection<EditorTabViewModel> Tabs { get; } = [];

    public ICommand NewTabCommand { get; }

    public ICommand CloseActiveCommand { get; }

    public ICommand NextCommand { get; }

    public ICommand PreviousCommand { get; }

    /// <summary>Traka se vidi tek sa dve kartice: jedan dokument izgleda kao i ranije.</summary>
    public bool HasTabs => Tabs.Count > 1;

    public EditorTabViewModel ActiveTab
    {
        get => _active;
        private set
        {
            if (!Set(ref _active, value)) return;

            foreach (var tab in Tabs) tab.IsSelected = tab == value;
            Raise(nameof(Active));
            Raise(nameof(WindowTitle));
        }
    }

    /// <summary>Dokument izabrane kartice.</summary>
    public TextEditorViewModel Active => _active.Editor;

    public string WindowTitle => Active.WindowTitle;

    public bool HasUnsavedChanges => Tabs.Any(t => t.Editor.HasUnsavedChanges);

    public string DocumentName => HasUnsavedChanges
        ? string.Join(", ", Tabs.Where(t => t.Editor.HasUnsavedChanges).Select(t => t.Editor.DocumentName))
        : Active.DocumentName;

    /// <summary>Kartica sa ovim fajlom, ako je otvoren u ovom prozoru.</summary>
    public EditorTabViewModel? Find(string path) => Tabs.FirstOrDefault(t => t.Editor.Path == path);

    /// <summary>
    /// Otvara dokument u kartici i bira je: već otvoren fajl samo dolazi napred, a netaknuta prazna kartica se zamenjuje
    /// (da iza otvaranja ne ostane "Bez naslova").
    /// </summary>
    public TextEditorViewModel OpenTab(string? path)
    {
        if (path is not null && Find(path) is { } existing)
        {
            ActiveTab = existing;
            return existing.Editor;
        }

        var editor = _create(this, path);
        EditorTabViewModel tab = null!;
        tab = new EditorTabViewModel(editor, Select, Close);
        editor.CloseRequested += () => Finish(tab);   // posle "Sačuvaj" ili "Odbaci" na pitanje o izmenama
        editor.PropertyChanged += (_, e) => OnEditorChanged(tab, e);

        var spare = path is not null && Tabs.Count > 0 && _active.Editor is { Path: null, HasUnsavedChanges: false } blank && blank.Buffer.LineCount <= 1
                    && blank.Buffer.Line(0).Length == 0 ? _active : null;
        if (spare is not null) Tabs[Tabs.IndexOf(spare)] = tab;
        else Tabs.Add(tab);
        Raise(nameof(HasTabs));
        ActiveTab = tab;
        return editor;
    }

    public void Select(EditorTabViewModel tab)
    {
        if (Tabs.Contains(tab)) ActiveTab = tab;
    }

    /// <summary>Prelazi na susednu karticu (ukrug).</summary>
    public void Move(int step)
    {
        if (Tabs.Count < 2) return;

        ActiveTab = Tabs[((Tabs.IndexOf(_active) + step) % Tabs.Count + Tabs.Count) % Tabs.Count];
    }

    /// <summary>Zatvara karticu; nesačuvan dokument prvo pita (kartica tada dolazi napred).</summary>
    public void Close(EditorTabViewModel tab)
    {
        if (!Tabs.Contains(tab)) return;

        _closingAll = false;
        if (tab.Editor.TryClose()) Finish(tab);
        else ActiveTab = tab;
    }

    /// <summary>Zatvaranje prozora: pita redom za svaki nesačuvan dokument.</summary>
    public bool TryClose()
    {
        if (Tabs.FirstOrDefault(t => !t.Editor.CanCloseSilently) is not { } unsaved) return true;

        _closingAll = true;
        ActiveTab = unsaved;
        unsaved.Editor.TryClose();
        return false;
    }

    // kartica sme da ode (čista je, sačuvana ili odbačena)
    private void Finish(EditorTabViewModel tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0) return;

        if (Tabs.Count == 1)
        {
            CloseRequested?.Invoke();   // poslednja kartica: zatvara se prozor
            return;
        }

        Tabs.RemoveAt(index);
        Raise(nameof(HasTabs));
        if (tab == _active) ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        // prozor se zatvarao: sledeći nesačuvan dokument pita, a kad ih više nema prozor se zatvara
        if (_closingAll && TryClose()) CloseRequested?.Invoke();
    }

    private void OnEditorChanged(EditorTabViewModel tab, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TextEditorViewModel.WindowTitle) && tab == _active) Raise(nameof(WindowTitle));
        // "Odustani" na pitanje o izmenama prekida i zatvaranje prozora
        if (e.PropertyName == nameof(TextEditorViewModel.Prompt) && tab.Editor is { HasPrompt: false, CanCloseSilently: false }) _closingAll = false;
    }
}
