namespace CloudAndBear.Device;

/// <summary>Koje tastere uređaj ima, po sysfs-u (<c>/sys/class/input/eventN/device/capabilities/key</c>).</summary>
public static class InputCapabilities
{
    private const int KeyA = 30;

    // tasteri koji dolaze i sa uređaja bez slova: zvuk, muzika, svetlina, "nazad"/"napred" i "meni" ("Consumer Control"
    // USB tastature, "Video Bus" na laptopu, bočna dugmad nekih miševa), i numerički deo kao zaseban uređaj
    private static readonly int[] MediaKeys =
        [113, 114, 115, 127, 158, 159, 163, 164, 165, 166, 224, 225, 69, 71, 72, 73, 75, 76, 77, 79, 80, 81, 82, 96];

    /// <summary>Uređaj čije tastere desktop čita: ima slovo A ili neki od tastera iz spiska iznad.</summary>
    public static bool IsKeyboard(string capabilities)
    {
        // heksadecimalne reči od po 64 bita, najniža je poslednja
        var words = capabilities.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

        bool Has(int key)
        {
            var index = words.Length - 1 - key / 64;
            return index >= 0 && ulong.TryParse(words[index], System.Globalization.NumberStyles.HexNumber, null, out var word)
                   && (word & (1UL << (key % 64))) != 0;
        }

        return Has(KeyA) || MediaKeys.Any(Has);
    }
}
