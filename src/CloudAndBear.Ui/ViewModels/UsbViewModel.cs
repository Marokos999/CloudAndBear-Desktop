using System.Collections.ObjectModel;
using System.Globalization;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Prenosivi diskovi u traci. Novi disk se sam montira (jednom: posle ručnog demontiranja ostaje demontiran), ali ne dok
/// je desktop prekriven (zaključan ekran): tada tek posle otključavanja.
/// </summary>
public sealed class UsbViewModel : ViewModelBase
{
    private readonly IUsbService _service;
    private readonly Func<bool> _canMount;

    /// <summary>Novi diskovi se sada montiraju sami (ne dok je ekran zaključan ili traje prvo pokretanje).</summary>
    public bool CanMountNow => _canMount();
    private readonly Action<string> _notify;
    private readonly HashSet<string> _handled = [];   // delovi koje ne treba ponovo montirati samo od sebe
    private HashSet<string>? _known;                   // diskovi viđeni pri prošlom čitanju; null pre prvog
    private Task _reading = Task.CompletedTask;
    private string _shown = "";
    private string _message = "";

    /// <param name="openFolder">Otvara fajlove montiranog diska.</param>
    public UsbViewModel(IUsbService service, Func<bool> canMount, Action<string> notify, Action<string> openFolder)
    {
        _service = service;
        _canMount = canMount;
        _notify = notify;
        OpenFolder = openFolder;
    }

    internal Action<string> OpenFolder { get; }

    public ObservableCollection<UsbDriveViewModel> Drives { get; } = [];

    public bool HasDrives => Drives.Count > 0;

