using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedno okruženje u doku (DevOps, Cloud i Platform, Network, Security): dugme gore, a ispod njegovi programi.</summary>
public sealed class DockEnvironmentViewModel : ViewModelBase
{
    private bool _isSelected;
    private int _count;

    public DockEnvironmentViewModel(string key, string title, string tooltip, string iconData, IReadOnlyList<string> apps,
        Action<DockEnvironmentViewModel> select, string? accent = null)
    {
        Accent = accent;
        Key = key;
        Title = title;
        Tooltip = tooltip;
        IconData = iconData;
        Apps = apps;
        SelectCommand = new RelayCommand(() => select(this));
    }

    public string Key { get; }

    /// <summary>Redni broj okruženja (1 do 4), kao krug u statusnoj pilulici.</summary>
    public int Number { get; internal set; }

    /// <summary>Boja akcenta okruženja (npr. "#38BDF8"); null znači boju teme.</summary>
    public string? Accent { get; }

    public string Title { get; }
    public string Tooltip { get; }
    public string IconData { get; }

    /// <summary>Programi okruženja: nazivi naših aplikacija i imena <c>.desktop</c> fajlova (kao zakačeni na traci).</summary>
    public IReadOnlyList<string> Apps { get; }

    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }

    /// <summary>Koliko je prozora otvoreno u okruženju (broj uz dugme; bez prozora se ne vidi).</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (Set(ref _count, value)) Raise(nameof(HasCount));
        }
    }

    public bool HasCount => _count > 0;
}

/// <summary>Program u doku: ikona koja ga otvara.</summary>
public sealed class DockAppViewModel : ViewModelBase
{
    public DockAppViewModel(AppInfo app, Action<AppInfo> open)
    {
        App = app;
        Image = IconImages.Load(app.IconFile, 32);
        OpenCommand = new RelayCommand(() => open(app));
    }

    public AppInfo App { get; }
    public string Title => App.Title;
    public string IconData => App.IconData;

    /// <summary>Ikona instaliranog programa; bez nje se crta <see cref="IconData"/>.</summary>
    public Bitmap? Image { get; }

    public bool HasImage => Image is not null;

    public ICommand OpenCommand { get; }
}

/// <summary>
/// Dok uz levu ivicu: četiri okruženja i programi izabranog. Za sada samo izgled; okruženja još ne razdvajaju prozore.
/// </summary>
public sealed class DockViewModel : ViewModelBase
{
    /// <summary>Širina doka u merama pogleda (radna površina prozora počinje desno od njega).</summary>
    public const double Width = 72;

    private readonly Func<string, AppInfo?> _find;
    private readonly Action<AppInfo> _open;
    private readonly Func<string, IReadOnlyList<string>?>? _custom;
    private DockEnvironmentViewModel _selected;

    /// <param name="custom">Korisnikov spisak programa za okruženje (po ključu); null = podrazumevani iz koda.</param>
    public DockViewModel(Func<string, AppInfo?> find, Action<AppInfo> open, Func<string, IReadOnlyList<string>?>? custom = null)
    {
        _find = find;
        _open = open;
        _custom = custom;
        Environments =
        [
            new("devops", "DevOps", "DevOps", Icons.EnvDevOps,
                ["Terminal", "code|codium|Uređivač teksta", "Kontejneri", "Servisi", "Fajlovi"], Select),
            new("cloud", "Cloud", "Cloud i Platform", Icons.EnvCloud,
                ["Kubernetes", "tool:k9s", "Kontejneri", "Terminal", "firefox-esr|firefox|chromium", "Uređivač teksta"], Select,
                "#38BDF8"),
            new("network", "Network", "Network", Icons.EnvNetwork,
                ["Mreža", "tool:mtr", "org.wireshark.Wireshark|wireshark", "org.remmina.Remmina|remmina",
                    "Terminal", "Sistem", "Servisi"], Select,
                "#2DD4BF"),
            new("security", "Security", "Security", Icons.EnvSecurity,
                ["Podešavanja", "Servisi", "org.keepassxc.KeePassXC|keepassxc", "org.gnome.seahorse.Application|seahorse",
                    "Terminal", "Mreža", "Kontejneri", "Sistem"], Select,
                "#A78BFA"),
        ];
        for (var i = 0; i < Environments.Count; i++) Environments[i].Number = i + 1;
        _selected = Environments[0];
        _selected.IsSelected = true;
        Refresh();
    }

    public IReadOnlyList<DockEnvironmentViewModel> Environments { get; }

    /// <summary>
    /// Programi izabranog okruženja. Svako mesto je naša aplikacija, ime <c>.desktop</c> fajla instaliranog programa ili alat za
    /// terminal (<c>tool:ime</c>); zamene se razdvajaju uspravnom crtom i važi prva koja postoji (<c>code|codium|Uređivač
    /// teksta</c>). Mesto bez ijednog instaliranog programa se preskače.
    /// </summary>
    public ObservableCollection<DockAppViewModel> Apps { get; } = [];

    public DockEnvironmentViewModel Selected => _selected;

    public void Select(int index) => Select(Environments[Math.Clamp(index, 0, Environments.Count - 1)]);

    public void Select(DockEnvironmentViewModel environment)
    {
        if (environment == _selected) return;

        _selected.IsSelected = false;
        _selected = environment;
        environment.IsSelected = true;
        Raise(nameof(Selected));
        Refresh();
    }

    /// <summary>Spisak programa izabranog okruženja iznova (pri izboru i kad se promeni spisak instaliranih programa).</summary>
    public void Refresh()
    {
        var apps = (_custom?.Invoke(_selected.Key) ?? _selected.Apps).Select(slot => slot.Split('|').Select(_find).FirstOrDefault(a => a is not null))
            .OfType<AppInfo>().DistinctBy(a => a.Group).ToList();
        if (apps.Select(a => a.Group).SequenceEqual(Apps.Select(a => a.App.Group))) return;

        Apps.Clear();
        foreach (var app in apps) Apps.Add(new DockAppViewModel(app, _open));
    }
}
