using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.Views;

public partial class DesktopView
{
    // Ceo koren (sa menijima i slojem iznad prozora) nacrtan u PNG. Spoljni programi su obične slike u stablu, pa su i oni na snimku.
    private bool CaptureScreen(string path)
    {
        var top = TopLevel.GetTopLevel(this);
        Visual target = top is null ? this : top;
        var scaling = top?.RenderScaling ?? 1;
        var pixels = new PixelSize((int)Math.Round(target.Bounds.Width * scaling), (int)Math.Round(target.Bounds.Height * scaling));
        if (pixels.Width < 1 || pixels.Height < 1) return false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * scaling, 96 * scaling));
            bitmap.Render(target);
            bitmap.Save(path, new PngBitmapEncoderOptions());
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
