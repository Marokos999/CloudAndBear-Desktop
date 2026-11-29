using System.Buffers.Binary;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>Program u arhivi koji se može pokrenuti.</summary>
/// <param name="Path">Putanja unutar arhive (bez zajedničkog gornjeg foldera).</param>
/// <param name="Machine">Arhitektura izvršnog fajla (<c>amd64</c>, <c>arm64</c>...); null za skriptu.</param>
public sealed record ArchiveProgram(string Path, string? Machine = null)
{
    public override string ToString() => Path;
}

/// <summary>Šta je u arhivi i kako bi se instalirala.</summary>
/// <param name="Name">Predlog naziva.</param>
/// <param name="Icon">PNG ikona unutar arhive.</param>
/// <param name="Programs">Ono što se može pokrenuti, najverovatniji prvo.</param>
/// <param name="Terminal">Predlog: program je komanda za terminal.</param>
/// <param name="Root">Zajednički gornji folder arhive (ne ide u instalaciju), ili prazno.</param>
/// <param name="Window">Po čemu se prepoznaju prozori programa (<c>StartupWMClass</c>); bez toga ime programa.</param>
public sealed record ArchiveInfo(
    string File, string Name, string? Icon, IReadOnlyList<ArchiveProgram> Programs, bool Terminal, long Size, string Root,
    string? Window = null);

/// <summary>Program instaliran iz arhive ili AppImage fajla.</summary>
public sealed record InstalledArchive(string Id, string Name, string Folder);

/// <summary>
/// Programi koji stižu kao arhiva (<c>.tar.gz</c>, <c>.tar.xz</c>, <c>.zip</c>...) ili kao AppImage: raspakuju se u
/// <c>~/.local/opt/NAZIV</c>, a <c>.desktop</c> fajl ih dodaje u pokretač; komande dobijaju i vezu u
/// <c>~/.local/bin</c>. Sve je u korisnikovom folderu, pa ne treba lozinka administratora. Uklanja se samo ono što je
/// ovde instalirano.
/// </summary>
public sealed partial class ArchiveInstaller
{
    private const string Marker = "X-CloudAndBear-Folder";
    private const string IdPrefix = "cab-";
    private const int Candidates = 12;

    private const string ZipSuffix = ".zip";
    private const string ImageSuffix = ".appimage";
    private const UnixFileMode Runs = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private static readonly (string Suffix, string? Decompressor)[] Formats =
    [
        (".tar.gz", null), (".tgz", null), (".tar.xz", "xz"), (".txz", "xz"), (".tar.bz2", "bzip2"), (".tbz2", "bzip2"),
        (".tar.zst", "zstd"), (".tar", null),
    ];

    private enum EntryKind
    {
        File,
        Folder,
        HardLink,
        SymbolicLink,
        Other,
    }

    // jedan unos arhive, isti za tar i zip; Mode je null kad ga arhiva ne zna (zip pravljen na Windowsu)
    private sealed record Entry(EntryKind Kind, long Length, UnixFileMode? Mode, string Link, Func<Stream?> Open, bool Zip = false);

    // po ovim fajlovima se prepoznaje izvorni kod (nema gotovog programa)
    private static readonly string[] Sources =
        ["configure", "makefile", "cmakelists.txt", "meson.build", "cargo.toml", "go.mod", "setup.py", "pyproject.toml"];

    private readonly string _apps;
    private readonly string _entries;
    private readonly string _bin;

    /// <param name="home">Kućni folder korisnika.</param>
    /// <param name="dataHome">Folder korisnikovih podataka (<c>XDG_DATA_HOME</c>); bez njega <c>~/.local/share</c>.</param>
    public ArchiveInstaller(string home, string? dataHome = null)
    {
        _apps = Path.Combine(home, ".local", "opt");
        _entries = Path.Combine(string.IsNullOrEmpty(dataHome) ? Path.Combine(home, ".local", "share") : dataHome, "applications");
        _bin = Path.Combine(home, ".local", "bin");
    }

    /// <summary>Da li se fajl instalira ovde (arhiva ili AppImage).</summary>
    public static bool CanInstall(string path) => IsTar(path) || IsZip(path) || IsAppImage(path);

