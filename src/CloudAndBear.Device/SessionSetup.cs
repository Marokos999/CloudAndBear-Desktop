using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Korisnički systemd: servisi koje on pokreće (i D-Bus preko njega) dobijaju Wayland okruženje, a zvuk (PipeWire) radi
/// i odmah posle instalacije paketa, bez ponovne prijave.
/// </summary>
public static class SessionSetup
{
    private static readonly string[] Variables =
    [
        "WAYLAND_DISPLAY", "XDG_CURRENT_DESKTOP", "XDG_SESSION_TYPE", "XDG_CONFIG_DIRS", "GDK_BACKEND", "QT_QPA_PLATFORM", "MOZ_ENABLE_WAYLAND",
    ];

    private static readonly string[] Sound =
        ["pipewire.socket", "pipewire-pulse.socket", "pipewire.service", "pipewire-pulse.service", "wireplumber.service"];

    private static readonly string[] Portals = ["xdg-desktop-portal-gtk.service", "xdg-desktop-portal.service"];

    /// <summary>Argumenti za <c>systemctl --user</c>, redom.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Commands(Func<string, string?> environment)
    {
        var set = Variables.Where(v => !string.IsNullOrEmpty(environment(v))).ToList();
        var commands = new List<IReadOnlyList<string>> { new[] { "daemon-reload" } };   // jedinice instalirane posle prijave
        if (set.Count > 0) commands.Add(["import-environment", .. set]);
        commands.Add(["start", "--no-block", .. Sound]);
        // portali su vezani za Wayland vezu prethodnog pokretanja desktopa (i čitaju podešavanje samo na startu): neka krenu iznova
        commands.Add(["try-restart", "--no-block", .. Portals]);
        return commands;
    }

    /// <summary>Izvršava ih kad korisnik ima svoj systemd; neuspeh (nema PipeWire-a) samo se zabeleži.</summary>
    public static async Task RunAsync()
    {
        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(runtime) || !Path.Exists(Path.Combine(runtime, "systemd", "private"))) return;

        foreach (var command in Commands(Environment.GetEnvironmentVariable))
        {
            var result = await ProcessRunner.RunAsync("systemctl", ["--user", .. command], timeoutSeconds: 30);
            if (!result.Ok) Console.Error.WriteLine($"Sesija: systemctl --user {command[0]}: {ProcessRunner.FirstLine(result)}");
        }
    }
}
