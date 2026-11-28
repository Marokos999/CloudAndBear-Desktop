using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Prozor spoljnog programa u našem okviru.</summary>
public sealed class ClientWindowViewModel : ViewModelBase, IWindowTitle, ICloseGuard, IClosableContent, IDisposable
{
    /// <summary>Koliko program ima da zatvori prozor pre nego što sledeći pokušaj prekine vezu sa njim.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    private readonly Func<DateTime> _now;
    private DateTime? _asked;
    private bool _closed;
    private int _pending;

    public ClientWindowViewModel(IClientWindow window, Func<DateTime>? now = null)
    {
        Window = window;
        _now = now ?? (() => DateTime.UtcNow);
        window.Changed += OnChanged;
        window.Closed += OnClosed;
        if (window.IsClosed) OnClosed();
    }

    public IClientWindow Window { get; }

    public string DocumentName =>
        !string.IsNullOrWhiteSpace(Window.Title) ? Window.Title : !string.IsNullOrWhiteSpace(Window.AppId) ? Window.AppId : "Program";

    public string WindowTitle => DocumentName;

    // da li program ima nesačuvan rad desktop ne zna
    public bool HasUnsavedChanges => false;

    /// <summary>Nova slika (na UI niti).</summary>
    public event Action? FrameChanged;

    public event Action? CloseRequested;

    /// <summary>
    /// Prozor nestaje tek kad ga zatvori sam program. Prvi pokušaj ga to zamoli; ako ne odgovori, sledeći posle
    /// <see cref="Patience"/> prekida vezu sa njim.
    /// </summary>
    public bool TryClose()
    {
        if (_closed || Window.IsClosed) return true;

        if (_asked is { } at && _now() - at >= Patience) Window.Kill();
        else
        {
            _asked ??= _now();
            Window.Close();
        }

        return false;
    }

    // dolazi sa niti kompozitora; više izmena pre nego što UI stigne spaja se u jednu
    private void OnChanged()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 1) return;

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _pending, 0);
            Raise(nameof(WindowTitle));
            FrameChanged?.Invoke();
        });
    }

    private void OnClosed() => Dispatcher.UIThread.Post(() =>
    {
        if (_closed) return;

        _closed = true;
        CloseRequested?.Invoke();
    });

    public void Dispose()
    {
        Window.Changed -= OnChanged;
        Window.Closed -= OnClosed;
    }
}
