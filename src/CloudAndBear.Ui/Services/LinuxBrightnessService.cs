using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Svetlina preko <c>/sys/class/backlight</c>. Upis sme grupa <c>video</c> (udev pravilo iz paketa); jačinu posle
/// restarta vraća sam systemd (<c>systemd-backlight</c>).
/// </summary>
public sealed class LinuxBrightnessService : IBrightnessService
{
    public const int MinimumPercent = 5;

    private readonly string _root;

    public LinuxBrightnessService(string root = "/sys/class/backlight") => _root = root;

    private sealed record Device(string Path, int Max, int Current)
    {
        public int Percent => (int)Math.Round(Current * 100.0 / Max);
    }

    public BrightnessState Get() =>
        Find() is { } device ? new BrightnessState(true, device.Percent) : NoDevice();

    public BrightnessState Set(int percent)
    {
        if (Find() is not { } device) return NoDevice();

        percent = Math.Clamp(percent, MinimumPercent, 100);
        var minimum = Math.Max(1, (int)Math.Round(device.Max * MinimumPercent / 100.0));
        var target = (int)Math.Round(percent * device.Max / 100.0);

        // na ekranu sa malo stepeni (npr. 7) mala promena bi se zaokružila na isto: pomeri se bar jedan stepen
        if (target == device.Current && percent != device.Percent)
            target += Math.Sign(percent - device.Percent);

        target = Math.Clamp(target, minimum, device.Max);

        try
        {
            File.WriteAllText(System.IO.Path.Combine(device.Path, "brightness"), target.ToString(CultureInfo.InvariantCulture));
        }
        catch (UnauthorizedAccessException)
        {
            return new BrightnessState(true, device.Percent, "nalog nema dozvolu da menja svetlinu (udev pravilo iz paketa)");
        }
        catch (IOException e)
        {
            return new BrightnessState(true, device.Percent, e.Message);
        }

        return new BrightnessState(true, (device with { Current = target }).Percent);
    }

    private static BrightnessState NoDevice() => BrightnessState.Unavailable("ovaj ekran nema podešavanje svetline");

    // Kad ima više uređaja za isti ekran, jezgro preporučuje redosled: firmware, platform, pa raw.
    private Device? Find()
    {
        try
        {
            return Directory.GetFileSystemEntries(_root)
                .OrderBy(Rank)
                .ThenBy(p => p, StringComparer.Ordinal)
                .Select(Read)
                .FirstOrDefault(d => d is not null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int Rank(string path) => Text(path, "type") switch
    {
        "firmware" => 0,
        "platform" => 1,
        "raw" => 2,
        _ => 3,
    };

    private static Device? Read(string path) =>
        int.TryParse(Text(path, "max_brightness"), CultureInfo.InvariantCulture, out var max) && max > 0
        && int.TryParse(Text(path, "brightness"), CultureInfo.InvariantCulture, out var current)
            ? new Device(path, max, Math.Clamp(current, 0, max))
            : null;

    private static string Text(string path, string file)
    {
        try
        {
            return File.ReadAllText(System.IO.Path.Combine(path, file)).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }
}
