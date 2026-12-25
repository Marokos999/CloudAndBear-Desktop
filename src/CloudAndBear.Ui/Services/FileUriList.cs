namespace CloudAndBear.Ui.Services;

/// <summary>
/// Spisak adresa fajlova kako ga programi šalju pri prevlačenju i kopiranju (<c>text/uri-list</c>, RFC 2483): jedna adresa
/// po redu, redovi koji počinju sa <c>#</c> su napomene.
/// </summary>
public static class FileUriList
{
    /// <summary>Putanje fajlova sa ovog računara; adrese sa mreže (http...) i neispravni redovi se preskaču.</summary>
    public static IReadOnlyList<string> Paths(string text)
    {
        var paths = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\t', '\0');
            if (line.Length == 0 || line[0] == '#') continue;

            if (Uri.TryCreate(line, UriKind.Absolute, out var uri) && uri.IsFile && uri.Host.Length == 0)
            {
                if (!paths.Contains(uri.LocalPath)) paths.Add(uri.LocalPath);
            }
        }

        return paths;
    }
}
