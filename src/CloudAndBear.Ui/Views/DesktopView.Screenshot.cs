using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.Views;

public partial class DesktopView
{
    private IInputElement? _snipFocus;

    // Ceo koren (sa menijima i slojem iznad prozora) nacrtan u sliku, bez pokazivača miša. Spoljni programi su obične
    // slike u stablu, pa su i oni na snimku.
    private RenderTargetBitmap? RenderScreen()
    {
        var top = TopLevel.GetTopLevel(this);
        Visual target = top is null ? this : top;
        var scaling = top?.RenderScaling ?? 1;
        var pixels = new PixelSize((int)Math.Round(target.Bounds.Width * scaling), (int)Math.Round(target.Bounds.Height * scaling));
        if (pixels.Width < 1 || pixels.Height < 1) return null;

        // kursor i filter plave svetlosti nisu deo slike
        var cursor = CursorLayer.IsVisible;
        var tint = NightLightLayer.IsVisible;
        CursorLayer.IsVisible = false;
        NightLightLayer.IsVisible = false;
        try
        {
            var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * scaling, 96 * scaling));
            bitmap.Render(target);
            return bitmap;
        }
        finally
        {
            CursorLayer.IsVisible = cursor;
            NightLightLayer.IsVisible = tint;
        }
    }

    private static bool SavePng(Bitmap bitmap, string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            bitmap.Save(path, new PngBitmapEncoderOptions());
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool CaptureScreen(string path)
    {
        using var bitmap = RenderScreen();
        return bitmap is not null && SavePng(bitmap, path);
    }

    // biranje dela ekrana: ekran se zamrzne (meniji ostaju otvoreni na slici), a tastatura ide biranju dok traje
    private bool BeginSnip()
    {
        if (Snip.IsOpen) return true;
        if (RenderScreen() is not { } frozen) return false;

        _snipFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        Snip.Open(frozen);
        return true;
    }

    private void EndSnip()
    {
        if (!Snip.IsOpen) return;

        Snip.Close();
        _snipFocus?.Focus();
        _snipFocus = null;
    }

    private void SaveSnip(Bitmap frozen, Rect area)
    {
        var scaling = frozen.Dpi.X / 96;
        var pixels = new PixelSize(Math.Max(1, (int)Math.Round(area.Width * scaling)), Math.Max(1, (int)Math.Round(area.Height * scaling)));
        using var crop = new RenderTargetBitmap(pixels, frozen.Dpi);
        using (var context = crop.CreateDrawingContext())
            context.DrawImage(frozen, area, new Rect(area.Size));

        EndSnip();
        _desktop.SaveScreenshot(path => SavePng(crop, path));
    }
}
