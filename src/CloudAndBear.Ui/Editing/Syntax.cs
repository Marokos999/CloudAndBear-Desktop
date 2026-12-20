namespace CloudAndBear.Ui.Editing;

/// <summary>Vrsta znaka pri bojenju: običan tekst, ključna reč, niska, komentar ili broj.</summary>
public enum SyntaxKind : byte
{
    Plain,
    Keyword,
    String,
    Comment,
    Number,
}

/// <summary>
/// Bojenje sintakse u Uređivaču, red po red (bez stanja između redova, pa se komentar preko više redova boji samo u
/// redu u kom počinje). Jezik se bira po nastavku imena fajla; nepoznat fajl ostaje neobojen.
/// </summary>
public static class Syntax
{
    private sealed record Language(string? LineComment, HashSet<string> Keywords, bool Tags = false, bool BlockComment = false);

    private static readonly Language CLike = new("//", Words(
        "abstract as async await base bool break byte case catch char class const continue default delegate do double else enum " +
        "event export extends false finally float for foreach from func function go if implements import in int interface internal " +
        "is let long namespace new null object operator out override package private protected public readonly record ref return " +
        "sealed short static string struct switch this throw true try type typeof uint ulong using var virtual void while yield " +
        "fn impl mut pub use mod match self trait where defer chan map range nil undefined"), BlockComment: true);

    private static readonly Language Script = new("#", Words(
        "and as assert async await break case class continue def del do done elif else esac except export false fi finally for from " +
        "function global if import in is lambda local none nonlocal not or pass raise return then true try while with yield " +
        "FROM RUN CMD COPY ADD ENV ARG EXPOSE ENTRYPOINT WORKDIR USER VOLUME LABEL True False None null yes no on off"));

    private static readonly Language Data = new(null, Words("true false null"));

    private static readonly Language Markup = new(null, [], Tags: true);

    private static readonly Language Sql = new("--", Words(
        "select from where insert into values update set delete create table alter drop index join left right inner outer on and or " +
        "not null primary key foreign references group by order having limit as distinct union all exists in is like between " +
        "SELECT FROM WHERE INSERT INTO VALUES UPDATE SET DELETE CREATE TABLE ALTER DROP INDEX JOIN LEFT RIGHT INNER OUTER ON AND OR " +
        "NOT NULL PRIMARY KEY FOREIGN REFERENCES GROUP BY ORDER HAVING LIMIT AS DISTINCT UNION ALL EXISTS IN IS LIKE BETWEEN"));

