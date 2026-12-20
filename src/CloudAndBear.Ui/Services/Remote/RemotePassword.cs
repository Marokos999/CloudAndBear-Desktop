namespace CloudAndBear.Ui.Services.Remote;

/// <summary>
/// Lozinka udaljenog desktopa. VNC provera traži samu lozinku (nije dovoljan njen otisak), pa se čuva u posebnom fajlu
/// koji sme da čita samo vlasnik; bez putanje (pregled na PC-u, provere) ostaje u memoriji.
/// </summary>
public sealed class RemotePassword(string? path)
{
    /// <summary>VNC uzima u obzir samo prvih osam znakova lozinke.</summary>
    public const int MaxLength = 8;

    public const int MinLength = 6;

    private string? _memory;

    public bool IsSet => !string.IsNullOrEmpty(Get());

    public string? Get()
    {
        if (path is null) return _memory;

        try
        {
            return File.Exists(path) ? File.ReadAllText(path).TrimEnd('\n') : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Razlog zbog kog lozinka ne valja; null kad valja.</summary>
    public static string? Problem(string password) =>
        password.Length < MinLength ? $"Lozinka mora imati bar {MinLength} znakova."
        : password.Length > MaxLength ? $"VNC koristi najviše {MaxLength} znakova lozinke; skrati je."
        : password.Any(c => c is < ' ' or > '~') ? "Lozinka sme da ima samo slova bez kvačica, cifre i znake sa tastature."
        : null;

    /// <returns>null kad je sačuvana, inače razlog.</returns>
    public string? Set(string password)
    {
        if (Problem(password) is { } problem) return problem;
        if (path is null)
        {
            _memory = password;
            return null;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // fajl prvo dobija prava (samo vlasnik), pa tek onda sadržaj
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                file.Write(System.Text.Encoding.ASCII.GetBytes(password));
            }

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "Lozinka nije sačuvana: " + e.Message;
        }
    }

    public void Clear()
    {
        _memory = null;
        try
        {
            if (path is not null) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
