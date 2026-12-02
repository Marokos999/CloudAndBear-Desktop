namespace CloudAndBear.Ui.Services;

/// <summary>Šta radi zatvaranje poklopca laptopa.</summary>
public enum LidAction
{
    /// <summary>Zaključava i prelazi u mirovanje; uz spoljni monitor samo zaključava (laptop je u dok stanici).</summary>
    Suspend,

    /// <summary>Samo zaključava ekran.</summary>
    Lock,

    Nothing,
}

/// <summary>Šta radi taster za napajanje.</summary>
public enum PowerButtonAction
{
    /// <summary>Pita da li da isključi računar.</summary>
    Ask,

    Suspend,

    Nothing,
}

/// <summary>Napajanje i mirovanje. Minuti su od poslednjeg unosa; 0 = nikad.</summary>
/// <param name="ScreenOffMinutes">Posle koliko minuta mirovanja ekran postaje crn (i gasi se pozadinsko svetlo).</param>
/// <param name="SuspendOnBatteryMinutes">Posle koliko minuta računar prelazi u mirovanje dok radi na bateriji.</param>
/// <param name="SuspendOnPowerMinutes">Isto, dok je na struji.</param>
/// <param name="Lid">Zatvaranje poklopca.</param>
/// <param name="Button">Taster za napajanje.</param>
public sealed record PowerSettings(int ScreenOffMinutes = 10, int SuspendOnBatteryMinutes = 30, int SuspendOnPowerMinutes = 0,
    LidAction Lid = LidAction.Suspend, PowerButtonAction Button = PowerButtonAction.Ask)
{
    public const int MaxMinutes = 600;

    public static PowerSettings Normalize(PowerSettings p) => p with
    {
        ScreenOffMinutes = Math.Clamp(p.ScreenOffMinutes, 0, MaxMinutes),
        SuspendOnBatteryMinutes = Math.Clamp(p.SuspendOnBatteryMinutes, 0, MaxMinutes),
        SuspendOnPowerMinutes = Math.Clamp(p.SuspendOnPowerMinutes, 0, MaxMinutes),
        Lid = Enum.IsDefined(p.Lid) ? p.Lid : LidAction.Suspend,
        Button = Enum.IsDefined(p.Button) ? p.Button : PowerButtonAction.Ask,
    };
}
