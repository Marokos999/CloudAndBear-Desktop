namespace CloudAndBear.Ui.Services;

/// <summary>Veličina teksta i kursora, za one kojima je podrazumevano premalo.</summary>
/// <param name="TextPercent">Veličina slova u desktopu i našim programima u procentima (samo ponuđene vrednosti).</param>
/// <param name="CursorPercent">Veličina kursora miša u procentima.</param>
public sealed record AccessibilitySettings(int TextPercent = 100, int CursorPercent = 100)
{
    public static readonly IReadOnlyList<int> TextSizes = [100, 110, 125, 150];

    public static readonly IReadOnlyList<int> CursorSizes = [100, 150, 200, 300];

    public static AccessibilitySettings Normalize(AccessibilitySettings a) =>
        a with { TextPercent = Nearest(TextSizes, a.TextPercent), CursorPercent = Nearest(CursorSizes, a.CursorPercent) };

    private static int Nearest(IReadOnlyList<int> allowed, int value) => allowed.MinBy(v => Math.Abs(v - value));
}
