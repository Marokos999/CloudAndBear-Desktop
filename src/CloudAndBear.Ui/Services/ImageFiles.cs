namespace CloudAndBear.Ui.Services;

/// <summary>Kako se slika okreće za prikaz: prvo ogledalo (levo-desno), pa okretanje u smeru kazaljke.</summary>
public readonly record struct ImageOrientation(int Degrees, bool Mirror = false);

/// <summary>Koju vrstu fajla čime otvoriti, spisak slika u folderu i orijentacija fotografije (EXIF).</summary>
public static class ImageFiles
{
    public const long MaxBytes = 100_000_000;

    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    // vrste koje ni uređivač teksta ni prikaz slika ne otvaraju
    private static readonly HashSet<string> Unsupported = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".zip", ".gz", ".tgz", ".xz", ".bz2", ".zst", ".7z", ".rar", ".tar", ".deb", ".rpm", ".iso", ".img", ".vdi", ".vmdk",
        ".qcow2", ".exe", ".dll", ".so", ".bin", ".o", ".class", ".jar", ".mp3", ".ogg", ".flac", ".wav", ".m4a", ".mp4", ".mkv",
        ".avi", ".mov", ".webm", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".tif", ".tiff", ".heic", ".ico",
    };

    public static bool IsImage(string path) => Images.Contains(Path.GetExtension(path));

    public static bool IsUnsupported(string path) => Unsupported.Contains(Path.GetExtension(path));

    /// <summary>Slike u folderu po imenu (bez skrivenih); prazno kad folder ne može da se pročita.</summary>
    public static IReadOnlyList<string> InFolder(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder)
                .Where(p => IsImage(p) && !Path.GetFileName(p).StartsWith('.'))
                .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => Path.GetFileName(p), StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>
    /// Orijentacija iz EXIF zapisa JPEG slike (fotografije sa telefona su često upisane "položene"). Bez zapisa ili
    /// za druge formate slika se ne okreće.
    /// </summary>
    public static ImageOrientation Orientation(ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return default;

        // segmenti: FF oznaka, dužina (2 bajta, računa i sebe), sadržaj
        var at = 2;
        while (at + 4 <= jpeg.Length && jpeg[at] == 0xFF)
        {
            var marker = jpeg[at + 1];
            if (marker == 0xDA) break;   // počinju podaci slike
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            var length = (jpeg[at + 2] << 8) | jpeg[at + 3];
            if (length < 2 || at + 2 + length > jpeg.Length) break;

            var body = jpeg.Slice(at + 4, length - 2);
            if (marker == 0xE1 && body.Length > 6 && body[..6].SequenceEqual("Exif\0\0"u8)) return FromTiff(body[6..]);
            at += 2 + length;
        }

        return default;
    }

    private static ImageOrientation FromTiff(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8) return default;

        var little = tiff[0] == 'I' && tiff[1] == 'I';
        if (!little && !(tiff[0] == 'M' && tiff[1] == 'M')) return default;

        static uint Read(ReadOnlySpan<byte> data, int at, int bytes, bool little)
        {
            uint value = 0;
            for (var i = 0; i < bytes; i++) value |= (uint)data[at + i] << 8 * (little ? i : bytes - 1 - i);
            return value;
        }

        var directory = Read(tiff, 4, 4, little);
        if (directory > tiff.Length - 2) return default;

        var count = (int)Read(tiff, (int)directory, 2, little);
        for (var i = 0; i < count; i++)
        {
            var entry = (int)directory + 2 + i * 12;
            if (entry + 12 > tiff.Length) break;
            if (Read(tiff, entry, 2, little) != 0x0112) continue;

            return Read(tiff, entry + 8, 2, little) switch
            {
                2 => new ImageOrientation(0, true),
                3 => new ImageOrientation(180),
                4 => new ImageOrientation(180, true),
                5 => new ImageOrientation(270, true),
                6 => new ImageOrientation(90),
                7 => new ImageOrientation(90, true),
                8 => new ImageOrientation(270),
                _ => default,
            };
        }

        return default;
    }
}
