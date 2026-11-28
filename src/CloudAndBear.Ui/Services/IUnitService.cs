namespace CloudAndBear.Ui.Services;

/// <param name="Name">Ime jedinice, na primer <c>ssh.service</c>.</param>
/// <param name="Active">Stanje po systemd-u: active, inactive, failed, activating...</param>
/// <param name="Enabled">Da li se pokreće sa sistemom: enabled, disabled, static, masked...; prazno kad nije poznato.</param>
public sealed record ServiceUnit(string Name, string Description, string Active, string Sub, string Enabled);

/// <summary>Servisi (systemd) i njihovi dnevnici.</summary>
public interface IUnitService
{
    Task<(IReadOnlyList<ServiceUnit> Units, string? Error)> ListAsync();

    /// <summary>Poslednje linije dnevnika servisa od pokretanja računara.</summary>
    Task<(string Text, string? Error)> LogAsync(string unit);

    /// <summary>Naredba za pokretanje, zaustavljanje... u terminalu (systemd tu traži lozinku).</summary>
    PackageCommand Control(string verb, string unit);
}

public static class ProtectedUnits
{
    // bez njih desktop ili prijava prestaju da rade: ne zaustavljaju se iz desktopa
    private static readonly HashSet<string> Names =
    [
        "cloudandbear-desktop.service", "dbus.service", "dbus-broker.service", "polkit.service",
        "systemd-logind.service", "systemd-journald.service", "systemd-udevd.service",
    ];

    public static bool Contains(string unit) => Names.Contains(unit);
}
