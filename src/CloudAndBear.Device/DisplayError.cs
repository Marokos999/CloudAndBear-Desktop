namespace CloudAndBear.Device;

/// <summary>
/// Poruka kad desktop ne može da otvori ekran (nema grafičke kartice, nema dozvole, ekran drži drugi program).
/// Bez nje bi program pao neuhvaćenim izuzetkom i ostavio core dump, a u dnevniku bi bio samo trag steka.
/// </summary>
public static class DisplayError
{
    /// <summary>Izlazni kod: servis ga broji kao pad, pa posle nekoliko pokušaja vraća konzolu.</summary>
    public const int ExitCode = 1;

    public static string Describe(Exception error, string? card)
    {
        var reason = error switch
        {
            DirectoryNotFoundException => "nema grafičke kartice (/dev/dri ne postoji)",
            UnauthorizedAccessException => $"nema dozvole za grafičku karticu ({error.Message})",
            _ => error.Message,
        };

        var which = card is null ? "" : $" ({card})";
        return $"CloudAndBear Desktop ne može da otvori ekran{which}: {reason}\n" +
               "Desktop crta direktno na ekran preko DRM/KMS (/dev/dri). Proveri da grafička kartica postoji, " +
               "da je nalog u grupama video i render i da ekran ne drži drugi program. " +
               "Druga kartica se bira sa --card=/dev/dri/card1.";
    }
}
