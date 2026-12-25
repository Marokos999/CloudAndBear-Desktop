using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Fajlovi preko .NET-a. Korpa je po pravilima freedesktop-a (<c>~/.local/share/Trash</c>, uz zapis odakle je fajl),
/// pa je dele i drugi programi. Veze (symlink) se brišu i kopiraju kao veze, njihov cilj se ne dira.
/// </summary>
public sealed class FileService : IFileService
{
    private readonly string? _media;

    /// <param name="home">Kućni folder korisnika.</param>
    /// <param name="media">Folder u kome se pojavljuju montirani prenosivi diskovi (/media/NALOG).</param>
    public FileService(string home, string? media = null)
    {
        Home = Path.GetFullPath(home);
        _media = media;
        Trash = Path.Combine(Home, ".local", "share", "Trash", "files");
    }

    public string Home { get; }

    public string Trash { get; }

    private string TrashInfo => Path.Combine(Path.GetDirectoryName(Trash)!, "info");

    public IReadOnlyList<Place> Places()
    {
        var places = new List<Place> { new("Moji fajlovi", Home) };
        foreach (var (folder, name) in new[] { ("Documents", "Dokumenta"), ("Downloads", "Preuzimanja"), ("Pictures", "Slike") })
        {
            var path = Path.Combine(Home, folder);
            if (Directory.Exists(path)) places.Add(new Place(name, path));
        }

        try
        {
            if (_media is not null && Directory.Exists(_media))
                places.AddRange(Directory.GetDirectories(_media).Order(StringComparer.OrdinalIgnoreCase)
                    .Select(d => new Place("Disk: " + Path.GetFileName(d), d)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // disk je upravo izvučen
        }

        places.Add(new Place("Ceo računar", Path.GetPathRoot(Home)!));
        places.Add(new Place("Korpa", Trash));
        return places;
    }

    public Task<FileListing> ListAsync(string path) => Task.Run(() =>
    {
        try
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists)
            {
                if (SamePath(path, Trash)) return new FileListing([]);   // korpa još nije napravljena
                return new FileListing([], "Fascikla ne postoji (disk je možda izvučen).");
            }

            var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
            var entries = folder.EnumerateFileSystemInfos("*", options).Select(Entry)
                .OrderByDescending(e => e.IsDirectory)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(e => e.Name, StringComparer.Ordinal)
                .ToList();
            return new FileListing(entries);
        }
        catch (UnauthorizedAccessException)
        {
            return new FileListing([], "Nemaš pristup ovoj fascikli.");
        }
        catch (IOException e)
        {
            return new FileListing([], e.Message);
        }
    });

    public IDisposable? Watch(string path, Action changed)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            if (!Directory.Exists(path)) return null;