    public static bool IsAppImage(string path) => path.EndsWith(ImageSuffix, StringComparison.OrdinalIgnoreCase);

    private static bool IsTar(string path) => Formats.Any(f => path.EndsWith(f.Suffix, StringComparison.OrdinalIgnoreCase));

    private static bool IsZip(string path) => path.EndsWith(ZipSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Folder u koji bi se instalirao program ovog naziva.</summary>
    public string FolderFor(string name) => Path.Combine(_apps, Slug(name));

    /// <summary>Ime komande u <c>~/.local/bin</c>: ime programa, a za AppImage po nazivu (svaki se zove isto).</summary>
    public static string CommandName(ArchiveProgram program, string name)
    {
        var file = Path.GetFileName(program.Path);
        if (file == "AppRun" || IsAppImage(file)) return Slug(name);

        return file.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ? file[..^3] : file;
    }

    /// <summary>Pročita arhivu bez raspakivanja: šta može da se pokrene, naziv i ikona.</summary>
    public Task<(ArchiveInfo? Info, string? Problem)> InspectAsync(string path, CancellationToken cancel = default) =>
        Task.Run<(ArchiveInfo?, string?)>(() =>
        {
            try
            {
                if (!CanInstall(path) || !File.Exists(path)) return (null, "Fajl nije pronađen.");

                return IsAppImage(path) ? InspectImage(path, cancel) : Inspect(path, cancel);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or ArgumentException
                                          or System.ComponentModel.Win32Exception)
            {
                return (null, $"{(IsAppImage(path) ? "AppImage nije pročitan" : "Arhiva nije pročitana")}: {e.Message}");
            }
        }, cancel);

    /// <summary>
    /// Raspakuje arhivu i dodaje program u pokretač; ranija instalacija istog naziva se zamenjuje. Vraća ime
    /// <c>.desktop</c> fajla (bez nastavka) ili razlog.
    /// </summary>
    public Task<(string? Id, string? Problem)> InstallAsync(ArchiveInfo info, string name, ArchiveProgram program, bool terminal,
        CancellationToken cancel = default) =>
        Task.Run<(string?, string?)>(() =>
        {
            name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (name.Length == 0) return (null, "Upiši naziv programa.");

            var slug = Slug(name);
            var folder = Path.Combine(_apps, slug);
            var staging = Path.Combine(_apps, $".{slug}.novo");
            var old = Path.Combine(_apps, $".{slug}.staro");
            try
            {
                var id = IdPrefix + slug;
                var entry = Path.Combine(_entries, id + ".desktop");
                // folder koji nije od nas (korisnikov) se ne dira
                if (Directory.Exists(folder) && !Installed().Any(i => SamePath(i.Folder, folder)))
                    return (null, $"Folder {folder} već postoji i nije instaliran ovde; izaberi drugi naziv.");

                Delete(staging);
                Delete(old);
                Directory.CreateDirectory(_apps);
                if (IsAppImage(info.File)) Unpack(info.File, staging, cancel);
                else
                {
                    Directory.CreateDirectory(staging);
                    Extract(info, staging, cancel);
                }

                var executable = Path.Combine(staging, program.Path);
                if (!File.Exists(executable)) return (null, $"U arhivi nema fajla {program.Path}.");
                // veza u AppImage fajlu sme da pokazuje bilo gde; program koji pokrećemo mora biti u svom folderu
                if (new FileInfo(executable).ResolveLinkTarget(returnFinalTarget: true) is { } real && !Within(staging, real.FullName))
                    return (null, $"Fajl {program.Path} pokazuje van foldera programa.");
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(executable, File.GetUnixFileMode(executable) | UnixFileMode.UserExecute);

                if (Directory.Exists(folder)) Directory.Move(folder, old);
                Directory.Move(staging, folder);
                Delete(old);

                RemoveCommands(folder);
                var target = Path.GetFullPath(Path.Combine(folder, program.Path));
                if (terminal) AddCommand(target, CommandName(program, name));
                Directory.CreateDirectory(_entries);
                var picture = info.Icon is { } icon ? Path.GetFullPath(Path.Combine(folder, icon)) : null;
                // AppRun očekuje da zna svoj folder; AppImage unutar arhive radi i bez FUSE-a
                string[] environment = IsAppImage(info.File) ? [$"APPDIR={folder}"]
                    : IsAppImage(program.Path) ? ["APPIMAGE_EXTRACT_AND_RUN=1"]
                    : [];
                File.WriteAllText(entry, DesktopEntry(name, target, environment, info.Window, picture, terminal, folder));
                return (id, null);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or ArgumentException
                                          or System.ComponentModel.Win32Exception)
            {
                return (null, $"Instalacija nije uspela: {e.Message}");
            }
            finally
            {
                try
                {
                    Delete(staging);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // ostatak koji se briše pri sledećoj instalaciji istog naziva
                }
            }
        }, cancel);

    /// <summary>Programi instalirani iz arhiva (po nazivu).</summary>
    public IReadOnlyList<InstalledArchive> Installed()
    {
        if (!Directory.Exists(_entries)) return [];

        var found = new List<InstalledArchive>();
        foreach (var file in Directory.EnumerateFiles(_entries, IdPrefix + "*.desktop"))
        {
            try
            {
                var lines = File.ReadAllLines(file);
                string? Value(string key) => lines.FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..];
                // samo folder neposredno u ~/.local/opt: ništa drugo se odavde ne briše
                if (Value(Marker)?.Replace(@"\\", @"\") is { } folder && SamePath(Path.GetDirectoryName(folder) ?? "", _apps))
                    found.Add(new InstalledArchive(Path.GetFileNameWithoutExtension(file), Value("Name") ?? file, folder));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // nečitljiv fajl se preskače
            }
        }

        return found.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Uklanja program instaliran iz arhive; vraća poruku kad ne uspe.</summary>
    public string? Remove(InstalledArchive program)
    {
        if (Installed().FirstOrDefault(i => i.Id == program.Id) is not { } installed) return $"{program.Name} nije instaliran odavde.";

        try
        {
            RemoveCommands(installed.Folder);
            Delete(installed.Folder);
            File.Delete(Path.Combine(_entries, installed.Id + ".desktop"));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{program.Name} nije uklonjen: {e.Message}";
        }
    }

    // ---- čitanje arhive ----

    private static (ArchiveInfo?, string?) Inspect(string path, CancellationToken cancel)
    {
        var files = new List<string>();
        var executables = new List<(string Path, string? Machine)>();
        var images = new List<(string Path, int Width)>();
        var desktops = new List<string>();
        long size = 0;
        Read(path, cancel, (name, entry) =>
        {
            if (entry.Kind != EntryKind.File) return;

            files.Add(name);
            size += entry.Length;
            var file = Path.GetFileName(name);
            // zip često ne pamti pravo izvršavanja, pa se u njemu gleda i sadržaj fajlova bez nastavka
            var runnable = (entry.Mode & Runs) is not (null or 0)
                           || file.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) || IsAppImage(file)
                           || entry.Zip && (entry.Mode is null || !file.Contains('.'));
            // slike i .desktop fajlovi prvo: u arhivama često i oni imaju pravo izvršavanja
            if (file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                var head = Head(entry.Open(), 24);
                if (head.Length == 24) images.Add((name, (int)Math.Min(int.MaxValue, BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(16)))));
            }
            else if (file.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase))
            {
                if (entry.Length < 64 * 1024) desktops.Add(Encoding.UTF8.GetString(Head(entry.Open(), (int)entry.Length)));
            }
            else if (runnable && !Library().IsMatch(file))
            {
                var head = Head(entry.Open(), 20);
                if (head is [0x7F, (byte)'E', (byte)'L', (byte)'F', ..] && head.Length >= 20)
                    executables.Add((name, Machine(BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(18)))));
                else if (head is [(byte)'#', (byte)'!', ..]) executables.Add((name, null));
            }
        });

