using CloudAndBear.Ui.Services;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CloudAndBear.Ui.Editing;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u pretrazi menija koji nije program: strana Podešavanja ili fajl.</summary>
public sealed record LauncherFindViewModel(string Title, string Detail, string Icon, ICommand OpenCommand)
{
    public Avalonia.Media.Geometry IconData { get; } = Avalonia.Media.Geometry.Parse(Icon);
}

// Pretraga u meniju (uzor: KRunner i pregled GNOME-a) pored programa nalazi i strane Podešavanja i fajlove iz ličnog
// foldera. Fajlovi se traže u pozadini, do tri nivoa u dubinu, bez skrivenih; najviše nekoliko rezultata.
public sealed partial class DesktopViewModel
{
    public const int MaxFileFinds = 6;

    private const int MaxVisited = 6000;

    /// <summary>Strane Podešavanja i reči po kojima se nalaze.</summary>
    private static readonly (string Page, string Words)[] SettingsPages =
    [
        ("Ekran", "ekran rezolucija osvetljenje noćno svetlo skaliranje"),
        ("Spoljni monitor", "spoljni monitor drugi ekran dupliraj proširi projektor"),
        ("Izgled i pristupačnost", "izgled tema boja naglaska pozadina veličina slova pristupačnost čitač ekrana"),
        ("Miš", "miš brzina pokazivač skrolovanje"),
        ("Dodirna tabla (touchpad)", "dodirna tabla touchpad dodir"),
        ("Tastatura", "tastatura raspored jezik prečice"),
        ("Napajanje", "napajanje baterija mirovanje gašenje ekrana štednja"),
        ("Zvuk", "zvuk jačina mikrofon zvučnici izlaz ulaz"),
        ("Štampači", "štampači štampa skener skeniranje"),
        ("Nalozi i SSH", "nalozi korisnik lozinka ssh ključ"),
        ("Bezbednost", "bezbednost zaštitni zid firewall sef šifrovanje"),
        ("Dozvole programa", "dozvole programa deljenje ekrana snimak zabrana"),
        ("Zaključavanje ekrana", "zaključavanje ekrana lozinka automatski"),
        ("Telefon", "telefon kde connect mobilni uparivanje slanje fajla"),
        ("Udaljeni desktop", "udaljeni desktop vnc daljinski pristup"),
        ("Datum i vreme", "datum vreme sat vremenska zona prognoza"),
    ];

    private int _findRequest;

    public ObservableCollection<LauncherFindViewModel> LauncherFinds { get; } = [];

    public bool HasLauncherFinds => LauncherFinds.Count > 0;

    /// <summary>Pretraga fajlova koja je u toku; provere je čekaju.</summary>
    public Task Finding { get; private set; } = Task.CompletedTask;

    /// <summary>Strane Podešavanja čiji naslov ili ključne reči sadrže upit (bar dva slova).</summary>
    public static IReadOnlyList<string> FindSettingsPages(string query)
    {
        var text = query.Trim().ToLowerInvariant();
        return text.Length < 2 ? [] : [.. SettingsPages.Where(p => TextSearch.Matches(p.Page, text) || TextSearch.Matches(p.Words, text)).Select(p => p.Page)];
    }

    /// <summary>Fajlovi i folderi čije ime sadrži upit: do tri nivoa ispod <paramref name="home"/>, bez skrivenih.</summary>
    public static IReadOnlyList<string> FindFiles(string home, string query, int limit = MaxFileFinds)
    {
        var text = query.Trim();
        var found = new List<string>();
        if (text.Length < 2 || !Directory.Exists(home)) return found;

        var visited = 0;
        var level = new List<string> { home };
        for (var depth = 0; depth < 3 && level.Count > 0 && found.Count < limit; depth++)
        {
            var next = new List<string>();
            foreach (var folder in level)
            {
                IEnumerable<string> entries;
                try
                {
                    entries = Directory.EnumerateFileSystemEntries(folder).OrderBy(e => e, StringComparer.OrdinalIgnoreCase).ToList();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var entry in entries)
                {
                    var name = Path.GetFileName(entry);
                    if (name.StartsWith('.') || ++visited > MaxVisited) continue;

                    if (TextSearch.Matches(name, text)) found.Add(entry);
                    if (found.Count >= limit) return found;
                    if (Directory.Exists(entry)) next.Add(entry);
                }
            }

            level = next;
        }

        return found;
    }

    /// <summary>Otvara Podešavanja na zadatoj strani.</summary>
    public void OpenSettingsPage(string page)
    {
        OpenFromFlyout("Podešavanja");
        if (ActiveWindow?.Content is SettingsViewModel settings) settings.RequestPage(page);
    }

    // posle svake promene upita: strane odmah, fajlovi iz pozadine (stari odgovor se odbacuje)
    private void RefreshFinds()
    {
        var request = ++_findRequest;
        var query = _launcherQuery;
        LauncherFinds.Clear();
        foreach (var page in FindSettingsPages(query))
            LauncherFinds.Add(new LauncherFindViewModel(page, "Podešavanja", Icons.Settings, new RelayCommand(() => OpenSettingsPage(page))));
        Raise(nameof(HasLauncherFinds));
        if (query.Trim().Length < 2 || Calc.LooksLikeExpression(query)) return;

        var home = Services.Files.Home;
        Finding = AddFilesAsync(request, home, query);
    }

    private async Task AddFilesAsync(int request, string home, string query)
    {
        var files = await Task.Run(() => FindFiles(home, query));
        if (request != _findRequest) return;

        foreach (var file in files)
        {
            var folder = Path.GetDirectoryName(file) ?? home;
            var isFolder = Directory.Exists(file);
            LauncherFinds.Add(new LauncherFindViewModel(Path.GetFileName(file), folder == home ? "Lični folder" : Path.GetRelativePath(home, folder),
                isFolder ? Icons.Folder : Icons.File, new RelayCommand(() =>
                {
                    CloseFlyouts(restoreFocus: false);
                    if (isFolder) OpenFolder(file);
                    else OpenFile(file);
                })));
        }

        Raise(nameof(HasLauncherFinds));
    }
}
