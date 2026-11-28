namespace CloudAndBear.Ui.Services;

/// <param name="Zone">Vremenska zona, na primer <c>Europe/Belgrade</c>.</param>
/// <param name="Automatic">Vreme se samo podešava preko mreže (NTP).</param>
/// <param name="Synchronized">Sat je usklađen sa mrežom.</param>
public sealed record TimeStatus(bool Available, string Zone, bool Automatic, bool Synchronized, string Problem = "")
{
    public static TimeStatus Unavailable(string problem) => new(false, "", false, false, problem);
}

/// <summary>Datum i vreme: vremenska zona i automatsko podešavanje preko mreže. Radnje vraćaju null kad uspeju.</summary>
public interface ITimeService
{
    Task<TimeStatus> GetAsync();

    Task<IReadOnlyList<string>> ZonesAsync();

    Task<string?> SetZoneAsync(string zone);

    Task<string?> SetAutomaticAsync(bool automatic);
}