    /// <summary>Ishod poslednje radnje, prikazan u prozoru sa diskovima.</summary>
    public string Message
    {
        get => _message;
        set
        {
            if (Set(ref _message, value)) Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    /// <summary>Čita diskove; poziv dok čitanje traje čeka to čitanje (ne pokreće drugo).</summary>
    public Task RefreshAsync()
    {
        if (_reading.IsCompleted) _reading = ReadAsync();
        return _reading;
    }

    private async Task ReadAsync()
    {
        var state = await GetAsync();
        var announcements = new List<string>();
        var first = _known is null;

        if (_canMount())
        {
            var mountedAny = false;
            foreach (var drive in state.Drives)
            foreach (var volume in drive.Volumes.Where(v => v is { CanMount: true, MountPoint: null }))
            {
                if (!_handled.Add(volume.Device)) continue;

                var result = await _service.MountAsync(volume.Device);
                mountedAny = true;
                announcements.Add(result.Ok
                    ? $"USB disk {drive.Name} je spreman: {result.Message}"
                    : $"USB disk {drive.Name} nije montiran: {result.Message}.");
            }

            if (mountedAny) state = await GetAsync();
        }

        var volumes = state.Drives.SelectMany(d => d.Volumes).ToList();
        foreach (var volume in volumes.Where(v => v.MountPoint is not null)) _handled.Add(volume.Device);
        _handled.IntersectWith(volumes.Select(v => v.Device));   // izvučen disk se sledeći put opet montira

        // priključen disk na kome nema šta da se montira ipak se javlja
        if (_known is not null && announcements.Count == 0 && _canMount())
            announcements.AddRange(state.Drives.Where(d => !_known.Contains(d.Device) && d.Volumes.All(v => v.MountPoint is null))
                .Select(d => $"USB disk {d.Name} je priključen."));
        _known = state.Drives.Select(d => d.Device).ToHashSet();

        Show(state);

        // diskovi zatečeni pri pokretanju se ne javljaju
        if (!first && announcements.Count > 0) _notify(string.Join("\n", announcements));
    }

    private async Task<UsbState> GetAsync()
    {
        try
        {
            return await _service.GetAsync();
        }
        catch (Exception e)
        {
            return UsbState.Unavailable(e.Message);
        }
    }

    private void Show(UsbState state)
    {
        var shown = string.Join(";", state.Drives.Select(d =>
            $"{d.Device}|{d.Name}|{d.Size}|{string.Join(",", d.Volumes.Select(v => v.ToString()))}"));
        if (shown == _shown) return;   // bez promene se redovi ne prave ponovo (tastatura ostaje gde je)

        _shown = shown;
        Drives.Clear();
        foreach (var drive in state.Drives) Drives.Add(new UsbDriveViewModel(drive, this));
        Raise(nameof(HasDrives));
    }

    internal Task MountAsync(UsbVolume volume) => RunAsync(() => _service.MountAsync(volume.Device),
        r => r.Ok ? $"Fajlovi su u {r.Message}" : $"Disk nije montiran: {r.Message}.");

    internal Task UnmountAsync(UsbVolume volume) => RunAsync(() => _service.UnmountAsync(volume.Device),
        r => r.Ok ? "Disk je demontiran." : $"Disk nije demontiran: {r.Message}.");

    internal Task RemoveAsync(UsbDrive drive) => RunAsync(() => _service.RemoveAsync(drive),
        r => !r.Ok ? $"Disk nije uklonjen: {r.Message}."
            : r.Message.Length > 0 ? r.Message : $"Disk {drive.Name} može da se izvuče.");

    private async Task RunAsync(Func<Task<UsbResult>> action, Func<UsbResult, string> message)
    {
        await _reading;   // da čitanje koje traje ne prikaže staro stanje preko novog
        UsbResult result;
        try
        {
            result = await action();
        }
        catch (Exception e)
        {
            result = new UsbResult(false, e.Message);
        }

        await RefreshAsync();
        _notify(message(result));
    }
}

public sealed class UsbDriveViewModel
{
    public UsbDriveViewModel(UsbDrive drive, UsbViewModel owner)
    {
        Name = drive.Name;
        SizeText = Format(drive.Size);
        Volumes = drive.Volumes.Select(v => new UsbVolumeViewModel(v, owner)).ToList();
        Remove = new AsyncRelayCommand(() => owner.RemoveAsync(drive));
    }

    public string Name { get; }
    public string SizeText { get; }
    public IReadOnlyList<UsbVolumeViewModel> Volumes { get; }
    public AsyncRelayCommand Remove { get; }

    /// <summary>Veličina kako je pišu proizvođači diskova (1 GB = 1000 MB).</summary>
    public static string Format(long bytes) => bytes >= 1_000_000_000
        ? (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
        : (bytes / 1_000_000).ToString(CultureInfo.InvariantCulture) + " MB";
}

public sealed class UsbVolumeViewModel
{
    public UsbVolumeViewModel(UsbVolume volume, UsbViewModel owner)
    {
        var fileSystem = volume.FileSystem switch
        {
            "vfat" => "FAT",
            "exfat" => "exFAT",
            "ntfs" => "NTFS",
            "iso9660" => "ISO",
            var other => other,
        };
        Title = volume.Label.Length > 0 ? volume.Label : "Bez imena";
        Details = $"{fileSystem}, {UsbDriveViewModel.Format(volume.Size)}";
        IsMounted = volume.MountPoint is not null;
        CanToggle = volume.CanMount;
        Status = volume.MountPoint ?? (volume.CanMount ? "Nije montiran" : "Šifrovan ili poseban deo: desktop ga ne otvara");
        Toggle = new AsyncRelayCommand(() => IsMounted ? owner.UnmountAsync(volume) : owner.MountAsync(volume));
        Open = new RelayCommand(() =>
        {
            if (volume.MountPoint is { } folder) owner.OpenFolder(folder);
        });
    }

    public RelayCommand Open { get; }

    public string Title { get; }
    public string Details { get; }
    public string Status { get; }
    public bool IsMounted { get; }
    public bool CanToggle { get; }
    public string ActionText => IsMounted ? "Demontiraj" : "Montiraj";
    public AsyncRelayCommand Toggle { get; }
}
