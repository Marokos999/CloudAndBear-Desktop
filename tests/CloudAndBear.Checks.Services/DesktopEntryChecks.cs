using CloudAndBear.Ui.Services;

/// <summary>Čitanje <c>.desktop</c> fajlova za pokretač (izmišljene fascikle podataka).</summary>
public static class DesktopEntryChecks
{
    public static void Run(Action<bool, string> check)
    {
        Commands(check);
        Scan(check);
    }

    private static void Commands(Action<bool, string> check)
    {
        void Is(string exec, params string[] words)
        {
            var got = DesktopEntries.Command(exec, "Ime programa");
            check(got.SequenceEqual(words), $"programi: Exec '{exec}' ({string.Join("|", got)})");
        }

        Is("firefox-esr %u", "firefox-esr");
        Is("/usr/bin/foot", "/usr/bin/foot");
        Is("env  MOZ=1\tgimp-2.10 %F", "env", "MOZ=1", "gimp-2.10");
        Is("\"/opt/Moj program/bin\" --ime=%c 100%%", "/opt/Moj program/bin", "--ime=Ime programa", "100%");
        Is("sh -c \"echo \\\"a b\\\" \\$HOME\"", "sh", "-c", "echo \"a b\" $HOME");
        Is("vlc --file=%f \"\" %i", "vlc", "--file=", "");
        Is("   ");
    }

    private static void Scan(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "cab-programi-" + Guid.NewGuid().ToString("N"));
        var user = Path.Combine(root, "korisnik");
        var system = Path.Combine(root, "sistem");

        void Entry(string data, string file, params string[] lines)
        {
            var path = Path.Combine(data, "applications", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, lines.Prepend("[Desktop Entry]"));
        }

        string Icon(string data, params string[] parts)
        {
            var path = Path.Combine([data, .. parts]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [1]);
            return path;
        }

        string[] App(string name, string exec, params string[] more) => ["Type=Application", "Name=" + name, "Exec=" + exec, .. more];

