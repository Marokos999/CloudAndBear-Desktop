using Avalonia;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Radnje za Super prečice (uzor ML4W): otvaranje programa, fokus po smeru, okruženja i ceo ekran.</summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Super+B: pregledač zakačen u traci (Firefox), ako je instaliran.</summary>
    /// <summary>Super+B: otvara podrazumevani pregledač (korisnikov izbor za veb adrese); ako nije izabran ili nije instaliran, Firefox.</summary>
    public void OpenBrowser() => _ = OpenBrowserAsync();

    public async Task OpenBrowserAsync()
    {
        var chosen = await Services.External.DefaultBrowserAsync();
        var browser = (chosen is null ? null : FindProgram(chosen)) ?? FindProgram("firefox-esr");
        if (browser is not null) Open(browser);
        else Notify("Pregledač nije instaliran (firefox-esr).", record: false);
    }

    /// <summary>
    /// Super+strelica: aktivan postaje najbliži prozor u tom smeru (dx, dy su -1, 0 ili 1). Gleda se sredina prozora;
    /// prozor tačno ispred se bira pre onog sa strane.
    /// </summary>
    public void FocusDirection(int dx, int dy)
    {
        if (ActiveWindow is not { } from) return;

        WindowViewModel? best = null;
        var bestScore = double.MaxValue;
        foreach (var window in Windows)
        {
            if (window == from || window.IsMinimized) continue;

            var delta = window.Center - from.Center;
            var ahead = delta.X * dx + delta.Y * dy;
            if (ahead <= 0) continue;

            var aside = Math.Abs(delta.X * dy - delta.Y * dx);
            var score = ahead + 2 * aside;
            if (score >= bestScore) continue;

            best = window;
            bestScore = score;
        }

        if (best is not null) Activate(best);
    }

    /// <summary>Super+broj: okruženje iz doka po redu (prvo je 1), kao radni prostor u ML4W.</summary>
    public void GoToEnvironment(int number)
    {
        if (number >= 1 && number <= Dock.Environments.Count) Dock.Select(number - 1);
    }

    /// <summary>
    /// Miš iznad prozora (follow_mouse u ML4W): dok su prozori složeni, aktivan postaje onaj iznad kog je pokazivač, bez
    /// klika. Ne radi dok je nešto otvoreno iznad prozora (meni, pokretač, zaključan ekran), da se to ne zatvori.
    /// </summary>
    public void FocusByPointer(WindowViewModel window)
    {
        if (!IsTiling || window.IsActive || window.IsMinimized || IsFlyoutOpen || IsLauncherOpen || IsCovered) return;

        Activate(window);
    }

    /// <summary>Super+F: aktivan prozor preko celog ekrana ili nazad.</summary>
    public void ToggleFullscreenActive()
    {
        if (ActiveWindow is { } window) window.IsFullscreen = !window.IsFullscreen;
    }

    /// <summary>Super+M: aktivan prozor maksimizovan ili nazad (preko celog ekrana ostaje kako jeste).</summary>
    public void ToggleMaximizeActive()
    {
        if (ActiveWindow is { IsFullscreen: false } window) window.IsMaximized = !window.IsMaximized;
    }
}
