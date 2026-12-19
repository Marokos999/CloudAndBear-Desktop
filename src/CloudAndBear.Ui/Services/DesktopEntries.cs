using System.Text;

namespace CloudAndBear.Ui.Services;

/// <summary>Programi iz <c>.desktop</c> fajlova (freedesktop), za pokretač.</summary>
public static class DesktopEntries
{
    /// <summary>Ime našeg desktopa za <c>OnlyShowIn</c> i <c>NotShowIn</c>.</summary>
    public const string Desktop = "CloudAndBear";

    private static readonly string[] IconSizes = ["48x48", "64x64", "96x96", "128x128", "32x32", "256x256", "24x24"];

    /// <summary>
    /// Programi iz fascikli podataka, redom važnosti (korisnikova pre sistemskih: isti fajl se uzima iz prve), po imenu.
    /// </summary>
    /// <param name="installed">Da li program iz <c>Exec</c> ili <c>TryExec</c> postoji.</param>
    public static IReadOnlyList<ExternalProgram> Scan(IEnumerable<string> dataDirectories, Func<string, bool>? installed = null)
    {
        installed ??= IsInstalled;
        var directories = dataDirectories.Where(d => d.Length > 0).ToList();
        var programs = new List<ExternalProgram>();
        foreach (var (id, entry) in Entries(directories))
        {
            if (!Shown(entry, installed) || Program(entry, installed) is not { } program) continue;

            programs.Add(program with { Id = id, Icon = FindIcon(entry.GetValueOrDefault("Icon"), directories) });
        }

        return programs.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Program čiji je prozor: <paramref name="appId"/> (Wayland <c>app_id</c>) je ime njegovog <c>.desktop</c> fajla
    /// (ili kraj tog imena, kao kod <c>org.primer.Program</c>) ili njegov <c>StartupWMClass</c>; program sme biti i
    /// skriven iz pokretača. Bez takvog fajla ostaje <paramref name="appId"/>, sa ikonom tog imena ako je ima.
    /// </summary>
    public static WindowProgram Identify(IEnumerable<string> dataDirectories, string appId)
    {
        if (appId.Length == 0 || appId.IndexOfAny(['/', '\\']) >= 0) return new WindowProgram(appId);

        var directories = dataDirectories.Where(d => d.Length > 0).ToList();
        var entries = Entries(directories).ToList();
        bool Same(string? value) => string.Equals(value, appId, StringComparison.OrdinalIgnoreCase);
        var (id, entry) = entries.FirstOrDefault(e => Same(e.Id));
        if (entry is null) (id, entry) = entries.FirstOrDefault(e => Same(e.Keys.GetValueOrDefault("StartupWMClass")));
        if (entry is null) (id, entry) = entries.FirstOrDefault(e => e.Id.EndsWith("." + appId, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return new WindowProgram(appId, Icon: FindIcon(appId, directories));

        return new WindowProgram(id, Name(entry), FindIcon(entry.GetValueOrDefault("Icon"), directories) ?? FindIcon(appId, directories));
    }

    // latinična imena imaju prednost nad engleskim
    private static string? Name(Dictionary<string, string> entry)
    {
        var name = new[] { "Name[sr@latin]", "Name[sr@Latn]", "Name[sr_RS@latin]", "Name" }
            .Select(entry.GetValueOrDefault).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        return name is null ? null : Unescape(name);
    }

    // .desktop fajlovi redom važnosti fascikli (isti fajl se uzima samo iz prve), sa imenom bez nastavka
    private static IEnumerable<(string Id, Dictionary<string, string> Keys)> Entries(IReadOnlyList<string> directories)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var data in directories)
        {
            var applications = Path.Combine(data, "applications");
            foreach (var file in Files(applications))
            {
                var relative = Path.GetRelativePath(applications, file);
                if (seen.Add(relative) && Read(file) is { } keys)
                    yield return (relative[..^".desktop".Length].Replace(Path.DirectorySeparatorChar, '-'), keys);
            }
        }
    }

    private static List<string> Files(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.desktop", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // ključevi iz odeljka [Desktop Entry]
    private static Dictionary<string, string>? Read(string file)
    {
        try
        {
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            var inside = false;
            foreach (var raw in File.ReadLines(file).Take(2000))
            {
                var line = raw.Trim();
                if (line.StartsWith('['))
                {
                    if (inside) break;
                    inside = line == "[Desktop Entry]";
                    continue;
                }

                var equals = line.IndexOf('=');
                if (inside && equals > 0 && !line.StartsWith('#')) keys.TryAdd(line[..equals].TrimEnd(), line[(equals + 1)..].TrimStart());
            }

            return keys.Count > 0 ? keys : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Program iz <c>.desktop</c> fajla sa imenom <paramref name="id"/> (kako ga javlja <c>xdg-mime</c>) koji otvara
    /// <paramref name="path"/>. Sme biti i skriven iz pokretača.
    /// </summary>
    public static ExternalProgram? Handler(IEnumerable<string> dataDirectories, string id, string path, Func<string, bool>? installed = null)
    {
        installed ??= IsInstalled;
        if (id.Length == 0 || id.IndexOfAny(['/', '\\']) >= 0) return null;

        // "kde-okular.desktop" može biti i fajl applications/kde/okular.desktop
        var names = id.IndexOf('-') is > 0 and var dash ? new[] { id, Path.Combine(id[..dash], id[(dash + 1)..]) } : [id];
        foreach (var data in dataDirectories.Where(d => d.Length > 0))
        foreach (var name in names)
        {
            var file = Path.Combine(data, "applications", name);
            if (!File.Exists(file)) continue;

            return Read(file) is { } entry && entry.GetValueOrDefault("Hidden") != "true" ? Program(entry, installed, path) : null;
        }

        return null;
    }

    // da li ide u pokretač
    private static bool Shown(Dictionary<string, string> entry, Func<string, bool> installed)
    {
        bool Yes(string key) => entry.GetValueOrDefault(key) == "true";
        bool Lists(string key) => entry.GetValueOrDefault(key)?.Split(';', StringSplitOptions.RemoveEmptyEntries).Contains(Desktop) == true;

        if (Yes("NoDisplay") || Yes("Hidden")) return false;
        if (entry.ContainsKey("OnlyShowIn") && !Lists("OnlyShowIn")) return false;
        if (Lists("NotShowIn")) return false;
        return entry.GetValueOrDefault("TryExec") is not { Length: > 0 } check || installed(Unescape(check));
    }

    private static ExternalProgram? Program(Dictionary<string, string> entry, Func<string, bool> installed, string? file = null)
    {
        if (entry.GetValueOrDefault("Type") != "Application") return null;

        if (Name(entry) is not { } name) return null;

        var command = Command(Unescape(entry.GetValueOrDefault("Exec") ?? ""), name, file);
        return command.Count == 0 || !installed(command[0]) ? null : new ExternalProgram(name, command, entry.GetValueOrDefault("Terminal") == "true",
            Categories: (entry.GetValueOrDefault("Categories") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string Unescape(string value)
    {
        if (!value.Contains('\\')) return value;

        var result = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length)
            {
                result.Append(value[i]);
                continue;
            }

            var next = value[++i];
            result.Append(next switch { 's' => " ", 'n' => "\n", 't' => "\t", 'r' => "\r", '\\' => "\\", _ => "\\" + next });
        }

        return result.ToString();
    }

    /// <summary>
    /// <c>Exec</c> kao program i argumenti: reči odvojene razmacima ili u navodnicima. Polja za fajlove i adrese
    /// (<c>%f</c>, <c>%u</c>...) zamenjuje <paramref name="file"/> (bez njega se izostavljaju; ako takvog polja nema, fajl
    /// se dodaje na kraj), <c>%c</c> je ime, a <c>%%</c> znak %.
    /// </summary>
    public static IReadOnlyList<string> Command(string exec, string name, string? file = null)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var started = false;
        var quoted = false;
        var placed = false;

        void End()
        {
            if (started) words.Add(word.ToString());
            word.Clear();
            started = false;
        }

        for (var i = 0; i < exec.Length; i++)
        {
            var c = exec[i];
            if (quoted)
            {
                if (c == '\\' && i + 1 < exec.Length && exec[i + 1] is '"' or '`' or '$' or '\\') word.Append(exec[++i]);
                else if (c == '"') quoted = false;
                else word.Append(c);
            }
            else if (c == '"') quoted = started = true;
            else if (c is ' ' or '\t') End();
            else if (c == '%' && i + 1 < exec.Length)
            {
                var code = exec[++i];
                if (code == '%')
                {
                    word.Append('%');
                    started = true;
                }
                else if (code == 'c')
                {
                    word.Append(name);
                    started = true;
                }
                else if (file is not null && code is 'f' or 'F' or 'u' or 'U')
                {
                    word.Append(file);
                    started = placed = true;
                }
            }
            else
            {
                word.Append(c);
                started = true;
            }
        }

        End();
        if (file is not null && !placed && words.Count > 0) words.Add(file);
        return words;
    }

    // PNG ikona programa (SVG desktop još ne crta)
    private static string? FindIcon(string? icon, IReadOnlyList<string> directories)
    {
        if (string.IsNullOrWhiteSpace(icon)) return null;

        icon = Unescape(icon);
        if (Path.IsPathRooted(icon)) return icon.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) ? icon : null;
        if (icon.IndexOfAny(['/', '\\']) >= 0) return null;

        var name = icon.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? icon[..^4] : icon;
        var candidates = directories.SelectMany(d => IconSizes.Select(s => Path.Combine(d, "icons", "hicolor", s, "apps", name + ".png")))
            .Concat(directories.Select(d => Path.Combine(d, "pixmaps", name + ".png")));
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>Da li program postoji: puna putanja, ili ime u nekoj fascikli iz <c>PATH</c>.</summary>
    public static bool IsInstalled(string program)
    {
        if (Path.IsPathRooted(program)) return File.Exists(program);

        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(d => File.Exists(Path.Combine(d, program)));
    }
}
