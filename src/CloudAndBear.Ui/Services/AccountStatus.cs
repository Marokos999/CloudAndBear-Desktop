namespace CloudAndBear.Ui.Services;

/// <summary>Stanje lozinke naloga pod kojim radi desktop (Linux, preko "passwd -S").</summary>
internal static class AccountStatus
{
    /// <summary>
    /// "passwd -S": "cloudandbear P 2026-11-22 0 99999 7 -1" (P = ima lozinku, L = zaključan, NP = bez lozinke).
    /// Vraća (true/false, null) ili (false, tekst greške) kad stanje ne može da se pročita.
    /// </summary>
    public static async Task<(bool HasPassword, string? Error)> ReadAsync(string passwd)
    {
        var result = await ProcessRunner.RunAsync(passwd, ["-S"], timeoutSeconds: 5);
        if (!result.Ok)
            return (false, ProcessRunner.FirstLine(result));

        var fields = result.Output.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (fields.Length >= 2 && fields[1] == "P", null);
    }
}