        if (files.Count == 0) return (null, "Arhiva je prazna.");

        // jedan gornji folder (Postman/..., helm-v3/...) ne ide u instalaciju
        var first = files[0].Split('/')[0];
        var root = files.All(f => f.StartsWith(first + "/", StringComparison.Ordinal)) ? first : "";
        string Inside(string name) => root.Length > 0 ? name[(root.Length + 1)..] : name;

        var archive = BaseName(path);
        var desktop = desktops.Select(d => (Name: Field(d, "Name"), Icon: Field(d, "Icon"))).FirstOrDefault(d => d.Name is not null);
        var name = desktop.Name ?? Clean(root) ?? Clean(archive) ?? "Program";
        var wanted = new[] { Key(name), Key(root), Key(Clean(archive) ?? "") }.Where(k => k.Length > 1).Distinct().ToList();

        // pomoćni programi (sandbox, ažuriranje...) se nude samo kad ništa drugo nema
        var main = executables.Where(e => !Helper().IsMatch(Path.GetFileName(e.Path))).ToList();
        var programs = (main.Count > 0 ? main : executables)
            .Select(e => (Program: new ArchiveProgram(Inside(e.Path), e.Machine), Score: Score(Inside(e.Path), e.Machine, wanted)))
            .OrderByDescending(p => p.Score).ThenBy(p => p.Program.Path, StringComparer.Ordinal)
            .Take(Candidates).Select(p => p.Program).ToList();
        if (programs.Count == 0)
        {
            var source = files.Any(f => Sources.Contains(Path.GetFileName(f).ToLowerInvariant()));
            return (null, source
                ? "Ovo je izvorni kod, a ne gotov program: mora prvo da se prevede (uputstvo je obično u fajlu README)."
                : "U arhivi nema programa za pokretanje (za Linux).");
        }

