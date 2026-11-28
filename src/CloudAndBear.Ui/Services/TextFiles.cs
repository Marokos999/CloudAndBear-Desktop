using System.Text;

namespace CloudAndBear.Ui.Services;

/// <summary>Veličina i vreme izmene: po tome se vidi da je fajl na disku u međuvremenu promenjen.</summary>
public sealed record FileStamp(long Length, DateTime ModifiedUtc);

/// <summary>
/// Tekstualni fajl za uređivač: redovi su razdvojeni sa "\n", a kraj reda i BOM se pamte da upis ne menja fajl.
/// <paramref name="Stamp"/> je null kad fajl još ne postoji.
/// </summary>
public sealed record TextDocument(string Text, string NewLine = "\n", bool HasBom = false, FileStamp? Stamp = null);

/// <summary><paramref name="Changed"/>: na disku je drugačiji fajl od očekivanog i ništa nije upisano.</summary>
public sealed record SaveResult(FileStamp? Stamp, string? Error = null, bool Changed = false);

/// <summary>Čitanje i upis tekstualnih fajlova (UTF-8). Radi isto na uređaju i u pregledu na PC-u.</summary>
public static class TextFiles
{
    public const int MaxBytes = 5_000_000;

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static Task<(TextDocument? Document, string? Error)> LoadAsync(string path) => Task.Run(() => Load(path));

    public static Task<SaveResult> SaveAsync(string path, TextDocument document, bool overwrite = false) =>
        Task.Run(() => Save(path, document, overwrite));

    public static FileStamp? StampOf(string path)
    {
        var file = new FileInfo(Target(path));
        return file.Exists ? new FileStamp(file.Length, file.LastWriteTimeUtc) : null;
    }

    private static (TextDocument?, string?) Load(string path)
    {
        try
        {
            if (Directory.Exists(path)) return (null, "To je fascikla, a ne fajl.");
            // uređaji (/dev/zero...) nemaju kraj ili čekaju drugi program
            if (path.StartsWith("/dev/", StringComparison.Ordinal)) return (null, "Ovo nije običan fajl.");
            if (!File.Exists(path))
                return Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(path)))
                    ? (new TextDocument(""), null)
                    : (null, "Fascikla ne postoji (disk je možda izvučen).");

            var stamp = StampOf(path);
            var bytes = ReadAtMost(path, MaxBytes + 1);
            if (bytes.Length > MaxBytes)
                return (null, $"Fajl je veći od {MaxBytes / 1_000_000} MB. Za velike fajlove koristi Terminal (less, tail).");
            if (Array.IndexOf(bytes, (byte)0) >= 0) return (null, "Ovo nije tekstualni fajl.");

            var hasBom = bytes is [0xEF, 0xBB, 0xBF, ..];
            var text = Strict.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));

            // Windows kraj reda samo ako ga ima svaki red; mešani redovi ostaju kakvi jesu ("\r" ostaje u redu)
            var newLine = "\n";
            var feeds = text.Count(c => c == '\n');
            if (feeds > 0 && CountOf(text, "\r\n") == feeds)
            {
                newLine = "\r\n";
                text = text.Replace("\r\n", "\n");
            }

            return (new TextDocument(text, newLine, hasBom, stamp), null);
        }
        catch (DecoderFallbackException)
        {
            return (null, "Fajl nije u UTF-8 zapisu (ili nije tekst).");
        }
        catch (UnauthorizedAccessException)
        {
            return (null, "Nemaš dozvolu da čitaš ovaj fajl.");
        }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException)
        {
            return (null, e.Message);
        }
    }

    // Upis: novi sadržaj prvo u pomoćni fajl (tako pun disk ne pokvari stari), pa u sam fajl, da ostanu njegov vlasnik,
    // dozvole i veze. Ako drugi korak pukne, pomoćni fajl ostaje.
    private static SaveResult Save(string path, TextDocument document, bool overwrite)
    {
        string? spare = null;
        try
        {
            var target = Target(path);
            if (Directory.Exists(target)) return new SaveResult(null, "To je fascikla, a ne fajl.");

            var current = StampOf(target);
            if (!overwrite && current is not null && current != document.Stamp) return new SaveResult(current, Changed: true);

            var text = document.NewLine == "\n" ? document.Text : document.Text.Replace("\n", document.NewLine);
            byte[] bytes = [.. document.HasBom ? Encoding.UTF8.Preamble.ToArray() : [], .. Strict.GetBytes(text)];

            if (current is not null)
            {
                using (new FileStream(target, FileMode.Open, FileAccess.Write)) { }   // sme li uopšte da se menja

                var name = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.cab-sacuvaj");
                try
                {
                    Write(name, bytes);
                    spare = name;
                }
                catch (UnauthorizedAccessException)
                {
                    // fascikla je samo za čitanje, a fajl nije: upisuje se bez pomoćnog fajla
                }
            }

            Write(target, bytes);
            if (spare is not null) File.Delete(spare);
            return new SaveResult(StampOf(target));
        }
        catch (UnauthorizedAccessException)
        {
            return new SaveResult(null, "Nemaš dozvolu da menjaš ovaj fajl. Sistemske fajlove menjaj u Terminalu (sudo).");
        }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException)
        {
            var kept = spare is not null && File.Exists(spare) ? $" Novi sadržaj je sačuvan u {spare}." : "";
            return new SaveResult(null, e.Message + kept);
        }
    }

    private static void Write(string path, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
        file.Write(bytes);
        file.Flush(flushToDisk: true);
    }

    // veza (symlink) se prati do pravog fajla, da upis ne zameni vezu običnim fajlom
    private static string Target(string path)
    {
        var file = new FileInfo(path);
        return file.LinkTarget is null ? file.FullName : file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file.FullName;
    }

    // čita najviše zadati broj bajtova (fajlovi u /proc prijavljuju veličinu 0)
    private static byte[] ReadAtMost(string path, int limit)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while (buffer.Length < limit && (read = file.Read(chunk, 0, (int)Math.Min(chunk.Length, limit - buffer.Length))) > 0)
            buffer.Write(chunk, 0, read);
        return buffer.ToArray();
    }

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
