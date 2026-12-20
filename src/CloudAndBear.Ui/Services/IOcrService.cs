namespace CloudAndBear.Ui.Services;

/// <summary>Čitanje teksta sa slike (snimak ekrana → tekst u međuspremnik).</summary>
public interface IOcrService
{
    bool IsAvailable { get; }

    /// <summary>Tekst sa PNG slike, ili razlog zašto nije pročitan.</summary>
    Task<(string? Text, string? Problem)> ReadAsync(byte[] png);
}

public sealed class FakeOcrService : IOcrService
{
    public bool IsAvailable { get; set; } = true;

    public string Text { get; set; } = "Tekst sa slike";

    /// <summary>Veličina poslednje slike koja je stigla na čitanje.</summary>
    public int LastBytes { get; private set; }

    public Task<(string? Text, string? Problem)> ReadAsync(byte[] png)
    {
        LastBytes = png.Length;
        return Task.FromResult<(string?, string?)>((Text, null));
    }
}

/// <summary>Tesseract (<c>tesseract-ocr</c>): slika ide u privremeni fajl koji čita samo korisnik, tekst se vraća sa izlaza.</summary>
public sealed class TesseractOcrService(string program = "/usr/bin/tesseract") : IOcrService
{
    // jezici koje tražimo ako su instalirani; engleski stiže uz sam paket
    private static readonly string[] Wanted = ["srp_latn", "srp", "eng"];

    public bool IsAvailable => File.Exists(program);

    public async Task<(string? Text, string? Problem)> ReadAsync(byte[] png)
    {
        var folder = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime ? runtime : Path.GetTempPath();
        var file = Path.Combine(folder, $"cab-ocr-{Guid.NewGuid():N}.png");
        try
        {
            await using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                await stream.WriteAsync(png);
            }

            var listed = await ProcessRunner.RunAsync(program, ["--list-langs"], timeoutSeconds: 10);
            var languages = Languages(listed.Output + "\n" + listed.Error);
            string[] args = languages.Length > 0 ? [file, "stdout", "-l", languages] : [file, "stdout"];
            var result = await ProcessRunner.RunAsync(program, args, timeoutSeconds: 60);
            return result.Ok ? (Clean(result.Output), null) : (null, ProcessRunner.FirstLine(result));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return (null, e.Message);
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>Jezici za čitanje ("srp_latn+eng") od onih koje tesseract ima; prazno kad nema nijednog našeg.</summary>
    public static string Languages(string listing)
    {
        var installed = listing.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        return string.Join("+", Wanted.Where(installed.Contains));
    }

    /// <summary>Bez praznih redova na krajevima i znaka za kraj strane.</summary>
    public static string Clean(string text) => text.Replace("\f", "", StringComparison.Ordinal).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
