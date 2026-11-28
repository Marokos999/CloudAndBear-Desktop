using System.ComponentModel;

namespace CloudAndBear.Device;

/// <summary>
/// Poruka kad desktop ne može da otvori ekran (nema grafičke kartice, nema dozvole, ekran drži drugi program).
/// Bez nje bi program pao neuhvaćenim izuzetkom i ostavio core dump, a u dnevniku bi bio samo trag steka.
/// </summary>
public static class DisplayError
{
    /// <summary>Izlazni kod: servis ga broji kao pad, pa posle nekoliko pokušaja vraća konzolu.</summary>
    public const int ExitCode = 1;

    /// <summary>Šta tačno nije uspelo. Uz greške libdrm-a ide i errno (13: ekran drži drugi program, 16: zauzet).</summary>
    public static string Reason(Exception error) => error switch
    {
        DirectoryNotFoundException => "nema grafičke kartice (/dev/dri ne postoji)",
        UnauthorizedAccessException => $"nema dozvole za grafičku karticu ({error.Message})",
        // drmModeSetCrtc errno vraća kao negativan broj
        Win32Exception { NativeErrorCode: not 0 } native => $"{native.Message} (errno {Math.Abs(native.NativeErrorCode)})",
        _ => error.Message,
    };

    public static string Describe(Exception error, string? card)
    {
        var which = card is null ? "" : $" ({card})";
        return $"CloudAndBear Desktop ne može da otvori ekran{which}: {Reason(error)}\n" +
               "Desktop crta direktno na ekran preko DRM/KMS (/dev/dri). Proveri da grafička kartica postoji, " +
               "da je nalog u grupama video i render i da ekran ne drži drugi program. " +
               "Druga kartica se bira sa --card=/dev/dri/card1.";
    }
}
