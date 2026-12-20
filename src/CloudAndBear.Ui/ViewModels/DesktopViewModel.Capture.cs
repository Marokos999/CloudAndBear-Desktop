using System.Windows.Input;
using Avalonia.Threading;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Ploča za snimak ekrana (uzor: GNOME u RHEL-u): na dnu ekrana se bira šta se snima (izbor mišem, ceo ekran, aktivni
/// prozor) i da li je slika ili video, a veliko dugme snima. Otvara je Super+Print Screen; stare prečice i dalje rade
/// bez ploče. Ploča se zatvara pre snimka da ne uđe u sliku.
/// </summary>
public sealed partial class DesktopViewModel
{
    public const int CaptureRegion = 0, CaptureScreen_ = 1, CaptureWindow = 2;

    private bool _capturePanel;
    private int _captureMode;
    private bool _captureVideo;
    private ICommand? _runCapture, _closeCapture;

    /// <summary>Koliko se čeka da ploča nestane sa ekrana pre snimka (provere stavljaju nulu).</summary>
    public TimeSpan CaptureDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    public bool IsCapturePanelOpen
    {
        get => _capturePanel;
        set
        {
            if (value && IsCovered) return;
            if (value) CloseFlyouts(restoreFocus: false);
            Set(ref _capturePanel, value);
        }
    }

    /// <summary>0 izbor mišem, 1 ceo ekran, 2 aktivni prozor.</summary>
    public int CaptureMode
    {
        get => _captureMode;
        set
        {
            if (!Set(ref _captureMode, Math.Clamp(value, 0, 2))) return;

            foreach (var name in new[] { nameof(IsCaptureRegion), nameof(IsCaptureScreen), nameof(IsCaptureWindow), nameof(CaptureHint) }) Raise(name);
        }
    }

    public bool IsCaptureRegion
    {
        get => _captureMode == CaptureRegion;
        set
        {
            if (value) CaptureMode = CaptureRegion;
        }
    }

    public bool IsCaptureScreen
    {
        get => _captureMode == CaptureScreen_;
        set
        {
            if (value) CaptureMode = CaptureScreen_;
        }
    }

    public bool IsCaptureWindow
    {
        get => _captureMode == CaptureWindow;
        set
        {
            if (value) CaptureMode = CaptureWindow;
        }
    }

    /// <summary>Video umesto slike; video uvek snima ceo ekran.</summary>
    public bool CaptureVideo
    {
        get => _captureVideo;
        set
        {
            if (!Set(ref _captureVideo, value)) return;

            Raise(nameof(CaptureHint));
            Raise(nameof(CanChooseCaptureMode));
        }
    }

    public bool CanChooseCaptureMode => !_captureVideo;

    public string CaptureHint => _captureVideo ? "Video snima ceo ekran; kraj je u oznaci gore."
        : _captureMode switch
        {
            CaptureRegion => "Prevuci mišem deo ekrana koji se snima.",
            CaptureScreen_ => "Snima se ceo ekran.",
            _ => "Snima se aktivni prozor.",
        };

    public ICommand RunCaptureCommand => _runCapture ??= new RelayCommand(RunCapture);

    public ICommand CloseCaptureCommand => _closeCapture ??= new RelayCommand(() => IsCapturePanelOpen = false);

    /// <summary>Super+Print Screen: otvara ili zatvara ploču.</summary>
    public void ToggleCapturePanel() => IsCapturePanelOpen = !IsCapturePanelOpen;

    /// <summary>Veliko dugme: zatvara ploču, pa snima ono što je izabrano.</summary>
    public void RunCapture()
    {
        if (!IsCapturePanelOpen) return;

        var video = _captureVideo;
        var mode = _captureMode;
        IsCapturePanelOpen = false;

        void Capture()
        {
            if (video) ToggleRecording();
            else if (mode == CaptureRegion) SnipScreen();
            else if (mode == CaptureScreen_) TakeScreenshot();
            else TakeWindowScreenshot();
        }

        if (CaptureDelay <= TimeSpan.Zero) Capture();
        else DispatcherTimer.RunOnce(Capture, CaptureDelay);
    }
}
