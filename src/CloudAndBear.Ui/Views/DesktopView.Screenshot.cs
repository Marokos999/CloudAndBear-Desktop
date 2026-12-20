using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using CloudAndBear.Ui.Services;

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
            if (_desktop.Services.ScreenGrabber is { } grabber && GpuFrames.Used && !GpuFrames.Failed && Grab(grabber) is { } frame)
            {
                // prozori na grafičkoj kartici se ne mogu nacrtati u bitmapu: uzima se gotova slika ekrana
                using var picture = new WriteableBitmap(new PixelSize(frame.Width, frame.Height), new Vector(96, 96),
                    Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
                using (var locked = picture.Lock())
                    for (var y = 0; y < frame.Height; y++)
                        System.Runtime.InteropServices.Marshal.Copy(frame.Pixels, y * frame.Width * 4, locked.Address + y * locked.RowBytes, frame.Width * 4);
                using var context = bitmap.CreateDrawingContext();
                context.DrawImage(picture, new Rect(picture.Size), new Rect(bitmap.Size));
                return bitmap;
            }

            bitmap.Render(target);
            return bitmap;
        }
        finally
        {
            CursorLayer.IsVisible = cursor;
            NightLightLayer.IsVisible = tint;
        }
    }

    // Čeka sliku sa niti crtanja ne puštajući UI nit: poslovi se izvršavaju dok se čeka, da sakriven kursor stigne na
    // sliku. Bez odgovora za pola sekunde snimak se crta po starom (prozori na kartici tada ostaju crni).
    private ScreenFrame? Grab(IScreenGrabber grabber)
    {
        InvalidateVisual();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var grab = grabber.GrabAsync();
        var until = Environment.TickCount64 + 500;
        while (!grab.IsCompleted && Environment.TickCount64 < until)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(2);
        }

        return grab.IsCompletedSuccessfully ? grab.Result : null;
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

    // Alt+Print Screen: deo ekrana (aktivni prozor) isečen iz slike celog ekrana
    private bool CaptureArea(string path, Rect area)
    {
        using var screen = RenderScreen();
        if (screen is null) return false;

        var bounds = new Rect(screen.Size).Intersect(area);
        if (bounds.Width < 1 || bounds.Height < 1) return false;

        var scaling = screen.Dpi.X / 96;
        using var crop = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)Math.Round(bounds.Width * scaling)), Math.Max(1, (int)Math.Round(bounds.Height * scaling))), screen.Dpi);
        using (var context = crop.CreateDrawingContext())
            context.DrawImage(screen, bounds, new Rect(bounds.Size));
        return SavePng(crop, path);
    }

    // slika celog ekrana za video snimak (BGRA)
    private ScreenFrame? GrabFrame()
    {
        using var screen = RenderScreen();
        if (screen is null) return null;

        var size = screen.PixelSize;
        var pixels = new byte[size.Width * size.Height * 4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            screen.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), pixels.Length, size.Width * 4);
        }
        finally
        {
            handle.Free();
        }

        return new ScreenFrame(pixels, size.Width, size.Height);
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
        _desktop.RegionCaptureEnded();
    }

    private RenderTargetBitmap Crop(Bitmap frozen, Rect area)
    {
        var scaling = frozen.Dpi.X / 96;
        var pixels = new PixelSize(Math.Max(1, (int)Math.Round(area.Width * scaling)), Math.Max(1, (int)Math.Round(area.Height * scaling)));
        var crop = new RenderTargetBitmap(pixels, frozen.Dpi);
        using (var context = crop.CreateDrawingContext())
        {
            context.DrawImage(frozen, area, new Rect(area.Size));
            using (context.PushTransform(Matrix.CreateTranslation(-area.X, -area.Y)))
                Snip.DrawMarks(context);   // crtež po izboru ulazi u sliku
        }

        return crop;
    }

    // Sačuvaj (Enter): isečak ide u Pictures/Snimci i u međuspremnik
    private void SaveSnip(Bitmap frozen, Rect area)
    {
        using var crop = Crop(frozen, area);
        EndSnip();
        _desktop.SaveScreenshot(path => SavePng(crop, path));
    }

    // Izvuci tekst: na čitanje ide isečak bez crteža (strelice i okviri bi smetali čitanju)
    private void ReadSnipText(Bitmap frozen, Rect area)
    {
        var scaling = frozen.Dpi.X / 96;
        using var crop = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)Math.Round(area.Width * scaling)), Math.Max(1, (int)Math.Round(area.Height * scaling))), frozen.Dpi);
        using (var context = crop.CreateDrawingContext())
            context.DrawImage(frozen, area, new Rect(area.Size));
        using var png = new MemoryStream();
        crop.Save(png, new PngBitmapEncoderOptions());
        EndSnip();
        _ = _desktop.ReadScreenshotTextAsync(png.ToArray());
    }

    // Kopiraj (Ctrl+C): isečak ide samo u međuspremnik, bez fajla
    private void CopySnip(Bitmap frozen, Rect area)
    {
        using var crop = Crop(frozen, area);
        using var png = new MemoryStream();
        crop.Save(png, new PngBitmapEncoderOptions());
        EndSnip();
        _desktop.CopyScreenshot(png.ToArray());
    }
}
