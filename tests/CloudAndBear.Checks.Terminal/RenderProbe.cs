using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CloudAndBear.Ui;
using CloudAndBear.Ui.Terminal;
using CloudAndBear.Ui.ViewModels;
using CloudAndBear.Ui.Views;

/// <summary>Crta TerminalControl u PNG: iz snimka prave Linux sesije i iz izmišljene ljuske.</summary>
public static class RenderProbe
{
    private sealed class ReplayService(byte[] data) : ITerminalService
    {
        public ITerminalSession Create(int cols, int rows) => new ReplaySession(data);
        public ITerminalSession Run(int cols, int rows, string program, IReadOnlyList<string> arguments) => new ReplaySession(data);
    }

    private sealed class ReplaySession(byte[] data) : ITerminalSession
    {
        public event Action<byte[]>? Output;
        public event Action<int>? Exited { add { } remove { } }   // sesija se nikad ne završava
        public void Start() => Output?.Invoke(data);
        public void Write(ReadOnlySpan<byte> bytes) { }
        public void Resize(int cols, int rows) { }
        public void Dispose() { }
    }

    public static int Run(string[] args)
    {
        var capture = args[1];
        var outDir = args[2];
        Directory.CreateDirectory(outDir);

        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var raw = File.ReadAllBytes(capture);
        var text = System.Text.Encoding.UTF8.GetString(raw);
        var firstAlt = System.Text.Encoding.UTF8.GetByteCount(text[..text.IndexOf("clear; echo glavni", StringComparison.Ordinal)]);

        // vim: sve do njegovog izlaza (drugi izlaz iz alternativnog ekrana u snimku)
        var altOff = new List<int>();
        for (var i = text.IndexOf("\x1b[?1049l", StringComparison.Ordinal); i >= 0; i = text.IndexOf("\x1b[?1049l", i + 1, StringComparison.Ordinal))
            altOff.Add(System.Text.Encoding.UTF8.GetByteCount(text[..i]));

        Shot(raw[..firstAlt], 120, 40, Path.Combine(outDir, "linux-shell.png"));
        if (altOff.Count >= 2) Shot(raw[..altOff[1]], 120, 40, Path.Combine(outDir, "linux-vim.png"));
        if (altOff.Count >= 3) Shot(raw[..altOff[2]], 120, 40, Path.Combine(outDir, "linux-top.png"));

        // izmišljena ljuska: komande kucane kroz isti put kao tastatura
        var fake = new TerminalViewModel(new FakeTerminalService(), 100, 30);
        Pump();
        foreach (var line in new[] { "help", "ls", "colors", "kubectl get pods", "unicode", "nepoznato" })
        {
            fake.SendText(line + "\r");
            Pump();
        }

        ShotVm(fake, 100, 30, Path.Combine(outDir, "fake.png"));

        var box = "┌──────┬──────┐  ╔══════╦══════╗  ┏━━━━━━┳━━━━━━┓  ╭──────╮\r\n" +
                  "│ ls   │ top  │  ║ ls   ║ top  ║  ┃ ls   ┃ top  ┃  │ okr. │\r\n" +
                  "├──────┼──────┤  ╠══════╬══════╣  ┣━━━━━━╋━━━━━━┫  ╰──────╯\r\n" +
                  "│  a   │  b   │  ║  a   ║  b   ║  ┃  a   ┃  b   ┃\r\n" +
                  "└──────┴──────┘  ╚══════╩══════╝  ┗━━━━━━┻━━━━━━┛\r\n\r\n" +
                  "█▓▒░ ▀▄▌▐ ▁▂▃▄▅▆▇█ ▏▎▍▌▋▊▉ ▖▗▘▙▚▛▜▝▞▟  \x1b[32m████████\x1b[90m░░░░░░░░\x1b[0m 50%\r\n";
        Shot(System.Text.Encoding.UTF8.GetBytes(box), 70, 10, Path.Combine(outDir, "box.png"));
        return 0;
    }

    /// <summary>Oblak iz logoa: veliki prikaz za poređenje sa originalom.</summary>
    public static int Logo(string[] args)
    {
        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var geometry = Avalonia.Media.StreamGeometry.Parse(args[2]);
        Console.WriteLine("bounds: " + geometry.Bounds);

        var grid = new Avalonia.Controls.Grid();
        grid.Children.Add(new Avalonia.Controls.Shapes.Rectangle { Width = 40, Height = 40, Fill = Avalonia.Media.Brushes.Red, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top });
        grid.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = geometry,
            Stretch = Avalonia.Media.Stretch.Uniform,
            Width = 600,
            Height = 440,
            Stroke = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#002A5A")),
            StrokeThickness = 26,
            StrokeJoin = Avalonia.Media.PenLineJoin.Round,
            StrokeLineCap = Avalonia.Media.PenLineCap.Round,
        });

        var window = new Window
        {
            Width = 760,
            Height = 560,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FDF6EF")),
            Content = grid,
        };
        window.Show();
        Pump();
        Pump();
        window.CaptureRenderedFrame()?.Save(args[1], new PngBitmapEncoderOptions());
        Console.WriteLine(args[1]);
        return 0;
    }

    /// <summary>Crta oblike iz fajla (data TAB stroke TAB fill TAB debljina) u kutiji 480x420 na zadatoj pozadini.</summary>
    public static int Shapes(string[] args)
    {
        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var canvas = new Avalonia.Controls.Canvas { Width = 480, Height = 420 };
        foreach (var line in File.ReadAllLines(args[3]).Where(l => l.Trim().Length > 0 && !l.StartsWith('#')))
        {
            var f = line.Split('\t');
            var path = new Avalonia.Controls.Shapes.Path { Data = Avalonia.Media.StreamGeometry.Parse(f[0]) };
            if (f[1] != "-") path.Stroke = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(f[1]));
            if (f[2] != "-") path.Fill = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(f[2]));
            path.StrokeThickness = double.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture);
            path.StrokeJoin = Avalonia.Media.PenLineJoin.Round;
            path.StrokeLineCap = Avalonia.Media.PenLineCap.Round;
            canvas.Children.Add(path);
        }

        var window = new Window
        {
            Width = 720,
            Height = 640,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(args[2])),
            Content = new Avalonia.Controls.Viewbox { Child = canvas, Margin = new Avalonia.Thickness(30) },
        };
        window.Show();
        Pump();
        Pump();
        window.CaptureRenderedFrame()?.Save(args[1], new PngBitmapEncoderOptions());
        Console.WriteLine(args[1]);
        return 0;
    }
    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static void Shot(byte[] bytes, int cols, int rows, string path)
    {
        var vm = new TerminalViewModel(new ReplayService(bytes), cols, rows);
        Pump();
        ShotVm(vm, cols, rows, path);
    }

    private static void ShotVm(TerminalViewModel vm, int cols, int rows, string path)
    {
        vm.Flush();
        var control = new TerminalControl { DataContext = vm };
        var window = new Window
        {
            Width = Math.Ceiling(cols * control.CellWidth),
            Height = rows * control.CellHeight,
            Content = control,
            Background = Avalonia.Media.Brushes.Black,
        };
        window.Show();
        Pump();
        vm.Flush();
        Pump();
        window.CaptureRenderedFrame()?.Save(path, new PngBitmapEncoderOptions());
        Console.WriteLine($"{path}  ({vm.Emulator.Screen.Cols}x{vm.Emulator.Screen.Rows}, cell {control.CellWidth:0.##}x{control.CellHeight})");
        window.Close();
    }
}
