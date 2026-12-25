namespace CloudAndBear.Ui.Services;

public sealed record FileEntry(string Name, string FullPath, bool IsDirectory, long Size, DateTime Modified, bool IsLink = false)
{
    public bool IsHidden => Name.StartsWith('.');
}

public sealed record FileListing(IReadOnlyList<FileEntry> Entries, string? Error = null);

/// <summary>Mesto u bočnoj traci: kućni folder, diskovi, korpa...</summary>
public sealed record Place(string Name, string Path);

/// <summary>Fajlovi korisnika. Radnje vraćaju null kad uspeju, inače poruku za korisnika.</summary>
public interface IFileService
{
    string Home { get; }

    /// <summary>Folder korpe (u njemu su obrisani fajlovi dok se ne vrate ili isprazne).</summary>
    string Trash { get; }

    IReadOnlyList<Place> Places();

    Task<FileListing> ListAsync(string path);

    /// <summary>
    /// Javlja kad se u folderu nešto promeni (novi, obrisan, preimenovan ili izmenjen fajl), i kad to uradi drugi program.
    /// Poziv stiže sa pozadinske niti i može da se ponovi više puta za jednu izmenu. Vraća null kad folder ne može da se
    /// prati (ne postoji, sistem nema više mesta za praćenje); praćenje prestaje kad se vraćeni objekat oslobodi.
    /// </summary>
    IDisposable? Watch(string path, Action changed);

    Task<string?> CreateFolderAsync(string parent, string name);

    Task<string?> RenameAsync(string path, string name);

    /// <summary>Kopira (ili premešta) u folder; postojeće ime dobija dodatak " (2)".</summary>
    Task<string?> TransferAsync(IReadOnlyList<string> sources, string folder, bool move, CancellationToken cancel = default);

    /// <summary>Premešta u korpu. Sa drugog diska (USB) to nije moguće, pa se vraća poruka.</summary>
    Task<string?> TrashAsync(string path);

    /// <summary>Vraća fajl iz korpe na staro mesto.</summary>
    Task<string?> RestoreAsync(string trashedPath);

    Task<string?> EmptyTrashAsync();

    /// <summary>Briše trajno (bez korpe).</summary>
    Task<string?> DeleteAsync(string path);
}
