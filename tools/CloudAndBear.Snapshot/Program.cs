using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CloudAndBear.Ui;
using CloudAndBear.Ui.Hosting;
using CloudAndBear.Ui.ViewModels;
using CloudAndBear.Ui.Views;

// Snimi pogled u PNG bez otvaranja prozora (za proveru izgleda i za review).
// Upotreba: dotnet run --project tools/CloudAndBear.Snapshot -- [folder] [1920x1080 1366x768 ...] [--dok]
// Sa --dok: po jedan snimak za svako okruženje u doku (dok-devops-1280x800.png, ...), sa otvorenim primernim prozorima.
var dock = args.Contains("--dok");
args = args.Where(a => a != "--dok").ToArray();

var outDir = args.Length > 0 ? args[0] : "snapshots";
var sizes = args.Skip(1).Select(PreviewWindow.ParseSize).OfType<PixelSize>().ToList();
if (sizes.Count == 0)
{
    sizes.Add(new PixelSize(1920, 1080));
    sizes.Add(new PixelSize(1366, 768));
}

Directory.CreateDirectory(outDir);

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHarfBuzz()
    .WithInterFont()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

foreach (var size in sizes)
{
    if (dock)
    {
        SnapshotDock(size, outDir);
        continue;
    }

    var window = new PreviewWindow(size);
    window.Show();
    Render();

    var path = Path.Combine(outDir, $"main-{size.Width}x{size.Height}.png");
    window.CaptureRenderedFrame()?.Save(path, new PngBitmapEncoderOptions());
    window.Close();

    Console.WriteLine(Path.GetFullPath(path));
}

static void Render()
{
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
}

// jedno okruženje po snimku: izabrano u doku, sa dva primerna prozora (izgled, ne stvarno razdvajanje prozora)
static void SnapshotDock(PixelSize size, string outDir)
{
    (string Name, string[] Apps)[] scenes =
    [
        ("devops", ["Terminal", "Kontejneri"]),
        ("cloud", ["Terminal", "Kubernetes"]),
        ("network", ["Terminal", "Mreža"]),
        ("security", ["Terminal", "Servisi"]),
    ];

    for (var i = 0; i < scenes.Length; i++)
    {
        var window = new PreviewWindow(size);
        window.Show();
        Render();

        var desktop = (DesktopViewModel)((DesktopView)window.Content!).DataContext!;
        desktop.Dock.Select(i);
        foreach (var environment in desktop.Dock.Environments) environment.Count = 2;   // primer broja prozora
        foreach (var app in scenes[i].Apps) desktop.OpenApp(app);
        for (var tick = 0; tick < 50; tick++)   // prozori sa podacima (Kubernetes, Mreža) ih učitavaju posle otvaranja, a lažni servisi kasne
        {
            Thread.Sleep(50);
            Render();
        }

        var path = Path.Combine(outDir, $"dok-{scenes[i].Name}-{size.Width}x{size.Height}.png");
        window.CaptureRenderedFrame()?.Save(path, new PngBitmapEncoderOptions());
        Console.WriteLine(Path.GetFullPath(path));

        // uz prvo okruženje i ono što se otvara iznad pilula: pokretač, brza podešavanja i kalendar
        if (i == 0)
        {
            (string Name, Action Open)[] extras =
            [
                ("pokretac", () => desktop.IsLauncherOpen = true),
                ("brza", () => desktop.IsQuickOpen = true),
                ("kalendar", () => desktop.IsCalendarOpen = true),
                ("napajanje", () => desktop.IsPowerMenuOpen = true),
                ("napajanje-pita", () =>
                {
                    desktop.IsPowerMenuOpen = true;
                    desktop.RestartCommand.Execute(null);
                }),
                ("bocna-sve", () =>
                {
                    desktop.IsQuickOpen = true;
                    Render();
                    foreach (var toggle in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window)
                                 .OfType<Avalonia.Controls.Primitives.ToggleButton>().Where(t => t.Classes.Contains("sectionhead")))
                        toggle.IsChecked = true;
                }),
                ("bezbednost", () =>
                {
                    desktop.OpenApp("Podešavanja");
                    for (var tick = 0; tick < 4; tick++)
                    {
                        Thread.Sleep(30);
                        Render();
                    }

                    // kartica Bezbednost je ispod prvih: skroluje se do nje
                    var list = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.Control>()
                        .First(c => c.Name == "SecurityList");
                    var scroll = Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(list).OfType<Avalonia.Controls.ScrollViewer>().First();
                    if (list.TranslatePoint(default, (Avalonia.Visual)scroll.Content!) is { } at)
                        scroll.Offset = new Avalonia.Vector(0, Math.Max(0, at.Y - 90));
                }),
                ("birac", () => desktop.IsWallpaperOpen = true),
                ("birac-zora", () =>
                {
                    desktop.IsWallpaperOpen = true;
                    Render();
                    desktop.WallpaperPicker.Items.First(item => item.Id == "zora").SelectCommand.Execute(null);   // posle ovoga se pozadina menja
                }),
            ];
            foreach (var (name, open) in extras)
            {
                open();
                for (var tick = 0; tick < 6; tick++)
                {
                    Thread.Sleep(30);
                    Render();
                }

                var extra = Path.Combine(outDir, $"dok-{name}-{size.Width}x{size.Height}.png");
                window.CaptureRenderedFrame()?.Save(extra, new PngBitmapEncoderOptions());
                Console.WriteLine(Path.GetFullPath(extra));
                desktop.CloseLauncher(restoreFocus: false);
                desktop.CloseFlyouts(restoreFocus: false);
            }
        }

        window.Close();
    }
}
