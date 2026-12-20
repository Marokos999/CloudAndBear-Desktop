using Avalonia.Input;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Prečice desktopa na jednom mestu. <see cref="DesktopView"/> ih vezuje za koren, a terminal ih preskače
/// (<see cref="IsReserved"/>) da ne bi progutao Alt+Tab i slične.
/// </summary>
public static class DesktopShortcuts
{
    private const KeyModifiers Alt = KeyModifiers.Alt;
    private const KeyModifiers Move = KeyModifiers.Alt | KeyModifiers.Shift;
    private const KeyModifiers Size = KeyModifiers.Alt | KeyModifiers.Control;
    private const KeyModifiers Super = KeyModifiers.Meta;
    private const KeyModifiers SuperShift = KeyModifiers.Meta | KeyModifiers.Shift;
    private const KeyModifiers SuperCtrl = KeyModifiers.Meta | KeyModifiers.Control;

    /// <param name="WhenLocked">Radi i dok je ekran zaključan (ostale prečice tada ne rade).</param>
    public sealed record Shortcut(Key Key, KeyModifiers Modifiers, Action<DesktopViewModel> Run, bool WhenLocked = false);

    public static IReadOnlyList<Shortcut> All { get; } =
    [
        new(Key.F1, Alt, d => d.ToggleLauncherCommand.Execute(null)),

        // tasteri za zvuk (rade i kad je ekran zaključan)
        new(Key.VolumeUp, KeyModifiers.None, d => _ = d.VolumeStepAsync(5), WhenLocked: true),
        new(Key.VolumeDown, KeyModifiers.None, d => _ = d.VolumeStepAsync(-5), WhenLocked: true),
        new(Key.VolumeMute, KeyModifiers.None, d => _ = d.ToggleMuteAsync(), WhenLocked: true),

        // tasteri za muziku idu programu koji pušta (rade i kad je ekran zaključan)
        new(Key.MediaPlayPause, KeyModifiers.None, d => d.MediaKey(MediaAction.PlayPause), WhenLocked: true),
        new(Key.MediaNextTrack, KeyModifiers.None, d => d.MediaKey(MediaAction.Next), WhenLocked: true),
        new(Key.MediaPreviousTrack, KeyModifiers.None, d => d.MediaKey(MediaAction.Previous), WhenLocked: true),
        new(Key.MediaStop, KeyModifiers.None, d => d.MediaKey(MediaAction.Stop), WhenLocked: true),

        // tasteri za svetlinu (rade i kad je ekran zaključan)
        new(DeviceKeys.BrightnessUp, KeyModifiers.None, d => d.BrightnessStep(10), WhenLocked: true),
        new(DeviceKeys.BrightnessDown, KeyModifiers.None, d => d.BrightnessStep(-10), WhenLocked: true),

        // snimak ekrana u Pictures/Snimci: biranje dela ekrana mišem, sa Shift ceo ekran odmah
        new(Key.Snapshot, KeyModifiers.None, d => d.SnipScreen()),
        new(Key.Snapshot, KeyModifiers.Shift, d => d.TakeScreenshot()),
        new(Key.Snapshot, Alt, d => d.TakeWindowScreenshot()),
        new(Key.Snapshot, Super, d => d.ToggleCapturePanel()),
        new(Key.Snapshot, KeyModifiers.Control | KeyModifiers.Shift, d => d.ToggleRecording()),

        // zaključavanje ekrana
        new(Key.L, KeyModifiers.Control | Alt, d => d.LockCommand.Execute(null)),

        // brza podešavanja i obaveštenja sa kalendarom (u Windows-u Win+A i Win+N)
        new(Key.A, KeyModifiers.Control | Alt, d => d.ToggleQuickCommand.Execute(null)),
        new(Key.N, KeyModifiers.Control | Alt, d => d.ToggleCalendarCommand.Execute(null)),

        // meni napajanja (zaključaj, mirovanje, odjava, restart, isključi)
        new(Key.P, KeyModifiers.Control | Alt, d => d.TogglePowerMenuCommand.Execute(null)),

        // birač pozadine
        new(Key.W, KeyModifiers.Control | Alt, d => d.ToggleWallpaperCommand.Execute(null)),

        // slaganje prozora (kao u ML4W): uključi ili isključi
        new(Key.G, KeyModifiers.Control | Alt, d => d.ToggleTilingCommand.Execute(null)),

        // sakrivena traka gore i dok levo (kao u ML4W: Super+Alt+B), pojavljuju se na ivici ekrana
        new(Key.B, KeyModifiers.Control | Alt, d => d.ToggleAutoHideCommand.Execute(null)),
        new(Key.B, KeyModifiers.Meta | Alt, d => d.ToggleAutoHideCommand.Execute(null)),

        // karusel pozadina preko celog ekrana
        new(Key.W, KeyModifiers.Control | Alt | KeyModifiers.Shift, d => d.ToggleCarouselCommand.Execute(null)),

        // izlaz u konzolu kad ništa drugo ne radi (na uređaju zatvara desktop, servis vraća prijavu na tty1); radi i zaključano
        new(Key.Q, KeyModifiers.Control | Alt, d => d.Services.System.ExitToConsole(), WhenLocked: true),

        // prozori: Alt+Tab menja prozor; Alt+F6 isto (Windows hvata Alt+Tab pa se u pregledu koristi ovo)
        new(Key.Tab, Alt, d => d.ActivateNext(1)),
        new(Key.Tab, Alt | KeyModifiers.Shift, d => d.ActivateNext(-1)),
        new(Key.F6, Alt, d => d.ActivateNext(1)),
        new(Key.F6, Alt | KeyModifiers.Shift, d => d.ActivateNext(-1)),

        // zatvaranje: Alt+F4; Alt+W isto (u pregledu Windows zatvara ceo program na Alt+F4)
        new(Key.F4, Alt, d => d.CloseActive()),
        new(Key.W, Alt, d => d.CloseActive()),

        // veličina i položaj aktivnog prozora
        new(Key.Up, Alt, d => d.MaximizeActive()),
        new(Key.Down, Alt, d => d.RestoreOrMinimizeActive()),

        new(Key.Left, Move, d => d.MoveActive(-1, 0)),
        new(Key.Right, Move, d => d.MoveActive(1, 0)),
        new(Key.Up, Move, d => d.MoveActive(0, -1)),
        new(Key.Down, Move, d => d.MoveActive(0, 1)),

        new(Key.Left, Size, d => d.ResizeActive(-1, 0)),
        new(Key.Right, Size, d => d.ResizeActive(1, 0)),
        new(Key.Up, Size, d => d.ResizeActive(0, -1)),
        new(Key.Down, Size, d => d.ResizeActive(0, 1)),

        // Super prečice iz ML4W-a (isti tasteri, isto značenje gde desktop ima tu radnju)
        new(Key.Enter, Super, d => d.OpenApp("Terminal")),
        new(Key.B, Super, d => d.OpenBrowser()),
        // drugi monitor: proširi, dupliraj, samo glavni ekran (u Windows-u Win+P)
        new(Key.P, Super, d => d.CycleMonitorUse()),
        new(Key.S, KeyModifiers.Meta | KeyModifiers.Alt, d => d.ToggleScreenReader()),
        // istorija međuspremnika (kao Klipper u Plasmi i Win+V)
        new(Key.V, Super, d => d.ToggleClipboardCommand.Execute(null)),
        new(Key.E, Super, d => d.OpenApp("Fajlovi")),
        new(Key.Q, Super, d => d.CloseActive()),
        new(Key.F, Super, d => d.ToggleFullscreenActive()),
        new(Key.M, Super, d => d.ToggleMaximizeActive()),
        new(Key.T, Super, d => d.ToggleTilingCommand.Execute(null)),
        new(Key.Tab, Super, d => d.ActivateNext(1)),
        new(Key.Left, Super, d => d.FocusDirection(-1, 0)),
        new(Key.Right, Super, d => d.FocusDirection(1, 0)),
        new(Key.Up, Super, d => d.FocusDirection(0, -1)),
        new(Key.Down, Super, d => d.FocusDirection(0, 1)),
        new(Key.Left, SuperShift, d => d.ResizeActive(-1, 0)),
        new(Key.Right, SuperShift, d => d.ResizeActive(1, 0)),
        new(Key.Up, SuperShift, d => d.ResizeActive(0, -1)),
        new(Key.Down, SuperShift, d => d.ResizeActive(0, 1)),
        new(Key.O, Super, d => d.ToggleOverview()),
        new(Key.W, Super, d => d.ToggleCarouselCommand.Execute(null)),
        new(Key.W, SuperCtrl, d => d.ToggleWallpaperCommand.Execute(null)),
        new(Key.Enter, SuperCtrl, d => d.ToggleLauncherCommand.Execute(null)),
        new(Key.S, SuperCtrl, d => d.ToggleQuickCommand.Execute(null)),
        new(Key.C, SuperCtrl, d => d.ToggleCalendarCommand.Execute(null)),
        new(Key.P, SuperCtrl, d => d.TogglePowerMenuCommand.Execute(null)),
        new(Key.L, SuperCtrl, d => d.LockCommand.Execute(null)),
        new(Key.K, SuperCtrl, d => d.OpenShortcuts()),
        new(Key.N, SuperShift, d => d.MoveActiveToOtherScreen()),
        new(Key.D1, SuperShift, d => d.MoveActiveToEnvironment(1)),
        new(Key.D2, SuperShift, d => d.MoveActiveToEnvironment(2)),
        new(Key.D3, SuperShift, d => d.MoveActiveToEnvironment(3)),
        new(Key.D4, SuperShift, d => d.MoveActiveToEnvironment(4)),
        new(Key.D1, Super, d => d.GoToEnvironment(1)),
        new(Key.D2, Super, d => d.GoToEnvironment(2)),
        new(Key.D3, Super, d => d.GoToEnvironment(3)),
        new(Key.D4, Super, d => d.GoToEnvironment(4)),
        new(Key.D5, Super, d => d.GoToEnvironment(5)),
        new(Key.D6, Super, d => d.GoToEnvironment(6)),
    ];

    /// <summary>Taster "meni" ili Shift+F10: otvara ono što i desni klik.</summary>
    public static bool IsMenuKey(KeyEventArgs e) => e.Key == Key.Apps || e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift;

    public static bool IsReserved(Key key, KeyModifiers modifiers)
    {
        // Num Lock i slično ne smeju da menjaju odgovor
        modifiers &= KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta;
        return All.Any(s => s.Key == key && s.Modifiers == modifiers);
    }
}
