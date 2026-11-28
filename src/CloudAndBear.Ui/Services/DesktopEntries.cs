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
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var programs = new List<ExternalProgram>();
        foreach (var data in directories)
        {
            var applications = Path.Combine(data, "applications");
            foreach (var file in Files(applications))
            {
                if (!seen.Add(Path.GetRelativePath(applications, file))) continue;

                if (Read(file) is not { } entry || Program(entry, installed) is not { } program) continue;

                programs.Add(program with { Icon = FindIcon(entry.GetValueOrDefault("Icon"), directories) });
            }
        }

        return programs.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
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

    private static ExternalProgram? Program(Dictionary<string, string> entry, Func<string, bool> installed)
    {
        bool Yes(string key) => entry.GetValueOrDefault(key) == "true";
        bool Lists(string key) => entry.GetValueOrDefault(key)?.Split(';', StringSplitOptions.RemoveEmptyEntries).Contains(Desktop) == true;

        if (entry.GetValueOrDefault("Type") != "Application" || Yes("NoDisplay") || Yes("Hidden")) return null;
        if (entry.ContainsKey("OnlyShowIn") && !Lists("OnlyShowIn")) return null;
        if (Lists("NotShowIn")) return null;
        if (entry.GetValueOrDefault("TryExec") is { Length: > 0 } check && !installed(Unescape(check))) return null;

        // latinična imena imaju prednost nad engleskim
        var name = new[] { "Name[sr@latin]", "Name[sr@Latn]", "Name[sr_RS@latin]", "Name" }
            .Select(entry.GetValueOrDefault).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        if (name is null) return null;

        name = Unescape(name);
        var command = Command(Unescape(entry.GetValueOrDefault("Exec") ?? ""), name);
        return command.Count == 0 || !installed(command[0]) ? null : new ExternalProgram(name, command, Yes("Terminal"));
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
    /// (<c>%f</c>, <c>%u</c>...) se izostavljaju, <c>%c</c> je ime, a <c>%%</c> znak %.
    /// </summary>
    public static IReadOnlyList<string> Command(string exec, string name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var started = false;
        var quoted = false;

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
            }
            else
            {
                word.Append(c);
                started = true;
            }
        }

        End();
        return words;
    }

    // PNG ikona programa (SVG desktop još ne crta)
    private static string? FindIcon(string? icon, IReadOnlyList<string> directories)
    {
        if (string.IsNullOrWhiteSpace(icon)) return null;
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
