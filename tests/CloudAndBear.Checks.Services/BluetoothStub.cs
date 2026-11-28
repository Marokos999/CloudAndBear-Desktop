using System.Text;
using CloudAndBear.Ui.Terminal;

/// <summary>
/// Lažni bluetoothctl (neinteraktivne naredbe): isti izvršni fajl. Stanje je u fajlu iz promenljive CAB_BT_STATE
/// ("on", "off", "blocked" ili "none"), pozivi se dopisuju u isti fajl + ".log". Lažni rfkill odblokira.
/// </summary>
public static class BluetoothStub
{
    private static readonly string[] Verbs = ["show", "devices", "power", "connect", "disconnect", "remove", "trust", "--timeout", "unblock"];

    public static bool IsStubCall(string[] args) =>
        Environment.GetEnvironmentVariable("CAB_BT_STATE") is not null && args.Length > 0 && Verbs.Contains(args[0]);

    public static int Run(string[] args)
    {
        var file = Environment.GetEnvironmentVariable("CAB_BT_STATE")!;
        File.AppendAllText(file + ".log", string.Join(" ", args) + "\n");
        var state = File.ReadAllText(file);

        string output;
        var code = 0;
        switch (args[0])
        {
            case "show" when state == "none":
                (output, code) = ("No default controller available\n", 1);
                break;
            case "show":
                output = $"Controller AA:BB:CC:00:11:22 (public)\n\tName: cloudandbear\n\tPowered: {(state == "on" ? "yes" : "no")}\n\tPairable: no\n";
                break;
            case "devices":
                output = args.Length == 1
                    ? "Device 11:22:33:44:55:66 Zvučnik\n\u001b[0;94m[bluetooth]\u001b[0m# Device 22:22:33:44:55:66 Miš MX\nDevice 33:22:33:44:55:66 33-22-33-44-55-66\nDevice 44:22:33:44:55:66 44-22-33-44-55-66\nDevice 55:22:33:44:55:66 Abeceda\n"
                    : args[1] == "Paired" ? "Device 22:22:33:44:55:66 Miš MX\nDevice 33:22:33:44:55:66 33-22-33-44-55-66\n"
                    : "Device 22:22:33:44:55:66 Miš MX\n";
                break;
            case "power" when state == "blocked":
                (output, code) = ("Failed to set power on: org.bluez.Error.Failed\n", 1);   // tako javlja pravi bluez 5.82
                break;
            case "power":
                File.WriteAllText(file, args[1]);
                output = $"Changing power {args[1]} succeeded\n";
                break;
            case "unblock":
                File.WriteAllText(file, "off");
                output = "";
                break;
            case "connect" when args[1].StartsWith("11"):
                (output, code) = ("Attempting to connect to 11:22:33:44:55:66\nFailed to connect: org.bluez.Error.Failed br-connection-profile-unavailable\n", 1);
                break;
            case "connect":
                output = $"Attempting to connect to {args[1]}\n[CHG] Device {args[1]} Connected: yes\nConnection successful\n";
                break;
            case "disconnect":
                output = "Successful disconnected\n";
                break;
            case "remove":
                output = "Device has been removed\n";
                break;
            case "trust":
                output = $"Changing {args[1]} trust succeeded\n";
                break;
            default:
                output = "Discovery started\n";
                break;
        }

        using var stdout = Console.OpenStandardOutput();
        stdout.Write(Encoding.UTF8.GetBytes(output));
        return code;
    }
}

/// <summary>Korisnik pri uparivanju: pamti pitanja i odgovara zadatim vrednostima.</summary>
public sealed class Prompts : CloudAndBear.Ui.Services.IBluetoothPrompt
{
    public bool Answer { get; init; }

    public string? Pin { get; init; }

    public List<string> Log { get; } = [];

    public void ShowCode(string code) => Log.Add("code " + code);

    public Task<bool> ConfirmAsync(string code)
    {
        Log.Add("confirm " + code);
        return Task.FromResult(Answer);
    }

    public Task<string?> AskPinAsync()
    {
        Log.Add("pin");
        return Task.FromResult(Pin);
    }
}

/// <summary>
/// Razgovor sa bluetoothctl-om pri uparivanju: na svaki upisani red odgovara zadatim delovima izlaza (i bez novog reda,
/// kao pravo pitanje), da se proveri da servis odgovara na pitanja.
/// </summary>
public sealed class ScriptedSession(Func<string, string[]> answers) : ITerminalSession
{
    public List<string> Written { get; } = [];

    public bool Disposed { get; private set; }

    public event Action<byte[]>? Output;

    public event Action<int>? Exited;

    public void Start() => Output?.Invoke("\u001b[0;94m[bluetooth]\u001b[0m# "u8.ToArray());

    public void Write(ReadOnlySpan<byte> data)
    {
        var line = Encoding.UTF8.GetString(data).TrimEnd('\n');
        Written.Add(line);
        var parts = answers(line);
        if (parts.Length == 0) return;

        _ = Task.Run(async () =>
        {
            foreach (var part in parts)
            {
                await Task.Delay(10);
                if (part == "<kraj>") Exited?.Invoke(1);
                else Output?.Invoke(Encoding.UTF8.GetBytes(part));
            }
        });
    }

    public void Resize(int cols, int rows)
    {
    }

    public void Dispose() => Disposed = true;
}
