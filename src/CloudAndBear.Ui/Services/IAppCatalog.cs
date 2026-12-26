using System.IO.Compression;

namespace CloudAndBear.Ui.Services;

/// <summary>Program iz kataloga (AppStream): ono što se vidi u centru programa, za razliku od golog paketa.</summary>
/// <param name="Id">Oznaka programa u katalogu, npr. <c>org.gnome.Calculator</c>.</param>
/// <param name="Package">Paket koji ga donosi.</param>
/// <param name="Categories">Kategorije po freedesktop spisku (<c>Utility</c>, <c>Game</c>…).</param>
/// <param name="IconPath">Slika ikone na disku; null kad je nema.</param>
/// <param name="ScreenshotUrl">Adresa snimka ekrana programa (umanjena slika sa servera kataloga); null kad ga katalog nema.</param>
public sealed record CatalogApp(string Id, string Package, string Name, string Summary, IReadOnlyList<string> Categories, string? IconPath,
    string? ScreenshotUrl = null);

/// <summary>Katalog programa koje sistem može da instalira.</summary>
public interface IAppCatalog
{
    /// <summary>Svi programi iz kataloga; prazno dok katalog nije preuzet.</summary>
    Task<IReadOnlyList<CatalogApp>> AppsAsync();

    /// <summary>Imena instaliranih paketa.</summary>
    Task<IReadOnlySet<string>> InstalledAsync();
}

/// <summary>Katalog za pregled na PC-u i provere.</summary>
public sealed class FakeAppCatalog : IAppCatalog
{
    public List<CatalogApp> Apps { get; } =
    [
        new("org.mozilla.firefox", "firefox-esr", "Firefox", "Pregledač interneta", ["Network", "WebBrowser"], null),
        new("org.mozilla.thunderbird", "thunderbird", "Thunderbird", "Pošta, kalendar i kontakti", ["Network", "Email"], null),
        new("org.libreoffice.writer", "libreoffice-writer", "LibreOffice Writer", "Pisanje i uređivanje dokumenata", ["Office", "WordProcessor"], null),
        new("org.libreoffice.calc", "libreoffice-calc", "LibreOffice Calc", "Tabele i proračuni", ["Office", "Spreadsheet"], null),
        new("org.gimp.GIMP", "gimp", "GIMP", "Obrada slika i fotografija", ["Graphics", "2DGraphics"], null),
        new("org.inkscape.Inkscape", "inkscape", "Inkscape", "Vektorsko crtanje", ["Graphics", "VectorGraphics"], null),
        new("org.videolan.VLC", "vlc", "VLC", "Pušta skoro svaki video i zvuk", ["AudioVideo", "Player"], null),
        new("org.audacityteam.Audacity", "audacity", "Audacity", "Snimanje i obrada zvuka", ["AudioVideo", "Audio"], null),
        new("org.gnome.Calculator", "gnome-calculator", "Kalkulator", "Računanje, naučno i finansijsko", ["Utility", "Calculator"], null),
        new("org.keepassxc.KeePassXC", "keepassxc", "KeePassXC", "Čuvanje lozinki", ["Utility", "Security"], null),
        new("org.gnome.Builder", "gnome-builder", "Builder", "Razvojno okruženje", ["Development", "IDE"], null),
        new("net.supertuxkart.SuperTuxKart", "supertuxkart", "SuperTuxKart", "Trke kartinga", ["Game", "ArcadeGame"], null),
        new("org.gnome.Chess", "gnome-chess", "Šah", "Šah protiv računara ili prijatelja", ["Game", "BoardGame"], null),
        new("org.kde.kstars", "kstars", "KStars", "Planetarijum na računaru", ["Education", "Science", "Astronomy"], null),
        new("org.gnome.DiskUtility", "gnome-disk-utility", "Diskovi", "Diskovi i particije", ["System", "Utility"], null),
        new("org.gnome.Orca", "orca", "Orca", "Čitač ekrana", ["Utility", "Accessibility"], null),
        // ova tri postoje i među izmišljenim paketima, pa se na PC-u mogu "instalirati"
        new("org.midnight-commander.mc", "mc", "Midnight Commander", "Upravljač fajlovima u terminalu", ["Utility", "FileManager"], null),
        new("htop.htop", "htop", "Htop", "Pregled procesa", ["System", "Monitor"], null),
        new("io.neovim.nvim", "neovim", "Neovim", "Uređivač teksta", ["Development", "TextEditor"], null),
    ];

    public HashSet<string> Installed { get; } = ["firefox-esr", "gnome-calculator", "htop"];

    public Task<IReadOnlyList<CatalogApp>> AppsAsync() => Task.FromResult<IReadOnlyList<CatalogApp>>([.. Apps]);

