using System.Globalization;
using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Zvuk preko ALSA-e (amixer iz paketa alsa-utils), bez zvučnog servera. Bira prvu karticu koja ima kontrolu jačine
/// (Master, pa PCM, Speaker, Headphone; laptop može da ima i karticu samo za HDMI). "-M" daje jačinu po uhu, kao
/// alsamixer. Nalog mora da bude u grupi audio.
/// </summary>
public sealed partial class AlsaAudioService : IAudioService
{
    private static readonly string[] ControlNames = ["Master", "PCM", "Speaker", "Headphone"];

    private readonly string _amixer;
    private readonly string _cards;
    private (int Card, string Name)? _control;

    /// <param name="amixer">Program (test zadaje svoj).</param>
    /// <param name="cards">Spisak kartica jezgra.</param>
    public AlsaAudioService(string amixer = "amixer", string cards = "/proc/asound/cards")
    {
        _amixer = amixer;
        _cards = cards;
    }

    public Task<AudioState> GetAsync() => CallAsync("sget");

    // "unmute" uz jačinu: pomeranje klizača vraća zvuk (bez prekidača ga amixer zanemaruje)
    public Task<AudioState> SetVolumeAsync(int percent) =>
        CallAsync("sset", Math.Clamp(percent, 0, 100).ToString(CultureInfo.InvariantCulture) + "%", "unmute");

    public async Task<AudioState> ToggleMuteAsync()
    {
        var state = await GetAsync();
        return state is { Available: true, CanMute: true } ? await CallAsync("sset", "toggle") : state;
    }

    // Pronalazi kontrolu (jednom, i ponovo kad nestane), pa zove amixer i čita stanje iz njegovog ispisa.
    private async Task<AudioState> CallAsync(string verb, params string[] values)
    {
        if (_control is null)
        {
            var problem = await FindAsync();
            if (problem is not null) return AudioState.Unavailable(problem);
        }

        var (card, name) = _control!.Value;
        var args = new List<string> { "-M", "-c", card.ToString(CultureInfo.InvariantCulture), verb, name };
        args.AddRange(values);

        var result = await ProcessRunner.RunAsync(_amixer, args, timeoutSeconds: 5);
        var state = result.Ok ? Parse(result.Output) : null;
        if (state is not null) return state;

        _control = null;   // kartica je nestala (USB zvuk): sledeći put se traži ponovo
        return AudioState.Unavailable(result.Ok ? "amixer nije javio jačinu" : ProcessRunner.FirstLine(result));
    }

    /// <summary>Vraća null kad je kontrola nađena, inače zašto nije.</summary>
    private async Task<string?> FindAsync()
    {
        var cards = ReadCards();
        if (cards.Count == 0) return "nema zvučne kartice";

        foreach (var card in cards)
        foreach (var name in ControlNames)
        {
            var result = await ProcessRunner.RunAsync(_amixer, ["-c", card.ToString(CultureInfo.InvariantCulture), "sget", name], timeoutSeconds: 5);
            if (result.ExitCode == -1) return $"{result.Error} (paket alsa-utils)";
            if (result.Ok && result.Output.Contains("pvolume", StringComparison.Ordinal))
            {
                _control = (card, name);
                return null;
            }
        }

        return "nijedna zvučna kartica nema kontrolu jačine";
    }

    private List<int> ReadCards()
    {
        try
        {
            // " 0 [PCH            ]: HDA-Intel - HDA Intel PCH"
            return File.ReadAllLines(_cards)
                .Select(line => CardLine().Match(line))
                .Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Čita ispis "amixer sget/sset": redovi "Front Left: Playback 52 [80%] [-10.00dB] [on]". Jačina je najveća po
    /// kanalima; utišano je kad su svi prekidači "off". null = u ispisu nema jačine za reprodukciju.
    /// </summary>
    public static AudioState? Parse(string output)
    {
        var volumes = new List<int>();
        var switches = new List<bool>();

        foreach (var line in output.Split('\n'))
        {
            if (!line.Contains("Playback", StringComparison.Ordinal)) continue;

            var percent = Percent().Match(line);
            if (percent.Success) volumes.Add(int.Parse(percent.Groups[1].Value, CultureInfo.InvariantCulture));

            var on = Switch().Match(line);
            if (on.Success) switches.Add(on.Groups[1].Value == "on");
        }

        if (volumes.Count == 0) return null;

        var canMute = switches.Count > 0;
        return new AudioState(true, volumes.Max(), canMute && switches.All(s => !s), canMute);
    }

    [GeneratedRegex(@"^\s*(\d+)\s+\[")]
    private static partial Regex CardLine();

    [GeneratedRegex(@"\[(\d+)%\]")]
    private static partial Regex Percent();

    [GeneratedRegex(@"\[(on|off)\]")]
    private static partial Regex Switch();
}
