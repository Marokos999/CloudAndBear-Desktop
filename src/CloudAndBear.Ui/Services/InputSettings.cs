namespace CloudAndBear.Ui.Services;

/// <summary>Pritisak na dodirnoj tabli koja se cela klikće: šta daje desni klik.</summary>
public enum TouchpadClick
{
    /// <summary>Pritisak sa dva prsta je desni, a sa tri srednji klik (kao u Windows-u).</summary>
    Fingers,

    /// <summary>Pritisak u donji desni ugao je desni klik.</summary>
    Corner,
}

/// <summary>Dugme miša koje dodatno radi kao desni klik (na primer kad je desni taster pokvaren).</summary>
public enum ExtraRightClick
{
    None,
    Back,
    Forward,
    Middle,
}

/// <summary>Miš. Brzine su u procentima: pokazivač od -100 (sporo) do 100 (brzo), točkić od 25 do 400.</summary>
/// <param name="LeftHanded">Zamenjeni levi i desni taster.</param>
/// <param name="Acceleration">Brži pokret miša pomera pokazivač dalje.</param>
/// <param name="NaturalScroll">Sadržaj prati točkić (obrnuto od uobičajenog).</param>
/// <param name="DoubleClickMs">Najviše milisekundi između dva klika da bi bili dvoklik (na uređaju, i za dodirnu tablu).</param>
public sealed record MouseSettings(bool LeftHanded = false, int Speed = 0, bool Acceleration = true, bool NaturalScroll = false,
    int ScrollSpeed = 100, ExtraRightClick ExtraRightClick = ExtraRightClick.None, int DoubleClickMs = 500);

/// <summary>Dodirna tabla (touchpad); brzine kao kod miša.</summary>
/// <param name="TapToClick">Dodir je klik: jednim prstom levi, sa dva desni, sa tri srednji.</param>
/// <param name="NaturalScroll">Sadržaj prati prste; podrazumevano uključeno, kao u ML4W (kod miša isključeno).</param>
/// <param name="TapDrag">Dodir pa odmah prevlačenje vuče (prozor, izbor).</param>
/// <param name="DisableWhileTyping">Dok se kuca, slučajni dodiri se ne primaju.</param>
/// <param name="OffWithMouse">Isključena dok je priključen miš.</param>
public sealed record TouchpadSettings(bool Enabled = true, int Speed = 0, bool TapToClick = true, bool TapDrag = true,
    bool NaturalScroll = true, int ScrollSpeed = 100, TouchpadClick Click = TouchpadClick.Fingers,
    bool DisableWhileTyping = true, bool OffWithMouse = false);

/// <summary>Tastatura (raspored se pamti posebno).</summary>
/// <param name="RepeatDelay">Koliko se taster drži pre nego što počne da se ponavlja, u milisekundama.</param>
/// <param name="RepeatRate">Ponavljanja u sekundi.</param>
/// <param name="NumLock">Num Lock je uključen kad se desktop pokrene.</param>
public sealed record InputKeyboardSettings(int RepeatDelay = 500, int RepeatRate = 30, bool NumLock = true);

public static class InputLimits
{
    public const int MinSpeed = -100, MaxSpeed = 100;
    public const int MinScroll = 25, MaxScroll = 400;
    public const int MinDelay = 150, MaxDelay = 1500;
    public const int MinRate = 2, MaxRate = 60;

    public const int MinDoubleClick = 200, MaxDoubleClick = 1000;

    public static MouseSettings Normalize(MouseSettings m) => m with
    {
        Speed = Math.Clamp(m.Speed, MinSpeed, MaxSpeed), ScrollSpeed = Math.Clamp(m.ScrollSpeed, MinScroll, MaxScroll),
        DoubleClickMs = Math.Clamp(m.DoubleClickMs, MinDoubleClick, MaxDoubleClick),
    };

    public static TouchpadSettings Normalize(TouchpadSettings t) => t with
    {
        Speed = Math.Clamp(t.Speed, MinSpeed, MaxSpeed), ScrollSpeed = Math.Clamp(t.ScrollSpeed, MinScroll, MaxScroll),
    };

    public static InputKeyboardSettings Normalize(InputKeyboardSettings k) => k with
    {
        RepeatDelay = Math.Clamp(k.RepeatDelay, MinDelay, MaxDelay), RepeatRate = Math.Clamp(k.RepeatRate, MinRate, MaxRate),
    };
}
