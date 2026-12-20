namespace CloudAndBear.Ui.Services;

/// <summary>Spoljni program se ugasio odmah po pokretanju.</summary>
/// <param name="TriedX11">Već je pokušan i kao X11 program (u Xwayland prozoru).</param>
/// <param name="X11Available">Na sistemu postoji sve za pokretanje X11 programa.</param>
public sealed record ProgramFailure(string Name, int ExitCode, bool TriedX11, bool X11Available);

/// <summary>
/// Šta posle izlaska tek pokrenutog programa. Desktop nudi samo Wayland; program koji zna samo X11 (ili mu fali dodatak
/// za Wayland) gasi se odmah, sa greškom. Tada se jednom proba u Xwayland prozoru, a ako ni to ne ide, javlja se korisniku.
/// </summary>
public static partial class ProgramLaunch
{
    public enum Next
    {
        Nothing,
        RetryX11,
        Report,
    }

    /// <summary>Program koji radi duže od ovoga se pokrenuo; kasniji izlazak je običan kraj rada.</summary>
    public static TimeSpan QuickExit { get; } = TimeSpan.FromSeconds(8);

    /// <param name="displayError">U ispisu programa stoji da nije mogao da otvori ekran (neki programi, npr. LibreOffice,
    /// tada ipak vrate "uspeh", pa sam izlazni kod nije dovoljan).</param>
    public static Next AfterExit(int exitCode, TimeSpan ran, bool inX11, bool x11Available, bool displayError = false) =>
        ran > QuickExit ? Next.Nothing
        // 129, 130, 143: neko ga je ugasio (HUP, INT, TERM), nije greška programa
        : exitCode is 129 or 130 or 143 ? Next.Nothing
        : exitCode == 0 && !displayError ? Next.Nothing   // npr. drugi start pregledača koji posao preda već otvorenom
        : !inX11 && x11Available ? Next.RetryX11
        : Next.Report;

    /// <summary>Ispis programa kaže da nema X11 ekrana ili dodatka za prikaz.</summary>
    public static bool IsDisplayError(string output) => DisplayError().IsMatch(output);

    [System.Text.RegularExpressions.GeneratedRegex(
        @"(can(no|')t|could ?n(o|')t|failed to|unable to) (open|connect to) (the )?(X )?display|DISPLAY environment variable|no Qt platform plugin|could not load the Qt platform plugin|Authorization required, but no authorization protocol",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex DisplayError();

    /// <summary>Obaveštenje korisniku; <paramref name="missing"/> je paket koji instaliranom programu fali, ako se zna.</summary>
    public static string FailureText(ProgramFailure failure, string? missing) =>
        missing is not null
            ? $"{failure.Name} se ugasio odmah po pokretanju. Verovatno mu fali paket {missing}: otvori Programe, tamo je dugme za instalaciju."
        : !failure.X11Available
            ? $"{failure.Name} se ugasio odmah po pokretanju (kod {failure.ExitCode}). Ako je to X11 program, treba mu paket xwayland (i xauth): potraži ga u Programima."
        : failure.TriedX11
            ? $"{failure.Name} se ugasio odmah po pokretanju, i kao X11 program (kod {failure.ExitCode}). Pokreni ga iz Terminala da vidiš grešku."
            : $"{failure.Name} se ugasio odmah po pokretanju (kod {failure.ExitCode}). Pokreni ga iz Terminala da vidiš grešku.";
}

/// <summary>Paket bez kog instaliran program ne može da se otvori na ovom desktopu.</summary>
public sealed record ProgramCompanion(string Package, string Text);

public static class ProgramCompanions
{
    private static readonly string[] OfficePlugins = ["libreoffice-gtk3", "libreoffice-gtk4", "libreoffice-qt6", "libreoffice-kf6", "libreoffice-qt5", "libreoffice-kf5"];

    /// <summary>Šta fali instaliranim programima, prema spisku instaliranih paketa.</summary>
    public static IReadOnlyList<ProgramCompanion> Missing(IReadOnlySet<string> installed)
    {
        var missing = new List<ProgramCompanion>();
        // LibreOffice bez dodatka za GTK ili Qt ume samo X11
        if (installed.Contains("libreoffice-core") && !OfficePlugins.Any(installed.Contains))
            missing.Add(new("libreoffice-gtk3", "LibreOffice je instaliran, ali bez paketa libreoffice-gtk3 ne može da se otvori na ovom desktopu."));
        // Qt programi (VLC, KeePassXC, Okular…) crtaju na Waylandu tek uz dodatak
        if ((installed.Contains("libqt6gui6") || installed.Contains("libqt6gui6t64")) && !installed.Contains("qt6-wayland"))
            missing.Add(new("qt6-wayland", "Instalirani su Qt 6 programi, ali bez paketa qt6-wayland se ne otvaraju kako treba na ovom desktopu."));
        if ((installed.Contains("libqt5gui5") || installed.Contains("libqt5gui5t64")) && !installed.Contains("qtwayland5"))
            missing.Add(new("qtwayland5", "Instalirani su Qt 5 programi, ali bez paketa qtwayland5 se ne otvaraju kako treba na ovom desktopu."));
        return missing;
    }
}
