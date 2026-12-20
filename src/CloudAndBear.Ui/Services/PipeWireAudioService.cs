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
    private const string Sink = "@DEFAULT_AUDIO_SINK@", Source = "@DEFAULT_AUDIO_SOURCE@";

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
        ["set-volume", "-l", "1.5", Sink, (Math.Clamp(percent, 0, IAudioService.MaxBoost) / 100.0).ToString("0.00", CultureInfo.InvariantCulture)],
        ["set-mute", Sink, "0"]);

    public Task<AudioState> ToggleMuteAsync() => ChangeAsync(fallback.ToggleMuteAsync, ["set-mute", Sink, "toggle"]);

    public async Task<AudioState> SelectOutputAsync(int id)
    {
        await RunAsync(["set-default", id.ToString(CultureInfo.InvariantCulture)]);
        return await GetAsync();
    }

    // ---- mikrofon ----

    public async Task<AudioInputState> GetInputAsync()
    {
        var result = await RunAsync(["get-volume", Source]);
        if (result.ExitCode == -1 || Parse(result.Output) is not { } state) return AudioInputState.None;

        var dump = await ProcessRunner.RunAsync(pwDump, ["--no-colors"], timeoutSeconds: 5);
        return new AudioInputState(true, Math.Min(state.Volume, 100), state.Muted)
        {
            Inputs = dump.Ok ? ParseOutputs(dump.Output, "Audio/Source", "default.audio.source") : [],
        };
    }

    public async Task<AudioInputState> SetInputVolumeAsync(int percent)
    {
        await RunAsync(["set-volume", Source, (Math.Clamp(percent, 0, 100) / 100.0).ToString("0.00", CultureInfo.InvariantCulture)]);
        return await GetInputAsync();
    }

    public async Task<AudioInputState> ToggleInputMuteAsync()
    {
        await RunAsync(["set-mute", Source, "toggle"]);
        return await GetInputAsync();
    }

    public async Task<AudioInputState> SelectInputAsync(int id)
    {
        await RunAsync(["set-default", id.ToString(CultureInfo.InvariantCulture)]);
        return await GetInputAsync();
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

        // preko 100 % je pojačanje; više od toga (drugi programi smeju) prikazuje se kao najviše
        return new AudioState(true, (int)Math.Round(Math.Clamp(volume, 0, IAudioService.MaxBoost / 100.0) * 100), match.Groups[2].Success, CanMute: true);
    }

    private async Task<IReadOnlyList<AudioOutput>> ReadOutputsAsync()
    {
        var result = await ProcessRunner.RunAsync(pwDump, ["--no-colors"], timeoutSeconds: 5);
        return result.Ok ? ParseOutputs(result.Output) : [];
    }

    /// <summary>Izlazi (čvorovi "Audio/Sink") iz JSON-a <c>pw-dump</c>-a, po imenu; izabran je podrazumevani.</summary>
    public static IReadOnlyList<AudioOutput> ParseOutputs(string json, string mediaClass = "Audio/Sink", string defaultKey = "default.audio.sink")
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
                        if (Text(entry, "key") == defaultKey) chosen = Text(entry, "value", "name");
                }
                else if (Text(item, "info", "props", "media.class") == mediaClass && item.TryGetProperty("id", out var id))
                {
                    var node = Text(item, "info", "props", "node.name");
                    var name = Text(item, "info", "props", "node.description");
                    sinks.Add((id.GetInt32(), node, name.Length > 0 ? name : node));
                }
            }

            var ordered = sinks.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id).ToList();
            var names = Distinguish(ordered.Select(s => s.Name).ToList());
            return ordered.Select((s, i) => new AudioOutput(s.Id, names[i], s.Node == chosen)).ToList();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    /// <summary>
    /// Izlazi iste kartice imaju ista početna imena ("… Audio Controller Speaker", "… Audio Controller HDMI 1 Output"), pa u
    /// uskom spisku izgledaju isto. Zajednički početak (cele reči) se skida ako izlazi posle toga ostaju različiti i nijedan
    /// ne ostane bez imena; ista imena koja i tada ostanu dobijaju redni broj ("Naziv", "Naziv (2)").
    /// </summary>
    public static IReadOnlyList<string> Distinguish(IReadOnlyList<string> names)
    {
        if (names.Count < 2) return names;

        var words = names.Select(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        var common = 0;
        while (common < words.Min(w => w.Length) - 1 && words.All(w => w[common] == words[0][common])) common++;

        var cut = words.Select(w => string.Join(' ', w.Skip(common))).ToList();
        var result = cut.Distinct(StringComparer.OrdinalIgnoreCase).Count() == cut.Count ? cut : names.ToList();

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < result.Count; i++)
        {
            var count = seen.GetValueOrDefault(result[i]) + 1;
            seen[result[i]] = count;
            if (count > 1) result[i] += $" ({count})";
        }

        return result;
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
