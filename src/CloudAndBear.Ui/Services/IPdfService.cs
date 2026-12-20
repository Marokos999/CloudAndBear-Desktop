using System.Diagnostics;
using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>Čitanje PDF-a: broj strana i slika jedne strane.</summary>
public interface IPdfService
{
    bool IsAvailable { get; }

    /// <returns>Broj strana; 0 kad fajl ne može da se pročita.</returns>
    Task<int> PageCountAsync(string path);

    /// <returns>PNG strane (prva je 1), ili null kad crtanje nije uspelo.</returns>
    Task<byte[]?> RenderAsync(string path, int page, int dpi);
}

/// <summary>Izmišljen PDF za pregled i provere: zadat broj strana i slika koju vraća za svaku.</summary>
public sealed class FakePdfService : IPdfService
{
    public bool IsAvailable { get; set; } = true;

    public int Pages { get; set; }

    public byte[]? Image { get; set; }

    public List<(int Page, int Dpi)> Rendered { get; } = [];

    public Task<int> PageCountAsync(string path) => Task.FromResult(Pages);

    public Task<byte[]?> RenderAsync(string path, int page, int dpi)
    {
        Rendered.Add((page, dpi));
        return Task.FromResult(Image);
    }
}

/// <summary>PDF preko poppler-utils: <c>pdfinfo</c> daje broj strana, a <c>pdftoppm</c> crta stranu u PNG.</summary>
public sealed class PopplerPdfService(string pdfinfo = "/usr/bin/pdfinfo", string pdftoppm = "/usr/bin/pdftoppm") : IPdfService
{
    public bool IsAvailable => File.Exists(pdfinfo) && File.Exists(pdftoppm);

    /// <summary>Broj strana iz ispisa <c>pdfinfo</c> (red "Pages: 12"); 0 kad ga nema.</summary>
    public static int ParsePages(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            if (line.StartsWith("Pages:", StringComparison.Ordinal)
                && int.TryParse(line["Pages:".Length..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var pages)) return pages;
        }

        return 0;
    }

    public static IReadOnlyList<string> RenderArguments(string path, int page, int dpi, string output) =>
    [
        "-png", "-singlefile", "-r", dpi.ToString(CultureInfo.InvariantCulture), "-f", page.ToString(CultureInfo.InvariantCulture),
        "-l", page.ToString(CultureInfo.InvariantCulture), "--", path, output,
    ];

    public async Task<int> PageCountAsync(string path)
    {
        var (code, output) = await RunAsync(pdfinfo, ["--", path]);
        return code == 0 ? ParsePages(output) : 0;
    }

    public async Task<byte[]?> RenderAsync(string path, int page, int dpi)
    {
        var prefix = Path.Combine(Path.GetTempPath(), "cab-pdf-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (code, _) = await RunAsync(pdftoppm, RenderArguments(path, page, dpi, prefix));
            return code == 0 && File.Exists(prefix + ".png") ? await File.ReadAllBytesAsync(prefix + ".png") : null;
        }
        finally
        {
            try
            {
                File.Delete(prefix + ".png");
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<(int Code, string Output)> RunAsync(string file, IReadOnlyList<string> arguments)
    {
        try
        {
            var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            await error;
            return (process.ExitCode, await output);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return (-1, "");
        }
    }
}
