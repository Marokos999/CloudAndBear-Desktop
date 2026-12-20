using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Muzika u brzim podešavanjima (kao u KDE-u i GNOME-u): šta se pušta i dugmad prethodno, pusti/pauziraj, sledeće.
/// Čita se dok su brza podešavanja otvorena; deo se ne vidi kad nijedan program ne pušta.
/// </summary>
public sealed partial class DesktopViewModel
{
    private MediaInfo? _media;

    public bool HasMedia => _media is not null;

    public string MediaTitle => _media?.Title ?? "";

    public string MediaArtist => _media?.Artist ?? "";

    public bool HasMediaArtist => MediaArtist.Length > 0;

    public string MediaPlayIcon => _media is { IsPlaying: true } ? Icons.Pause : Icons.Play;

    public string MediaPlayTip => _media is { IsPlaying: true } ? "Pauziraj" : "Pusti";

    public ICommand MediaPlayPauseCommand { get; private set; } = null!;

    public ICommand MediaNextCommand { get; private set; } = null!;

    public ICommand MediaPreviousCommand { get; private set; } = null!;

    private void CreateMediaCommands()
    {
        MediaPlayPauseCommand = new RelayCommand(() => _ = MediaButtonAsync(MediaAction.PlayPause));
        MediaNextCommand = new RelayCommand(() => _ = MediaButtonAsync(MediaAction.Next));
        MediaPreviousCommand = new RelayCommand(() => _ = MediaButtonAsync(MediaAction.Previous));
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsQuickOpen) && IsQuickOpen) _ = RefreshMediaAsync();
        };
    }

    public async Task MediaButtonAsync(MediaAction action)
    {
        await Services.Media.SendAsync(action);
        await RefreshMediaAsync();
    }

    /// <summary>Čita šta se pušta (pri otvaranju brzih podešavanja i dok su otvorena).</summary>
    public async Task RefreshMediaAsync()
    {
        var media = await Services.Media.CurrentAsync();
        if (media == _media) return;

        _media = media;
        foreach (var name in new[] { nameof(HasMedia), nameof(MediaTitle), nameof(MediaArtist), nameof(HasMediaArtist), nameof(MediaPlayIcon), nameof(MediaPlayTip) })
            Raise(name);
    }
}
