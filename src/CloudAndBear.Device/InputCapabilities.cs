namespace CloudAndBear.Device;

/// <summary>Koje tastere uređaj ima, po sysfs-u (<c>/sys/class/input/eventN/device/capabilities/key</c>).</summary>
public static class InputCapabilities
{
    private const int KeyA = 30;

    // tasteri za zvuk dolaze i sa uređaja koji nemaju slova (na primer "Consumer Control" USB tastature)
    private static readonly int[] VolumeKeys = [113, 114, 115];

    /// <summary>Uređaj čije tastere desktop čita: ima slovo A ili neki taster za zvuk.</summary>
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

        return Has(KeyA) || VolumeKeys.Any(Has);
    }
}
