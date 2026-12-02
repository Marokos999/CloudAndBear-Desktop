using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Input;

/// <summary>Raspored tastature koji se može uključiti: oznaka (<c>de</c>, <c>de(nodeadkeys)</c>) i naziv.</summary>
public sealed record LayoutEntry(string Id, string Title);

/// <summary>
/// Svi rasporedi xkeyboard-config-a sa nazivima, iz <c>/usr/share/X11/xkb/rules/evdev.lst</c> (paket <c>xkb-data</c>). Fajl ima
/// odeljke "! layout" (oznaka i naziv) i "! variant" (varijanta, raspored i naziv).
/// </summary>
public static partial class LayoutCatalog
{
    public const string DefaultFile = "/usr/share/X11/xkb/rules/evdev.lst";

    [GeneratedRegex(@"^\s+(\S+)\s+(.+?)\s*$")]
    private static partial Regex LayoutLine();

    [GeneratedRegex(@"^\s+(\S+)\s+(\S+):\s+(.+?)\s*$")]
    private static partial Regex VariantLine();

    /// <summary>Rasporedi iz fajla, po nazivu; prazno kad fajla nema (pregled na PC-u).</summary>
    public static IReadOnlyList<LayoutEntry> Load(string? path = null)
    {
        try
        {
            return Parse(File.ReadLines(path ?? DefaultFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static IReadOnlyList<LayoutEntry> Parse(IEnumerable<string> lines)
    {
        var entries = new List<LayoutEntry>();
        var section = "";
        foreach (var line in lines)
        {
            if (line.StartsWith("! ", StringComparison.Ordinal))
            {
                section = line[2..].Trim();
                continue;
            }

            if (section == "layout" && LayoutLine().Match(line) is { Success: true } layout)
                entries.Add(new LayoutEntry(layout.Groups[1].Value, layout.Groups[2].Value));
            else if (section == "variant" && VariantLine().Match(line) is { Success: true } variant)
                entries.Add(new LayoutEntry($"{variant.Groups[2].Value}({variant.Groups[1].Value})", variant.Groups[3].Value));
        }

        return [.. entries.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Id, StringComparer.Ordinal)];
    }
}
