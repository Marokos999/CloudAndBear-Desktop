using System.Runtime.InteropServices;
using Avalonia;

namespace CloudAndBear.Device;

/// <summary>Čist deo preslikavanja na spoljni monitor: izbor rezolucije i smeštanje slike u bafer ekrana.</summary>
public static class FrameCopy
{
    /// <summary>
    /// Rezolucija jednaka slici (kad je zadata); ako je monitor nema ili slika nije zadata, ona koju preporučuje,
    /// inače prva.
    /// </summary>
    public static int ChooseMode(IReadOnlyList<(PixelSize Size, bool Preferred)> modes, PixelSize? picture)
    {
        for (var i = 0; i < modes.Count; i++)
            if (modes[i].Size == picture) return i;

        for (var i = 0; i < modes.Count; i++)
            if (modes[i].Preferred) return i;

        return 0;
    }

    /// <summary>
    /// Kopira sliku pročitanu iz grafike (4 bajta po tački, redovi odozdo nagore) u bafer ekrana čiji red zauzima
    /// <paramref name="pitch"/> bajtova: u sredinu, bez razvlačenja, a ono što ne staje se seče.
    /// </summary>
    public static void Place(byte[] source, PixelSize sourceSize, IntPtr target, PixelSize targetSize, int pitch)
    {
        var width = Math.Min(sourceSize.Width, targetSize.Width);
        var height = Math.Min(sourceSize.Height, targetSize.Height);
        var fromX = (sourceSize.Width - width) / 2;
        var fromY = (sourceSize.Height - height) / 2;
        var toX = (targetSize.Width - width) / 2;
        var toY = (targetSize.Height - height) / 2;

        for (var row = 0; row < height; row++)
        {
            var bottomUp = sourceSize.Height - 1 - (fromY + row);
            Marshal.Copy(source, (bottomUp * sourceSize.Width + fromX) * 4, target + (toY + row) * pitch + toX * 4, width * 4);
        }
    }
}
