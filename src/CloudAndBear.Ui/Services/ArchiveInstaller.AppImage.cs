using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

// AppImage je mali program (ELF) iza kojeg je squashfs sa celim programom. Fajl se pri instalaciji ne pokreće:
// "unsquashfs" (paket squashfs-tools) čita taj deo od mesta gde se ELF završava, a program se posle pokreće iz
// raspakovanog foldera preko AppRun, pa FUSE ne treba.
public sealed partial class ArchiveInstaller
{
    private sealed record ImageFile(string Path, long Size, bool Folder, bool Link);

    private static (ArchiveInfo?, string?) InspectImage(string path, CancellationToken cancel)
    {
        if (ImageStart(path) is not var (offset, machine)) return (null, "Ovaj AppImage nije podržan (nije program sa squashfs sadržajem).");

        var files = Listing(path, offset, cancel);
        if (!files.Any(f => f.Path == "AppRun" && !f.Folder)) return (null, "U AppImage fajlu nema programa AppRun.");

        var launcher = files.Where(f => !f.Folder && !f.Path.Contains('/') && f.Path.EndsWith(".desktop", StringComparison.Ordinal))
            .Select(f => f.Path).Order(StringComparer.Ordinal).FirstOrDefault();
        // "-cat" prati i veze unutar slike, a .desktop fajl je obično veza
        var desktop = launcher is null ? "" : Encoding.UTF8.GetString(Unsquash(cancel, "-o", $"{offset}", "-cat", path, launcher));

        var name = Field(desktop, "Name") ?? Clean(BaseName(path)) ?? "Program";
        var window = Field(desktop, "StartupWMClass") ?? (launcher is null ? null : Path.GetFileNameWithoutExtension(launcher));
        var icon = ImageIcon(files, Field(desktop, "Icon"));
        var size = files.Where(f => !f.Folder && !f.Link).Sum(f => f.Size);
        return (new ArchiveInfo(path, name, icon, [new ArchiveProgram("AppRun", machine)], Field(desktop, "Terminal") == "true", size, "", window), null);
    }

    /// <summary>Gde počinje squashfs deo (tamo gde se ELF završava) i za koji je računar; null kad ga nema.</summary>
    public static (long Offset, string Machine)? ImageStart(string path)
    {
        using var file = File.OpenRead(path);
        var head = Head(file, 64);
        if (head.Length < 64 || head is not [0x7F, (byte)'E', (byte)'L', (byte)'F', _, 1, ..]) return null;

        // kraj tabele sekcija: njen početak + broj * veličina (32-bitni i 64-bitni ELF ih drže na drugim mestima)
        var wide = head[4] == 2;
        var table = wide ? BinaryPrimitives.ReadUInt64LittleEndian(head.AsSpan(0x28)) : BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x20));
        if (table > (ulong)file.Length) return null;

        var offset = (long)table + BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(wide ? 0x3A : 0x2E))
            * BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(wide ? 0x3C : 0x30));
        if (offset <= 0 || offset > file.Length - 4) return null;

        file.Position = offset;
        return Head(file, 4) is [(byte)'h', (byte)'s', (byte)'q', (byte)'s']
            ? (offset, Machine(BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(18))))
            : null;
    }

    private static List<ImageFile> Listing(string path, long offset, CancellationToken cancel)
    {
        var files = new List<ImageFile>();
        foreach (var line in Encoding.UTF8.GetString(Unsquash(cancel, "-o", $"{offset}", "-lln", path)).Split('\n'))
        {
            if (ListLine().Match(line) is not { Success: true } match) continue;

            var type = match.Groups["type"].Value;
            var name = match.Groups["path"].Value;
            if (type == "l" && name.IndexOf(" -> ", StringComparison.Ordinal) is > 0 and var arrow) name = name[..arrow];
            _ = long.TryParse(match.Groups["size"].Value, out var size);
            files.Add(new ImageFile(name, size, type == "d", type == "l"));
        }

        return files;
    }

    // ikona koju navodi .desktop fajl: prvo iz teme (oko 128 tačaka je najbolja), pa u korenu slike, pa u pixmaps
    private static string? ImageIcon(IReadOnlyList<ImageFile> files, string? named)
    {
        if (named is null) return null;

        var file = named.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? named : named + ".png";
        var themed = files.Where(f => !f.Folder)
            .Select(f => (f.Path, Match: ThemeIcon().Match(f.Path)))
            .Where(f => f.Match.Success && f.Match.Groups["file"].Value == file)
            .Select(f => (f.Path, Width: int.Parse(f.Match.Groups["width"].Value)))
            .Where(f => f.Width is >= 32 and <= 1024)
            .OrderBy(f => Math.Abs(f.Width - 128)).Select(f => f.Path).FirstOrDefault();

        return themed ?? new[] { file, "usr/share/pixmaps/" + file }.FirstOrDefault(p => files.Any(f => !f.Folder && f.Path == p));
    }

    // cela slika u novi folder
    private static void Unpack(string path, string destination, CancellationToken cancel)
    {
        if (ImageStart(path) is not var (offset, _)) throw new InvalidDataException("fajl više nije AppImage");

        Unsquash(cancel, "-o", $"{offset}", "-no-progress", "-no-xattrs", "-d", destination, path);
        if (!OperatingSystem.IsWindows()) Writable(destination);
    }

    // slika sme da ima fascikle bez prava pisanja: vlasnik mora moći da ih ukloni
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void Writable(string folder)
    {
        File.SetUnixFileMode(folder, File.GetUnixFileMode(folder) | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        foreach (var inner in new DirectoryInfo(folder).EnumerateDirectories("*", new EnumerationOptions { AttributesToSkip = 0 }))
            if (inner.LinkTarget is null) Writable(inner.FullName);
    }

    private static byte[] Unsquash(CancellationToken cancel, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("unsquashfs", arguments)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        })!;
        using var stop = cancel.Register(() =>
        {
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException)
            {
                // već je završio
            }
        });
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        cancel.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new InvalidDataException(errors.GetAwaiter().GetResult().Trim());
        return output.ToArray();
    }

    // "-rwxr-xr-x 1000/1000    20 2026-11-29 10:54 squashfs-root/AppRun"
    [GeneratedRegex(@"^(?<type>[-dlbcps])\S{9}\s+\S+\s+(?<size>\d+)?.*?\d{4}-\d\d-\d\d \d\d:\d\d squashfs-root/(?<path>.+?)\r?$")]
    private static partial Regex ListLine();

    [GeneratedRegex(@"^usr/share/icons/[^/]+/(?<width>\d{1,4})x\d{1,4}/apps/(?<file>[^/]+)$")]
    private static partial Regex ThemeIcon();
}
