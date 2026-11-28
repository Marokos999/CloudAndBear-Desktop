namespace CloudAndBear.Ui.Services;

/// <summary>Jedan fajl sistem na prenosivom disku.</summary>
/// <param name="Device">Uređaj, na primer <c>/dev/sdb1</c>.</param>
/// <param name="Label">Ime fajl sistema; prazno kad ga nema.</param>
/// <param name="MountPoint">Folder u kom su fajlovi; null kad nije montiran.</param>
/// <param name="CanMount">Netačno za šifrovane i slične delove koje desktop ne otvara.</param>
public sealed record UsbVolume(string Device, string Label, string FileSystem, long Size, string? MountPoint, bool CanMount = true);

/// <summary>Prenosivi disk (USB stik, spoljni disk, kartica).</summary>
public sealed record UsbDrive(string Device, string Name, long Size, IReadOnlyList<UsbVolume> Volumes);

public sealed record UsbState(bool Available, IReadOnlyList<UsbDrive> Drives, string Problem = "")
{
    public static UsbState Unavailable(string problem) => new(false, [], problem);
}

/// <param name="Message">Kod uspešnog montiranja folder sa fajlovima, inače razlog neuspeha ili napomena.</param>
public sealed record UsbResult(bool Ok, string Message = "");

/// <summary>Prenosivi diskovi: spisak, montiranje i bezbedno uklanjanje. Disk na kom je sistem se ne prikazuje.</summary>
public interface IUsbService
{
    Task<UsbState> GetAsync();

    Task<UsbResult> MountAsync(string volume);

    Task<UsbResult> UnmountAsync(string volume);

    /// <summary>Demontira sve na disku i isključuje ga, pa može da se izvuče.</summary>
    Task<UsbResult> RemoveAsync(UsbDrive drive);
}
