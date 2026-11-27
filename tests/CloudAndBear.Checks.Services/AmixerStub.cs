/// <summary>
/// Lažni amixer: isti izvršni fajl, argumenti kao za amixer. Kartica 0 nema kontrolu jačine (HDMI), kartica 1 ima
/// Master. Stanje ("jačina on/off") je u fajlu iz promenljive CAB_AMIXER_STATE, pozivi se dopisuju u isti fajl + ".log".
/// </summary>
public static class AmixerStub
{
    public static bool IsStubCall(string[] args) => args.Length > 0 && (args[0] == "-c" || args[0] == "-M");

    public static int Run(string[] args)
    {
        var state = Environment.GetEnvironmentVariable("CAB_AMIXER_STATE")!;
        File.AppendAllText(state + ".log", string.Join(" ", args) + "\n");

        var rest = args.SkipWhile(a => a is "-M").ToArray();   // -c N sget|sset IME [vrednosti]
        var card = rest[1];
        var verb = rest[2];
        var name = rest[3];

        if (card != "1" || name != "Master" || !File.Exists(state))
        {
            Console.Error.Write($"amixer: Unable to find simple control '{name}',0\n");
            return 1;
        }

        var parts = File.ReadAllText(state).Split(' ');
        var volume = int.Parse(parts[0]);
        var on = parts[1] == "on";

        if (verb == "sset")
        {
            foreach (var value in rest.Skip(4))
            {
                if (value.EndsWith('%')) volume = int.Parse(value[..^1]);
                else if (value == "unmute") on = true;
                else if (value == "toggle") on = !on;
            }

            File.WriteAllText(state, $"{volume} {(on ? "on" : "off")}");
        }

        var flag = on ? "on" : "off";
        Console.Out.Write(
            "Simple mixer control 'Master',0\n" +
            "  Capabilities: pvolume pswitch\n" +
            "  Playback channels: Front Left - Front Right\n" +
            "  Limits: Playback 0 - 87\n" +
            "  Mono:\n" +
            $"  Front Left: Playback 44 [{volume}%] [-20.00dB] [{flag}]\n" +
            $"  Front Right: Playback 44 [{volume}%] [-20.00dB] [{flag}]\n");
        return 0;
    }
}
