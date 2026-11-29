using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

public sealed record CalendarDayViewModel(DateOnly Date, bool IsOtherMonth, bool IsToday)
{
    public int Day => Date.Day;
}

/// <summary>Kalendar iznad sata: prikazani mesec (nedelje od ponedeljka) i današnji dan.</summary>
public sealed class CalendarViewModel : ViewModelBase
{
    private static readonly string[] DayNames = ["nedelja", "ponedeljak", "utorak", "sreda", "četvrtak", "petak", "subota"];

    private static readonly string[] MonthNames =
        ["januar", "februar", "mart", "april", "maj", "jun", "jul", "avgust", "septembar", "oktobar", "novembar", "decembar"];

    private readonly Func<DateOnly> _today;
    private DateOnly _shownToday;
    private DateOnly _month;
    private bool _isExpanded = true;

    public CalendarViewModel(Func<DateOnly>? today = null)
    {
        _today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));
        Previous = new RelayCommand(() => Show(_month.AddMonths(-1)));
        Next = new RelayCommand(() => Show(_month.AddMonths(1)));
        Today = new RelayCommand(GoToday);
        ToggleExpanded = new RelayCommand(() => IsExpanded = !IsExpanded);
        GoToday();
    }

    /// <summary>Na primer "nedelja, 29. novembar".</summary>
    public static string LongDate(DateOnly date) => $"{DayNames[(int)date.DayOfWeek]}, {date.Day}. {MonthNames[date.Month - 1]}";

    public IReadOnlyList<string> WeekDays { get; } = ["Po", "Ut", "Sr", "Če", "Pe", "Su", "Ne"];

    /// <summary>Današnji datum, iznad meseca.</summary>
    public string Header => LongDate(_shownToday) is var text ? char.ToUpper(text[0]) + text[1..] : "";

    /// <summary>Na primer "Novembar 2026".</summary>
    public string MonthTitle => $"{char.ToUpper(MonthNames[_month.Month - 1][0])}{MonthNames[_month.Month - 1][1..]} {_month.Year}";

    /// <summary>Šest nedelja koje obuhvataju prikazani mesec.</summary>
    public IReadOnlyList<CalendarDayViewModel> Days { get; private set; } = [];

    /// <summary>Mesec je prikazan (inače samo današnji datum).</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public ICommand Previous { get; }
    public ICommand Next { get; }
    public ICommand Today { get; }
    public ICommand ToggleExpanded { get; }

    public void GoToday()
    {
        _shownToday = _today();
        Raise(nameof(Header));
        Show(new DateOnly(_shownToday.Year, _shownToday.Month, 1));
    }

    /// <summary>Posle ponoći: novi današnji dan (prikazani mesec ostaje, osim ako je bio tekući).</summary>
    public void Refresh()
    {
        var today = _today();
        if (today == _shownToday) return;

        var wasCurrent = _month.Year == _shownToday.Year && _month.Month == _shownToday.Month;
        _shownToday = today;
        Raise(nameof(Header));
        Show(wasCurrent ? new DateOnly(today.Year, today.Month, 1) : _month);
    }

    private void Show(DateOnly month)
    {
        _month = month;
        var first = month.AddDays(-(((int)month.DayOfWeek + 6) % 7));   // ponedeljak
        Days = Enumerable.Range(0, 42).Select(first.AddDays)
            .Select(d => new CalendarDayViewModel(d, d.Month != month.Month, d == _shownToday))
            .ToList();
        Raise(nameof(MonthTitle));
        Raise(nameof(Days));
    }
}