        try
        {
            Entry(system, "firefox-esr.desktop", "# komentar", "Type=Application", "Name=Firefox ESR", "Name[sr]=Фајерфокс",
                "Exec=/usr/lib/firefox-esr/firefox-esr %u", "Icon=firefox-esr", "Terminal=false",
                "[Desktop Action new-window]", "Name=Novi prozor", "Exec=nema --new-window");
            Entry(system, "htop.desktop", App("Htop", "htop", "Terminal=true", "Icon=htop"));
            Entry(system, "gimp.desktop", App("GNU Image Manipulation Program", "gimp %U", "Name[sr@latin]=Gimp na našem", "Icon=gimp.png"));
            Entry(system, "kde/okular.desktop", App("Okular", "okular", "NotShowIn=GNOME;XFCE;", "Icon=/nema/ikona.png"));
            Entry(system, "nas.desktop", App("Samo kod nas", "nas", "OnlyShowIn=GNOME;CloudAndBear;"));
            Entry(system, "razmak.desktop", App("Dve\\sreči", "razmak", "TryExec=razmak"));
            Entry(system, "skriven.desktop", App("Skriven", "foot", "NoDisplay=true"));
            Entry(system, "obrisan.desktop", App("Obrisan", "foot", "Hidden=true"));
            Entry(system, "gnome.desktop", App("Samo GNOME", "foot", "OnlyShowIn=GNOME;"));
            Entry(system, "ne-kod-nas.desktop", App("Ne kod nas", "foot", "NotShowIn=CloudAndBear;"));
            Entry(system, "veza.desktop", "Type=Link", "Name=Veza", "URL=https://example.org");
            Entry(system, "fali.desktop", App("Nije instaliran", "nema-ga"));
            Entry(system, "fali-tryexec.desktop", App("Nema TryExec", "foot", "TryExec=nema-ga"));
            Entry(system, "bez-imena.desktop", "Type=Application", "Exec=foot");
            Entry(system, "bez-komande.desktop", "Type=Application", "Name=Bez komande");
            File.WriteAllText(Path.Combine(system, "applications", "smece.desktop"), "\0\u0001nije ini\n=\n[Desktop Entry\n");
            Entry(system, "zamenjen.desktop", App("Sistemski", "foot"));
            Entry(user, "zamenjen.desktop", App("Korisnikov", "foot -a moj"));
            Entry(system, "ugasen.desktop", App("Ugašen", "foot"));
            Entry(user, "ugasen.desktop", App("Ugašen", "foot", "Hidden=true"));

            var firefoxSmall = Icon(system, "icons", "hicolor", "32x32", "apps", "firefox-esr.png");
            var firefox = Icon(system, "icons", "hicolor", "48x48", "apps", "firefox-esr.png");
            var gimp = Icon(system, "pixmaps", "gimp.png");
            Icon(system, "icons", "hicolor", "scalable", "apps", "htop.svg");

            var installed = new HashSet<string> { "/usr/lib/firefox-esr/firefox-esr", "htop", "gimp", "okular", "nas", "razmak", "foot" };
            var programs = DesktopEntries.Scan([user, system, Path.Combine(root, "nema"), ""], installed.Contains);
            var names = string.Join(", ", programs.Select(p => p.Name));
            check(programs.Select(p => p.Name).SequenceEqual(["Dve reči", "Firefox ESR", "Gimp na našem", "Htop", "Korisnikov", "Okular", "Samo kod nas"]),
                $"programi: samo oni koji se prikazuju, po imenu ({names})");
            ExternalProgram? Named(string name) => programs.FirstOrDefault(p => p.Name == name);
            check(Named("Firefox ESR") is { Terminal: false, Command: ["/usr/lib/firefox-esr/firefox-esr"] } f && f.Icon == firefox && f.Icon != firefoxSmall,
                $"programi: komanda i PNG ikona od 48 tačaka ({Named("Firefox ESR")?.Icon})");
            check(Named("Htop") is { Terminal: true, Icon: null }, "programi: program za terminal, SVG ikona se preskače");
            check(Named("Gimp na našem")?.Icon == gimp && Named("Okular")?.Icon is null, "programi: ikona iz pixmaps; nepostojeća putanja se ne uzima");
            check(Named("Korisnikov") is { Command: ["foot", "-a", "moj"] }, "programi: korisnikov fajl zamenjuje sistemski (i sakriva ga)");
            check(DesktopEntries.Scan([Path.Combine(root, "nema")]).Count == 0, "programi: bez fascikle nema programa");

            ExternalProgram? Handler(string id) => DesktopEntries.Handler([user, system], id, "/tmp/izveštaj o radu.pdf", installed.Contains);
            Entry(system, "citac.desktop", App("Čitač", "foot --open-file=%f %i", "NoDisplay=true"));
            Entry(system, "bez-polja.desktop", App("Bez polja", "gimp -n", "Terminal=true"));
            check(Handler("citac.desktop") is { Name: "Čitač", Command: ["foot", "--open-file=/tmp/izveštaj o radu.pdf"] },
                $"programi: otvaranje fajla, i skrivenim programom ({string.Join("|", Handler("citac.desktop")?.Command ?? [])})");
            check(Handler("bez-polja.desktop") is { Terminal: true, Command: ["gimp", "-n", "/tmp/izveštaj o radu.pdf"] }, "programi: bez %f fajl ide na kraj");
            check(Handler("firefox-esr.desktop") is { Command: ["/usr/lib/firefox-esr/firefox-esr", "/tmp/izveštaj o radu.pdf"] }, "programi: %u dobija putanju");
            check(Handler("kde-okular.desktop") is { Name: "Okular" }, "programi: ime sa crticom iz podfascikle");
            check(Handler("zamenjen.desktop") is { Name: "Korisnikov" } && Handler("ugasen.desktop") is null, "programi: korisnikov fajl ima prednost i pri otvaranju");
            check(Handler("nema.desktop") is null && Handler("") is null && Handler("../sistem/applications/htop.desktop") is null
                  && Handler("fali.desktop") is null && Handler("veza.desktop") is null, "programi: nepostojeći, neinstaliran i sumnjiv naziv");
            check(DesktopEntries.IsInstalled(Environment.ProcessPath!) && !DesktopEntries.IsInstalled("cab-nema-ovog-programa")
                  && !DesktopEntries.IsInstalled(Path.Combine(root, "nema")), "programi: provera da li program postoji");

            // ikona prozora po app_id
            var byClass = Icon(system, "pixmaps", "klasa.png");
            var dotted = Icon(system, "pixmaps", "tacke.png");
            var loose = Icon(system, "pixmaps", "samo-ikona.png");
            Entry(system, "sa-klasom.desktop", App("Sa klasom", "foot", "StartupWMClass=Moja-Klasa", "Icon=klasa", "NoDisplay=true"));
            Entry(system, "org.primer.Beleske.desktop", App("Beleške", "foot", "Icon=tacke"));
            string? Window(string appId) => DesktopEntries.Identify([user, system], appId).Icon;
            check(DesktopEntries.Identify([user, system], "moja-klasa") is { Id: "sa-klasom", Name: "Sa klasom" }
                  && DesktopEntries.Identify([user, system], "Firefox-ESR") is { Id: "firefox-esr", Name: "Firefox ESR" }
                  && DesktopEntries.Identify([user, system], "nema") is { Id: "nema", Name: null, Icon: null }
                  && DesktopEntries.Identify([user, system], "") is { Id: "", Name: null }, "programi: prozor se prepoznaje kao svoj program");
            check(programs.Single(p => p.Name == "Firefox ESR").Id == "firefox-esr" && programs.Single(p => p.Name == "Okular").Id == "kde-okular",
                "programi: ime .desktop fajla, i iz podfascikle");
            check(Window("firefox-esr") == firefox && Window("Firefox-ESR") == firefox && Window("gimp") == gimp,
                $"programi: ikona prozora po imenu .desktop fajla ({Window("firefox-esr")})");
            check(Window("moja-klasa") == byClass && Window("org.primer.Beleske") == dotted && Window("beleske") == dotted,
                $"programi: i po StartupWMClass i kraju imena sa tačkama ({Window("moja-klasa")}, {Window("beleske")})");
            check(Window("samo-ikona") == loose && Window("htop") is null && Window("nema") is null && Window("") is null
                  && Window("../pixmaps/gimp") is null, "programi: ikona istog imena, a bez PNG-a i za sumnjiv naziv je nema");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
