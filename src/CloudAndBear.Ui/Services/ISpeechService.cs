using System.Diagnostics;

namespace CloudAndBear.Ui.Services;

/// <summary>Izgovaranje teksta (čitač ekrana).</summary>
public interface ISpeechService
{
    /// <summary>Izgovara tekst; novi tekst prekida prethodni.</summary>
    void Speak(string text);

    void Stop();
}

/// <summary>Za pregled i provere: pamti šta bi bilo izgovoreno.</summary>
public sealed class FakeSpeechService : ISpeechService
{
    public List<string> Spoken { get; } = [];

    public int Stops { get; private set; }

    public void Speak(string text) => Spoken.Add(text);

    public void Stop() => Stops++;
}

/// <summary>
/// Govor preko <c>espeak-ng</c> (paket espeak-ng, sa srpskim glasom): svaki tekst je jedan proces, a novi prekida
/// prethodni. Bez programa se ne dešava ništa.
/// </summary>
public sealed class LinuxSpeechService(string program = "/usr/bin/espeak-ng") : ISpeechService
{
    private readonly object _sync = new();
    private Process? _process;

    public bool IsAvailable => File.Exists(program);

    /// <summary>Argumenti za espeak-ng: srpski glas, nešto brži govor, tekst kao poseban argument (ne tumači se).</summary>
    public static IReadOnlyList<string> Arguments(string text) => ["-v", "sr", "-s", "165", "--", text];

    public void Speak(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !IsAvailable) return;

        lock (_sync)
        {
            StopLocked();
            try
            {
                var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
                foreach (var argument in Arguments(text.Length > 400 ? text[..400] : text)) start.ArgumentList.Add(argument);
                _process = Process.Start(start);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Console.Error.WriteLine("Čitač ekrana: " + e.Message);
            }
        }
    }

    public void Stop()
    {
        lock (_sync) StopLocked();
    }

    private void StopLocked()
    {
        try
        {
            if (_process is { HasExited: false } running) running.Kill();
        }
        catch (InvalidOperationException)
        {
        }

        _process?.Dispose();
        _process = null;
    }
}