    private static readonly Dictionary<string, Language> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = CLike, [".js"] = CLike, [".ts"] = CLike, [".tsx"] = CLike, [".jsx"] = CLike, [".java"] = CLike, [".c"] = CLike,
        [".h"] = CLike, [".cpp"] = CLike, [".hpp"] = CLike, [".go"] = CLike, [".rs"] = CLike, [".kt"] = CLike, [".swift"] = CLike,
        [".css"] = CLike, [".scss"] = CLike,
        [".py"] = Script, [".sh"] = Script, [".bash"] = Script, [".yaml"] = Script, [".yml"] = Script, [".toml"] = Script,
        [".conf"] = Script, [".ini"] = Script, [".env"] = Script, [".service"] = Script, [".rules"] = Script, [".tf"] = Script,
        [".json"] = Data,
        [".xml"] = Markup, [".html"] = Markup, [".htm"] = Markup, [".axaml"] = Markup, [".xaml"] = Markup, [".csproj"] = Markup,
        [".svg"] = Markup, [".slnx"] = Markup,
        [".sql"] = Sql,
    };

    private static HashSet<string> Words(string words) => [.. words.Split(' ', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Naziv jezika za dati fajl (ključ za <see cref="Kinds"/>), ili null kad se fajl ne boji.</summary>
    public static string? LanguageOf(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        var name = Path.GetFileName(path);
        if (name is "Dockerfile" or "Makefile" or ".bashrc" or ".profile") return ".sh";

        var extension = Path.GetExtension(name);
        return ByExtension.ContainsKey(extension) ? extension.ToLowerInvariant() : null;
    }

    /// <summary>Vrsta svakog znaka u redu; null kad u redu nema šta da se oboji.</summary>
    public static SyntaxKind[]? Kinds(string line, string? language) => Kinds(line, language, false, out _);

    /// <summary>
    /// Za svaki red da li počinje unutar komentara koji je otvoren u nekom ranijem redu (/* … */ ili &lt;!-- … --&gt;).
    /// Računa se do reda <paramref name="count"/> (isključivo).
    /// </summary>
    public static bool[] CommentStarts(Func<int, string> line, int count, string? language)
    {
        var starts = new bool[count];
        var open = false;
        for (var i = 0; i < count; i++)
        {
            starts[i] = open;
            Kinds(line(i), language, open, out open);
        }

        return starts;
    }

    /// <summary>Kao <see cref="Kinds(string, string?)"/>, uz komentar preko više redova: red može da počne i da se završi u njemu.</summary>
    public static SyntaxKind[]? Kinds(string line, string? language, bool startsInComment, out bool endsInComment)
    {
        endsInComment = startsInComment;
        if (language is null || !ByExtension.TryGetValue(language, out var rules)) return null;
        if (!rules.BlockComment && !rules.Tags) endsInComment = startsInComment = false;
        if (line.Length == 0 || line.Length > 2000) return null;

        var kinds = new SyntaxKind[line.Length];
        var any = false;
        var start = 0;
        if (startsInComment)
        {
            var closing = rules.Tags ? "-->" : "*/";
            var close = line.IndexOf(closing, StringComparison.Ordinal);
            start = close < 0 ? line.Length : close + closing.Length;
            for (var k = 0; k < start; k++) kinds[k] = SyntaxKind.Comment;
            any = true;
            endsInComment = close < 0;
        }

        void Mark(int from, int to, SyntaxKind kind)
        {
            for (var k = from; k < to && k < kinds.Length; k++) kinds[k] = kind;
            any = true;
        }

        for (var i = start; i < line.Length;)
        {
            var c = line[i];

            // komentar do kraja reda
            if (rules.LineComment is { } mark && string.CompareOrdinal(line, i, mark, 0, mark.Length) == 0
                && (mark != "#" || i == 0 || char.IsWhiteSpace(line[i - 1])))
            {
                Mark(i, line.Length, SyntaxKind.Comment);
                break;
            }

            // komentar u okviru reda: /* ... */ i <!-- ... -->
            if (rules.BlockComment && c == '/' && i + 1 < line.Length && line[i + 1] == '*')
            {
                var close = line.IndexOf("*/", i + 2, StringComparison.Ordinal);
                var to = close < 0 ? line.Length : close + 2;
                endsInComment = close < 0;
                Mark(i, to, SyntaxKind.Comment);
                i = to;
                continue;
            }

            if (rules.Tags && string.CompareOrdinal(line, i, "<!--", 0, 4) == 0)
            {
                var close = line.IndexOf("-->", i + 4, StringComparison.Ordinal);
                var to = close < 0 ? line.Length : close + 3;
                endsInComment = close < 0;
                Mark(i, to, SyntaxKind.Comment);
                i = to;
                continue;
            }

            // niska u navodnicima (sa \ ispred navodnika u njoj)
            if (c is '"' or '\'' or '`')
            {
                var at = i + 1;
                while (at < line.Length && line[at] != c) at += line[at] == '\\' ? 2 : 1;
                var to = Math.Min(line.Length, at + 1);
                Mark(i, to, SyntaxKind.String);
                i = to;
                continue;
            }

            // ime oznake: <Grid, </Grid
            if (rules.Tags && c == '<')
            {
                var at = i + 1;
                if (at < line.Length && line[at] == '/') at++;
                var from = at;
                while (at < line.Length && (char.IsLetterOrDigit(line[at]) || line[at] is ':' or '.' or '-' or '_')) at++;
                if (at > from) Mark(from, at, SyntaxKind.Keyword);
                i = Math.Max(at, i + 1);
                continue;
            }

            if (char.IsDigit(c) && (i == 0 || !IsWord(line[i - 1])))
            {
                var at = i + 1;
                while (at < line.Length && (char.IsLetterOrDigit(line[at]) || line[at] is '.' or '_')) at++;
                Mark(i, at, SyntaxKind.Number);
                i = at;
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var at = i + 1;
                while (at < line.Length && IsWord(line[at])) at++;
                if (rules.Keywords.Contains(line[i..at])) Mark(i, at, SyntaxKind.Keyword);
                i = at;
                continue;
            }

            i++;
        }

        return any ? kinds : null;
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
}
