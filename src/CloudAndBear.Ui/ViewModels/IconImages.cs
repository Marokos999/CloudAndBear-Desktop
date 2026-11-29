using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>PNG ikone instaliranih programa.</summary>
internal static class IconImages
{
    /// <summary>Ikona iz fajla u datoj širini; null kad je nema ili je pokvarena (tada se crta naša).</summary>
    public static Bitmap? Load(string? file, int width)
    {
        if (file is null) return null;

        try
        {
            using var stream = File.OpenRead(file);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
