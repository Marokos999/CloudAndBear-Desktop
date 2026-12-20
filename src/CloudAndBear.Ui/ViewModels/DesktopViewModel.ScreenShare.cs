using System.Windows.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Deljenje ekrana: program (pregledač u video pozivu) traži ekran preko portala, a desktop pita korisnika. Deli se ceo
/// ekran računara; dok traje, gore stoji oznaka sa dugmetom za prekid. Zaključavanje ekrana prekida deljenje, a dok je
/// ekran zaključan zahtevi se odbijaju.
/// </summary>
public sealed partial class DesktopViewModel
{
    private ScreenCastPortal? _cast;
    private TaskCompletionSource<bool>? _shareAnswer;
    private string? _shareApp;
    private bool _isScreenShared;
    private ICommand? _allowShare, _denyShare, _stopSharing;

    /// <summary>Program koji čeka dozvolu da deli ekran (ime za prikaz), ili null.</summary>
    public string? ShareRequestApp
    {
        get => _shareApp;
        private set
        {
            _shareApp = value;
            Raise();
            Raise(nameof(IsShareRequested));
            Raise(nameof(ShareRequestText));
        }
    }

    public bool IsShareRequested => _shareApp is not null;

    public string ShareRequestText => $"{_shareApp} {_shareWhat}";

    private string _shareWhat = ShareWhole;

    private const string ShareWhole = "traži da deli ceo ekran.";

    /// <summary>Ekran se sada deli.</summary>
    public bool IsScreenShared
    {
        get => _isScreenShared;
        private set
        {
            if (_isScreenShared == value) return;

            _isScreenShared = value;
            Raise();
        }
    }

    public ICommand AllowShareCommand => _allowShare ??= new RelayCommand(() => AnswerShare(true));

    public ICommand DenyShareCommand => _denyShare ??= new RelayCommand(() => AnswerShare(false));

    public ICommand StopSharingCommand => _stopSharing ??= new RelayCommand(() => _cast?.StopSharing());

    private void StartScreenShare(DesktopServices services)
    {
        // uvoz slike sa grafičke kartice nije uspeo: novi programi opet šalju slike kroz deljenu memoriju
        GpuFrames.Problem += _ => Dispatcher.UIThread.Post(() => Notify("GPU ubrzanje programa nije uspelo i isključeno je. Pokreni program ponovo."));
        _cast = new ScreenCastPortal(services.ScreenCaster,
            app => Dispatcher.UIThread.InvokeAsync(() => AskShareAsync(app)),
            sharing => Dispatcher.UIThread.Post(() =>
            {
                IsScreenShared = sharing;
                Notify(sharing ? "Ekran se deli. Prekid je u oznaci gore." : "Deljenje ekrana je završeno.");
            }));
        services.ScreenshotPortal.Cast = _cast;
        Lock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(LockViewModel.IsLocked) || !Lock.IsLocked) return;

            AnswerShare(false);
            _cast.StopSharing();
        };
    }

    /// <summary>Pita korisnika; nov zahtev odbija prethodni koji još čeka.</summary>
    public Task<bool> AskShareAsync(string app, string what = ShareWhole)
    {
        AnswerShare(false);
        if (IsCovered) return Task.FromResult(false);

        // dozvole programa: zabranjen program se odbija bez pitanja; svaki koji pita ostaje upisan u Podešavanjima
        var kind = what == ShareWhole ? AppPermissions.Share : AppPermissions.Shot;
        var id = app.Trim();
        if (AppPermissions.IsDenied(Services.Settings.Current.AppPermissions, id, kind))
        {
            Notify($"{ShareAppName(id)}: {AppPermissions.KindText(kind).ToLowerInvariant()} je zabranjeno u Podešavanjima.");
            return Task.FromResult(false);
        }

        if (id.Length > 0 && Services.Settings.Current.AppPermissions?.ContainsKey(AppPermissions.Key(id, kind)) != true)
            Services.Settings.Update(s => s with { AppPermissions = AppPermissions.With(s.AppPermissions, id, kind, AppPermissions.Ask) });

        _shareWhat = what;
        _shareAnswer = new TaskCompletionSource<bool>();
        ShareRequestApp = ShareAppName(app);
        return _shareAnswer.Task;
    }

    /// <summary>Ime programa iz oznake portala (<c>com.google.Chrome</c> → Chrome); prazno kad se program nije predstavio.</summary>
    public static string ShareAppName(string app)
    {
        if (string.IsNullOrWhiteSpace(app)) return "Program";

        var last = app.Split('.', StringSplitOptions.RemoveEmptyEntries)[^1].Replace('-', ' ').Replace('_', ' ');
        return char.ToUpperInvariant(last[0]) + last[1..];
    }

    private void AnswerShare(bool allow)
    {
        if (_shareAnswer is not { } answer) return;

        _shareAnswer = null;
        ShareRequestApp = null;
        answer.TrySetResult(allow);
    }
}
