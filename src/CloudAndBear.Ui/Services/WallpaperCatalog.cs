namespace CloudAndBear.Ui.Services;

public enum WallpaperKind
{
    /// <summary>Medved: animacija iz sličica ili statična slika (kako je podešeno).</summary>
    Bear,

    /// <summary>Pozadina koju pravimo u kodu (preliv boja našeg izgleda); ne traži fajlove.</summary>
    Generated,

    /// <summary>Slika iz foldera (<c>/usr/share/backgrounds/cloudandbear</c>, <c>~/Pictures/Wallpapers</c>).</summary>
    File,
}

/// <param name="Id">Ono što se pamti u podešavanjima: <c>bear</c>, <c>noc</c>..., ili <c>file:putanja</c>.</param>
public sealed record WallpaperChoice(string Id, string Title, WallpaperKind Kind, string? Path = null);

/// <summary>
/// Pozadine koje se mogu izabrati: medved (animiran), nekoliko pozadina koje pravimo sami (preliv boja našeg izgleda) i
/// slike iz foldera. Foldera nema u pregledu na PC-u i u proverama, pa su tamo samo prve dve vrste.
/// </summary>
public sealed class WallpaperCatalog
{
    public const string BearId = "bear";

    /// <summary>Koliko slika iz foldera se nudi (da spisak ne postane težak).</summary>
    public const int MaxFiles = 60;

    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp", ".bmp"];

    private readonly IReadOnlyList<string> _folders;

    public WallpaperCatalog(IReadOnlyList<string> folders)
    {
        _folders = folders;
    }

    /// <summary>Folderi sa slikama na Linuxu: sistemski (iz paketa) i korisnikov.</summary>
    public static WallpaperCatalog ForLinux() => new(
    [
        "/usr/share/backgrounds/cloudandbear",
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures", "Wallpapers"),
    ]);

    /// <summary>Pozadine koje se prave u kodu: id, naziv.</summary>
    public static IReadOnlyList<(string Id, string Title)> GeneratedList { get; } =
    [
        ("noc", "Noć"),
        ("zora", "Zora"),
        ("magla", "Magla"),
        ("ugalj", "Ugalj"),
        ("oblak", "Planine plave"),
        ("mreza", "Planine tirkizne"),
        ("stit", "Planine noću"),
    ];

    public IReadOnlyList<string> Folders => _folders;

    public IReadOnlyList<WallpaperChoice> List()
    {
        var list = new List<WallpaperChoice> { new(BearId, "Medved", WallpaperKind.Bear) };
        list.AddRange(GeneratedList.Select(g => new WallpaperChoice(g.Id, g.Title, WallpaperKind.Generated)));
        list.AddRange(Files().Select(path => new WallpaperChoice("file:" + path, System.IO.Path.GetFileNameWithoutExtension(path), WallpaperKind.File, path)));
        return list;
    }

    /// <summary>Izbor po pamćenom id-u; nepoznat (fajl je obrisan) ili prazan znači medveda.</summary>
    public WallpaperChoice Find(string? id) =>
        string.IsNullOrEmpty(id) ? new(BearId, "Medved", WallpaperKind.Bear) : List().FirstOrDefault(c => c.Id == id) ?? new(BearId, "Medved", WallpaperKind.Bear);

    private IEnumerable<string> Files()
    {
        var found = new List<string>();
        foreach (var folder in _folders)
        {
            try
            {
                if (!Directory.Exists(folder)) continue;

                found.AddRange(Directory.EnumerateFiles(folder).Where(f => Extensions.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)));
            }
            catch (Exception)
            {
                // nedostupan folder se preskače
            }
        }

        return found.OrderBy(f => System.IO.Path.GetFileName(f), StringComparer.CurrentCultureIgnoreCase).Take(MaxFiles);
    }
}
