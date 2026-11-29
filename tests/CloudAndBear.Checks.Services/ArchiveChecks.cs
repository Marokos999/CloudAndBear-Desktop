using System.Buffers.Binary;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using CloudAndBear.Ui.Services;

/// <summary>
/// Instalacija iz arhive, nad pravim arhivama u privremenom folderu. Na Linuxu proverava i veze, prava i <c>xz</c>
/// (pokreni sa <c>--archives</c>).
/// </summary>
public static partial class ArchiveChecks
{
    private sealed record Item(string Name, byte[]? Data = null, bool Run = false, string? Link = null);

    private static byte[] Elf(ushort machine = 0x3E)
    {
        var bytes = new byte[64];
        "\u007fELF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(18), machine);
        return bytes;
    }

    private static byte[] Png(int width)
    {
        var bytes = new byte[32];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), (uint)width);
        return bytes;
    }

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    private static string Programs(ArchiveInfo? info) => string.Join(", ", info?.Programs.Select(p => p.Path) ?? []);

    private static string Tar(string path, params Item[] items)
    {
        var plain = path.EndsWith(".xz", StringComparison.Ordinal) ? path[..^3] : path;
        using (var file = File.Create(plain))
        using (Stream stream = plain.EndsWith(".gz", StringComparison.Ordinal) ? new GZipStream(file, CompressionLevel.Fastest) : file)
        using (var writer = new TarWriter(stream, TarEntryFormat.Pax))
            foreach (var item in items)
            {
                var type = item.Link is not null ? TarEntryType.SymbolicLink
                    : item.Name.EndsWith('/') ? TarEntryType.Directory : TarEntryType.RegularFile;
                var entry = new PaxTarEntry(type, item.Name)
                {
                    Mode = (UnixFileMode)(item.Run || type == TarEntryType.Directory ? 0x1ED : 0x1A4),   // 755 i 644
                };
                if (item.Link is not null) entry.LinkName = item.Link;
                else if (type == TarEntryType.RegularFile) entry.DataStream = new MemoryStream(item.Data ?? []);
                writer.WriteEntry(entry);
            }

        if (plain != path)
        {
            using var process = Process.Start("xz", ["-f", plain]);
            process.WaitForExit();
        }

        return path;
    }

    public static async Task Run(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("cab-arhive-").FullName;
        try
        {
            await Inspect(check, root);
            await Install(check, root);
            await Unsafe(check, root);
            await Zips(check, root);
            await Images(check, root);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static async Task Inspect(Action<bool, string> check, string root)
    {
        var installer = new ArchiveInstaller(Path.Combine(root, "dom"));
        async Task<(ArchiveInfo? Info, string? Problem)> Read(string file, params Item[] items) =>
            await installer.InspectAsync(Tar(Path.Combine(root, file), items));

        check(ArchiveInstaller.CanInstall("a.tar.gz") && ArchiveInstaller.CanInstall("B.TAR.XZ") && ArchiveInstaller.CanInstall("c.tgz")
              && !ArchiveInstaller.CanInstall("dnevnik.gz") && !ArchiveInstaller.CanInstall("paket.deb"), "arhive: prepoznaju se po nastavku");

        // program sa prozorom (kao Postman): ikona, pomoćni fajlovi i biblioteke
        var (postman, problem) = await Read("postman-linux-x64.tar.gz",
            new("Postman/"), new("Postman/app/Postman", Elf(), Run: true), new("Postman/app/libffmpeg.so", Elf(), Run: true),
            new("Postman/app/chrome-sandbox", Elf(), Run: true), new("Postman/app/resources/icons/icon_16.png", Png(16)),
            new("Postman/app/resources/icons/icon_128.png", Png(128)), new("Postman/app/resources/slika.png", Png(128)),
            new("Postman/README", Text("x")));
        check(postman is { Name: "Postman", Root: "Postman", Terminal: false, Icon: "app/resources/icons/icon_128.png" }
              && postman.Programs is [{ Path: "app/Postman", Machine: "amd64" }],
            $"arhive: program sa prozorom ({problem}; {postman?.Name}; {Programs(postman)}; {postman?.Icon})");

        // komanda za terminal (kao helm i k9s)
        var (helm, _) = await Read("helm-v3.14.0-linux-amd64.tar.gz",
            new("linux-amd64/helm", Elf(), Run: true), new("linux-amd64/LICENSE", Text("x")), new("linux-amd64/README.md", Text("x")));
        check(helm is { Name: "Helm", Terminal: true, Icon: null, Root: "linux-amd64" } && Programs(helm) == "helm",
            $"arhive: komanda za terminal ({helm?.Name}; {Programs(helm)})");
        var (k9s, _) = await Read("k9s_Linux_amd64.tar.gz", new("LICENSE", Text("x")), new("k9s", Elf(), Run: true));
        check(k9s is { Name: "K9s", Terminal: true, Root: "" } && Programs(k9s) == "k9s", $"arhive: bez gornjeg foldera ({k9s?.Name})");

        // skripta i program u bin/, ikona po imenu; arhitektura drugog računara ide na kraj
        var (rider, _) = await Read("JetBrains.Rider-2024.1.2.tar.gz",
            new("JetBrains Rider-2024.1.2/bin/fsnotifier", Elf(), Run: true), new("JetBrains Rider-2024.1.2/bin/rider.sh", Text("#!/bin/sh\n")),
            new("JetBrains Rider-2024.1.2/bin/rider", Elf(), Run: true), new("JetBrains Rider-2024.1.2/bin/rider.png", Png(128)),
            new("JetBrains Rider-2024.1.2/plugins/arm/rider", Elf(0xB7), Run: true), new("JetBrains Rider-2024.1.2/lib/x.so.1", Elf(), Run: true),
            new("JetBrains Rider-2024.1.2/bin/beleske.txt", Text("x"), Run: true));
        check(rider is { Name: "JetBrains Rider", Icon: "bin/rider.png", Terminal: false } && rider.Programs[0].Path is "bin/rider" or "bin/rider.sh"
              && rider.Programs[^1].Machine == "arm64" && rider.Programs.Count == 4,
            $"arhive: izbor programa ({rider?.Name}; {Programs(rider)}; {rider?.Icon})");

        var (named, _) = await Read("alat.tar.gz", new("alat/pokreni.sh", Text("#!/bin/sh\n")),
            new("alat/share/alat.desktop", Text("[Desktop Entry]\nName=Moj Alat\nIcon=znak\n")), new("alat/share/znak.png", Png(64)));
        check(named is { Name: "Moj Alat", Icon: "share/znak.png", Terminal: false }, $"arhive: naziv i ikona iz .desktop fajla ({named?.Name}, {named?.Icon})");

        // mnoge arhive i slikama i .desktop fajlu daju pravo izvršavanja
        var (marked, _) = await Read("alat2.tar.gz", new("alat2/alat2", Elf(), Run: true),
            new("alat2/share/pokretac.desktop", Text("#!/usr/bin/env xdg-open\n[Desktop Entry]\nName=Alat Dva\nIcon=znak\n"), Run: true),
            new("alat2/share/znak.png", Png(64), Run: true));
        check(marked is { Name: "Alat Dva", Icon: "share/znak.png", Terminal: false } && Programs(marked) == "alat2",
            $"arhive: slika i .desktop sa pravom izvršavanja ({marked?.Name}; {Programs(marked)}; {marked?.Icon})");

        var source = await Read("program-1.0.tar.gz",new("program-1.0/configure", Text("#!/bin/sh\n")), new("program-1.0/main.c", Text("x")));
        check(source.Info is null || source.Info.Programs.Count > 0, "arhive: izvorni kod sa skriptom configure");
        var code = await Read("izvor-1.0.tar.gz", new("izvor-1.0/Makefile", Text("x")), new("izvor-1.0/main.c", Text("x")));
        check(code.Info is null && code.Problem!.StartsWith("Ovo je izvorni kod"), $"arhive: izvorni kod ({code.Problem})");
        var nothing = await Read("slike.tar.gz", new Item("slike/a.png", Png(100)));
        check(nothing.Info is null && nothing.Problem!.StartsWith("U arhivi nema programa"), $"arhive: nema šta da se pokrene ({nothing.Problem})");
        File.WriteAllText(Path.Combine(root, "smece.tar.gz"), "ovo nije arhiva");
        var broken = await installer.InspectAsync(Path.Combine(root, "smece.tar.gz"));
        check(broken.Info is null && broken.Problem!.StartsWith("Arhiva nije pročitana"), $"arhive: pokvarena arhiva ({broken.Problem})");
        check((await installer.InspectAsync(Path.Combine(root, "nema.tar.gz"))).Problem == "Fajl nije pronađen.", "arhive: nema fajla");

        if (!OperatingSystem.IsLinux()) return;

        var (xz, xzProblem) = await Read("k9s2.tar.xz", new Item("k9s2", Elf(), Run: true));
        check(xz is { Name: "K9s2" }, $"arhive: tar.xz ({xzProblem})");
        File.WriteAllText(Path.Combine(root, "smece.tar.xz"), "ovo nije arhiva");
        var badXz = await installer.InspectAsync(Path.Combine(root, "smece.tar.xz"));
        check(badXz.Info is null && badXz.Problem!.StartsWith("Arhiva nije pročitana"), $"arhive: pokvaren tar.xz ({badXz.Problem})");
    }

    private static async Task Install(Action<bool, string> check, string root)
    {
        var home = Path.Combine(root, "moj dom $1");   // razmak i znak koji Exec mora da zaštiti
        var installer = new ArchiveInstaller(home);
        var data = Path.Combine(home, ".local", "share");
        var file = Tar(Path.Combine(root, "postman.tar.gz"),
            new("Postman/app/Postman", Elf(), Run: true), new("Postman/app/staro.txt", Text("x")), new("Postman/app/icon.png", Png(128)),
            new("Postman/app/veza", Link: "Postman"), new("Postman/app/libx.so", Elf()));
        var (info, _) = await installer.InspectAsync(file);
        var (id, problem) = await installer.InstallAsync(info!, "Postman", info!.Programs[0], terminal: false);
        var folder = Path.Combine(home, ".local", "opt", "postman");
        var program = Path.Combine(folder, "app", "Postman");
        check(id == "cab-postman" && File.Exists(program) && File.Exists(Path.Combine(folder, "app", "staro.txt")),
            $"arhive: raspakovano u ~/.local/opt ({problem})");
        var scanned = DesktopEntries.Scan([data]).SingleOrDefault();
        check(scanned is { Name: "Postman", Terminal: false, Id: "cab-postman" } && scanned.Command.SequenceEqual([program])
              && scanned.Icon == Path.Combine(folder, "app", "icon.png"),
            $"arhive: pokretač ga vidi ({scanned?.Name}; {string.Join("|", scanned?.Command ?? [])})");
        check(installer.Installed() is [{ Id: "cab-postman", Name: "Postman" } listed] && listed.Folder == folder, "arhive: na spisku instaliranih");
        if (OperatingSystem.IsLinux())
        {
            check(File.GetUnixFileMode(program).HasFlag(UnixFileMode.UserExecute), "arhive: program je izvršan");
            check(new FileInfo(Path.Combine(folder, "app", "veza")).LinkTarget == "Postman", "arhive: veza unutar foldera ostaje");
        }

        // nova verzija zamenjuje staru
        var newer = Tar(Path.Combine(root, "postman2.tar.gz"), new("Postman/app/Postman", Elf(), Run: true), new("Postman/app/novo.txt", Text("x")));
        var (second, _) = await installer.InspectAsync(newer);
        var replaced = await installer.InstallAsync(second!, "Postman", second!.Programs[0], terminal: false);
        check(replaced.Id == "cab-postman" && File.Exists(Path.Combine(folder, "app", "novo.txt")) && !File.Exists(Path.Combine(folder, "app", "staro.txt"))
              && installer.Installed().Count == 1 && Directory.GetDirectories(Path.GetDirectoryName(folder)!).Length == 1,
            $"arhive: zamena ({replaced.Problem})");

        // tuđ folder istog imena ostaje
        var mine = Path.Combine(home, ".local", "opt", "moje");
        Directory.CreateDirectory(mine);
        File.WriteAllText(Path.Combine(mine, "vazno.txt"), "x");
        var refused = await installer.InstallAsync(second, "Moje", second.Programs[0], terminal: false);
        check(refused.Id is null && refused.Problem!.Contains("već postoji") && File.Exists(Path.Combine(mine, "vazno.txt")), $"arhive: tuđ folder se ne dira ({refused.Problem})");
        check((await installer.InstallAsync(second, "   ", second.Programs[0], terminal: false)).Problem == "Upiši naziv programa.", "arhive: bez naziva");
        var odd = await installer.InstallAsync(second, "Čudan/../naziv", second.Programs[0], terminal: false);
        check(odd.Id == "cab-cudan-naziv" && Directory.Exists(Path.Combine(home, ".local", "opt", "cudan-naziv")), $"arhive: naziv ne određuje putanju ({odd.Id})");

        // komanda za terminal
        var tool = Tar(Path.Combine(root, "helm.tar.gz"), new Item("linux-amd64/helm", Elf(), Run: true));
        var (helm, _) = await installer.InspectAsync(tool);
        await installer.InstallAsync(helm!, "Helm", helm!.Programs[0], terminal: true);
        var command = Path.Combine(home, ".local", "bin", "helm");
        check(DesktopEntries.Scan([data]).Single(p => p.Id == "cab-helm") is { Terminal: true }, "arhive: komanda se otvara u Terminalu");
        if (OperatingSystem.IsLinux())
            check(new FileInfo(command).LinkTarget == Path.Combine(home, ".local", "opt", "helm", "helm"), "arhive: veza u ~/.local/bin");

        // uklanjanje: samo instalirano odavde
        var installed = installer.Installed().Single(i => i.Id == "cab-helm");
        check(installer.Remove(installed) is null && !Directory.Exists(installed.Folder) && new FileInfo(command).LinkTarget is null && !File.Exists(command)
              && installer.Installed().All(i => i.Id != "cab-helm"), "arhive: uklanjanje briše folder, stavku i komandu");
        check(installer.Remove(new InstalledArchive("cab-nema", "Nema", mine)) is not null && Directory.Exists(mine), "arhive: nepoznato se ne briše");
        File.WriteAllText(Path.Combine(data, "applications", "cab-zlo.desktop"), $"[Desktop Entry]\nType=Application\nName=Zlo\nX-CloudAndBear-Folder={home}\n");
        check(installer.Installed().All(i => i.Id != "cab-zlo") && installer.Remove(new InstalledArchive("cab-zlo", "Zlo", home)) is not null && Directory.Exists(home),
            "arhive: folder van ~/.local/opt se ne briše");
    }

    // arhiva koja pokušava da piše van svog foldera
    private static async Task Unsafe(Action<bool, string> check, string root)
    {
        var home = Path.Combine(root, "zlonamerna");
        var installer = new ArchiveInstaller(home);
        var outside = Path.Combine(root, "napolju");
        Directory.CreateDirectory(outside);
        var file = Tar(Path.Combine(root, "zlo.tar.gz"),
            new("zlo/zlo", Elf(), Run: true), new("zlo/../../../napolju/a", Text("x")), new("../napolju/b", Text("x")),
            new(outside.Replace('\\', '/') + "/c", Text("x")), new("zlo/van", Link: "../../../../napolju"), new("zlo/apsolutna", Link: outside),
            new("zlo/van/d", Text("x")), new("zlo/tu", Link: "."), new("zlo/tu/dalje", Link: "../.."));
        var (info, problem) = await installer.InspectAsync(file);
        var (id, installProblem) = info is null ? (null, problem) : await installer.InstallAsync(info, "Zlo", info.Programs[0], terminal: false);
        var folder = Path.Combine(home, ".local", "opt", "zlo");
        check(!Directory.EnumerateFileSystemEntries(outside).Any(), "arhive: ništa se ne upisuje van foldera");
        if (OperatingSystem.IsLinux())
            check(id is not null && new FileInfo(Path.Combine(folder, "apsolutna")).LinkTarget is null && new FileInfo(Path.Combine(folder, "van")).LinkTarget is null
                  && !File.Exists(Path.Combine(Path.GetDirectoryName(folder)!, "dalje")),
                $"arhive: veze ne izlaze iz foldera ({installProblem})");
    }
}
