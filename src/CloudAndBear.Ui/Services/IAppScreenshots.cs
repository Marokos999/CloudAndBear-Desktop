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

            using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes) return null;

            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (bytes.Length is 0 or > MaxBytes) return null;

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
}
