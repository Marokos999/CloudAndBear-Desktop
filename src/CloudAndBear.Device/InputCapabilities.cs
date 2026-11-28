namespace CloudAndBear.Device;

/// <summary>Koje tastere uređaj ima, po sysfs-u (<c>/sys/class/input/eventN/device/capabilities/key</c>).</summary>
public static class InputCapabilities
{
    private const int KeyA = 30;

    // tasteri za zvuk i svetlinu dolaze i sa uređaja koji nemaju slova (na primer "Consumer Control" USB tastature,
    // "Video Bus" na laptopu)
    private static readonly int[] MediaKeys = [113, 114, 115, 224, 225];

    /// <summary>Uređaj čije tastere desktop čita: ima slovo A ili neki taster za zvuk ili svetlinu.</summary>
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
