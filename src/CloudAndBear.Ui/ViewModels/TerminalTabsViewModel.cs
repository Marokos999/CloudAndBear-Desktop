using System.Collections.ObjectModel;
using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedna kartica Terminala.</summary>
public sealed class TerminalTabViewModel : ViewModelBase
{
    private bool _isSelected;
    private string _title;

    public TerminalTabViewModel(TerminalViewModel terminal, int number, Action<TerminalTabViewModel> select, Action<TerminalTabViewModel> close)
    {
        Terminal = terminal;
        _title = "Terminal " + number;
        SelectCommand = new RelayCommand(() => select(this));
        CloseCommand = new RelayCommand(() => close(this));
        // naslov koji ljuska sama postavi (korisnik@računar: folder) menja naziv kartice
        terminal.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TerminalViewModel.Title) && terminal.Title.Length > 0) Title = terminal.Title;
        };
    }

    public TerminalViewModel Terminal { get; }

    public ICommand SelectCommand { get; }

    public ICommand CloseCommand { get; }

    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

/// <summary>
/// Terminal sa karticama (uzor: GNOME Terminal i Konsole): više ljuski u jednom prozoru. Traka sa karticama se vidi tek
/// kad ih ima više od jedne. Ctrl+Shift+T otvara novu, Ctrl+Shift+W zatvara, Ctrl+Page Up/Down prelazi na susednu.
/// Kad se zatvori poslednja kartica (ili njena ljuska završi), zatvara se prozor.
/// </summary>
public sealed class TerminalTabsViewModel : ViewModelBase, IDisposable, IClosableContent
{
    private readonly Func<TerminalViewModel> _create;
    private TerminalTabViewModel _active = null!;
    private int _count;

    public TerminalTabsViewModel(Func<TerminalViewModel> create)
    {
        _create = create;
        NewTabCommand = new RelayCommand(NewTab);
        NewTab();
    }

    public event Action? CloseRequested;

    public ObservableCollection<TerminalTabViewModel> Tabs { get; } = [];

    public ICommand NewTabCommand { get; }

    /// <summary>Traka se vidi tek sa dve kartice: jedan terminal izgleda kao i ranije.</summary>
    public bool HasTabs => Tabs.Count > 1;

    public TerminalTabViewModel ActiveTab
    {
        get => _active;
        private set
        {
            if (!Set(ref _active, value)) return;

            foreach (var tab in Tabs) tab.IsSelected = tab == value;
            Raise(nameof(Active));
        }
    }

    /// <summary>Terminal izabrane kartice (njega crta kontrola).</summary>
    public TerminalViewModel Active => _active.Terminal;

    public void NewTab()
    {
        var terminal = _create();
        TerminalTabViewModel tab = null!;
        tab = new TerminalTabViewModel(terminal, ++_count, Select, Close);
        terminal.CloseRequested += () => Close(tab);   // ljuska je završila
        Tabs.Add(tab);
        Raise(nameof(HasTabs));
        ActiveTab = tab;
    }

    public void Select(TerminalTabViewModel tab)
    {
        if (Tabs.Contains(tab)) ActiveTab = tab;
    }

    /// <summary>Prelazi na susednu karticu (ukrug).</summary>
    public void Move(int step)
    {
        if (Tabs.Count < 2) return;

        ActiveTab = Tabs[((Tabs.IndexOf(_active) + step) % Tabs.Count + Tabs.Count) % Tabs.Count];
    }

    public void CloseActive() => Close(_active);

    public void Close(TerminalTabViewModel tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0) return;

        if (Tabs.Count == 1)
        {
            CloseRequested?.Invoke();   // poslednja kartica: zatvara se prozor (on oslobađa i terminal)
            return;
        }

        Tabs.RemoveAt(index);
        Raise(nameof(HasTabs));
        if (tab == _active) ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        tab.Terminal.Dispose();
    }

    public void Dispose()
    {
        foreach (var tab in Tabs) tab.Terminal.Dispose();
    }
}
