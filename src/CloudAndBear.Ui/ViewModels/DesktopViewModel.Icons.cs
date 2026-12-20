using System.Collections.ObjectModel;
using Avalonia;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Ikona na desktopu: fajl ili fascikla iz foldera Desktop.</summary>
public sealed class DesktopIconViewModel(string name, string path, bool isDirectory, Action<DesktopIconViewModel> open)
{
    public string Name { get; } = name;

    public string Path { get; } = path;

    public bool IsDirectory { get; } = isDirectory;

    public string IconData => IsDirectory ? Icons.Folder : Icons.File;

    public void Open() => open(this);
}

/// <summary>
/// Ikone na desktopu (kao u Windows-u i KDE-u): sadržaj foldera <c>Desktop</c> u kućnom folderu, složen u kolone od gornjeg
/// levog ugla radne površine. Dvoklik otvara fajl ili fasciklu. Isključuje se u meniju desktopa.
/// </summary>
public sealed partial class DesktopViewModel
{
    private Thickness _iconsMargin;
    private double _iconsHeight = 400;
    private bool _readingIcons;

    public ObservableCollection<DesktopIconViewModel> DesktopIcons { get; } = [];

    public string DesktopFolder => Path.Combine(Services.Files.Home, "Desktop");

    public bool ShowDesktopIcons => Services.Settings.Current.DesktopIcons;

    /// <summary>Gornji levi ugao radne površine (desno od doka, ispod gornje pilule).</summary>
    public Thickness DesktopIconsMargin
    {
        get => _iconsMargin;
        private set => Set(ref _iconsMargin, value);
    }

    /// <summary>Visina kolone ikona: do dna radne površine.</summary>
    public double DesktopIconsHeight
    {
        get => _iconsHeight;
        private set => Set(ref _iconsHeight, value);
    }

    /// <summary>Čita folder Desktop; spisak se menja samo kad se sadržaj promenio.</summary>
    public async Task RefreshDesktopIconsAsync()
    {
        if (_readingIcons) return;

        _readingIcons = true;
        try
        {
            var work = WorkAreas.Count > 0 ? WorkAreas[0] : CurrentWork;
            DesktopIconsMargin = new Thickness(work.X + 8, work.Y + 8, 0, 0);
            DesktopIconsHeight = Math.Max(100, work.Height - 16);

            var entries = ShowDesktopIcons && Directory.Exists(DesktopFolder)
                ? (await Services.Files.ListAsync(DesktopFolder)).Entries.Where(e => !e.IsHidden)
                    .OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).Take(60).ToList()
                : [];
            if (entries.Select(e => e.FullPath).SequenceEqual(DesktopIcons.Select(i => i.Path))) return;

            DesktopIcons.Clear();
            foreach (var entry in entries) DesktopIcons.Add(new DesktopIconViewModel(entry.Name, entry.FullPath, entry.IsDirectory, OpenDesktopIcon));
        }
        finally
        {
            _readingIcons = false;
        }
    }

    private void OpenDesktopIcon(DesktopIconViewModel icon)
    {
        if (icon.IsDirectory) OpenFolder(icon.Path);
        else if (OpenFile(icon.Path) is { Length: > 0 } problem) Notify(problem);
    }

    public void ToggleDesktopIcons()
    {
        Services.Settings.Update(s => s with { DesktopIcons = !s.DesktopIcons });
        Raise(nameof(ShowDesktopIcons));
        _ = RefreshDesktopIconsAsync();
    }
}
