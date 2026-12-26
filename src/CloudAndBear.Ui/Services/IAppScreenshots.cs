using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Snimci ekrana programa iz kataloga (centar programa). Slika se preuzima sa servera kataloga tek kad korisnik izabere
/// program, i tada server saznaje samo koja je slika tražena. Jednom preuzeta slika ostaje u kešu.
/// </summary>
public interface IAppScreenshots
{
    /// <returns>Putanja preuzete slike, ili null kad je nema, nema mreže ili slika nije prihvatljiva.</returns>
    Task<string?> GetAsync(string url);
}

/// <summary>Bez snimaka (pregled na PC-u, provere koje ih ne gledaju).</summary>
public sealed class NoAppScreenshots : IAppScreenshots
{
    public Task<string?> GetAsync(string url) => Task.FromResult<string?>(null);
}

/// <summary>Preuzima sliku preko https-a u keš korisnika (<c>~/.cache/cloudandbear/screenshots</c>).</summary>
public sealed class HttpAppScreenshots(string? cacheFolder = null, HttpClient? client = null) : IAppScreenshots
{
    /// <summary>Najveća slika koja se prihvata.</summary>
    public const int MaxBytes = 4_000_000;

    private readonly HttpClient _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    private readonly string _folder = cacheFolder ?? Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } cache ? cache : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"),
        "cloudandbear", "screenshots");

    public async Task<string?> GetAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps) return null;

        var extension = Path.GetExtension(address.AbsolutePath).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp")) return null;

        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..32] + extension;
        var path = Path.Combine(_folder, name);
        try
        {
            if (File.Exists(path)) return path;

            // Katalog stabilnog Debiana pominje slike pod oznakom verzije koje na serveru više nema (provereno u VM
            // 2026-12-26: 404), a ista slika postoji pod novijom oznakom: tada se traži tamo.
            var bytes = await DownloadAsync(address);
            if (bytes is null && await NewerAsync(address) is { } newer) bytes = await DownloadAsync(newer);
            if (bytes is null) return null;

            Directory.CreateDirectory(_folder);
            // prvo u pomoćni fajl: prekinuto preuzimanje ne ostavlja polovičnu sliku u kešu
            var partial = path + ".deo";
            await File.WriteAllBytesAsync(partial, bytes);
            File.Move(partial, path, overwrite: true);
            return path;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<byte[]?> DownloadAsync(Uri address)
    {
        using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes) return null;

        var bytes = await response.Content.ReadAsByteArrayAsync();
        return bytes.Length is 0 or > MaxBytes ? null : bytes;
    }

    private async Task<string?> PageAsync(Uri address)
    {
        using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > IndexBytes) return null;

        var text = await response.Content.ReadAsStringAsync();
        return text.Length > IndexBytes ? null : text;
    }

    private const int IndexBytes = 500_000;

    /// <summary>
    /// Adresa iste slike pod trenutnom oznakom verzije na istom serveru. Adrese su oblika
    /// <c>…/program/OZNAKA/screenshots/slika.png</c>: iz spiska foldera programa se čita oznaka koja postoji, a iz
    /// njenog foldera <c>screenshots</c> ista slika, ili prva slika iste veličine. Null kad se ne nađe.
    /// </summary>
    private async Task<Uri?> NewerAsync(Uri address)
    {
        var parts = address.AbsolutePath.Split('/');
        var at = Array.FindLastIndex(parts, IsStamp);
        if (at < 1 || at != parts.Length - 3 || parts[at + 1] != "screenshots") return null;

        var program = new Uri(address, string.Join("/", parts[..at]) + "/");
        if (await PageAsync(program) is not { } folders) return null;

        var stamp = Links(folders).Select(l => l.TrimEnd('/')).FirstOrDefault(l => IsStamp(l) && l != parts[at]);
        if (stamp is null) return null;

        var shots = new Uri(program, stamp + "/screenshots/");
        if (await PageAsync(shots) is not { } files) return null;

        var names = Links(files).Where(n => IsImageName(n)).ToList();
        var wanted = parts[^1];
        // ista slika; inače prva slika srednje veličine, pa veća, pa izvorna
        var chosen = names.FirstOrDefault(n => n == wanted)
                     ?? names.FirstOrDefault(n => n.StartsWith("image-1_624x", StringComparison.Ordinal))
                     ?? names.FirstOrDefault(n => n.StartsWith("image-1_752x", StringComparison.Ordinal))
                     ?? names.FirstOrDefault(n => n.StartsWith("image-1_orig", StringComparison.Ordinal));
        return chosen is null ? null : new Uri(shots, chosen);
    }

    // oznaka verzije u adresi: 32 heksadecimalne cifre
    private static bool IsStamp(string part) => part.Length == 32 && part.All(char.IsAsciiHexDigitLower);

    // ime slike iz spiska: bez kosih crta i upita, sa poznatim nastavkom
    private static bool IsImageName(string name) =>
        name.Length is > 4 and < 120 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '@')
        && (name.EndsWith(".png", StringComparison.Ordinal) || name.EndsWith(".jpg", StringComparison.Ordinal) || name.EndsWith(".webp", StringComparison.Ordinal));

    /// <summary>Veze sa strane koja lista folder (Apache): vrednosti <c>href</c>, bez upita i apsolutnih putanja.</summary>
    public static IEnumerable<string> Links(string page)
    {
        const string Mark = "href=\"";
        for (var at = page.IndexOf(Mark, StringComparison.Ordinal); at >= 0; at = page.IndexOf(Mark, at + 1, StringComparison.Ordinal))
        {
            var end = page.IndexOf('"', at + Mark.Length);
            if (end < 0) yield break;

            var link = page[(at + Mark.Length)..end];
            if (link.Length > 0 && link[0] is not ('?' or '/') && !link.Contains("://", StringComparison.Ordinal) && !link.Contains("..", StringComparison.Ordinal))
                yield return link;
        }
    }
}
