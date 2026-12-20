using System.Diagnostics;

namespace CloudAndBear.Ui.Services;

/// <summary>Video snimak ekrana: prima slike ekrana (BGRA) i pravi MP4.</summary>
public interface IScreenRecorder
{
    bool IsRecording { get; }

    /// <summary>Počinje snimak u fajl; vraća tekst greške, a null kad je krenulo.</summary>
    string? Start(string path, int width, int height, int framesPerSecond);

    /// <summary>Sledeća slika, iste veličine kao pri početku.</summary>
    void Write(byte[] bgra);

    /// <summary>Završava fajl; vraća tekst greške, a null kad je video sačuvan.</summary>
    string? Stop();
}

/// <summary>Za pregled na PC-u i provere: broji slike i pravi prazan fajl.</summary>
public sealed class FakeScreenRecorder : IScreenRecorder
{
    private string? _path;

    public bool IsRecording => _path is not null;

    public int Frames { get; private set; }

    public (int Width, int Height, int Fps) Format { get; private set; }

    public string? Problem { get; set; }

    public string? Start(string path, int width, int height, int framesPerSecond)
    {
        if (Problem is not null) return Problem;

        _path = path;
        Frames = 0;
        Format = (width, height, framesPerSecond);
        return null;
    }

    public void Write(byte[] bgra)
    {
        if (IsRecording && bgra.Length == Format.Width * Format.Height * 4) Frames++;
    }

    public string? Stop()
    {
        if (_path is not { } path) return "Snimanje nije u toku.";

        _path = null;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return null;
    }
}

/// <summary>
/// Snimak preko <c>ffmpeg</c>-a: sirove slike idu na njegov ulaz, a on pravi H.264 u MP4 (brzo kodiranje, da ne koči
/// desktop). Neparne mere se dopunjuju do parnih, jer ih H.264 traži.
/// </summary>
public sealed class FfmpegScreenRecorder(string ffmpeg = "ffmpeg") : IScreenRecorder
{
    private Process? _process;
    private Stream? _input;
    private int _frameBytes;

    public bool IsRecording => _process is not null;

    public static IReadOnlyList<string> Arguments(string path, int width, int height, int framesPerSecond) =>
    [
        "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{width}x{height}", "-r", framesPerSecond.ToString(),
        "-i", "-", "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "23", "-pix_fmt", "yuv420p",
        "-movflags", "+faststart", path,
    ];

    public string? Start(string path, int width, int height, int framesPerSecond)
    {
        if (IsRecording) return "Snimanje je već u toku.";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var info = new ProcessStartInfo(ffmpeg) { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var argument in Arguments(path, width, height, framesPerSecond)) info.ArgumentList.Add(argument);
            _process = Process.Start(info);
            if (_process is null) return "Video snimak nije pokrenut.";

            _process.ErrorDataReceived += (_, _) => { };   // greške se ne čuvaju, ali se cev mora prazniti
            _process.BeginErrorReadLine();
            _input = _process.StandardInput.BaseStream;
            _frameBytes = width * height * 4;
            return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            _process = null;
            return "Video snimak nije pokrenut: program ffmpeg nije instaliran.";
        }
    }

    public void Write(byte[] bgra)
    {
        if (_input is null || bgra.Length != _frameBytes) return;

        try
        {
            _input.Write(bgra, 0, bgra.Length);
        }
        catch (IOException)
        {
            _input = null;   // ffmpeg je stao; Stop javlja grešku
        }
    }

    public string? Stop()
    {
        if (_process is not { } process) return "Snimanje nije u toku.";

        var broken = _input is null;
        try
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(15000)) process.Kill();
            return broken || process.ExitCode != 0 ? "Video snimak nije sačuvan (ffmpeg je prijavio grešku)." : null;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            return "Video snimak nije sačuvan.";
        }
        finally
        {
            process.Dispose();
            _process = null;
            _input = null;
        }
    }
}
