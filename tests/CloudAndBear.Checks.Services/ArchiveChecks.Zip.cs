using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using CloudAndBear.Ui.Services;

/// <summary>
/// <c>.zip</c> i AppImage. Prava, veze i sadržaj AppImage fajla proveravaju se na Linuxu (<c>--archives</c>; tamo
/// trebaju <c>mksquashfs</c> i <c>unsquashfs</c>).
/// </summary>
public static partial class ArchiveChecks
{
    // zip kakav pravi Linux (sa pravima i vezama); "windows" = bez prava, kao kad se pravi na Windowsu
    private static string Zip(string path, bool windows, params Item[] items)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var item in items)
        {
            var entry = zip.CreateEntry(item.Name);
            uint unix = item.Link is not null ? 0xA1FFu : item.Name.EndsWith('/') ? 0x41EDu : item.Run ? 0x81EDu : 0x81A4u;
            entry.ExternalAttributes = windows ? 0 : unchecked((int)(unix << 16));
            if (item.Name.EndsWith('/')) continue;
            using var stream = entry.Open();
            stream.Write(item.Link is not null ? Text(item.Link) : item.Data ?? []);
        }

        return path;
    }

    private static async Task Zips(Action<bool, string> check, string root)
    {
        var installer = new ArchiveInstaller(Path.Combine(root, "zip dom"));
        var data = Path.Combine(root, "zip dom", ".local", "share");
        check(ArchiveInstaller.CanInstall("a.zip") && ArchiveInstaller.CanInstall("B.ZIP") && ArchiveInstaller.CanInstall("c.AppImage")
              && ArchiveInstaller.IsAppImage("c.APPIMAGE") && !ArchiveInstaller.IsAppImage("c.zip"), "zip i AppImage: prepoznaju se po nastavku");

        var made = Zip(Path.Combine(root, "Alatka-linux-x64.zip"), false,
            new("Alatka/"), new("Alatka/alatka", Elf(), Run: true), new("Alatka/libx.so", Elf(), Run: true),
            new("Alatka/icon.png", Png(128)), new("Alatka/LICENSE", Text("x")), new("__MACOSX/Alatka/._alatka", Text("x")),
            new("Alatka/veza", Link: "alatka"), new("Alatka/van", Link: "../../.."));
        var (info, problem) = await installer.InspectAsync(made);
        check(info is { Name: "Alatka", Root: "Alatka", Icon: "icon.png", Terminal: false } && Programs(info) == "alatka",
            $"zip: program, ikona i gornji folder ({problem}; {info?.Name}; {info?.Root}; {Programs(info)}; {info?.Icon})");
        var (id, failed) = await installer.InstallAsync(info!, "Alatka", info!.Programs[0], terminal: false);
        var folder = installer.FolderFor("Alatka");
        check(id == "cab-alatka" && File.Exists(Path.Combine(folder, "alatka")) && File.Exists(Path.Combine(folder, "LICENSE"))
              && !Directory.Exists(Path.Combine(folder, "__MACOSX")), $"zip: raspakovan ({failed})");
        if (OperatingSystem.IsLinux())
            check(File.GetUnixFileMode(Path.Combine(folder, "alatka")).HasFlag(UnixFileMode.UserExecute)
                  && new FileInfo(Path.Combine(folder, "veza")).LinkTarget == "alatka" && new FileInfo(Path.Combine(folder, "van")).LinkTarget is null
                  && !File.Exists(Path.Combine(folder, "van")), "zip: prava i veze, a veza van foldera se ne pravi");

        // zip sa Windowsa ne zna za prava izvršavanja
        var windows = Zip(Path.Combine(root, "win-alat.zip"), true,
            new("alat", Elf()), new("pokreni.sh", Text("#!/bin/sh\n")), new("pomocni", Text("#!/bin/sh\n")), new("LICENSE", Text("x")));
        var (plain, plainProblem) = await installer.InspectAsync(windows);
        check(plain is { Root: "" } && Programs(plain) == "alat, pokreni.sh, pomocni", $"zip: bez prava, po sadržaju ({plainProblem}; {Programs(plain)})");
        var (plainId, _) = await installer.InstallAsync(plain!, "Win alat", plain!.Programs[0], terminal: true);
        var plainFolder = installer.FolderFor("Win alat");
        check(plainId == "cab-win-alat", "zip: bez prava, instaliran");
        if (OperatingSystem.IsLinux())
            check(File.GetUnixFileMode(Path.Combine(plainFolder, "pomocni")).HasFlag(UnixFileMode.UserExecute)
                  && !File.GetUnixFileMode(Path.Combine(plainFolder, "LICENSE")).HasFlag(UnixFileMode.UserExecute)
                  && new FileInfo(Path.Combine(root, "zip dom", ".local", "bin", "alat")).LinkTarget == Path.Combine(plainFolder, "alat"),
                "zip: bez prava, programi i skripte se mogu pokrenuti");

        // neki alati svemu upišu 600: o izvršavanju se tada ne zna ništa
        var closed = Path.Combine(root, "zatvoren.zip");
        Zip(closed, false, new("zatvoren", Elf()), new("pomocni", Text("#!/bin/sh\n")), new("LICENSE", Text("x")));
        using (var zip = ZipFile.Open(closed, ZipArchiveMode.Update))
            foreach (var entry in zip.Entries) entry.ExternalAttributes = unchecked((int)(0x8180u << 16));
        var (shut, _) = await installer.InspectAsync(closed);
        await installer.InstallAsync(shut!, "Zatvoren", shut!.Programs[0], terminal: false);
        check(Programs(shut) == "zatvoren, pomocni", $"zip: prava bez izvršavanja ({Programs(shut)})");
        if (OperatingSystem.IsLinux())
            check(File.GetUnixFileMode(Path.Combine(installer.FolderFor("Zatvoren"), "pomocni")).HasFlag(UnixFileMode.UserExecute),
                "zip: i tada se pomoćni program može pokrenuti");

        var foreign = await installer.InspectAsync(Zip(Path.Combine(root, "windows.zip"), true, new("setup.exe", Text("MZ")), new("citaj.txt", Text("x"))));
        check(foreign.Info is null && foreign.Problem!.StartsWith("U arhivi nema programa"), $"zip: program za Windows ({foreign.Problem})");
        File.WriteAllText(Path.Combine(root, "smece.zip"), "ovo nije arhiva");
        var broken = await installer.InspectAsync(Path.Combine(root, "smece.zip"));
        check(broken.Info is null && broken.Problem!.StartsWith("Arhiva nije pročitana"), $"zip: pokvaren ({broken.Problem})");

        var outside = Path.Combine(root, "napolju2");
        Directory.CreateDirectory(outside);
        var evil = Zip(Path.Combine(root, "zlo2.zip"), false,
            new("zlo/zlo", Elf(), Run: true), new("zlo/../../../napolju2/a", Text("x")), new("../napolju2/b", Text("x")),
            new(outside.Replace('\\', '/') + "/c", Text("x")), new(@"zlo\..\..\..\napolju2\d", Text("x")),
            new("zlo/apsolutna", Link: outside), new("zlo/apsolutna/e", Text("x")));
        var (bad, badProblem) = await installer.InspectAsync(evil);
        if (bad is not null) await installer.InstallAsync(bad, "Zlo2", bad.Programs[0], terminal: false);
        check(bad is not null && !Directory.EnumerateFileSystemEntries(outside).Any(), $"zip: ništa se ne upisuje van foldera ({badProblem})");

        // AppImage zapakovan u zip pokreće se bez FUSE-a
        var wrapped = Zip(Path.Combine(root, "Slika-1.0.zip"), false, new Item("Slika-1.0.AppImage", Elf(), Run: true));
        var (inner, _) = await installer.InspectAsync(wrapped);
        await installer.InstallAsync(inner!, "Slika", inner!.Programs[0], terminal: false);
        var command = DesktopEntries.Scan([data], _ => true).Single(p => p.Id == "cab-slika").Command;
        check(command.Count == 3 && command[0] == "env" && command[1] == "APPIMAGE_EXTRACT_AND_RUN=1" && command[2].EndsWith("Slika-1.0.AppImage"),
            $"zip: AppImage unutra ({string.Join('|', command)})");
        check(ArchiveInstaller.CommandName(inner.Programs[0], "Slika") == "slika"
              && ArchiveInstaller.CommandName(new ArchiveProgram("bin/alat.sh"), "Nešto") == "alat", "zip: ime komande");
    }

    // ELF zaglavlje iza kojeg je sadržaj; tabela sekcija je prazna, pa sadržaj počinje odmah
    private static byte[] Image(byte[] content, bool wide = true)
    {
        var head = new byte[64];
        "\u007fELF"u8.CopyTo(head);
        head[4] = (byte)(wide ? 2 : 1);
        head[5] = 1;
        "AI\u0002"u8.CopyTo(head.AsSpan(8));
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(18), (ushort)(wide ? 0x3E : 0x03));
        if (wide) BinaryPrimitives.WriteUInt64LittleEndian(head.AsSpan(0x28), 64);
        else BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(0x20), 64);
        return [.. head, .. content];
    }

    private static async Task Images(Action<bool, string> check, string root)
    {
        var installer = new ArchiveInstaller(Path.Combine(root, "slika dom $1"));
        string Saved(string name, byte[] bytes)
        {
            var path = Path.Combine(root, name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        check(ArchiveInstaller.ImageStart(Saved("a.AppImage", Image("hsqs...."u8.ToArray()))) is (64, "amd64")
              && ArchiveInstaller.ImageStart(Saved("b.AppImage", Image("hsqs...."u8.ToArray(), wide: false))) is (64, "i386"),
            "AppImage: nalazi sadržaj iza programa");
        check(ArchiveInstaller.ImageStart(Saved("c.AppImage", Image("DWARFS.."u8.ToArray()))) is null
              && ArchiveInstaller.ImageStart(Saved("d.AppImage", Elf())) is null && ArchiveInstaller.ImageStart(Saved("e.AppImage", Text("x"))) is null,
            "AppImage: drugačiji sadržaj nije podržan");
        var junk = await installer.InspectAsync(Saved("smece.AppImage", Text("ovo nije slika")));
        check(junk.Info is null && junk.Problem!.StartsWith("Ovaj AppImage nije podržan"), $"AppImage: neispravan ({junk.Problem})");

        if (!OperatingSystem.IsLinux()) return;

        // prava slika, onako kako je pravi linuxdeploy: .desktop i ikona su veze, ikone u temi
        string Source(string name, bool launcher = true, string? run = null)
        {
            var source = Path.Combine(root, name);
            Directory.CreateDirectory(Path.Combine(source, "usr", "bin"));
            if (run is not null) File.CreateSymbolicLink(Path.Combine(source, "AppRun"), run);
            else
            {
                File.WriteAllText(Path.Combine(source, "AppRun"), "#!/bin/sh\necho \"APPDIR=$APPDIR\"\n");
                File.SetUnixFileMode(Path.Combine(source, "AppRun"), (UnixFileMode)0x1ED);
            }

            if (!launcher) return source;

            File.WriteAllText(Path.Combine(source, "usr", "bin", "crtez.desktop"),
                "[Desktop Entry]\nType=Application\nName=Crtež\nExec=AppRun --no-sandbox %U\nIcon=crtez\nStartupWMClass=crtez-prozor\n");
            File.CreateSymbolicLink(Path.Combine(source, "Crtez Program.desktop"), "usr/bin/crtez.desktop");
            foreach (var width in new[] { 32, 128, 512 })
            {
                var icons = Path.Combine(source, "usr", "share", "icons", "hicolor", $"{width}x{width}", "apps");
                Directory.CreateDirectory(icons);
                File.WriteAllBytes(Path.Combine(icons, "crtez.png"), Png(width));
            }

            File.CreateSymbolicLink(Path.Combine(source, "crtez.png"), "usr/share/icons/hicolor/32x32/apps/crtez.png");
            File.CreateSymbolicLink(Path.Combine(source, "van"), "/etc/hostname");
            return source;
        }

        string Made(string file, string source)
        {
            var content = Path.Combine(root, file + ".sqfs");
            using (var process = Process.Start("mksquashfs", [source, content, "-noappend", "-quiet", "-no-progress"])) process.WaitForExit();
            return Saved(file, Image(File.ReadAllBytes(content)));
        }

        // fascikla bez prava pisanja, kakvih ima u nekim slikama
        var drawing = Source("crtez izvor");
        var locked = Path.Combine(drawing, "usr", "zakljucano");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(locked, "fajl"), "x");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var file = Made("Crtez-2.0-x86_64.AppImage", drawing);
        File.SetUnixFileMode(locked, (UnixFileMode)0x1ED);

        var (info, problem) = await installer.InspectAsync(file);
        check(info is { Name: "Crtež", Window: "crtez-prozor", Terminal: false, Icon: "usr/share/icons/hicolor/128x128/apps/crtez.png", Size: > 0 }
              && info.Programs is [{ Path: "AppRun", Machine: "amd64" }], $"AppImage: naziv, ikona i program ({problem}; {info?.Name}; {info?.Window}; {info?.Icon})");
        var (id, failed) = await installer.InstallAsync(info!, "Crtež", info!.Programs[0], terminal: false);
        var folder = installer.FolderFor("Crtež");
        var data = Path.Combine(root, "slika dom $1", ".local", "share");
        var entry = DesktopEntries.Scan([data]).SingleOrDefault();
        check(id == "cab-crtez" && entry is { Name: "Crtež" } && entry.Command.SequenceEqual(["env", $"APPDIR={folder}", Path.Combine(folder, "AppRun")])
              && entry.Icon == Path.Combine(folder, "usr", "share", "icons", "hicolor", "128x128", "apps", "crtez.png"),
            $"AppImage: raspakovan i u pokretaču ({failed}; {string.Join('|', entry?.Command ?? [])})");
        check(DesktopEntries.Identify([data], "crtez-prozor") is { Id: "cab-crtez" }, "AppImage: prozor se prepoznaje");

        var start = new ProcessStartInfo(entry!.Command[0], entry.Command.Skip(1)) { RedirectStandardOutput = true };
        using (var process = Process.Start(start)!)
        {
            var said = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            check(said == $"APPDIR={folder}", $"AppImage: program se pokreće i zna svoj folder ({said})");
        }

        var listed = installer.Installed().Single(i => i.Id == "cab-crtez");
        check(installer.Remove(listed) is null && !Directory.Exists(folder), "AppImage: uklanja se i sa zaključanom fasciklom u sebi");

        await installer.InstallAsync(info, "Crtež", info.Programs[0], terminal: true);
        check(new FileInfo(Path.Combine(root, "slika dom $1", ".local", "bin", "crtez")).LinkTarget == Path.Combine(folder, "AppRun"),
            "AppImage: komanda za Terminal po nazivu");

        var (bare, _) = await installer.InspectAsync(Made("Bez-opisa-1.2-x86_64.AppImage", Source("bez opisa", launcher: false)));
        check(bare is { Name: "Bez opisa", Icon: null, Window: null }, $"AppImage: bez .desktop fajla ({bare?.Name})");
        var empty = Path.Combine(root, "prazna slika");
        Directory.CreateDirectory(empty);
        File.WriteAllText(Path.Combine(empty, "nesto"), "x");
        var none = await installer.InspectAsync(Made("Prazna.AppImage", empty));
        check(none.Info is null && none.Problem == "U AppImage fajlu nema programa AppRun.", $"AppImage: bez AppRun ({none.Problem})");
        var (escaping, _) = await installer.InspectAsync(Made("Bezi.AppImage", Source("bezi", launcher: false, run: "/bin/true")));
        var refused = await installer.InstallAsync(escaping!, "Bezi", escaping!.Programs[0], terminal: false);
        check(refused.Id is null && refused.Problem!.Contains("van foldera") && !Directory.Exists(installer.FolderFor("Bezi")),
            $"AppImage: AppRun koji pokazuje napolje ({refused.Problem})");
    }
}
