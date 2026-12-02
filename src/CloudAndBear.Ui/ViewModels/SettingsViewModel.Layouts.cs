using System.Collections.ObjectModel;
using System.Windows.Input;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Rasporedi tastature (svi iz xkeyboard-config-a) i oblik sata i datuma. Uključeni rasporedi se menjaju Alt+Shift, a spoljni
// programi odmah dobijaju novi spisak.
public sealed partial class SettingsViewModel
{
    /// <summary>Uključen raspored sa dugmetom za uklanjanje (poslednji se ne uklanja).</summary>
    public sealed record EnabledLayout(string Title, KeyboardLayout Layout, bool CanRemove, ICommand Remove);

    public sealed record DateChoice(string Title, DateStyle Value);

    public sealed record HoursChoice(string Title, bool Hours24);

    private const int MaxResults = 60;

    private readonly IReadOnlyList<LayoutEntry> _catalog;
    private string _layoutSearch = "";
    private string _layoutMessage = "";

    /// <summary>Uključeni rasporedi, redom kojim ih menja Alt+Shift.</summary>
    public ObservableCollection<EnabledLayout> EnabledLayouts { get; } = [];

    /// <summary>Ima rasporeda koji se mogu dodati (nema ih u pregledu na PC-u bez xkb-data).</summary>
    public bool CanAddLayouts => _catalog.Count > 0;

    public string LayoutSearch
    {
        get => _layoutSearch;
        set
        {
            if (Set(ref _layoutSearch, value)) Raise(nameof(LayoutResults));
        }
    }

    /// <summary>Rasporedi koji odgovaraju pretrazi (naziv ili oznaka), bez već uključenih; najviše 60.</summary>
    public IReadOnlyList<LayoutEntry> LayoutResults
    {
        get
        {
            var enabled = _keyboard.Layouts.Select(l => l.XkbId ?? "").Where(id => id != "").ToHashSet();
            var query = _layoutSearch.Trim();
            return [.. _catalog
                .Where(e => !enabled.Contains(e.Id) && e.Id != "us"
                            && (query.Length == 0 || e.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                                || e.Id.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .Take(MaxResults)];
        }
    }

    /// <summary>Izbor u listi rezultata dodaje raspored; sama vrednost ostaje prazna.</summary>
    public LayoutEntry? SelectedNewLayout
    {
        get => null;
        set
        {
            if (value is not null) AddLayout(value);
            Raise();
        }
    }

    /// <summary>Poruka kad se raspored ne može dodati.</summary>
    public string LayoutMessage
    {
        get => _layoutMessage;
        private set => Set(ref _layoutMessage, value);
    }

    public bool HasLayoutMessage => LayoutMessage.Length > 0;

    private string TitleOf(KeyboardLayout layout) =>
        AllLayoutChoices.FirstOrDefault(c => ReferenceEquals(c.Layout, layout))?.Title
        ?? _catalog.FirstOrDefault(e => e.Id == layout.XkbId)?.Title ?? layout.Name;

    private void RefreshLayouts()
    {
        LayoutChoices = [.. _keyboard.Layouts.Select(l => new LayoutChoice(TitleOf(l), l))];
        EnabledLayouts.Clear();
        foreach (var layout in _keyboard.Layouts)
            EnabledLayouts.Add(new EnabledLayout(TitleOf(layout), layout, _keyboard.Layouts.Count > 1, new RelayCommand(() => RemoveLayout(layout))));

        Raise(nameof(LayoutChoices));
        Raise(nameof(SelectedLayout));
        Raise(nameof(LayoutResults));
    }

    private void AddLayout(LayoutEntry entry)
    {
        LayoutMessage = "";
        Raise(nameof(HasLayoutMessage));
        if (_keyboard.Layouts.Count >= KeyboardLayoutService.MaxLayouts)
        {
            LayoutMessage = $"Najviše {KeyboardLayoutService.MaxLayouts} rasporeda može da bude uključeno: ukloni neki da bi dodao novi.";
            Raise(nameof(HasLayoutMessage));
            return;
        }

        if (KeyboardLayout.FromXkb(entry.Id) is not { } layout)
        {
            LayoutMessage = $"Raspored „{entry.Title}“ se ne može učitati (xkbcommon).";
            Raise(nameof(HasLayoutMessage));
            return;
        }

        _keyboard.SetLayouts([.. _keyboard.Layouts, layout]);
        LayoutSearch = "";
        RefreshLayouts();
    }

    private void RemoveLayout(KeyboardLayout layout)
    {
        if (_keyboard.Layouts.Count < 2) return;

        _keyboard.SetLayouts([.. _keyboard.Layouts.Where(l => !ReferenceEquals(l, layout))]);
        RefreshLayouts();
    }

    // ---- sat i datum ----

    private FormatSettings Formats => _settings.Current.FormatsOrDefault();

    public IReadOnlyList<HoursChoice> HoursChoices { get; } = [new("24 sata (14:30)", true), new("12 sati (2:30 PM)", false)];

    public IReadOnlyList<DateChoice> DateChoices { get; } =
    [
        new("2.12.2026.", DateStyle.Serbian),
        new("02/12/2026", DateStyle.European),
        new("2026-12-02", DateStyle.Iso),
        new("12/2/2026", DateStyle.American),
    ];

    public HoursChoice SelectedHours
    {
        get => HoursChoices.First(c => c.Hours24 == Formats.Hours24);
        set
        {
            if (value is null) return;

            _settings.Update(s => s with { Formats = s.FormatsOrDefault() with { Hours24 = value.Hours24 } });
            Raise();
        }
    }

    public DateChoice SelectedDate
    {
        get => DateChoices.First(c => c.Value == Formats.Date);
        set
        {
            if (value is null) return;

            _settings.Update(s => s with { Formats = s.FormatsOrDefault() with { Date = value.Value } });
            Raise();
        }
    }
}