            // na Linuxu ide preko inotify-a; podfolderi se ne prate (spisak pokazuje samo ovaj folder)
            watcher = new FileSystemWatcher(path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Created += (_, _) => changed();
            watcher.Deleted += (_, _) => changed();
            watcher.Changed += (_, _) => changed();
            watcher.Renamed += (_, _) => changed();
            watcher.Error += (_, _) => changed();   // događaji su izgubljeni (previše izmena odjednom): folder se čita iznova
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            // nema više mesta za praćenje (fs.inotify.max_user_watches) ili folder upravo nestao: ostaje čitanje na 3 sekunde
            watcher?.Dispose();
            return null;
        }
    }

    private static FileEntry Entry(FileSystemInfo info)
    {
        var isLink = info.LinkTarget is not null;
        // veza ka folderu se otvara kao folder
        var isDirectory = info is DirectoryInfo || (isLink && Directory.Exists(info.FullName));
        long size = 0;
        var modified = DateTime.MinValue;
        try
        {
            if (info is FileInfo { Exists: true } file) size = file.Length;
            modified = info.LastWriteTime;
        }
        catch (IOException)
        {
            // veza koja ne vodi nikud
        }

        return new FileEntry(info.Name, info.FullName, isDirectory, size, modified, isLink);
    }

    public Task<string?> CreateFolderAsync(string parent, string name) => Do(() =>
    {
        if (Invalid(name) is { } problem) return problem;
        var path = Path.Combine(parent, name);
        if (Exists(path)) return $"'{name}' već postoji.";

        Directory.CreateDirectory(path);
        return null;
    });

    public Task<string?> RenameAsync(string path, string name) => Do(() =>
    {
        if (Invalid(name) is { } problem) return problem;
        var target = Path.Combine(Path.GetDirectoryName(path)!, name);
        if (SamePath(path, target) && path == target) return null;
        if (Exists(target) && !SamePath(path, target)) return $"'{name}' već postoji.";

        Move(path, target);
        return null;
    });

    public Task<string?> TransferAsync(IReadOnlyList<string> sources, string folder, bool move, CancellationToken cancel = default) => Do(() =>
    {
        foreach (var source in sources)
        {
            cancel.ThrowIfCancellationRequested();
            if (!Exists(source)) return $"'{Path.GetFileName(source)}' više ne postoji.";
            if (IsInside(folder, source)) return "Fascikla ne može u samu sebe.";
            if (move && SamePath(Path.GetDirectoryName(source)!, folder)) continue;   // već je tu

            var target = Free(Path.Combine(folder, Path.GetFileName(source)));
            if (move)
            {
                if (!TryRename(source, target))
                {
                    // drugi disk: kopiraj, pa tek posle uspešnog kopiranja obriši izvor
                    CopyTree(source, target, cancel);
                    Remove(source);
                }
            }
            else CopyTree(source, target, cancel);
        }

        return null;
    });

    public Task<string?> TrashAsync(string path) => Do(() =>
    {
        if (IsInside(Trash, path) || IsInside(path, Trash)) return "Ovo je korpa ili deo nje.";

        Directory.CreateDirectory(Trash);
        Directory.CreateDirectory(TrashInfo);
        var target = Free(Path.Combine(Trash, Path.GetFileName(path)));
        var info = Path.Combine(TrashInfo, Path.GetFileName(target) + ".trashinfo");
        File.WriteAllText(info, $"[Trash Info]\nPath={Uri.EscapeDataString(path).Replace("%2F", "/")}\n"
                                + $"DeletionDate={DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\n");
        if (TryRename(path, target)) return null;

        File.Delete(info);
        return "Fajl je na drugom disku, pa ne može u korpu. Može samo trajno da se obriše.";
    });

    public Task<string?> RestoreAsync(string trashedPath) => Do(() =>
    {
        var info = Path.Combine(TrashInfo, Path.GetFileName(trashedPath) + ".trashinfo");
        if (!SamePath(Path.GetDirectoryName(trashedPath)!, Trash) || !File.Exists(info)) return "Nije poznato odakle je ovaj fajl.";

        var line = File.ReadLines(info).FirstOrDefault(l => l.StartsWith("Path=", StringComparison.Ordinal));
        if (line is null) return "Nije poznato odakle je ovaj fajl.";

        var original = Uri.UnescapeDataString(line[5..]);
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        var target = Free(original);
        Move(trashedPath, target);
        File.Delete(info);
        return null;
    });

    public Task<string?> EmptyTrashAsync() => Do(() =>
    {
        if (Directory.Exists(Trash))
            foreach (var entry in new DirectoryInfo(Trash).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
                Remove(entry.FullName);
        if (Directory.Exists(TrashInfo))
            foreach (var file in Directory.GetFiles(TrashInfo)) File.Delete(file);
        return null;
    });

    public Task<string?> DeleteAsync(string path) => Do(() =>
    {
        if (SamePath(path, Home) || IsInside(Home, path)) return "Kućni folder se ne briše.";

        Remove(path);
        if (SamePath(Path.GetDirectoryName(path)!, Trash))
            File.Delete(Path.Combine(TrashInfo, Path.GetFileName(path) + ".trashinfo"));
        return null;
    });

    // ---- pomoćno ----

    private static Task<string?> Do(Func<string?> work) => Task.Run(() =>
    {
        try
        {
            return work();
        }
        catch (OperationCanceledException)
        {
            return "Radnja je prekinuta.";
        }
        catch (UnauthorizedAccessException)
        {
            return "Nemaš dozvolu za ovo.";
        }
        catch (IOException e)
        {
            return e.Message;
        }
    });

    private static string? Invalid(string name) =>
        name.Trim().Length == 0 || name is "." or ".." || name.IndexOfAny(['/', '\\', '\0']) >= 0
            ? "Ime ne sme biti prazno niti sadržati kosu crtu." : null;

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    private static StringComparison Comparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static string Normal(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool SamePath(string a, string b) => string.Equals(Normal(a), Normal(b), Comparison);

    /// <summary>Da li je <paramref name="path"/> sam <paramref name="folder"/> ili unutar njega.</summary>
    private static bool IsInside(string path, string folder) =>
        SamePath(path, folder) || Normal(path).StartsWith(Normal(folder) + Path.DirectorySeparatorChar, Comparison);

    // prvo slobodno ime: "slika.png", "slika (2).png"...
    private static string Free(string path)
    {
        if (!Exists(path)) return path;

        var folder = Path.GetDirectoryName(path)!;
        var isFolder = Directory.Exists(path);
        var name = Path.GetFileName(path);
        var extension = isFolder || name.LastIndexOf('.') <= 0 ? "" : Path.GetExtension(name);
        var stem = name[..^extension.Length];
        for (var i = 2;; i++)
        {
            var candidate = Path.Combine(folder, $"{stem} ({i}){extension}");
            if (!Exists(candidate)) return candidate;
        }
    }

    private static void Move(string source, string target)
    {
        if (Directory.Exists(source) && !IsLink(source)) Directory.Move(source, target);
        else File.Move(source, target);
    }

    // preimenovanje uspeva samo na istom disku
    private static bool TryRename(string source, string target)
    {
        try
        {
            if (Directory.Exists(source) && !IsLink(source)) Directory.Move(source, target);
            else if (!SameDisk(source, target)) return false;
            else File.Move(source, target);
            return true;
        }
        catch (IOException) when (!SameDisk(source, target))
        {
            return false;
        }
    }

    // File.Move bi preko diskova sam kopirao (i za korpu na USB-u popunio kućni disk), pa se disk proverava unapred
    private static bool SameDisk(string a, string b) => MountOf(a) == MountOf(b);

    private static string MountOf(string path)
    {
        var full = Normal(path);
        return DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName)
            .Where(root => IsInside(full, root) || root == "/")
            .OrderByDescending(root => root.Length)
            .FirstOrDefault() ?? "";
    }

    private static void CopyTree(string source, string target, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (new FileInfo(source).LinkTarget is { } link)
        {
            if (Directory.Exists(source)) Directory.CreateSymbolicLink(target, link);
            else File.CreateSymbolicLink(target, link);
            return;
        }

        if (!Directory.Exists(source))
        {
            File.Copy(source, target);
            return;
        }

        Directory.CreateDirectory(target);
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            CopyTree(entry.FullName, Path.Combine(target, entry.Name), cancel);
    }

    private static void Remove(string path)
    {
        if (IsLink(path) && Directory.Exists(path)) Directory.Delete(path);   // samo veza, ne ono na šta pokazuje
        else if (Directory.Exists(path) && !IsLink(path)) Directory.Delete(path, recursive: true);
        else File.Delete(path);
    }
}
