using System.Text;
using System.Text.RegularExpressions;
using CloudAndBear.Ui.Terminal;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Bluetooth preko <c>bluetoothctl</c> (paket bluez; nalog je u grupi <c>bluetooth</c>). Uparivanje vodi razgovor sa
/// programom na pseudo-terminalu, jer on usred posla pita za potvrdu koda ili PIN.
/// </summary>
public sealed partial class LinuxBluetoothService : IBluetoothService
{
    private readonly string _bluetoothctl;
    private readonly string _rfkill;
    private readonly Func<ITerminalSession> _session;

    /// <summary>Koliko najduže traje uparivanje (korisnik ume da kuca kod na tastaturi).</summary>
    public TimeSpan PairTimeout { get; set; } = TimeSpan.FromSeconds(90);

    /// <summary>Koliko se pri uparivanju čeka da se ponovo pojavi uređaj koji je servis u međuvremenu zaboravio.</summary>
    public TimeSpan FindTimeout { get; set; } = TimeSpan.FromSeconds(20);

    public LinuxBluetoothService(string bluetoothctl = "bluetoothctl", string rfkill = "rfkill", Func<ITerminalSession>? session = null)
    {
        _bluetoothctl = bluetoothctl;
        _rfkill = rfkill;
        _session = session ?? (() => new PtyTerminalService().RunPlain(bluetoothctl, "--agent", "KeyboardDisplay"));
    }

    public async Task<BluetoothState> GetAsync()
    {
        var show = await RunAsync(["show"], 5);
        if (show.ExitCode == -1)
            return BluetoothState.Unavailable(show.Error.Contains("nije instaliran") ? "bluez nije instaliran" : "Bluetooth servis ne radi");

        var text = Clean(show.Output);
        if (!text.Contains("Controller ")) return BluetoothState.Unavailable("ovaj računar nema Bluetooth ili ga sistem ne vidi");

        var powered = text.Contains("Powered: yes");
        var all = Devices((await RunAsync(["devices"])).Output);
        var paired = Devices((await RunAsync(["devices", "Paired"])).Output).Keys.ToHashSet();
        var connected = Devices((await RunAsync(["devices", "Connected"])).Output).Keys.ToHashSet();

        // uređaji bez imena (ime im je adresa) su uglavnom tuđi senzori: prikazuju se samo ako su upareni
        var devices = all.Where(d => paired.Contains(d.Key) || !NamelessName().IsMatch(d.Value))
            .Select(d => new BluetoothDevice(d.Key, d.Value, paired.Contains(d.Key), connected.Contains(d.Key)))
            .OrderByDescending(d => d.Connected).ThenByDescending(d => d.Paired)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new BluetoothState(true, powered, devices);
    }

    public async Task<BluetoothResult> SetPowerAsync(bool on)
    {
        var result = await RunAsync(["power", on ? "on" : "off"]);
        if (on && result.ExitCode != -1 && !Outcome(result, "succeeded").Ok)
        {
            // najčešće je isključen prekidačem (rfkill, na laptopu na primer režim letenja), a bluetoothctl tada javlja samo
            // "org.bluez.Error.Failed" (ili "Blocked"): odblokiraj pa probaj ponovo
            await ProcessRunner.RunAsync(_rfkill, ["unblock", "bluetooth"]);
            await Task.Delay(1000);
            result = await RunAsync(["power", "on"]);
        }

        return Outcome(result, "succeeded");
    }

    public async Task<BluetoothResult> ScanAsync(int seconds)
    {
        var result = await RunAsync(["--timeout", seconds.ToString(), "scan", "on"], seconds + 10);
        var text = Clean(result.Output + "\n" + result.Error);
        return result.ExitCode == -1 || text.Contains("Failed to start discovery")
            ? new BluetoothResult(false, Reason(text))
            : new BluetoothResult(true);
    }

    public async Task<BluetoothResult> ConnectAsync(string address) =>
        Outcome(await RunAsync(["connect", address], 40), "Connection successful");

    public async Task<BluetoothResult> DisconnectAsync(string address) =>
        Outcome(await RunAsync(["disconnect", address]), "uccessful");   // "Successful disconnected" ili "Disconnection successful"