        // ikona se traži i po imenu programa koji se pokreće (rider.sh i rider.png)
        var icon = Icon(images, [.. wanted, Key(Path.GetFileNameWithoutExtension(programs[0].Path))], desktop.Icon);
        var libraries = files.Any(f => Library().IsMatch(Path.GetFileName(f)));
        var terminal = desktops.Count == 0 && icon is null && !libraries && executables.Count <= 3;
        return (new ArchiveInfo(path, name, icon is null ? null : Inside(icon), programs, terminal, size, root), null);
    }

    // koliko je verovatno da je baš ovo program koji se pokreće
    private static int Score(string path, string? machine, IReadOnlyList<string> wanted)
    {
        var parts = path.Split('/');
        var file = parts[^1];
        var stem = Key(Path.GetFileNameWithoutExtension(file));
        var score = 0;
        if (wanted.Any(w => stem == w)) score += 100;
        else if (wanted.Any(w => stem.Length > 2 && (w.Contains(stem) || stem.Contains(w)))) score += 50;
        if (file == "AppRun" || file.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)) score += 60;
        if (parts.Length == 1) score += 30;
        else if (parts.Length == 2 && parts[0] == "bin") score += 25;
        score -= 5 * (parts.Length - 1);
        if (machine is not null && machine != LinuxSoftwareService.Architecture) score -= 200;
        return score;
    }

    // ikona: ona koju navodi .desktop fajl, pa slika imenom programa, "icon" ili "logo"; oko 128 tačaka je najbolja
    private static string? Icon(IReadOnlyList<(string Path, int Width)> images, IReadOnlyList<string> wanted, string? named)
    {
        int Rank((string Path, int Width) image)
        {
            var stem = Key(Path.GetFileNameWithoutExtension(image.Path));
            if (named is not null && stem == Key(Path.GetFileNameWithoutExtension(named))) return 4;
            if (wanted.Contains(stem)) return 3;
            if (stem.StartsWith("icon", StringComparison.Ordinal) || stem.EndsWith("icon", StringComparison.Ordinal)
                || stem.Contains("logo")) return 2;
            return wanted.Any(w => stem.StartsWith(w, StringComparison.Ordinal)) ? 1 : 0;
        }

        return images.Where(i => i.Width is >= 32 and <= 1024 && Rank(i) > 0)
            .OrderByDescending(Rank).ThenBy(i => Math.Abs(i.Width - 128)).ThenBy(i => i.Path.Length)
            .Select(i => i.Path).FirstOrDefault();
    }

    // ---- raspakivanje ----

    // ništa ne sme da završi van odredišta: ni imenom (..), ni vezom
    private static void Extract(ArchiveInfo info, string destination, CancellationToken cancel)
    {
        var links = new List<(string Path, string Target)>();
        string? Target(string name)
        {
            if (info.Root.Length == 0) return Path.Combine(destination, name);
            return name.StartsWith(info.Root + "/", StringComparison.Ordinal) ? Path.Combine(destination, name[(info.Root.Length + 1)..]) : null;
        }

        Read(info.File, cancel, (name, entry) =>
        {
            if (Target(name) is not { } path) return;

            switch (entry.Kind)
            {
                case EntryKind.Folder:
                    Directory.CreateDirectory(path);
                    break;
                case EntryKind.File:
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using (var output = File.Create(path)) entry.Open()?.CopyTo(output);
                    if (!OperatingSystem.IsWindows())
                        // bez posebnih bitova (setuid...), a vlasnik uvek sme da čita i menja
                        File.SetUnixFileMode(path, ((entry.Mode ?? Guess(path)) & (UnixFileMode)0x1FF) | UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    break;
                case EntryKind.HardLink:
                    if (Safe(entry.Link) is { } source && Target(source) is { } existing && File.Exists(existing))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        File.Copy(existing, path, overwrite: true);
                    }
                    break;
                case EntryKind.SymbolicLink:
                    links.Add((path, entry.Link));   // tek na kraju, da se kroz vezu ništa ne upiše
                    break;
            }
        });

        var made = new List<string>();
        foreach (var (path, target) in links)
        {
            var folder = Path.GetDirectoryName(path)!;
            if (target.Length == 0 || Path.IsPathRooted(target) || !Within(destination, Path.GetFullPath(Path.Combine(folder, target)))
                || PassesLink(destination, folder) || File.Exists(path) || Directory.Exists(path))
                continue;

            Directory.CreateDirectory(folder);
            Link(path, target);
            made.Add(path);
        }

        // veza preko druge veze ipak ne sme da izađe iz foldera (a veze u krug se brišu)
        foreach (var path in made)
        {
            try
            {
                if (new FileInfo(path).ResolveLinkTarget(returnFinalTarget: true) is { } end && !Within(destination, end.FullName))
                    File.Delete(path);
            }
            catch (IOException)
            {
                File.Delete(path);
            }
        }
    }

    private static void Link(string path, string target)
    {
        try
        {
            File.CreateSymbolicLink(path, target);
        }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException)
        {
            // pregled na PC-u bez prava za veze: program na uređaju ih dobija
        }
    }

    private static bool PassesLink(string root, string folder)
    {
        for (var at = folder; at.Length > root.Length; at = Path.GetDirectoryName(at)!)
            if (new DirectoryInfo(at).LinkTarget is not null) return true;

        return false;
    }

    private static bool Within(string root, string path) =>
        Path.GetFullPath(path) is var full && (SamePath(full, root)
            || full.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal));

    private static bool SamePath(string a, string b) =>
        a.Length > 0 && b.Length > 0 && Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)) == Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));

    // ime unosa kao relativna putanja; null za ono što bi izašlo iz foldera
    private static string? Safe(string name)
    {
        var parts = name.Split('/').Where(p => p.Length > 0 && p != ".").ToList();
        return name.StartsWith('/') || name.Contains('\\') || name.Contains(':') && OperatingSystem.IsWindows()
               || parts.Count == 0 || parts.Contains("..")
            ? null
            : string.Join('/', parts);
    }

    // prava za fajl iz arhive koja ih ne pamti: program i skripta se mogu pokrenuti
    private static UnixFileMode Guess(string path)
    {
        using var file = File.OpenRead(path);
        var runs = Head(file, 4) is [0x7F, (byte)'E', (byte)'L', (byte)'F'] or [(byte)'#', (byte)'!', ..];
        return (UnixFileMode)(runs ? 0x1ED : 0x1A4);   // 755 i 644
    }

    // redom kroz unose; zip čita .NET, a stisnutu tar arhivu .NET (gzip) ili sistemski program (xz, bzip2, zstd)
    private static void Read(string path, CancellationToken cancel, Action<string, Entry> visit)
    {
        if (IsZip(path))
        {
            ReadZip(path, cancel, visit);
            return;
        }

        var format = Formats.First(f => path.EndsWith(f.Suffix, StringComparison.OrdinalIgnoreCase));
        using var file = File.OpenRead(path);
        using var process = format.Decompressor is { } program ? Process.Start(new ProcessStartInfo(program, ["-dc", "--", path])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        }) : null;
        using Stream stream = process is not null ? process.StandardOutput.BaseStream
            : format.Suffix is ".tar" ? file
            : new GZipStream(file, CompressionMode.Decompress);
        try
        {
            using var reader = new TarReader(stream, leaveOpen: true);
            while (reader.GetNextEntry() is { } entry)
            {
                cancel.ThrowIfCancellationRequested();
                if (Safe(entry.Name) is not { } name) continue;

                var kind = entry.EntryType switch
                {
                    TarEntryType.RegularFile or TarEntryType.V7RegularFile => EntryKind.File,
                    TarEntryType.Directory => EntryKind.Folder,
                    TarEntryType.HardLink => EntryKind.HardLink,
                    TarEntryType.SymbolicLink => EntryKind.SymbolicLink,
                    _ => EntryKind.Other,
                };
                var link = kind is EntryKind.HardLink or EntryKind.SymbolicLink ? entry.LinkName : "";
                visit(name, new Entry(kind, entry.Length, entry.Mode, link, () => entry.DataStream));
            }

            if (process is null) return;

            // oštećena arhiva se vidi tek po tome kako je program za raspakivanje završio
            stream.CopyTo(Stream.Null);
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidDataException(process.StandardError.ReadToEnd().Trim());
        }
        finally
        {
            if (process is { HasExited: false }) process.Kill();
        }
    }

    private static void ReadZip(string path, CancellationToken cancel, Action<string, Entry> visit)
    {
        using var zip = ZipFile.OpenRead(path);
        // mnogi alati u zip ne upisuju pravo izvršavanja ni za programe: tada se o pravima ne zna ništa
        var marked = zip.Entries.Any(e => ((e.ExternalAttributes >> 16) & 0xF000) is 0 or 0x8000
                                          && ((UnixFileMode)(e.ExternalAttributes >> 16) & Runs) != 0);
        foreach (var entry in zip.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            // neki Windows alati u putanje pišu "\", a macOS dodaje svoj folder sa ostacima
            var raw = entry.FullName.Replace('\\', '/');
            if (Safe(raw) is not { } name || name == "__MACOSX" || name.StartsWith("__MACOSX/", StringComparison.Ordinal)) continue;
            if (entry.IsEncrypted) throw new InvalidDataException("arhiva je zaštićena lozinkom");

            var unix = (entry.ExternalAttributes >> 16) & 0xFFFF;
            var kind = raw.EndsWith('/') ? EntryKind.Folder : (unix & 0xF000) switch
            {
                0 or 0x8000 => EntryKind.File,
                0x4000 => EntryKind.Folder,
                0xA000 => EntryKind.SymbolicLink,
                _ => EntryKind.Other,
            };
            UnixFileMode? mode = marked && (unix & 0x1FF) != 0 ? (UnixFileMode)(unix & 0x1FF) : null;
            var link = "";
            if (kind == EntryKind.SymbolicLink)
            {
                using var target = entry.Open();
                link = Encoding.UTF8.GetString(Head(target, (int)Math.Min(entry.Length, 4096)));
            }

            Stream? data = null;
            visit(name, new Entry(kind, entry.Length, mode, link, () => data ??= entry.Open(), Zip: true));
            data?.Dispose();
        }
    }

    private static byte[] Head(Stream? data, int count)
    {
        if (data is null || count <= 0) return [];

        var buffer = new byte[count];
        var read = data.ReadAtLeast(buffer, count, throwOnEndOfStream: false);
        return read == count ? buffer : buffer[..read];
    }

    // ---- pokretač i komande ----

    private static string DesktopEntry(string name, string program, IReadOnlyList<string> environment, string? window,
        string? icon, bool terminal, string folder)
    {
        // Exec: reč u navodnicima (znakovi " ` $ \ sa kosom crtom), % se udvaja; zatim se \ udvaja kao u svakoj vrednosti
        static string Quote(string word)
        {
            var quoted = new StringBuilder("\"");
            foreach (var c in word)
            {
                if (c is '"' or '`' or '$' or '\\') quoted.Append('\\');
                quoted.Append(c);
                if (c == '%') quoted.Append('%');
            }

            return quoted.Append('"').ToString();
        }

        static string Value(string text) => text.Replace(@"\", @"\\");
        var words = environment.Count > 0 ? ["env", .. environment.Select(Quote), Quote(program)] : new List<string> { Quote(program) };
        var lines = new List<string>
        {
            "[Desktop Entry]", "Type=Application", "Name=" + Value(name), "Exec=" + Value(string.Join(' ', words)) + (terminal ? "" : " %U"),
            "Terminal=" + (terminal ? "true" : "false"),
            "StartupWMClass=" + Value(window ?? Path.GetFileNameWithoutExtension(program)), $"{Marker}={Value(folder)}",
        };
        if (icon is not null) lines.Add("Icon=" + Value(icon));
        return string.Join("\n", lines) + "\n";
    }

    // komanda u ~/.local/bin; tuđa (korisnikova) ista imena se ne diraju
    private void AddCommand(string program, string name)
    {
        var link = Path.Combine(_bin, name);
        if (File.Exists(link) || Directory.Exists(link) || new FileInfo(link).LinkTarget is not null) return;

        Directory.CreateDirectory(_bin);
        Link(link, program);
    }

    private void RemoveCommands(string folder)
    {
        if (!Directory.Exists(_bin)) return;

        foreach (var link in Directory.EnumerateFileSystemEntries(_bin))
            if (new FileInfo(link).LinkTarget is { } target && Within(folder, target)) File.Delete(link);
    }

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    // ---- nazivi ----

    private static string BaseName(string path)
    {
        var file = Path.GetFileName(path);
        var suffix = Formats.Select(f => f.Suffix).Append(ZipSuffix).Append(ImageSuffix)
            .First(s => file.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        return file[..^suffix.Length];
    }

    // "helm-v3.14.0-linux-amd64" → "Helm", "JetBrains Rider-2024.1" → "JetBrains Rider"; null kad ne ostane ništa
    private static string? Clean(string raw)
    {
        var words = raw.Split(['-', '_', ' '], StringSplitOptions.RemoveEmptyEntries)
            .TakeWhile(w => !Version().IsMatch(w)).Where(w => !Platform().IsMatch(w)).ToList();
        if (words.Count == 0) return null;

        var name = string.Join(' ', words);
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    private static string Key(string text) => new(text.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    private static string Slug(string name)
    {
        var plain = name.ToLowerInvariant().Replace("č", "c").Replace("ć", "c").Replace("š", "s").Replace("ž", "z").Replace("đ", "dj");
        var slug = Separators().Replace(plain, "-").Trim('-');
        return slug.Length == 0 ? "program" : slug.Length > 40 ? slug[..40].TrimEnd('-') : slug;
    }

    private static string? Field(string desktop, string key) => desktop.Split('\n')
        .FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..].Trim() is { Length: > 0 } value
        ? value
        : null;

    private static string Machine(ushort code) => code switch { 0x3E => "amd64", 0xB7 => "arm64", 0x03 => "i386", 0x28 => "armhf", _ => "nepoznato" };

    [GeneratedRegex(@"\.so(\.\d+)*$", RegexOptions.IgnoreCase)]
    private static partial Regex Library();

    [GeneratedRegex(@"helper|crash|sandbox|updat|uninstall|install|chromedriver|elevate", RegexOptions.IgnoreCase)]
    private static partial Regex Helper();

    [GeneratedRegex(@"^v?\d+(\.\d+)+.*$|^v\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex Version();

    [GeneratedRegex(@"^(linux|linux64|x86|x64|x86\.64|amd64|arm64|aarch64|64|64bit|gnu|musl|gtk|portable|unknown|tar)$", RegexOptions.IgnoreCase)]
    private static partial Regex Platform();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex Separators();
}
