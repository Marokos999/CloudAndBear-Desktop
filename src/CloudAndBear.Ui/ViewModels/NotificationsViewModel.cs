using System.Collections.ObjectModel;
using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

public sealed record NotificationViewModel(string Time, string Text)
{
    public ICommand? Dismiss { get; init; }
}

/// <summary>
/// Spisak obaveštenja (iznad sata), "Ne uznemiravaj" i fokus: odbrojavanje tokom kog se obaveštenja ne prikazuju.
/// </summary>
public sealed class NotificationsViewModel : ViewModelBase
{
    private const int Limit = 50;
    private const int FocusStep = 5;

    private readonly ISettingsService _settings;
    private readonly Func<DateTime> _now;
    private int _unread;
    private int _focusMinutes = 30;
    private DateTime? _focusEnd;

    public NotificationsViewModel(ISettingsService settings, Func<DateTime>? now = null)
    {
        _settings = settings;
        _now = now ?? (() => DateTime.Now);
        Clear = new RelayCommand(() =>
        {
            Items.Clear();
            Unread = 0;
            Raise(nameof(HasItems));
        });
        ToggleDoNotDisturb = new RelayCommand(() => _settings.Update(s => s with { DoNotDisturb = !s.DoNotDisturb }));
        Longer = new RelayCommand(() => FocusMinutes += FocusStep);
        Shorter = new RelayCommand(() => FocusMinutes -= FocusStep);
        ToggleFocus = new RelayCommand(() =>
        {
            if (IsFocusing) End();
            else
            {
                _focusEnd = _now() + TimeSpan.FromMinutes(FocusMinutes);
                RaiseFocus();
            }
        });
    }

    /// <summary>Najnovije prvo.</summary>
    public ObservableCollection<NotificationViewModel> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>Koliko ih korisnik nije video (broj uz sat).</summary>
    public int Unread
    {
        get => _unread;
        private set
        {
            if (Set(ref _unread, value)) Raise(nameof(HasUnread));
        }
    }

    public bool HasUnread => Unread > 0;

    /// <summary>Uključeno prekidačem, ili dok traje fokus.</summary>
    public bool IsDoNotDisturb => _settings.Current.DoNotDisturb || IsFocusing;

    public ICommand Clear { get; }
    public ICommand ToggleDoNotDisturb { get; }

    public int FocusMinutes
    {
        get => _focusMinutes;
        set
        {
            if (Set(ref _focusMinutes, Math.Clamp(value, FocusStep, 120))) Raise(nameof(FocusText));
        }
    }

    public bool IsFocusing => _focusEnd is not null;

    /// <summary>Trajanje ("30 min"), a dok fokus traje preostalo vreme ("29:59").</summary>
    public string FocusText
    {
        get
        {
            if (_focusEnd is not { } end) return $"{FocusMinutes} min";

            var left = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, (end - _now()).TotalSeconds)));
            return $"{(int)left.TotalMinutes}:{left.Seconds:00}";
        }
    }

    public ICommand Longer { get; }
    public ICommand Shorter { get; }
    public ICommand ToggleFocus { get; }

    /// <summary>Odbrojavanje je isteklo (ne kad ga korisnik prekine).</summary>
    public event Action? FocusFinished;

    public void Add(string text)
    {
        var item = new NotificationViewModel(_now().ToString("HH:mm"), text);
        NotificationViewModel? added = null;
        added = item with { Dismiss = new RelayCommand(() => Remove(added!)) };
        Items.Insert(0, added);
        while (Items.Count > Limit) Items.RemoveAt(Items.Count - 1);
        Unread = Math.Min(Unread + 1, Items.Count);
        Raise(nameof(HasItems));
    }

    public void MarkRead() => Unread = 0;

    /// <summary>Svake sekunde.</summary>
    public void Tick()
    {
        if (_focusEnd is not { } end) return;

        if (_now() < end) Raise(nameof(FocusText));
        else
        {
            End();
            FocusFinished?.Invoke();
        }
    }

    /// <summary>Podešavanje se promenilo.</summary>
    public void Refresh() => Raise(nameof(IsDoNotDisturb));

    private void Remove(NotificationViewModel item)
    {
        Items.Remove(item);
        Unread = Math.Min(Unread, Items.Count);
        Raise(nameof(HasItems));
    }

    private void End()
    {
        _focusEnd = null;
        RaiseFocus();
    }

    private void RaiseFocus()
    {
        Raise(nameof(IsFocusing));
        Raise(nameof(FocusText));
        Raise(nameof(IsDoNotDisturb));
    }
}