    public async Task<BluetoothResult> ForgetAsync(string address) =>
        Outcome(await RunAsync(["remove", address]), "removed");

    public async Task<BluetoothResult> PairAsync(string address, IBluetoothPrompt prompt, CancellationToken cancel = default)
    {
        var paired = await TalkAsync(address, prompt, cancel);
        if (!paired.Ok) return paired;

        await RunAsync(["trust", address]);   // pouzdan uređaj se sledeći put povezuje sam
        var connected = await ConnectAsync(address);
        return connected.Ok ? connected : new BluetoothResult(true, $"Uparen, ali povezivanje nije uspelo: {connected.Message}");
    }

    private async Task<BluetoothResult> TalkAsync(string address, IBluetoothPrompt prompt, CancellationToken cancel)
    {
        ITerminalSession session;
        try
        {
            session = _session();
        }
        catch (Exception e)
        {
            return new BluetoothResult(false, e.Message);
        }

        var output = new StringBuilder();
        var decoder = Encoding.UTF8.GetDecoder();
        using var arrived = new SemaphoreSlim(0);
        var ended = false;
        void Receive(byte[] bytes)
        {
            var chars = new char[bytes.Length + 4];
            lock (output) output.Append(chars, 0, decoder.GetChars(bytes, 0, bytes.Length, chars, 0));
            Signal();
        }
        void Exit(int code)
        {
            ended = true;
            Signal();
        }
        void Signal()
        {
            try { arrived.Release(); } catch (ObjectDisposedException) { /* razgovor je već gotov */ }
        }
        void Send(string line) => session.Write(Encoding.UTF8.GetBytes(line + "\n"));

        session.Output += Receive;
        session.Exited += Exit;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(PairTimeout);
        var searching = false;     // uređaj nije poznat: čeka se da ga traženje ponovo nađe
        try
        {
            session.Start();
            Send("default-agent");
            // pronađen, a neuparen uređaj servis zaboravi posle pola minuta: traženje ga vraća dok se uparuje
            Send("scan on");
            Send("pair " + address);

            var done = 0;          // do kog mesta je izlaz obrađen
            var shownCode = "";
            while (true)
            {
                string text;
                lock (output) text = Clean(output.ToString());

                while (done < text.Length && Question().Match(text, done) is { Success: true } match)
                {
                    done = match.Index + match.Length;
                    if (match.Groups["confirm"].Success)
                        Send(await prompt.ConfirmAsync(match.Groups["confirm"].Value).WaitAsync(limit.Token) ? "yes" : "no");
                    else if (match.Groups["accept"].Success)
                        Send("yes");   // korisnik je sam pokrenuo uparivanje
                    else if (match.Groups["code"].Success)
                    {
                        // tastature javljaju isti kod posle svakog ukucanog znaka
                        if (match.Groups["code"].Value != shownCode) prompt.ShowCode(shownCode = match.Groups["code"].Value);
                    }
                    else if (match.Groups["pin"].Success)
                    {
                        var pin = await prompt.AskPinAsync().WaitAsync(limit.Token);
                        if (pin is null)
                        {
                            Send("");
                            Send("cancel-pairing " + address);
                            return new BluetoothResult(false, "uparivanje otkazano");
                        }

                        Send(pin);
                    }
                    else if (match.Groups["ok"].Success || match.Value.Contains("AlreadyExists"))
                        return new BluetoothResult(true);
                    else if (match.Groups["found"].Success)
                    {
                        if (!searching || match.Groups["found"].Value != address) continue;

                        searching = false;
                        limit.CancelAfter(PairTimeout);
                        Send("pair " + address);
                    }
                    else if (match.Groups["unknown"].Success)
                    {
                        if (match.Groups["unknown"].Value != address) continue;

                        searching = true;
                        limit.CancelAfter(FindTimeout);
                    }
                    else
                        return new BluetoothResult(false, Reason(match.Value));
                }

                if (ended) return new BluetoothResult(false, "bluetoothctl se zatvorio");
                await arrived.WaitAsync(limit.Token);
            }
        }
        catch (OperationCanceledException)
        {
            Send("cancel-pairing " + address);
            return new BluetoothResult(false, cancel.IsCancellationRequested ? "uparivanje otkazano"
                : searching ? Reason("not available") : "uređaj nije odgovorio na vreme");
        }
        finally
        {
            session.Output -= Receive;
            session.Exited -= Exit;
            Send("quit");
            session.Dispose();
        }
    }