    public Task<IReadOnlySet<string>> InstalledAsync() => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(Installed));
}

/// <summary>
/// Katalog iz AppStream podataka koje <c>apt update</c> preuzima kad je instaliran paket <c>appstream</c> (DEP-11:
/// <c>Components-*.yml.gz</c> i ikone). Isti podaci koje koriste GNOME Software i Discover; ovde se čitaju direktno, bez
/// njihove biblioteke.
/// </summary>
public sealed class LinuxAppCatalog(IReadOnlyList<string>? dataFolders = null, IReadOnlyList<string>? iconFolders = null, string status = "/var/lib/dpkg/status",
    string? iconCache = null) : IAppCatalog
{
    private readonly IReadOnlyList<string> _dataFolders = dataFolders ??
        ["/var/lib/apt/lists", "/var/lib/swcatalog/yaml", "/var/cache/swcatalog/yaml", "/var/lib/app-info/yaml", "/var/cache/app-info/yaml",
         "/usr/share/swcatalog/yaml", "/usr/share/app-info/yaml"];

    private readonly IReadOnlyList<string> _iconFolders = iconFolders ??
        ["/var/lib/swcatalog/icons", "/var/cache/swcatalog/icons", "/var/lib/app-info/icons", "/var/cache/app-info/icons",
         "/usr/share/swcatalog/icons", "/usr/share/app-info/icons"];

    private readonly object _sync = new();
    private (string Stamp, IReadOnlyList<CatalogApp> Apps)? _cache;

    public Task<IReadOnlyList<CatalogApp>> AppsAsync() => Task.Run(Load);

    public Task<IReadOnlySet<string>> InstalledAsync() => Task.Run<IReadOnlySet<string>>(() =>
    {
        try
        {
            using var reader = new StreamReader(status);
            return AppCatalogParser.Installed(reader);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>();
        }
    });

    private IReadOnlyList<CatalogApp> Load()
    {
        var files = Files();
        // katalog se čita ponovo tek kad se fajlovi promene (posle "Proveri")
        var stamp = string.Join("|", files.Concat(IconArchives()).Select(f => $"{f}:{File.GetLastWriteTimeUtc(f).Ticks}"));
        lock (_sync)
        {
            if (_cache is { } cache && cache.Stamp == stamp) return cache.Apps;
        }

        // Debian (appstreamcli) ikone sam raspakuje u /var/lib/swcatalog/icons; naš keš je rezerva kad toga nema
        if (!IconSizeFolders().Any(f => Directory.EnumerateFiles(f.Folder).Any())) UnpackIcons();
        var icons = IconSizeFolders();
        var apps = new Dictionary<string, CatalogApp>();
        foreach (var file in files)
        {
            try
            {
                using var stream = File.OpenRead(file);
                using var text = file.EndsWith(".gz", StringComparison.Ordinal) ? new StreamReader(new GZipStream(stream, CompressionMode.Decompress)) : new StreamReader(stream);
                foreach (var app in AppCatalogParser.Parse(text, (origin, name) => FindIcon(icons, origin, name)))
                    apps.TryAdd(app.Id, app);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // oštećen ili nedostupan fajl: ostali i dalje važe
            }
        }

        IReadOnlyList<CatalogApp> result = [.. apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
        lock (_sync) _cache = (stamp, result);
        return result;
    }

    private List<string> Files()
    {
        var files = new List<string>();
        foreach (var folder in _dataFolders)
        {
            try
            {
                if (!Directory.Exists(folder)) continue;

                files.AddRange(Directory.EnumerateFiles(folder).Where(f =>
                    Path.GetFileName(f) is var name && (name.EndsWith(".yml.gz", StringComparison.Ordinal) || name.EndsWith(".yml", StringComparison.Ordinal))
                    && (!folder.EndsWith("/lists", StringComparison.Ordinal) || name.Contains("_dep11_Components-", StringComparison.Ordinal))));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        // /var/lib/swcatalog/yaml su prečice ka fajlovima iz apt spiskova: isti fajl se čita jednom
        return [.. files.Select(Resolve).Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal)];
    }

    // Ikone stižu kao arhive uz spiskove paketa (…_dep11_icons-64x64.tar.gz). Ako ih sistem nije sam raspakovao,
    // raspakuju se u korisnikov keš, jednom za svaku novu arhivu.
    private readonly string _iconCache = iconCache ?? Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } cache ? cache : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "/tmp", ".cache"),
        "cloudandbear", "catalog-icons");

    private List<string> IconArchives()
    {
        var archives = new List<string>();
        foreach (var folder in _dataFolders)
        {
            try
            {
                if (Directory.Exists(folder)) archives.AddRange(Directory.EnumerateFiles(folder, "*_icons-64x64.tar.gz"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        archives.Sort(StringComparer.Ordinal);
        return archives;
    }

    private void UnpackIcons()
    {
        foreach (var group in IconArchives().GroupBy(a => 0))
        {
            try
            {
                foreach (var archive in group)
                {
                    var name = Path.GetFileName(archive);
                    var target = Path.Combine(_iconCache, name[..^"_icons-64x64.tar.gz".Length], "64x64");
                    var stamp = Path.Combine(target, ".stamp");
                    var version = $"{File.GetLastWriteTimeUtc(archive).Ticks}:{new FileInfo(archive).Length}";
                    if (File.Exists(stamp) && File.ReadAllText(stamp) == version) continue;

                    Directory.CreateDirectory(target);
                    using (var stream = File.OpenRead(archive))
                    using (var gz = new GZipStream(stream, CompressionMode.Decompress))
                    using (var tar = new System.Formats.Tar.TarReader(gz))
                    {
                        while (tar.GetNextEntry() is { } entry)
                        {
                            // samo obične slike, pod svojim imenom (bez putanje iz arhive), razumne veličine
                            var file = Path.GetFileName(entry.Name);
                            if (entry.EntryType is not (System.Formats.Tar.TarEntryType.RegularFile or System.Formats.Tar.TarEntryType.V7RegularFile)
                                || entry.DataStream is null || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || entry.Length > 512 * 1024) continue;

                            using var output = File.Create(Path.Combine(target, file));
                            entry.DataStream.CopyTo(output);
                        }
                    }

                    File.WriteAllText(stamp, version);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // oštećena arhiva ili pun disk: katalog radi i bez ikona
            }
        }
    }

    private static string Resolve(string file)
    {
        try
        {
            return new FileInfo(file).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file;
        }
        catch (IOException)
        {
            return file;
        }
    }

    // folderi ikona: <koren>/<poreklo>/<veličina>; veće ikone imaju prednost
    private List<(string Origin, string Folder)> IconSizeFolders()
    {
        var found = new List<(string, string)>();
        foreach (var root in _iconFolders.Append(_iconCache))
        {
            try
            {
                if (!Directory.Exists(root)) continue;

                foreach (var origin in Directory.EnumerateDirectories(root))
                    foreach (var size in new[] { "64x64", "128x128", "48x48" })
                        if (Directory.Exists(Path.Combine(origin, size))) found.Add((Path.GetFileName(origin), Path.Combine(origin, size)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return found;
    }

    private static string? FindIcon(List<(string Origin, string Folder)> folders, string origin, string name)
    {
        if (name.Length == 0 || name.Contains('/') || name.Contains("..", StringComparison.Ordinal)) return null;

        // prvo folder istog porekla (isto ime ikone može postojati u više izvora)
        foreach (var (_, folder) in folders.OrderBy(f => f.Origin == origin ? 0 : 1))
        {
            var path = Path.Combine(folder, name);
            if (File.Exists(path)) return path;
        }

        return null;
    }
}

/// <summary>Čitanje DEP-11 (YAML) kataloga i spiska instaliranih paketa; bez pristupa sistemu, da bi se proveravalo.</summary>
public static class AppCatalogParser
{
    /// <summary>Kategorija koju dobijaju fontovi (u katalogu su posebna vrsta, bez kategorija).</summary>
    public const string FontCategory = "Fonts";

    /// <summary>Programi sa radne površine i fontovi iz jednog DEP-11 fajla.</summary>
    /// <param name="icon">(poreklo, ime fajla ikone) → putanja slike ili null.</param>
    public static IEnumerable<CatalogApp> Parse(TextReader reader, Func<string, string, string?> icon)
    {
        var origin = "";
        var fields = new Dictionary<string, string>();
        var categories = new List<string>();
        var icons = new List<string>();
        var shots = new List<string>();   // adrese slika prvog snimka ekrana
        var shotIndex = 0;
        var media = "";
        string top = "", inner = "";

        CatalogApp? Finish()
        {
            if (fields.GetValueOrDefault("File") == "DEP-11")
            {
                origin = fields.GetValueOrDefault("Origin", "");
                media = fields.GetValueOrDefault("MediaBaseUrl", "");
            }

            CatalogApp? app = null;
            // fontovi nisu programi, ali se instaliraju isto: dobijaju svoju kategoriju
            var font = fields.GetValueOrDefault("Type") == "font";
            if (font) categories.Add(FontCategory);
            if ((font || fields.GetValueOrDefault("Type") == "desktop-application") && fields.TryGetValue("ID", out var id) && fields.TryGetValue("Package", out var package)
                && fields.TryGetValue("Name", out var name) && id.Length > 0 && IsPackageName(package) && name.Length > 0)
            {
                var path = icons.Select(i => icon(origin, i)).FirstOrDefault(p => p is not null);
                app = new CatalogApp(id, package, name, fields.GetValueOrDefault("Summary", ""), [.. categories], path, ScreenshotUrl(media, shots));
            }

            fields.Clear();
            categories.Clear();
            icons.Clear();
            shots.Clear();
            shotIndex = 0;
            top = inner = "";
            return app;
        }

        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("---", StringComparison.Ordinal))
            {
                if (Finish() is { } done) yield return done;
                continue;
            }

            if (line.Length == 0) continue;

            var indent = line.Length - line.TrimStart(' ').Length;
            var text = line[indent..];
            if (indent == 0 && !text.StartsWith("- ", StringComparison.Ordinal))
            {
                var colon = text.IndexOf(':');
                if (colon <= 0) continue;

                top = text[..colon];
                inner = "";
                var value = Unquote(text[(colon + 1)..]);
                if (value.Length > 0) fields[top] = value;
                continue;
            }

            if (top == "Categories" && text.StartsWith("- ", StringComparison.Ordinal))
            {
                categories.Add(Unquote(text[2..]));
                continue;
            }

            if (top is "Name" or "Summary" && indent == 2 && text.StartsWith("C:", StringComparison.Ordinal))
            {
                var value = Unquote(text[2..]);
                if (value.Length > 0 && value is not (">" or ">-" or "|" or "|-")) fields[top] = value;
                continue;
            }

            // snimci ekrana: stavke spiska počinju u prvoj koloni; uzimaju se slike samo prvog snimka (onog koji je
            // u katalogu označen kao glavni)
            if (top == "Screenshots")
            {
                if (indent == 0 && text.StartsWith("- ", StringComparison.Ordinal)) shotIndex++;
                var entry = text.TrimStart('-', ' ');
                if (shotIndex == 1 && entry.StartsWith("url:", StringComparison.Ordinal)) shots.Add(Unquote(entry["url:".Length..]));
                continue;
            }

            if (top == "Icon")
            {
                if (indent == 2 && text.EndsWith(':')) inner = text[..^1];
                else if (inner == "cached" && text.TrimStart('-', ' ').StartsWith("name:", StringComparison.Ordinal))
                    icons.Add(Unquote(text.TrimStart('-', ' ')["name:".Length..]));
            }
        }

        if (Finish() is { } last) yield return last;
    }

    /// <summary>
    /// Adresa slike za prikaz uz opis programa: srednja umanjena slika (624 tačke), inače veća, inače izvorna. Samo sa
    /// servera kataloga preko https-a; putanja iz kataloga ne sme da izađe iz njegovog foldera.
    /// </summary>
    public static string? ScreenshotUrl(string mediaBase, IReadOnlyList<string> paths)
    {
        if (!mediaBase.StartsWith("https://", StringComparison.Ordinal)) return null;

        var usable = paths.Where(p => p.Length > 0 && !p.Contains("..", StringComparison.Ordinal) && !p.Contains("://", StringComparison.Ordinal)
                                      && !p.StartsWith('/')).ToList();
        var chosen = usable.FirstOrDefault(p => p.Contains("_624x", StringComparison.Ordinal))
                     ?? usable.FirstOrDefault(p => p.Contains("_752x", StringComparison.Ordinal))
                     ?? usable.FirstOrDefault(p => p.Contains("_orig", StringComparison.Ordinal))
                     ?? usable.FirstOrDefault();
        return chosen is null ? null : mediaBase.TrimEnd('/') + "/" + chosen;
    }

    /// <summary>Imena paketa koji su instalirani, iz <c>/var/lib/dpkg/status</c>.</summary>
    public static HashSet<string> Installed(TextReader status)
    {
        var installed = new HashSet<string>();
        var package = "";
        while (status.ReadLine() is { } line)
        {
            if (line.StartsWith("Package: ", StringComparison.Ordinal)) package = line[9..].Trim();
            else if (line.StartsWith("Status: ", StringComparison.Ordinal) && line.EndsWith(" installed", StringComparison.Ordinal) && package.Length > 0) installed.Add(package);
            else if (line.Length == 0) package = "";
        }

        return installed;
    }

    /// <summary>Ime paketa ide u naredbu za instalaciju: sme samo ono što Debian dozvoljava.</summary>
    public static bool IsPackageName(string name) =>
        name.Length is > 1 and < 128 && char.IsAsciiLetterOrDigit(name[0]) && name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '+' or '-' or '.');

    private static string Unquote(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 && ((value[0] == '\'' && value[^1] == '\'') || (value[0] == '"' && value[^1] == '"')))
            value = value[1..^1].Replace("''", "'", StringComparison.Ordinal);
        return value;
    }
}
