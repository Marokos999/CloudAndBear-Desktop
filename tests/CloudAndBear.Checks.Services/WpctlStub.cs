/// <summary>
/// Lažni wpctl i pw-dump (PipeWire): isti izvršni fajl. Stanje je u fajlu iz promenljive CAB_WPCTL_STATE
/// ("jačina;utišano;izabrani-id", ili "nema-veze" i "nema-izlaza"), pozivi se dopisuju u isti fajl + ".log".
/// Ispisi su kao pravi (PipeWire 1.4 na Debianu 13).
/// </summary>
public static class WpctlStub
{
    private static readonly (int Id, string Node, string Description)[] Sinks =
    [
        (55, "alsa_output.pci-0000_00_1f.3.analog-stereo", "Zvučnici laptopa"),
        (71, "bluez_output.00_1B_66.1", "WH-1000XM4"),
    ];

    public static bool IsStubCall(string[] args) =>
        args.Length > 0 && args[0] is "get-volume" or "set-volume" or "set-mute" or "set-default" or "--no-colors";

    public static int Run(string[] args)
    {
        var path = Environment.GetEnvironmentVariable("CAB_WPCTL_STATE")!;
        File.AppendAllText(path + ".log", string.Join(" ", args) + "\n");
        var state = File.ReadAllText(path).Trim();
        Console.Error.WriteLine("W 16:25:30.498900             mod.rt ../src/modules/module-rt.c:330:translate_error: RTKit error");
        if (state == "nema-veze")
        {
            Console.Error.WriteLine("Could not connect to PipeWire");
            return 2;
        }

        if (state == "nema-izlaza")
        {
            Console.Error.WriteLine("Node '@DEFAULT_AUDIO_SINK@' not found");
            return 0;
        }

        var parts = state.Split(';');
        var volume = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        var muted = parts[1] == "1";
        var chosen = int.Parse(parts[2]);
        switch (args[0])
        {
            case "get-volume":
                Console.WriteLine(FormattableString.Invariant($"Volume: {volume:0.00}") + (muted ? " [MUTED]" : ""));
                return 0;
            case "set-volume":
                volume = double.Parse(args[^1], System.Globalization.CultureInfo.InvariantCulture);   // ispred mogu biti "-l 1.5"
                break;
            case "set-mute":
                muted = args[2] == "toggle" ? !muted : args[2] == "1";
                break;
            case "set-default":
                chosen = int.Parse(args[1]);
                break;
            default:
                // pravi pw-dump piše UTF-8 (Windows konzola bi ovde izgubila naša slova)
                using (var output = Console.OpenStandardOutput())
                    output.Write(System.Text.Encoding.UTF8.GetBytes(Dump(Sinks.First(s => s.Id == chosen).Node)));
                return 0;
        }

        File.WriteAllText(path, FormattableString.Invariant($"{volume:0.00};{(muted ? 1 : 0)};{chosen}"));
        return 0;
    }

    private static string Dump(string chosen)
    {
        var nodes = string.Join(",\n", Sinks.Select(s =>
            $$$"""{ "id": {{{s.Id}}}, "type": "PipeWire:Interface:Node", "info": { "props": { "media.class": "Audio/Sink", "node.name": "{{{s.Node}}}", "node.description": "{{{s.Description}}}" } } }"""));
        return $$"""
            [
              { "id": 0, "type": "PipeWire:Interface:Core", "info": { "cookie": 1, "props": {} } },
              { "id": 56, "type": "PipeWire:Interface:Node", "info": { "props": { "media.class": "Audio/Source", "node.name": "mikrofon" } } },
              { "id": 90, "type": "PipeWire:Interface:Node", "info": null },
              { "id": 40, "type": "PipeWire:Interface:Metadata", "props": { "metadata.name": "default" },
                "metadata": [ { "subject": 0, "key": "default.audio.sink", "type": "Spa:String:JSON", "value": { "name": "{{chosen}}" } },
                              { "subject": 0, "key": "default.audio.source", "type": "Spa:String:JSON", "value": { "name": "mikrofon" } } ] },
              { "id": 41, "type": "PipeWire:Interface:Metadata", "props": { "metadata.name": "settings" }, "metadata": [] },
              {{nodes}}
            ]
            """;
    }
}
