using CloudAndBear.Ui.Editing;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Računanje u pretrazi pokretača (uzor: KRunner): kad je upisan račun ("12*7", "200*15%"), iznad spiska stoji rezultat, a
/// Enter ga kopira umesto da otvori program.
/// </summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Rezultat upisanog računa; null kad pretraga nije račun.</summary>
    public string? LauncherResult => Calc.LooksLikeExpression(_launcherQuery) ? Calc.Result(_launcherQuery) : null;

    public bool HasLauncherResult => LauncherResult is not null;

    public string LauncherResultText => LauncherResult is { } result ? "= " + result : "";

    /// <summary>Enter u pretrazi: daje rezultat za međuspremnik i zatvara pokretač; null kad pretraga nije račun.</summary>
    public string? TakeLauncherResult()
    {
        if (LauncherResult is not { } result) return null;

        CloseLauncher();
        Notify($"Rezultat je kopiran: {result}", record: false);
        return result;
    }
}
