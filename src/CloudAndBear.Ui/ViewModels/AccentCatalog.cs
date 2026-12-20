namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Boje naglaska koje se biraju u Podešavanjima (uzor: GNOME 47+ "Accent color"). Prva je boja teme (narandžasta iz loga).
/// Crvene nema: u temi ona znači opasnost.
/// </summary>
public static class AccentCatalog
{
    public sealed record Choice(string Title, string? Color);

    public static IReadOnlyList<Choice> Choices { get; } =
    [
        new("Narandžasta (podrazumevana)", null),
        new("Plava", "#4C9AFF"),
        new("Tirkizna", "#2DD4BF"),
        new("Zelena", "#3DDC97"),
        new("Žuta", "#F5C542"),
        new("Ružičasta", "#F472B6"),
        new("Ljubičasta", "#A78BFA"),
    ];

    /// <summary>Redni broj boje u izboru; nepoznata boja (ručno upisana u fajl) se prikazuje kao podrazumevana.</summary>
    public static int IndexOf(string? color)
    {
        for (var i = 0; i < Choices.Count; i++)
            if (string.Equals(Choices[i].Color, color, StringComparison.OrdinalIgnoreCase)) return i;
        return 0;
    }

    /// <summary>Boja iz podešavanja ako je ispravna (<c>#RRGGBB</c>), inače null (boja teme).</summary>
    public static string? Valid(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0 ? color : null;
}
