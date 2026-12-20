namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Čitač ekrana (pristupačnost): izgovara kontrolu koja dobije tastaturu, naslov prozora koji postane aktivan i
/// obaveštenja. Uključuje se u Podešavanjima ili sa Super+Alt+S. Ne izgovara ništa dok je ekran zaključan.
/// </summary>
public sealed partial class DesktopViewModel
{
    private string _lastSpoken = "";
    private WindowViewModel? _spokenWindow;

    public bool IsScreenReaderOn => Services.Settings.Current.ScreenReader;

    /// <summary>Super+Alt+S: uključuje ili isključuje čitač i to kaže.</summary>
    public void ToggleScreenReader()
    {
        var on = !IsScreenReaderOn;
        Services.Settings.Update(s => s with { ScreenReader = on });
        if (on) Services.Speech.Speak("Čitač ekrana je uključen.");
        else Services.Speech.Stop();
        Notify(on ? "Čitač ekrana je uključen (Super+Alt+S ga isključuje)." : "Čitač ekrana je isključen.", record: false);
    }

    /// <summary>Izgovara tekst ako je čitač uključen; isto dva puta zaredom se ne ponavlja.</summary>
    public void Say(string text, bool repeat = false)
    {
        if (!IsScreenReaderOn || IsCovered || string.IsNullOrWhiteSpace(text) || (!repeat && text == _lastSpoken)) return;

        _lastSpoken = text;
        Services.Speech.Speak(text);
    }

    // prozor koji je postao aktivan: njegov naslov
    private void SayActiveWindow()
    {
        var active = ActiveWindow;
        if (active == _spokenWindow) return;

        _spokenWindow = active;
        if (active is not null) Say("Prozor " + active.Title, repeat: true);
    }
}
