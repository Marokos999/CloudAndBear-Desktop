using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Zvuk preko PipeWire-a: jačina i izbor izlaza sa <c>wpctl</c> (paket wireplumber), spisak izlaza sa <c>pw-dump</c>.
/// Tako klizač menja isto ono što čuju programi, i radi i za Bluetooth slušalice. Kad PipeWire nije instaliran ili ne
/// radi, koristi se <paramref name="fallback"/> (ALSA).
/// </summary>
public sealed partial class PipeWireAudioService(IAudioService fallback, string wpctl = "wpctl", string pwDump = "pw-dump") : IAudioService
{
    private const string Sink = "@DEFAULT_AUDIO_SINK@";

    private IReadOnlyList<AudioOutput> _outputs = [];

    public async Task<AudioState> GetAsync()
    {
        var state = await ReadAsync();
        if (state is null) return await fallback.GetAsync();

        _outputs = await ReadOutputsAsync();
        return state with { Outputs = _outputs };
    }

    // pomeranje klizača vraća utišan zvuk
    public Task<AudioState> SetVolumeAsync(int percent) => ChangeAsync(
        () => fallback.SetVolumeAsync(percent),
        ["set-volume", Sink, (Math.Clamp(percent, 0, 100) / 100.0).ToString("0.00", CultureInfo.InvariantCulture)],
        ["set-mute", Sink, "0"]);

    public Task<AudioState> ToggleMuteAsync() => ChangeAsync(fallback.ToggleMuteAsync, ["set-mute", Sink, "toggle"]);

    public async Task<AudioState> SelectOutputAsync(int id)
    {
        await RunAsync(["set-default", id.ToString(CultureInfo.InvariantCulture)]);
        return await GetAsync();
    }

    // spisak izlaza se pri promeni jačine ne čita ponovo (klizač zove često)
    private async Task<AudioState> ChangeAsync(Func<Task<AudioState>> otherwise, params string[][] commands)
    {
        if (await ReadAsync() is not { } before) return await otherwise();
        if (!before.Available) return before;

        foreach (var command in commands) await RunAsync(command);
        return await ReadAsync() is { } after ? after with { Outputs = _outputs } : await otherwise();
    }

    private Task<CommandResult> RunAsync(IEnumerable<string> args) => ProcessRunner.RunAsync(wpctl, args, timeoutSeconds: 5);

    /// <summary>Stanje podrazumevanog izlaza; null kad PipeWire nije dostupan.</summary>
    private async Task<AudioState?> ReadAsync()
    {
        var result = await RunAsync(["get-volume", Sink]);
        if (result.ExitCode == -1 || result.Error.Contains("Could not connect", StringComparison.Ordinal)) return null;

        // wpctl i za nepoznat izlaz vraća uspeh, pa se gleda samo ispis
        return Parse(result.Output) ?? AudioState.Unavailable("nema zvučnog izlaza");
    }

    /// <summary>Čita ispis "wpctl get-volume": "Volume: 0.35" ili "Volume: 0.35 [MUTED]". null kad ispis nije takav.</summary>
    public static AudioState? Parse(string output)
    {
        var match = VolumeLine().Match(output);
        if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume)) return null;

        // drugi programi smeju i iznad 100 %
        return new AudioState(true, (int)Math.Round(Math.Clamp(volume, 0, 1) * 100), match.Groups[2].Success, CanMute: true);
    }

    private async Task<IReadOnlyList<AudioOutput>> ReadOutputsAsync()
    {
        var result = await ProcessRunner.RunAsync(pwDump, ["--no-colors"], timeoutSeconds: 5);
        return result.Ok ? ParseOutputs(result.Output) : [];
    }

    /// <summary>Izlazi (čvorovi "Audio/Sink") iz JSON-a <c>pw-dump</c>-a, po imenu; izabran je podrazumevani.</summary>
    public static IReadOnlyList<AudioOutput> ParseOutputs(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var sinks = new List<(int Id, string Node, string Name)>();
            var chosen = "";
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("metadata", out var entries) && Text(item, "props", "metadata.name") == "default")
                {
                    foreach (var entry in entries.EnumerateArray())
                        if (Text(entry, "key") == "default.audio.sink") chosen = Text(entry, "value", "name");
                }
                else if (Text(item, "info", "props", "media.class") == "Audio/Sink" && item.TryGetProperty("id", out var id))
                {
                    var node = Text(item, "info", "props", "node.name");
                    var name = Text(item, "info", "props", "node.description");
                    sinks.Add((id.GetInt32(), node, name.Length > 0 ? name : node));
                }
            }

            return sinks.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id)
                .Select(s => new AudioOutput(s.Id, s.Name, s.Node == chosen)).ToList();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    private static string Text(JsonElement element, params string[] path)
    {
        foreach (var name in path)
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
                return "";

        return element.ValueKind == JsonValueKind.String ? element.GetString()! : "";
    }

    [GeneratedRegex(@"^Volume:\s*(\d+(?:\.\d+)?)(\s*\[MUTED\])?", RegexOptions.Multiline)]
    private static partial Regex VolumeLine();
}
