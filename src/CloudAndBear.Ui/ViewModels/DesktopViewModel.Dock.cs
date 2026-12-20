using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Dok uz levu ivicu: okruženja i njihovi podrazumevani programi (vidi <see cref="DockViewModel"/>). Pored naših aplikacija i
/// instaliranih programa, okruženje može da ima i alat za terminal (<c>tool:ime</c>), koji se vidi samo kad je instaliran.
/// </summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Alat za terminal u doku: naslov i komanda. Otvara se u našem Terminalu.</summary>
    public sealed record DockTool(string Title, IReadOnlyList<string> Command);

    /// <summary>Alati koje okruženja nude; ključ je ime programa na disku (u doku <c>tool:ime</c>).</summary>
    public static IReadOnlyDictionary<string, DockTool> DockTools { get; } = new Dictionary<string, DockTool>
    {
        ["k9s"] = new("Kubernetes u terminalu (k9s)", ["k9s"]),
        // putanja do javne adrese pokazuje gde veza zapinje: u kući, kod provajdera ili dalje
        ["mtr"] = new("Dijagnostika mreže (mtr do 1.1.1.1)", ["mtr", "1.1.1.1"]),
    };

    public DockViewModel Dock { get; private set; } = null!;

    /// <summary>Da li je program instaliran (traži se u PATH-u); provera može da ga zameni.</summary>
    public Func<string, bool> HasCommand { get; set; } = CommandExists;

    private void CreateDock()
    {
        Dock = new DockViewModel(DockEntry, Open, key => Services.Settings.Current.DockApps?.GetValueOrDefault(key));
        // okruženje izabrano pre gašenja ostaje izabrano
        if (Dock.Environments.FirstOrDefault(e => e.Key == Services.Settings.Current.Environment) is { } saved) Dock.Select(saved);
        Dock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DockViewModel.Selected) && Services.Settings.Current.Environment != Dock.Selected.Key)
                Services.Settings.Update(s => s with { Environment = Dock.Selected.Key });
        };
    }

    /// <summary>Program je u doku izabranog okruženja.</summary>
    public bool IsInDock(string key) => Dock.Apps.Any(a => a.App.Group == key);

    /// <summary>Korisnik je menjao programe izabranog okruženja (pa postoji povratak na podrazumevane).</summary>
    public bool IsDockCustom => Services.Settings.Current.DockApps?.ContainsKey(Dock.Selected.Key) == true;

    /// <summary>Kači program u dok izabranog okruženja (na kraj) ili ga otkači; pamti se po okruženju.</summary>
    public void SetDockApp(string key, bool pinned)
    {
        var apps = Dock.Apps.Select(a => a.App.Group).Where(g => g != key).ToList();
        if (pinned) apps.Add(key);
        SaveDockApps(apps);
    }

    /// <summary>Vraća podrazumevane programe izabranog okruženja.</summary>
    public void ResetDockApps() => SaveDockApps(null);

    private void SaveDockApps(IReadOnlyList<string>? apps)
    {
        var all = new Dictionary<string, IReadOnlyList<string>>(Services.Settings.Current.DockApps ?? new Dictionary<string, IReadOnlyList<string>>());
        if (apps is null) all.Remove(Dock.Selected.Key);
        else all[Dock.Selected.Key] = apps;
        Services.Settings.Update(s => s with { DockApps = all.Count > 0 ? all : null });
        Dock.Refresh();
    }

    /// <summary>Desni klik na program u doku: otvaranje, otkačivanje i povratak na podrazumevane programe okruženja.</summary>
    public void OpenDockAppMenu(DockAppViewModel app, Avalonia.Point at)
    {
        var environment = Dock.Selected.Title;
        ShowMenu(new TaskMenuViewModel(app.Title, [],
        [
            Action("Otvori", () => Open(app.App)),
            Action($"Otkači iz okruženja {environment}", () => SetDockApp(app.App.Group, false)),
            .. IsDockCustom ? new[] { Action("Vrati podrazumevane programe okruženja", ResetDockApps) } : [],
        ], At: at));
    }

    // naša aplikacija ili instaliran program po ključu, ili alat za terminal (tool:ime) kad je instaliran
    private AppInfo? DockEntry(string key)
    {
        if (!key.StartsWith("tool:", StringComparison.Ordinal)) return EntryFor(key);

        var name = key["tool:".Length..];
        if (!DockTools.TryGetValue(name, out var tool) || !HasCommand(name)) return null;

        return new AppInfo(tool.Title, Icons.Terminal,
            () => new TerminalViewModel(Services.Terminal, tool.Command[0], tool.Command.Skip(1).ToList(), 90, 26),
            Width: 820, Height: 520, AllowMultiple: true, Key: key);
    }

    private static bool CommandExists(string name)
    {
        if (!OperatingSystem.IsLinux()) return false;   // pregled na PC-u: alata nema

        return (Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin")
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Any(folder => File.Exists(Path.Combine(folder, name)));
    }
}