    private Task<CommandResult> RunAsync(string[] args, int timeoutSeconds = 20) =>
        ProcessRunner.RunAsync(_bluetoothctl, args, timeoutSeconds);

    private static BluetoothResult Outcome(CommandResult result, string success)
    {
        var text = Clean(result.Output + "\n" + result.Error);
        return result.ExitCode != -1 && text.Contains(success) ? new BluetoothResult(true) : new BluetoothResult(false, Reason(text));
    }

    private static string Reason(string text)
    {
        if (text.Contains("NotReady")) return "Bluetooth je isključen";
        if (text.Contains("Blocked")) return "Bluetooth je blokiran prekidačem (rfkill)";
        if (text.Contains("AuthenticationFailed") || text.Contains("AuthenticationRejected")) return "uparivanje odbijeno ili pogrešan kod";
        if (text.Contains("AuthenticationCanceled")) return "uparivanje otkazano";
        if (text.Contains("AuthenticationTimeout")) return "uređaj nije odgovorio na vreme";
        if (text.Contains("profile-unavailable"))
            return "za ovaj uređaj sistemu nedostaje deo (zvuk preko Bluetooth-a još nije podržan)";
        if (text.Contains("No default controller")) return "ovaj računar nema Bluetooth ili ga sistem ne vidi";
        if (text.Contains("not available")) return "uređaj više nije u dometu, pokreni traženje ponovo";
        if (text.Contains("ConnectionAttemptFailed") || text.Contains("page-timeout") || text.Contains("br-connection"))
            return "uređaj nije dostupan (uključi ga i primakni)";
        if (text.Contains("nije instaliran")) return "bluez nije instaliran";
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.FirstOrDefault(l => l.Contains("Failed")) ?? lines.LastOrDefault() ?? "nepoznata greška";
    }

    private static Dictionary<string, string> Devices(string output)
    {
        var devices = new Dictionary<string, string>();
        foreach (Match m in DeviceLine().Matches(Clean(output))) devices[m.Groups[1].Value] = m.Groups[2].Value.Trim();
        return devices;
    }

    /// <summary>Bez boja i oznaka koje bluetoothctl ubacuje i kad izlaz ide u program.</summary>
    private static string Clean(string text) => Escapes().Replace(text, "");

    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]|\x1B.|[\x01\x02\r]")]
    private static partial Regex Escapes();

    // ispred reda ume da stoji upit programa ("[bluetooth]# "); redovi o promenama ("[CHG] Device ...") se preskaču
    [GeneratedRegex(@"^(?:\[[^\]\n]*\][#>] )?Device ([0-9A-F]{2}(?::[0-9A-F]{2}){5}) (.*)$", RegexOptions.Multiline)]
    private static partial Regex DeviceLine();

    [GeneratedRegex(@"^(?:[0-9A-F]{2}-){5}[0-9A-F]{2}$")]
    private static partial Regex NamelessName();

    [GeneratedRegex(@"Confirm passkey (?<confirm>\d+) \(yes/no\):"
        + @"|(?<accept>(?:Authorize service|Accept pairing)[^\n]*\(yes/no\):)"
        + @"|(?:Passkey|PIN code): (?<code>\d+)(?=\D)"
        + @"|(?<pin>Enter (?:PIN code|passkey)[^\n:]*:)"
        + @"|(?<ok>Pairing successful)"
        + @"|Failed to pair: [^\n]*\n"
        + @"|Device (?<unknown>[0-9A-F:]{17}) not available"
        + @"|\[NEW\] Device (?<found>[0-9A-F:]{17})(?=[^0-9A-F:])"
        + @"|No default controller available")]
    private static partial Regex Question();
}
