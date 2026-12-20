using System.Diagnostics;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Sef: šifrovana fascikla u kućnom folderu. Dok je zaključan, fajlovi postoje samo šifrovani; otključan se vidi kao
/// obična fascikla <see cref="Folder"/>. Lozinku zna samo korisnik (zaboravljena lozinka znači izgubljene fajlove).
/// </summary>
public interface IVaultService
{
    /// <summary>Fascikla u kojoj se vide fajlovi dok je sef otključan.</summary>
    string Folder { get; }

    bool IsAvailable { get; }

    bool Exists { get; }

    bool IsOpen { get; }

    /// <summary>Pravi sef sa lozinkom i otključava ga. Vraća opis greške ili null.</summary>
    Task<string?> CreateAsync(string password);

    Task<string?> OpenAsync(string password);

    Task<string?> LockAsync();
}

/// <summary>Izmišljen sef za pregled i provere.</summary>
public sealed class FakeVaultService : IVaultService
{
    private string? _password;

    public string Folder { get; init; } = "/home/korisnik/Sef";

    public bool IsAvailable { get; set; } = true;

    public bool Exists => _password is not null;

    public bool IsOpen { get; private set; }

    public Task<string?> CreateAsync(string password)
    {
        _password = password;
        IsOpen = true;
        return Task.FromResult<string?>(null);
    }

    public Task<string?> OpenAsync(string password)
    {
        if (password != _password) return Task.FromResult<string?>("Lozinka nije tačna.");

        IsOpen = true;
        return Task.FromResult<string?>(null);
    }

    public Task<string?> LockAsync()
    {
        IsOpen = false;
        return Task.FromResult<string?>(null);
    }
}

/// <summary>
/// Sef preko <c>gocryptfs</c> (FUSE, bez administratora): šifrovani fajlovi su u <c>~/.local/share/cloudandbear/sef</c>,
/// a otključani se vide u <c>~/Sef</c>. Lozinka se programu daje na ulaz (nikad kao argument).
/// </summary>
public sealed class LinuxVaultService(string home, string program = "/usr/bin/gocryptfs") : IVaultService
{
    private readonly string _cipher = Path.Combine(home, ".local", "share", "cloudandbear", "sef");

    public string Folder { get; } = Path.Combine(home, "Sef");

    public bool IsAvailable => File.Exists(program);

    public bool Exists => File.Exists(Path.Combine(_cipher, "gocryptfs.conf"));

    public bool IsOpen => IsMounted(Folder, File.Exists("/proc/mounts") ? File.ReadAllText("/proc/mounts") : "");

    /// <summary>Da li je fascikla tačka montiranja (red u /proc/mounts sa njom na drugom mestu; razmak je tamo \040).</summary>
    public static bool IsMounted(string folder, string mounts)
    {
        var escaped = folder.Replace(" ", "\\040");
        return mounts.Split('\n').Any(line => line.Split(' ') is { Length: > 1 } parts && parts[1] == escaped);
    }

    public static IReadOnlyList<string> InitArguments(string cipher) => ["-init", "-q", "--", cipher];

    public static IReadOnlyList<string> MountArguments(string cipher, string folder) => ["-q", "--", cipher, folder];

    public async Task<string?> CreateAsync(string password)
    {
        if (!IsAvailable) return "Program gocryptfs nije instaliran.";
        if (Exists) return "Sef već postoji.";

        Directory.CreateDirectory(_cipher);
        var problem = await RunAsync(program, InitArguments(_cipher), password);
        return problem ?? await OpenAsync(password);
    }

    public async Task<string?> OpenAsync(string password)
    {
        if (!IsAvailable) return "Program gocryptfs nije instaliran.";
        if (!Exists) return "Sef još nije napravljen.";
        if (IsOpen) return null;

        Directory.CreateDirectory(Folder);
        var problem = await RunAsync(program, MountArguments(_cipher, Folder), password);
        return problem is null ? null : problem.Contains("assword", StringComparison.Ordinal) ? "Lozinka nije tačna." : problem;
    }

    public async Task<string?> LockAsync()
    {
        if (!IsOpen) return null;

        var tool = File.Exists("/usr/bin/fusermount3") ? "/usr/bin/fusermount3" : "/usr/bin/fusermount";
        var problem = await RunAsync(tool, ["-u", "--", Folder], null);
        return problem is null ? null : "Sef je zauzet: zatvori programe koji koriste fajlove iz njega.";
    }

    private static async Task<string?> RunAsync(string file, IReadOnlyList<string> arguments, string? input)
    {
        try
        {
            var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            if (input is not null) await process.StandardInput.WriteLineAsync(input);
            process.StandardInput.Close();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return process.ExitCode == 0 ? null : error.Trim() is { Length: > 0 } text ? text : $"Nije uspelo (kod {process.ExitCode}).";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return e.Message;
        }
    }
}
