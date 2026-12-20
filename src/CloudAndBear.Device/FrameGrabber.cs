using Avalonia;
using Avalonia.OpenGL;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Čita gotovu sliku ekrana za snimak (vidi <see cref="IScreenGrabber"/>). Zahtev traži novo crtanje i uzima drugu
/// sliku posle njega, da izmene pred snimak (sakriven kursor) sigurno budu na njoj.
/// </summary>
internal sealed class FrameGrabber(Action redraw) : IScreenGrabber
{
    private readonly object _sync = new();
    private TaskCompletionSource<ScreenFrame?>? _pending;
    private int _skip;
    private ExternalMonitor.GlReader? _reader;

    public Task<ScreenFrame?> GrabAsync()
    {
        var next = new TaskCompletionSource<ScreenFrame?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            _pending?.TrySetResult(null);
            _pending = next;
            _skip = 1;
        }

        redraw();
        return next.Task;
    }

    /// <summary>Zove se na niti crtanja kad je slika gotova, pre nego što ode na ekran.</summary>
    public void Capture(IGlContext context, int framebuffer, PixelSize size)
    {
        TaskCompletionSource<ScreenFrame?> waiting;
        lock (_sync)
        {
            if (_pending is null) return;

            if (_skip-- > 0)
            {
                redraw();
                return;
            }

            waiting = _pending;
            _pending = null;
        }

        try
        {
            var row = size.Width * 4;
            var bottomUp = new byte[row * size.Height];
            (_reader ??= new ExternalMonitor.GlReader(context.GlInterface)).Read(context.GlInterface, framebuffer, 0, 0, size, bottomUp);
            var pixels = new byte[bottomUp.Length];
            for (var y = 0; y < size.Height; y++)
                Buffer.BlockCopy(bottomUp, (size.Height - 1 - y) * row, pixels, y * row, row);
            waiting.TrySetResult(new ScreenFrame(pixels, size.Width, size.Height));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Snimak ekrana: {e.Message}");
            waiting.TrySetResult(null);
        }
    }
}
