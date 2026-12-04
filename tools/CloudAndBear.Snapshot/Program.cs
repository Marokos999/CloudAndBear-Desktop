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
    // predlog rasporeda po okruženju: prozor i njegov deo radne površine (x, y, širina, visina od 0 do 1)
    (string Name, (string App, double X, double Y, double W, double H)[] Apps)[] scenes =
    [
        ("devops", [("Terminal", 0, 0, 0.52, 1), ("Kontejneri", 0.52, 0, 0.48, 0.55), ("Servisi", 0.52, 0.55, 0.48, 0.45)]),
        ("cloud", [("Kubernetes", 0, 0, 0.64, 1), ("Terminal", 0.64, 0, 0.36, 1)]),
        ("network", [("Mreža", 0, 0, 0.55, 1), ("Terminal", 0.55, 0, 0.45, 0.55), ("Sistem", 0.55, 0.55, 0.45, 0.45)]),
        ("security", [("Servisi", 0, 0, 0.55, 1), ("Terminal", 0.55, 0, 0.45, 0.55), ("Sistem", 0.55, 0.55, 0.45, 0.45)]),
    ];

    for (var i = 0; i < scenes.Length; i++)
    {
        var window = new PreviewWindow(size);
        window.Show();
        Render();

        var desktop = (DesktopViewModel)((DesktopView)window.Content!).DataContext!;
        desktop.Dock.Select(i);
        desktop.Dock.Environments[i].Count = scenes[i].Apps.Length;   // primer broja prozora
        var area = desktop.WorkAreas[0];

        // prvo sama pozadina okruženja, bez prozora
        for (var tick = 0; tick < 6; tick++)
        {
            Thread.Sleep(50);
            Render();
        }
        var empty = Path.Combine(outDir, $"pozadina-{scenes[i].Name}-{size.Width}x{size.Height}.png");
        window.CaptureRenderedFrame()?.Save(empty, new PngBitmapEncoderOptions());
        Console.WriteLine(Path.GetFullPath(empty));

        foreach (var scene in scenes[i].Apps)
        {
            desktop.OpenApp(scene.App);
            Render();
            var opened = desktop.ActiveWindow!;
            opened.MoveTo(area.X + scene.X * area.Width, area.Y + scene.Y * area.Height);
            opened.ResizeBy(scene.W * area.Width - 14 - opened.Width, scene.H * area.Height - 14 - opened.Height);   // razmak kao u ML4W
        }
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
