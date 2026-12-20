using Avalonia.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedan red spiska prečica: tasteri kako se pišu i šta rade.</summary>
/// <param name="Key">Taster u tabeli prečica (za grupu sa strelicama jedna od njih); provere traže da postoji.</param>
public sealed record ShortcutHelp(string Keys, string Text, Key Key, KeyModifiers Modifiers);

public sealed record ShortcutGroup(string Title, IReadOnlyList<ShortcutHelp> Items);

/// <summary>Prozor "Prečice": spisak prečica desktopa po grupama (dugme u bočnoj traci, Super+Ctrl+K).</summary>
public sealed class ShortcutsViewModel : ViewModelBase
{
    private const KeyModifiers Alt = KeyModifiers.Alt;
    private const KeyModifiers Ctrl = KeyModifiers.Control;
    private const KeyModifiers Shift = KeyModifiers.Shift;
    private const KeyModifiers Super = KeyModifiers.Meta;

    public IReadOnlyList<ShortcutGroup> Groups { get; } =
    [
        new("Programi",
        [
            new("Super + Enter", "Terminal", Key.Enter, Super),
            new("Super + B", "Pregledač", Key.B, Super),
            new("Super + E", "Fajlovi", Key.E, Super),
            new("Alt + F1", "Pokretač programa", Key.F1, Alt),
            new("Super + Ctrl + Enter", "Pokretač programa", Key.Enter, Super | Ctrl),
            new("Super + V", "Istorija međuspremnika", Key.V, Super),
            new("Super + P", "Drugi monitor: proširi, dupliraj, samo glavni", Key.P, Super),
            new("Super + Shift + N", "Aktivni prozor na drugi ekran", Key.N, Super | KeyModifiers.Shift),
            new("Super + Alt + S", "Čitač ekrana", Key.S, Super | KeyModifiers.Alt),
            new("Super + Ctrl + K", "Ovaj spisak prečica", Key.K, Super | Ctrl),
        ]),
        new("Prozori",
        [
            new("Alt + Tab", "Sledeći prozor", Key.Tab, Alt),
            new("Alt + Shift + Tab", "Prethodni prozor", Key.Tab, Alt | Shift),
            new("Alt + F4", "Zatvori prozor", Key.F4, Alt),
            new("Super + Q", "Zatvori prozor", Key.Q, Super),
            new("Super + M", "Maksimizuj ili vrati", Key.M, Super),
            new("Super + F", "Ceo ekran", Key.F, Super),
            new("Alt + ↑", "Maksimizuj", Key.Up, Alt),
            new("Alt + ↓", "Vrati ili minimizuj", Key.Down, Alt),
            new("Alt + Shift + strelice", "Pomeri prozor", Key.Left, Alt | Shift),
            new("Alt + Ctrl + strelice", "Promeni veličinu", Key.Left, Alt | Ctrl),
            new("Super + strelice", "Pređi na susedni prozor", Key.Left, Super),
            new("Super + T", "Slaganje prozora", Key.T, Super),
            new("Super + 1 … 6", "Okruženje 1 do 6", Key.D1, Super),
            new("Super + Shift + 1 … 4", "Premesti prozor u okruženje", Key.D1, Super | Shift),
        ]),
        new("Desktop",
        [
            new("Ctrl + Alt + A", "Brza podešavanja", Key.A, Ctrl | Alt),
            new("Ctrl + Alt + N", "Obaveštenja i kalendar", Key.N, Ctrl | Alt),
            new("Ctrl + Alt + P", "Meni napajanja", Key.P, Ctrl | Alt),
            new("Ctrl + Alt + W", "Birač pozadine", Key.W, Ctrl | Alt),
            new("Super + O", "Pregled svih prozora", Key.O, Super),
            new("Super + W", "Pozadine preko celog ekrana", Key.W, Super),
            new("Ctrl + Alt + B", "Sakrij ili prikaži traku i dok", Key.B, Ctrl | Alt),
            new("Ctrl + Alt + L", "Zaključaj ekran", Key.L, Ctrl | Alt),
            new("Ctrl + Alt + Q", "Izlaz u konzolu", Key.Q, Ctrl | Alt),
        ]),
        new("Snimak ekrana",
        [
            new("Print Screen", "Izaberi deo ekrana mišem", Key.Snapshot, KeyModifiers.None),
            new("Shift + Print Screen", "Ceo ekran odmah", Key.Snapshot, Shift),
            new("Alt + Print Screen", "Samo aktivni prozor", Key.Snapshot, Alt),
            new("Super + Print Screen", "Ploča za snimak: izbor, ekran ili prozor, slika ili video", Key.Snapshot, Super),
            new("Ctrl + Shift + Print Screen", "Video snimak ekrana: početak i kraj", Key.Snapshot, Ctrl | Shift),
        ]),
    ];
}
