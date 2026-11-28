using Avalonia.Platform;

namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljen kućni folder za pregled na PC-u (u privremenom folderu, da se u pregledu ne diraju pravi fajlovi).</summary>
public static class SampleFiles
{
    public static FileService Create(string? root = null)
    {
        root ??= Path.Combine(Path.GetTempPath(), "cloudandbear-pregled");
        var home = Path.Combine(root, "home");
        var media = Path.Combine(root, "media");
        if (!Directory.Exists(home))
        {
            foreach (var folder in new[] { "Documents", "Downloads", "Pictures", "projekti", ".kube" })
                Directory.CreateDirectory(Path.Combine(home, folder));
            Directory.CreateDirectory(Path.Combine(media, "PODACI"));
            File.WriteAllText(Path.Combine(home, "beleške.txt"), "Kupiti med.\nProveriti klaster.\n");
            File.WriteAllText(Path.Combine(home, "deploy.sh"), "#!/bin/sh\nkubectl apply -f .\n");
            File.WriteAllText(Path.Combine(home, ".bashrc"), "alias ll='ls -l'\n");
            File.WriteAllText(Path.Combine(home, "Documents", "plan.md"), "# Plan\n");
            File.WriteAllText(Path.Combine(media, "PODACI", "slike.zip"), new string('x', 20_000));
        }

        AddPictures(Path.Combine(home, "Pictures"));
        return new FileService(home, media);
    }

    // dve slike iz samog desktopa, da prikaz slika ima šta da pokaže
    private static void AddPictures(string folder)
    {
        if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) return;

        try
        {
            foreach (var (asset, name) in new[] { ("wallpaper-bear.jpg", "medved.jpg"), ("wallpaper/f040.jpg", "munje.jpg") })
            {
                using var from = AssetLoader.Open(new Uri($"avares://CloudAndBear.Ui/Assets/{asset}"));
                using var to = File.Create(Path.Combine(folder, name));
                from.CopyTo(to);
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            // bez pokrenute Avalonije (provera servisa) nema slika
        }
    }
}
