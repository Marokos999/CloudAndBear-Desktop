using System.Diagnostics;

namespace CloudAndBear.Ui.Services;

/// <summary>Telefon koji KDE Connect vidi na mreži.</summary>
public sealed record PhoneDevice(string Id, string Name, bool Paired, bool Reachable);

/// <summary>
/// Veza sa telefonom preko KDE Connect-a (uzor: Plasma): uparivanje, ping, zvono da se telefon nađe i slanje fajla.
/// Obaveštenja sa telefona stižu sama, kroz naš server obaveštenja, čim je telefon uparen.
/// </summary>
public interface IPhoneService
{
    bool IsAvailable { get; }

    Task<IReadOnlyList<PhoneDevice>> ListAsync();

    /// <returns>null kad uspe, inače razlog.</returns>
    Task<string?> PairAsync(string id);

    Task<string?> UnpairAsync(string id);

    Task<string?> PingAsync(string id);

    Task<string?> RingAsync(string id);

    Task<string?> SendFileAsync(string id, string path);
}

/// <summary>Izmišljen telefon za pregled i provere.</summary>
public sealed class FakePhoneService : IPhoneService
{
    public bool IsAvailable { get; set; }

    public List<PhoneDevice> Devices { get; } = [];

    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<PhoneDevice>> ListAsync() => Task.FromResult<IReadOnlyList<PhoneDevice>>([.. Devices]);

    public Task<string?> PairAsync(string id) => Change(id, "pair", d => d with { Paired = true });

    public Task<string?> UnpairAsync(string id) => Change(id, "unpair", d => d with { Paired = false });

    public Task<string?> PingAsync(string id) => Change(id, "ping", d => d);

    public Task<string?> RingAsync(string id) => Change(id, "ring", d => d);

    public Task<string?> SendFileAsync(string id, string path) => Change(id, "share " + path, d => d);

    private Task<string?> Change(string id, string what, Func<PhoneDevice, PhoneDevice> change)
    {
        Calls.Add($"{what} {id}");
        var index = Devices.FindIndex(d => d.Id == id);
        if (index < 0) return Task.FromResult<string?>("uređaj nije nađen");

        Devices[index] = change(Devices[index]);
        return Task.FromResult<string?>(null);
    }
}

/// <summary>KDE Connect preko programa <c>kdeconnect-cli</c> (paket <c>kdeconnect</c>; pozadinski deo se sam pokreće).</summary>
public sealed class KdeConnectPhoneService(string program = "/usr/bin/kdeconnect-cli") : IPhoneService
{
    public bool IsAvailable => File.Exists(program);

    /// <summary>Redovi ispisa <c>kdeconnect-cli -l</c>: "- Ime: oznaka (paired and reachable)".</summary>
    public static IReadOnlyList<PhoneDevice> Parse(string output)
    {
        var devices = new List<PhoneDevice>();
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("- ", StringComparison.Ordinal)) continue;

            var open = line.LastIndexOf('(');
            var state = open > 0 && line.EndsWith(')') ? line[(open + 1)..^1] : "";
            var body = (open > 0 ? line[2..open] : line[2..]).Trim();
            var colon = body.LastIndexOf(": ", StringComparison.Ordinal);
            if (colon <= 0) continue;

            var id = body[(colon + 2)..].Trim();
            if (!IsValidId(id)) continue;

            devices.Add(new PhoneDevice(id, body[..colon].Trim(), state.Contains("paired", StringComparison.Ordinal), state.Contains("reachable", StringComparison.Ordinal)));
        }

        return devices;
    }

    /// <summary>Oznaka uređaja ide u naredbu: samo slova, cifre, crtice i donje crte.</summary>
    public static bool IsValidId(string id) => id.Length is > 0 and < 100 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public async Task<IReadOnlyList<PhoneDevice>> ListAsync()
    {
        if (!IsAvailable) return [];

        await RunAsync(["--refresh"]);
        return Parse((await RunAsync(["-l"])).Output);
    }

    public Task<string?> PairAsync(string id) => DeviceAsync(id, "--pair");

    public Task<string?> UnpairAsync(string id) => DeviceAsync(id, "--unpair");

    public Task<string?> PingAsync(string id) => DeviceAsync(id, "--ping");

    public Task<string?> RingAsync(string id) => DeviceAsync(id, "--ring");

    public Task<string?> SendFileAsync(string id, string path) => File.Exists(path) ? DeviceAsync(id, "--share", path) : Task.FromResult<string?>("fajl ne postoji");

    private async Task<string?> DeviceAsync(string id, params string[] action)
    {
        if (!IsAvailable) return "KDE Connect nije instaliran";
        if (!IsValidId(id)) return "neispravna oznaka uređaja";

        var (code, output) = await RunAsync(["-d", id, .. action]);
        return code == 0 ? null : output.Trim().Length > 0 ? output.Trim().Split('\n')[^1] : "naredba nije uspela";
    }

    private async Task<(int Code, string Output)> RunAsync(IReadOnlyList<string> arguments)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return (-1, "nema odgovora");
            }

            var text = await output;
            return (process.ExitCode, process.ExitCode == 0 ? text : text + "\n" + await error);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return (-1, "");
        }
    }
}
