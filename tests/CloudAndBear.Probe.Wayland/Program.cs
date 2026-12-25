using System.Diagnostics;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using CloudAndBear.Wayland;
using NWayland;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgShell;

// Wayland server desktopa protiv pravog klijenta. Pokretanje (Linux, bez root prava):
//   dotnet publish tests/CloudAndBear.Probe.Wayland -r linux-x64 --self-contained -c Release -o publish-wayland
//   ./publish-wayland/CloudAndBear.Probe.Wayland
// stanja koja prozor uvek ima (priljubljen sa sve četiri strane)
if (args.Contains("--camera")) return CameraProbe.Run();
if (args.Length == 4 && args[0] == "--camera-photo") return CameraProbe.Photo(args[1], int.Parse(args[2]), int.Parse(args[3]));
if (args.Length >= 2 && args[0] == "--camera-shot") return CameraProbe.Shot(args[1], args.Length > 2 ? int.Parse(args[2]) : null);

// Proba sa pravim programima na desktopu koji radi: prozor koji ispisuje koje vrste podataka program nudi kad se preko
// njega nešto prevlači (npr. veza iz Firefoxa). Pokretanje: --drag-types /run/user/1000/wayland-cab [sekundi]
if (args.Length >= 2 && args[0] == "--drag-types")
{
    using var catcher = new TestClient(args[1]);
    catcher.UseInput();
    catcher.MakeWindow("vrste prevlačenja");
    var (shown, _) = catcher.Buffer(400, 300, 0xFF2266AA);
    catcher.Surface.Attach(shown, 0, 0);
    catcher.Surface.Commit();
    var limit = TimeSpan.FromSeconds(args.Length > 2 ? int.Parse(args[2]) : 60);
    var running = Stopwatch.StartNew();
    string? printed = null;
    while (running.Elapsed < limit && catcher.Display.Roundtrip() >= 0)
    {
        if (catcher.DragTypes is { } offered && string.Join(", ", offered) is var line && line != printed)
        {
            printed = line;
            Console.WriteLine($"VRSTE ({catcher.OfferedActions}): {line}");
        }

        Thread.Sleep(10);
    }

    return 0;
}

const string Tiled = "5,6,7,8";
var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
}

// čeka da klijent vidi ono što server šalje (server radi na svojoj niti)
bool Until(TestClient client, Func<bool> condition, int milliseconds = 3000)
{
    var watch = Stopwatch.StartNew();
    while (true)
    {
        if (client.Display.Roundtrip() < 0) return condition();
        if (condition()) return true;
        if (watch.ElapsedMilliseconds > milliseconds) return false;
        Thread.Sleep(5);
    }
}

bool Wait(Func<bool> condition, int milliseconds = 3000)
{
    var watch = Stopwatch.StartNew();
    while (!condition())
    {
        if (watch.ElapsedMilliseconds > milliseconds) return false;
        Thread.Sleep(5);
    }

    return true;
}

var directory = Directory.CreateTempSubdirectory("cab-wl-").FullName;
var socket = Path.Combine(directory, "wayland-cab");
var layouts = new KeyboardLayoutService();
var host = WaylandHost.TryStart(layouts, directory)!;
Check(host is not null && File.Exists(socket), "server: utičnica u zadatom folderu");
Check(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") == "wayland-cab", "server: WAYLAND_DISPLAY za pokrenute programe");
var gtk = Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS")?.Split(':')[0] ?? "";
Check(gtk.StartsWith(directory) && File.ReadAllText(Path.Combine(gtk, "gtk-3.0", "settings.ini")).Contains("gtk-decoration-layout=:")
      && File.Exists(Path.Combine(gtk, "gtk-4.0", "settings.ini")) && Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS")!.Contains("/etc/xdg"),
    "server: GTK programi bez svoje dugmadi za prozor");
var requested = new List<string>();
host!.OpenRequested += path =>
{
    lock (requested) requested.Add(path);
};
var toOpen = Path.Combine(directory, "za otvaranje č.txt");
File.WriteAllText(toOpen, "x");
Check(OpenRequests.Run([toOpen], directory, Console.Out) == 0 && Wait(() =>
{
    lock (requested) return requested.SequenceEqual([toOpen]);
}), "server: --open stiže desktopu");
File.Delete(toOpen);
var opened = new List<IClientWindow>();
host.Opened += window =>
{
    lock (opened) opened.Add(window);
};
host.SetScreens([new ScreenArea(0, 0, 1280, 800)]);

static int OpenFiles() => Directory.GetFiles("/proc/self/fd").Length;
Thread.Sleep(200);

// ---- veza i prozor ----
using var client = new TestClient(socket);
Check(client.Globals.Keys.Order().SequenceEqual(new[]
    {
        "wl_compositor", "wl_data_device_manager", "wl_output", "wl_seat", "wl_shm", "wl_subcompositor", "wp_viewporter", "xdg_activation_v1",
        "xdg_wm_base", "zwp_idle_inhibit_manager_v1",
    }) && client.Globals["wl_data_device_manager"].Version == 3 && client.Globals["wl_compositor"].Version == 5,
    $"objave: {string.Join(", ", client.Globals.Select(g => $"{g.Key} {g.Value.Version}"))}");
Check(Until(client, () => client.Mode == (1280, 800)), $"ekran: veličina ({client.Mode})");
Check(client.Capabilities == (WlSeat.CapabilityEnum.Pointer | WlSeat.CapabilityEnum.Keyboard), "sedište: tastatura i miš");
Check(client.Events.Contains("format Argb8888") && client.Events.Contains("format Xrgb8888"), "memorija: oba formata");
client.UseInput();
Check(Until(client, () => client.Keymap.Contains("xkb_keymap") && client.Keymap.Contains("SR-US")), $"tastatura: raspored ({client.Keymap.Length} znakova)");

client.MakeWindow("Proba č ć š");
Check(client.Configured is (0, 0, "") && client.SurfaceConfigure > 0, $"prozor: prvo podešavanje bira program sam ({client.Configured})");
Check(opened.Count == 0, "prozor: bez slike se ne prikazuje");

const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF;
var (buffer, file) = client.Buffer(200, 100, Red);
var frames = 0;
client.Frame(() => frames++);
client.Surface.Attach(buffer, 0, 0);
client.Surface.Commit();
Check(Until(client, () => opened.Count == 1 && client.Released == 1), "prozor: prva slika ga otvara, bafer odmah slobodan");
var window = opened[0];
IReadOnlyList<(int W, int H, int X, int Y, uint Pixel)> Layers(IClientWindow w)
{
    var result = new List<(int, int, int, int, uint)>();
    w.Read(layers => result.AddRange(layers.Select(l => (l.Image.Width, l.Image.Height, l.X, l.Y, BitConverter.ToUInt32(l.Image.Pixels, 0)))));
    return result;
}

Check(window is { Width: 200, Height: 100, Title: "Proba č ć š", AppId: "cab.probe", IsClosed: false }, $"prozor: veličina i naslov ({window.Width}x{window.Height} '{window.Title}')");
Check(Layers(window).SequenceEqual([(200, 100, 0, 0, Red)]), "prozor: pikseli stižu");
Check(Until(client, () => client.Events.Contains("surface enter output")), "prozor: površina je na ekranu");
Thread.Sleep(100);
client.Display.Roundtrip();
Check(frames == 0, "slika: program čeka dok desktop ne prikaže");
window.Shown();
Check(Until(client, () => frames == 1), "slika: posle prikaza sme sledeća");

var changes = 0;
window.Changed += () => Interlocked.Increment(ref changes);
client.Toplevel!.SetTitle("Drugi naslov");
Check(Until(client, () => window.Title == "Drugi naslov" && changes > 0), "prozor: nov naslov se javlja");

// ---- veličina i fokus ----
var before = client.Configures;
window.Resize(300, 200);
Check(Until(client, () => client.Configured is (300, 200, Tiled)), $"veličina: desktop je javlja programu ({client.Configured})");
window.Resize(300, 200);
Thread.Sleep(50);
client.Display.Roundtrip();
Check(client.Configures == before + 1, "veličina: ista se ne javlja dvaput");
var (bigger, _) = client.Buffer(300, 200, Green, WlShm.FormatEnum.Xrgb8888);
client.Surface.Attach(bigger, 0, 0);
client.Surface.Commit();
Check(Until(client, () => window.Width == 300 && window.Height == 200), "veličina: nova slika je menja");
var opaque = false;
window.Read(layers => opaque = layers[0].Image.Opaque);
Check(opaque && Layers(window)[0].Pixel == Green, "slika: XRGB je bez providnosti");

client.Events.Clear();
window.Focus(true);
Check(Until(client, () => client.Events.Contains("key enter") && client.Configured.States == "4," + Tiled), $"fokus: tastatura i stanje 'aktivan' ({string.Join("; ", client.Events)})");
Check(client.Events.Contains("mods 0 0 0"), "fokus: modifikatori uz ulazak");

client.Events.Clear();
window.Key(30, true);
window.Key(30, true);   // ponavljanje
window.Key(30, false);
window.Key(31, false);   // nije bio pritisnut
Check(Until(client, () => client.Events.Count >= 2) && client.Events.SequenceEqual(["key 30 Pressed", "key 30 Released"]),
    $"tastatura: pritisak i puštanje, bez ponavljanja ({string.Join("; ", client.Events)})");
client.Events.Clear();
window.Key(42, true);
window.Key(42, false);
Check(Until(client, () => client.Events.Count >= 4) && client.Events.SequenceEqual(["key 42 Pressed", "mods 1 0 0", "key 42 Released", "mods 0 0 0"]),
    $"tastatura: Shift menja modifikatore ({string.Join("; ", client.Events)})");
client.Events.Clear();
layouts.Select(KeyboardLayout.Serbian);
Check(Until(client, () => client.Events.Contains("mods 0 0 1")), $"tastatura: promena rasporeda stiže programu ({string.Join("; ", client.Events)})");
layouts.Select(KeyboardLayout.Us);
client.Events.Clear();
window.Key(29, true);
window.Focus(false);
Check(Until(client, () => client.Events.Contains("key leave") && client.Configured.States == Tiled), "fokus: odlazak tastature");
client.Events.Clear();
window.Key(30, true);
window.Focus(true);
Check(Until(client, () => client.Events.Contains("key enter")) && !client.Events.Any(e => e.StartsWith("key 30")) && client.Events.Contains("mods 0 0 0"),
    $"fokus: bez fokusa nema tastera, a Ctrl ne ostaje pritisnut ({string.Join("; ", client.Events)})");

// ---- miš ----
client.Events.Clear();
window.PointerMove(10, 20);
window.PointerMove(30, 40);
window.PointerButton(0x110, true);
window.PointerMove(900, 900);   // dok je dugme pritisnuto, miš ostaje na prozoru
window.PointerButton(0x110, false);
window.PointerScroll(0, 1);
window.PointerMove(900, 900);
Check(Until(client, () => client.Events.Contains("leave")) && client.Events.SequenceEqual([
    "enter 10 20", "motion 30 40", "button 272 Pressed", "motion 900 900", "button 272 Released", "discrete 1", "axis VerticalScroll 15", "leave"]),
    $"miš: ulazak, pomeraj, dugme sa držanjem, točkić, izlazak ({string.Join("; ", client.Events)})");

// ---- potpovršine i deo prozora ----
var child = client.NewSurface();
var sub = client.Sub(child);
sub.SetPosition(5, 6);
var (small, _) = client.Buffer(20, 10, Blue);
child.Attach(small, 0, 0);
child.Commit();
void Settle()
{
    client.Display.Roundtrip();
    Thread.Sleep(50);
    client.Display.Roundtrip();
}

SurfaceLayer Layer(int index)
{
    SurfaceLayer found = default;
    window.Read(layers => found = layers[index]);
    return found;
}

Settle();
Check(Layers(window).Count == 1, "potpovršina: sinhrona čeka roditelja");
client.Surface.Commit();
Check(Until(client, () => Layers(window).Count == 2) && Layers(window)[1] == (20, 10, 5, 6, Blue), $"potpovršina: iznad prozora ({string.Join("; ", Layers(window))})");
var released = client.Released;
var (first, _) = client.Buffer(20, 10, Red);
var (second, _) = client.Buffer(20, 10, Green);
child.Attach(first, 0, 0);
child.Commit();
child.Attach(second, 0, 0);
child.Commit();
Check(Until(client, () => client.Released == released + 1) && Layers(window)[1].Pixel == Blue, "potpovršina: preskočena slika se odmah vraća programu");
client.Surface.Commit();
Check(Until(client, () => Layers(window)[1].Pixel == Green && client.Released == released + 2), "potpovršina: uz roditelja stiže poslednja");
sub.SetPosition(7, 8);
child.Commit();
Settle();
Check(Layers(window)[1] is { X: 5, Y: 6 }, "potpovršina: nov položaj čeka roditelja");
sub.SetDesync();
child.Attach(small, 0, 0);
child.Commit();
Check(Until(client, () => Layers(window)[1].Pixel == Blue) && Layers(window)[1] is { X: 5, Y: 6 }, "potpovršina: nesinhrona se menja sama");
sub.SetPosition(5, 6);
client.Surface.Commit();
Settle();
client.Events.Clear();
client.Entered = null;
window.PointerMove(8, 9);
Check(Until(client, () => client.Entered == child) && client.Events.Contains("enter 3 3"), $"potpovršina: miš je pogađa ({string.Join("; ", client.Events)})");
window.PointerLeave();
var region = client.Region();
child.SetInputRegion(region);   // prazna: miš prolazi kroz nju
child.Commit();
client.Surface.Commit();
Settle();
client.Entered = null;
window.PointerMove(8, 9);
Check(Until(client, () => client.Entered == client.Surface), "oblast unosa: prazna propušta miša");
window.PointerLeave();
region.Add(0, 0, 10, 10);
region.Subtract(2, 2, 8, 8);
child.SetInputRegion(region);
child.Commit();
client.Surface.Commit();
Settle();
client.Entered = null;
window.PointerMove(8, 9);
Check(Until(client, () => client.Entered == client.Surface), "oblast unosa: izuzet deo propušta miša");
window.PointerLeave();
client.Entered = null;
window.PointerMove(6, 7);
Check(Until(client, () => client.Entered == child), "oblast unosa: dodati deo ga prima");
window.PointerLeave();
child.SetInputRegion(null!);

var viewport = client.Viewport(child);
viewport.SetSource(new WlFixed(5), new WlFixed(0), new WlFixed(10), new WlFixed(10));
viewport.SetDestination(40, 30);
child.Commit();
Check(Until(client, () => Layer(1) is { Width: 40, Height: 30, Source: { X: 5, Y: 0, Width: 10, Height: 10 } }),
    $"viewporter: isečak i veličina ({Layer(1).Width}x{Layer(1).Height}, {Layer(1).Source})");
client.Entered = null;
client.Events.Clear();
window.PointerMove(40, 31);
Check(Until(client, () => client.Entered == child) && client.Events.Contains("enter 35 25"), "viewporter: miš prema novoj veličini");
window.PointerLeave();
viewport.Destroy();
child.Commit();
Check(Until(client, () => Layer(1) is { Width: 20, Height: 10, Source: { X: 0, Width: 20, Height: 10 } }), "viewporter: uklonjen vraća veličinu slike");
sub.PlaceBelow(client.Surface);
client.Surface.Commit();
Check(Until(client, () => Layers(window) is [{ W: 20 }, { W: 300 }]), "potpovršina: ispod prozora");
sub.Destroy();
Check(Until(client, () => Layers(window).Count == 1), "potpovršina: uklonjena");
window.PointerLeave();
client.XdgSurface!.SetWindowGeometry(10, 20, 280, 160);
client.Surface.Commit();
Check(Until(client, () => window.Width == 280 && window.Height == 160) && Layers(window)[0] is { X: -10, Y: -20 }, "prozor: deo površine bez senki");

// ---- meniji ----
window.Place(100, 100);
var popupChanges = changes;
var menu = client.Popup(client.XdgSurface, client.Positioner(150, 100, (10, 10, 20, 20)));
Check(menu is { Configured: (10, 30, 150, 100), Configures: > 0, Done: false } && Layers(window).Count == 1, $"meni: položaj uz sidro ({menu.Configured})");
client.Events.Clear();
menu.Show(Red);
Check(Until(client, () => Layers(window).Count == 2) && Layer(1) is { X: 10, Y: 30, Width: 150, Popup: true } && !Layer(0).Popup && changes > popupChanges,
    $"meni: sloj iznad prozora ({string.Join("; ", Layers(window))})");
Check(Until(client, () => client.KeyboardOn == menu.Surface) && client.Events.Contains("key leave"), "meni: preuzima tastaturu");
var menuFrame = false;
client.Frame(menu.Surface, () => menuFrame = true);
menu.Surface.Commit();
Settle();
Check(!menuFrame, "meni: i on čeka da bude prikazan");
window.Shown();
Check(Until(client, () => menuFrame), "meni: posle prikaza sme sledeća slika");
client.Events.Clear();
client.Entered = null;
window.PointerMove(20, 40);
Check(Until(client, () => client.Entered == menu.Surface) && client.Events.Contains("enter 10 10"), $"meni: miš ga pogađa ({string.Join("; ", client.Events)})");
window.PointerMove(200, 150);
Check(Until(client, () => client.Entered == client.Surface) && client.Events.Contains("enter 210 170"), $"meni: van njega je prozor ({string.Join("; ", client.Events)})");
window.PointerLeave();
var inner = client.Popup(menu.XdgSurface, client.Positioner(200, 50, (0, 0, 150, 20), edge: XdgPositioner.AnchorEnum.TopRight));
inner.Show(Green);
Check(inner.Configured is (150, 0, 200, 50) && Until(client, () => Layers(window).Count == 3) && Layer(2) is { X: 160, Y: 30, Popup: true },
    $"meni u meniju: položaj od roditelja ({inner.Configured}, {Layer(2).X},{Layer(2).Y})");
Check(Until(client, () => client.KeyboardOn == inner.Surface), "meni u meniju: tastatura prelazi na njega");
client.Entered = null;
window.PointerMove(340, 40);   // van prozora i prvog menija
Check(Until(client, () => client.Entered == inner.Surface), "meni: i van prozora prima miša");
window.PointerLeave();
inner.Destroy();
Check(Until(client, () => Layers(window).Count == 2 && client.KeyboardOn == menu.Surface), "meni u meniju: zatvoren vraća tastaturu meniju");
menu.Popup.Reposition(client.Positioner(120, 80, (50, 50, 1, 1)), 7);
Check(Until(client, () => menu.Repositioned == 7 && menu.Configured is (50, 51, 120, 80)), $"meni: premeštanje ({menu.Configured})");
window.DismissPopups();
Check(Until(client, () => menu.Done && Layers(window).Count == 1 && client.KeyboardOn == client.Surface), "meni: desktop ga zatvara, tastatura se vraća");
menu.Destroy();
var outer = client.Popup(client.XdgSurface, client.Positioner(100, 60, (0, 0, 1, 1)));
outer.Show(Red);
var deeper = client.Popup(outer.XdgSurface, client.Positioner(100, 60, (0, 0, 1, 1)));
deeper.Show(Green);
window.Focus(false);
Check(Until(client, () => outer.Done && deeper.Done && Layers(window).Count == 1), "meni: gubitak fokusa zatvara sve");
deeper.Destroy();
outer.Destroy();
window.Focus(true);

// meni ostaje na ekranu: prozor u donjem desnom uglu
window.Place(1000, 700);
foreach (var (adjustment, expected, how) in new (XdgPositioner.ConstraintAdjustmentEnum, (int, int, int, int), string)[]
         {
             (0, (100, 40, 200, 150), "bez prilagođavanja"),
             (XdgPositioner.ConstraintAdjustmentEnum.FlipX | XdgPositioner.ConstraintAdjustmentEnum.FlipY, (-50, -130, 200, 150), "okretanje"),
             (XdgPositioner.ConstraintAdjustmentEnum.SlideX | XdgPositioner.ConstraintAdjustmentEnum.SlideY, (80, -50, 200, 150), "pomeranje"),
             (XdgPositioner.ConstraintAdjustmentEnum.ResizeX | XdgPositioner.ConstraintAdjustmentEnum.ResizeY, (100, 40, 180, 60), "smanjivanje"),
         })
{
    var edge = client.Popup(client.XdgSurface, client.Positioner(200, 150, (100, 20, 50, 20), adjustment), grab: false);
    Check(edge.Configured == expected, $"meni na ivici ekrana: {how} ({edge.Configured})");
    edge.Destroy();
}

var orphan = client.Popup(null!, client.Positioner(10, 10, (0, 0, 1, 1)), grab: false);
Check(Until(client, () => orphan.Done) && Layers(window).Count == 1, "meni: bez roditelja se odmah zatvara");
orphan.Destroy();
window.Place(0, 0);

// ---- drugi ekran (spoljni monitor) ----
Check(client.OutputNames.Count == 1, $"ekrani: jedan dok nema monitora ({client.OutputNames.Count})");
ScreenArea laptop = new(0, 0, 1280, 800), monitor = new(1280, 0, 1600, 900);
client.Screens.Clear();
host.SetScreens([laptop, monitor]);
Check(Until(client, () => client.OutputNames.Count == 2), "ekrani: monitor se programu objavljuje u hodu");
var external = client.BindOutput(client.OutputNames[^1]);
Check(Until(client, () => external is { Name: "CAB-2", Mode: (1600, 900), Position: (1280, 0) }), $"ekrani: opis monitora ({external.Name} {external.Mode} {external.Position})");
Check(client.Mode == (1280, 800), "ekrani: glavni ostaje isti");

window.Place(1400, 100);
Check(Until(client, () => client.Screens.SequenceEqual(["leave CAB-1", "enter CAB-2"])), $"ekrani: prozor prelazi na monitor ({string.Join(", ", client.Screens)})");

// meni uz prozor na monitoru ostaje na monitoru, a ne vraća se na glavni ekran
window.Place(2700, 700);
var far = client.Popup(client.XdgSurface, client.Positioner(200, 150, (100, 20, 50, 20),
    XdgPositioner.ConstraintAdjustmentEnum.SlideX | XdgPositioner.ConstraintAdjustmentEnum.SlideY), grab: false);
Check(far.Configured is (-20, 40, 200, 150), $"ekrani: meni na monitoru staje uz njegovu desnu ivicu ({far.Configured})");
far.Show(Red);
Check(Until(client, () => client.Screens.Contains("other enter CAB-2")), $"ekrani: meni je na istom ekranu ({string.Join(", ", client.Screens)})");
far.Destroy();

client.Screens.Clear();
host.SetScreens([laptop]);
Check(Until(client, () => client.Removed.Contains(external.Global) && client.Screens.Contains("leave CAB-2") && client.Screens.Contains("enter CAB-1")),
    $"ekrani: bez monitora površine se vraćaju na glavni ({string.Join(", ", client.Screens)})");
external.Resource.Release();
window.Place(0, 0);
Check(Until(client, () => client.OutputNames.Count == 1), "ekrani: objava monitora je uklonjena");

// ---- razmera ekrana: oštra slika programa ----
host.SetScreens([new ScreenArea(0, 0, 1280, 800, 1.5)]);
Check(Until(client, () => client.OutputScale == 2 && client.Mode == (2560, 1600)), $"razmera: ekran od 150 % se javlja kao 2 ({client.OutputScale}, {client.Mode})");
host.SetScreens([new ScreenArea(0, 0, 1280, 800, 2)]);
Check(Until(client, () => client.OutputScale == 2 && client.Mode == (2560, 1600)), "razmera: 200 % je 2");
host.SetScreens([new ScreenArea(0, 0, 1280, 800)]);
Check(Until(client, () => client.OutputScale == 1 && client.Mode == (1280, 800)), $"razmera: 100 % je opet 1 ({client.OutputScale}, {client.Mode})");

(int W, int H, double SourceW, double SourceH) Drawn()
{
    var r = (0, 0, 0.0, 0.0);
    window.Read(layers => r = (layers[0].Width, layers[0].Height, layers[0].Source.Width, layers[0].Source.Height));
    return r;
}

var (beforeW, beforeH, _, _, beforePixel) = Layers(window)[0];   // slika kakva je bila: vraća se na kraju
var (sharp, sharpFile) = client.Buffer(400, 200, Green);
client.Surface.SetBufferScale(2);
client.Surface.Attach(sharp, 0, 0);
client.Surface.Commit();
Check(Until(client, () => Drawn() == (200, 100, 400, 200)), $"razmera: slika 400x200 sa razmerom 2 je površina 200x100 ({Drawn()})");
var (odd, oddFile) = client.Buffer(401, 201, Green);
client.Surface.Attach(odd, 0, 0);
client.Surface.Commit();
Check(Until(client, () => Drawn() is (201, 101, _, _)), $"razmera: neparna slika se zaokružuje naviše ({Drawn()})");
client.Surface.SetBufferScale(1);
var (plain, plainFile) = client.Buffer(beforeW, beforeH, beforePixel);
client.Surface.Attach(plain, 0, 0);
client.Surface.Commit();
Check(Until(client, () => Drawn() == (beforeW, beforeH, beforeW, beforeH)), $"razmera: bez razmere slika je površina ({Drawn()})");

// ---- kursor ----
var cursorChanges = 0;
window.CursorChanged += () => Interlocked.Increment(ref cursorChanges);
client.Entered = null;
window.PointerMove(100, 100);
Check(Until(client, () => client.Entered == client.Surface) && window.Cursor.Kind == CursorKind.Default, "kursor: na ulasku naš");
var cursor = client.NewSurface();
var (arrow, _) = client.Buffer(16, 16, Green);
client.SetCursor(cursor, 2, 3);
cursor.Attach(arrow, 0, 0);
cursor.Commit();
Check(Until(client, () => window.Cursor is { Kind: CursorKind.Image, HotspotX: 2, HotspotY: 3, Image.Width: 16 }) && cursorChanges > 0
      && BitConverter.ToUInt32(window.Cursor.Image!.Pixels, 0) == Green, $"kursor: slika programa ({window.Cursor.Kind})");
var cursorVersion = window.Cursor.Image!.Version;
var cursorFrame = false;
client.Frame(cursor, () => cursorFrame = true);
var (hand, _) = client.Buffer(16, 16, Red);
cursor.Attach(hand, 0, 0);
cursor.Commit();
Check(Until(client, () => window.Cursor.Image!.Version > cursorVersion), "kursor: nova slika");
window.Shown();
Check(Until(client, () => cursorFrame), "kursor: animacija dobija sledeću sliku");
client.SetCursor(null);
Check(Until(client, () => window.Cursor.Kind == CursorKind.Hidden), "kursor: program ga sakriva");
client.SetCursor(cursor, 1, 1);
Check(Until(client, () => window.Cursor.Kind == CursorKind.Image), "kursor: vraća ga");
cursor.Destroy();
Check(Until(client, () => window.Cursor.Kind == CursorKind.Hidden), "kursor: uništena slika");
window.PointerLeave();
Check(Until(client, () => window.Cursor.Kind == CursorKind.Default), "kursor: van prozora je opet naš");
client.SetCursor(null);
Settle();
Check(window.Cursor.Kind == CursorKind.Default, "kursor: bez miša ga program ne menja");

// ---- točkić sa razlomcima (dva prsta) ----
window.PointerMove(100, 100);
Settle();
client.Events.Clear();
client.AxisSources.Clear();
window.PointerScroll(0, 0.5);
Check(Until(client, () => client.Events.Contains("axis VerticalScroll 7.5")) && !client.Events.Any(e => e.StartsWith("discrete"))
      && client.AxisSources.SequenceEqual([WlPointer.AxisSourceEnum.Continuous]), $"miš: pomeraj dva prsta ({string.Join("; ", client.Events)})");
window.PointerLeave();

// ---- zahtevi prozora ----
var requests = new List<WindowRequest>();
window.Requested += request =>
{
    lock (requests) requests.Add(request);
};
bool Asked(params WindowRequest[] expected)
{
    var ok = Until(client, () =>
    {
        lock (requests) return requests.SequenceEqual(expected);
    });
    Settle();
    lock (requests)
    {
        ok &= requests.SequenceEqual(expected);
        requests.Clear();
    }

    return ok;
}

var configures = client.Configures;
client.Toplevel!.SetMaximized();
Check(Asked(WindowRequest.Maximize) && client.Configures > configures, "zahtevi: uvećanje (uz odgovor programu)");
window.SetMaximized(true);
Check(Until(client, () => client.Configured.States == "4,1," + Tiled), $"zahtevi: stanje 'uvećan' stiže programu ({client.Configured.States})");
client.Toplevel!.UnsetMaximized();
Check(Asked(WindowRequest.Restore), "zahtevi: vraćanje");
window.SetMaximized(false);
Check(Until(client, () => client.Configured.States == "4," + Tiled), "zahtevi: više nije uvećan");
configures = client.Configures;
client.Toplevel!.SetFullscreen(null!);
Check(Asked(WindowRequest.Fullscreen) && window.WantsFullscreen && client.Configures == configures,
    $"zahtevi: na ceo ekran se ne odgovara pre desktopa ({client.Configures - configures})");
window.SetFullscreen(true, 800, 600);
window.Resize(800, 600);   // raspored posle javlja istu veličinu
Until(client, () => client.Configures > configures);
Settle();
Check(client.Configured == (800, 600, "4,2," + Tiled) && client.Configures == configures + 1,
    $"zahtevi: stanje 'ceo ekran' i veličina u jednom odgovoru ({client.Configured}; {client.Configures - configures})");
client.Toplevel!.SetFullscreen(null!);
Check(Asked(WindowRequest.Fullscreen) && client.Configures == configures + 2, "zahtevi: ponovljen zahtev dobija odgovor odmah");
client.Toplevel!.UnsetFullscreen();
Check(Asked(WindowRequest.ExitFullscreen) && !window.WantsFullscreen && client.Configures == configures + 2, "zahtevi: izlaz sa celog ekrana");
window.SetFullscreen(false, 640, 360);
Check(Until(client, () => client.Configured == (640, 360, "4," + Tiled)), $"zahtevi: više nije preko celog ekrana ({client.Configured})");
client.Toplevel!.SetMinimized();
Check(Asked(WindowRequest.Minimize), "zahtevi: umanjivanje");
client.Toplevel!.Move(client.Seat, 0);
Check(Asked(), "zahtevi: bez pritisnutog dugmeta nema pomeranja");
window.PointerMove(100, 100);
window.PointerButton(0x110, true);
Settle();
client.Toplevel!.Move(client.Seat, 0);
Check(Asked(WindowRequest.Move), "zahtevi: pomeranje dok se drži dugme");
window.PointerButton(0x110, false);
window.PointerLeave();
Settle();
var token = client.Activate(client.Surface);
Check(token.Length > 0 && Asked(WindowRequest.Activate), $"zahtevi: aktiviranje žetonom (da dođe napred) ({token.Length} znakova)");
client.Activate(client.NewSurface());
Check(Asked(), "zahtevi: površina koja nije prozor se ne aktivira");

// ---- ekran ostaje upaljen (idle-inhibit) ----
Check(!host.InhibitsIdle, "idle-inhibit: dok niko ne traži, mirovanje se računa");
var inhibitor = client.InhibitIdle(client.Surface);
Check(Wait(() => host.InhibitsIdle), "idle-inhibit: program traži da ekran ostane upaljen");
inhibitor.Destroy();
client.Display.Roundtrip();
Check(Wait(() => !host.InhibitsIdle), "idle-inhibit: kad program odustane, mirovanje se opet računa");
using (var video = new TestClient(socket))
{
    video.MakeWindow("Video");
    video.InhibitIdle(video.Surface);
    Check(Wait(() => host.InhibitsIdle), "idle-inhibit: drugi program traži isto");
}

Check(Wait(() => !host.InhibitsIdle), "idle-inhibit: program koji nestane ne drži ekran");

// ---- pokvarena memorija ----
var (shrunk, shrunkFile) = client.Buffer(100, 100, Red);
RandomAccess.SetLength(shrunkFile, 100 * 4 * 10);
client.Surface.Attach(shrunk, 0, 0);
client.Surface.Commit();
var tail = 1u;
Check(Until(client, () => Layers(window)[0].W == 100) && Layers(window)[0].Pixel == Red, "memorija: skraćen fajl ne ruši desktop");
window.Read(layers => tail = BitConverter.ToUInt32(layers[0].Image.Pixels, 100 * 4 * 50));
Check(tail == 0, "memorija: ono što fali je prazno");

using (var bad = new TestClient(socket))
{
    bad.MakeWindow("los");
    var pool = bad.Shm.CreatePool((int)Memory.Create(100).DangerousGetHandle(), 100, null!, null!);
    pool.CreateBuffer(0, 100, 100, 400, WlShm.FormatEnum.Argb8888, null!, null!);
    Check(Wait(() => bad.Display.Roundtrip() < 0), "greška: bafer van memorije odjavljuje taj program");
}

using (var other = new TestClient(socket))
{
    var pool = other.Shm.CreatePool((int)Memory.Create(4000).DangerousGetHandle(), 4000, null!, null!);
    pool.CreateBuffer(0, 10, 10, 8, WlShm.FormatEnum.Argb8888, null!, null!);
    Check(Wait(() => other.Display.Roundtrip() < 0), "greška: premali red bafera odjavljuje taj program");
}

Check(client.Display.Roundtrip() >= 0 && !window.IsClosed, "greška: ostali programi rade dalje");

// ---- zatvaranje ----
var closed = false;
window.Closed += () => closed = true;
window.Close();
Check(Until(client, () => client.CloseRequested) && !window.IsClosed, "zatvaranje: program dobija zahtev i sam odlučuje");
client.Toplevel!.Destroy();
Check(Until(client, () => closed && window.IsClosed), "zatvaranje: uništen prozor nestaje");

using (var stuck = new TestClient(socket))
{
    stuck.MakeWindow("zaglavljen");
    var (b, _) = stuck.Buffer(50, 50, Red);
    stuck.Surface.Attach(b, 0, 0);
    stuck.Surface.Commit();
    Check(Until(stuck, () => opened.Count == 2), "prinudno: drugi prozor");
    var gone = false;
    opened[1].Closed += () => gone = true;
    opened[1].Kill();
    Check(Wait(() => gone && stuck.Display.Roundtrip() < 0), "prinudno: program je odjavljen, prozor nestaje");
}

var abrupt = new TestClient(socket);
abrupt.MakeWindow("pada");
var (ab, _) = abrupt.Buffer(50, 50, Green);
abrupt.Surface.Attach(ab, 0, 0);
abrupt.Surface.Commit();
Check(Until(abrupt, () => opened.Count == 3), "pad: treći prozor");
abrupt.UseInput();
var third = opened[2];
third.Focus(true);
third.PointerMove(5, 5);
Thread.Sleep(50);
var lost = false;
third.Closed += () => lost = true;
abrupt.Dispose();   // veza nestaje bez ijedne odjave, kao kad program padne
Check(Wait(() => lost), "pad: prozor nestaje kad program nestane");
third.Key(30, true);
third.PointerMove(1, 1);
third.Resize(10, 10);
third.Shown();
third.Close();
third.Kill();
Check(client.Display.Roundtrip() >= 0, "pad: radnje nad nestalim prozorom ne smetaju");

// ---- fajlovi se ne gomilaju ----
Thread.Sleep(300);
var start = OpenFiles();
for (var i = 0; i < 20; i++)
{
    using var temporary = new TestClient(socket);
    temporary.UseInput();
    temporary.MakeWindow("kratak");
    var (b, f) = temporary.Buffer(32, 32, Red);
    temporary.Surface.Attach(b, 0, 0);
    temporary.Surface.Commit();
    temporary.Display.Roundtrip();
    f.Dispose();
}

Check(Wait(() => OpenFiles() <= start + 1), $"fajlovi: posle 20 programa bez gomilanja ({start} -> {OpenFiles()})");

// ---- brzina: slika 1920x1080 ----
using (var fast = new TestClient(socket))
{
    fast.MakeWindow("brzina");
    var (b, _) = fast.Buffer(1920, 1080, Blue);
    var count = opened.Count;
    fast.Surface.Attach(b, 0, 0);
    fast.Surface.Commit();
    Until(fast, () => opened.Count > count);
    var target = opened[^1];
    var watch = Stopwatch.StartNew();
    for (var i = 0; i < 100; i++)
    {
        var done = false;
        fast.Frame(() => done = true);
        fast.Surface.Attach(b, 0, 0);
        fast.Surface.Commit();
        fast.Display.Roundtrip();
        target.Shown();
        while (!done) fast.Display.Roundtrip();
    }

    Console.WriteLine($"      slika 1920x1080: {watch.Elapsed.TotalMilliseconds / 100:0.0} ms po slici (program -> desktop -> odgovor)");
}

// ---- ceo ekran zatražen pre prve slike (igre, video programi) ----
{
    using var early = new TestClient(socket);
    early.UseInput();
    early.MakeWindow("odmah preko celog");
    early.Toplevel!.SetFullscreen(null!);
    var (picture, _) = early.Buffer(64, 64, Red);
    var count = opened.Count;
    early.Surface.Attach(picture, 0, 0);
    early.Surface.Commit();
    Check(Until(early, () => opened.Count > count) && opened[^1].WantsFullscreen, "zahtevi: ceo ekran pre prve slike se pamti");
}

// ---- sakriven pa ponovo prikazan prozor ----
(TestClient Client, IClientWindow Window) Show(string title)
{
    var program = new TestClient(socket);
    program.UseInput();
    program.MakeWindow(title);
    var (picture, _) = program.Buffer(64, 64, Red);
    var count = opened.Count;
    program.Surface.Attach(picture, 0, 0);
    program.Surface.Commit();
    Until(program, () => opened.Count > count);
    return (program, opened[^1]);
}

{
    var (hider, hidden) = Show("skriva se");
    var count = opened.Count;
    var wasClosed = false;
    hidden.Closed += () => wasClosed = true;
    var popup = hider.Popup(hider.XdgSurface!, hider.Positioner(10, 10, (0, 0, 1, 1)));
    popup.Show(Green);
    hider.Surface.Attach(null!, 0, 0);
    hider.Surface.Commit();
    Check(Until(hider, () => wasClosed && hidden.IsClosed && popup.Done), "sakriven prozor: za desktop je zatvoren, meni takođe");
    popup.Destroy();
    var before2 = hider.Configures;
    hider.Surface.Commit();
    Check(Until(hider, () => hider.Configures > before2) && opened.Count == count, "sakriven prozor: ponovo dobija veličinu");
    var (again, _) = hider.Buffer(80, 40, Blue);
    hider.Surface.Attach(again, 0, 0);
    hider.Surface.Commit();
    Check(Until(hider, () => opened.Count == count + 1) && opened[^1] is { Title: "skriva se", Width: 80, IsClosed: false }, "sakriven prozor: vraća se kao nov");
    var newClose = false;
    opened[^1].Closed += () => newClose = true;
    hider.Toplevel!.Destroy();
    Check(Until(hider, () => newClose), "sakriven prozor: zatvaranje posle povratka");
    hider.Dispose();
}

// ---- međuspremnik ----
{
    var copied = new List<string>();
    host.Copied += text =>
    {
        lock (copied) copied.Add(text);
    };
    bool Got(string text)
    {
        lock (copied) return copied.Contains(text);
    }

    var (writer, writerWindow) = Show("kopira");
    var (reader, readerWindow) = Show("lepi");
    writerWindow.Focus(true);
    Until(writer, () => writer.KeyboardOn == writer.Surface);
    const string Text = "Zdravo iz programa: č ć š đ ž";
    var source = writer.Copy(Text);
    Check(Until(writer, () => Got(Text)) && source.Sent.SequenceEqual(["text/plain;charset=utf-8"]), "međuspremnik: kopirano u programu stiže desktopu");
    Check(writer.Selection?.Contains("text/plain;charset=utf-8") == true, "međuspremnik: izbor vidi i sam program");

    reader.Events.Clear();
    readerWindow.Focus(true);
    Check(Until(reader, () => reader.KeyboardOn == reader.Surface) && reader.Events.IndexOf("selection") is >= 0 and var at
          && at < reader.Events.IndexOf("key enter"), $"međuspremnik: izbor stiže pre tastature ({string.Join("; ", reader.Events)})");
    var pasted = reader.Paste();
    Check(Until(writer, () => pasted.IsCompleted) && pasted.Result == Text, "međuspremnik: drugi program lepi tekst prvog");

    writer.Copy("uljez");
    Settle();
    Until(writer, () => false, 100);
    Check(!Got("uljez") && !source.Cancelled, "međuspremnik: bez tastature program ga ne menja");

    host.SetClipboard("iz desktopa");
    Check(Until(writer, () => source.Cancelled), "međuspremnik: tekst desktopa zamenjuje izbor programa");
    Until(reader, () => false, 100);
    var desktop = reader.Paste();
    Check(Wait(() => desktop.IsCompleted) && desktop.Result == "iz desktopa", "međuspremnik: program lepi tekst desktopa");
    var large = string.Concat(Enumerable.Repeat("0123456789abcdef", 200_000));
    host.SetClipboard(large);
    Until(reader, () => false, 100);
    var big = reader.Paste("UTF8_STRING");
    Check(Wait(() => big.IsCompleted) && big.Result == large, "međuspremnik: 3 MB iz desktopa");
    var back = reader.Copy(large);
    Check(Until(reader, () => Got(large), 10000), "međuspremnik: 3 MB iz programa");
    var count = copied.Count;
    reader.Copy(new string('x', 11_000_000));
    Until(reader, () => false, 1500);
    Check(copied.Count == count && back.Cancelled, "međuspremnik: preveliko se ne prenosi desktopu");
    reader.Copy("slika", "image/png");
    Until(reader, () => false, 200);
    Check(copied.Count == count, "međuspremnik: ono što nije tekst ostaje među programima");
    var last = reader.Copy("poslednje");
    Check(Until(reader, () => Got("poslednje")), "međuspremnik: sledeće opet radi");

    Thread.Sleep(200);
    var filesBefore = OpenFiles();
    for (var i = 0; i < 20; i++)
    {
        reader.Copy("krug " + i);
        Until(reader, () => Got("krug " + i));
        var round = reader.Paste();
        Until(reader, () => round.IsCompleted);
    }

    Check(Wait(() => OpenFiles() <= filesBefore + 1), $"međuspremnik: cevi se zatvaraju ({filesBefore} -> {OpenFiles()})");

    reader.Dispose();   // vlasnik izbora nestaje
    Thread.Sleep(200);
    writer.Events.Clear();
    writerWindow.Focus(true);
    Check(Until(writer, () => writer.KeyboardOn == writer.Surface) && writer.Events.Contains("selection none"),
        $"međuspremnik: prazan kad vlasnik ode ({string.Join("; ", writer.Events)})");
    writer.Dispose();
}

// ---- slika iz programa u istoriju međuspremnika desktopa ----
{
    var images = new List<byte[]>();
    host.CopiedImage += png =>
    {
        lock (images) images.Add(png);
    };
    var (painter, painterWindow) = Show("kopira sliku");
    painterWindow.Focus(true);
    Until(painter, () => painter.KeyboardOn == painter.Surface);
    var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5 };
    var pngSource = painter.CopyBytes(png, "image/png");
    Check(Until(painter, () =>
    {
        lock (images) return images.Count == 1;
    }) && images[0].SequenceEqual(png) && pngSource.Sent.SequenceEqual(["image/png"]), "međuspremnik: slika kopirana u programu stiže desktopu");
    painter.Dispose();
}

// ---- prevlačenje sadržaja između programa (drag and drop) ----
{
    var (giver, giverWindow) = Show("izvor");
    var (taker, takerWindow) = Show("odredište");
    const string Uri = "text/uri-list";
    const string Dragged = "file:///home/marko/slika.png\r\n";

    // bez pritisnutog dugmeta nema prevlačenja: izvor se odmah prekida
    giverWindow.PointerMove(10, 10);
    Until(giver, () => giver.Entered == giver.Surface);
    var refused = giver.StartDrag(Dragged, Uri);
    Check(Until(giver, () => refused.Cancelled) && !host.IsDragging, "prevlačenje: bez pritisnutog dugmeta se odbija");

    giverWindow.PointerButton(0x110, true);
    Until(giver, () => giver.Events.Any(e => e.StartsWith("button")));
    giver.Events.Clear();
    var drag = giver.StartDrag(Dragged, Uri, "text/plain");
    Check(Until(giver, () => giver.Events.Contains("leave")) && Wait(() => host.IsDragging), $"prevlačenje: počinje, a izvor gubi pokazivač ({string.Join("; ", giver.Events)})");

    // preko samog izvora: i on dobija ponudu (kartice u pregledaču se tako premeštaju)
    giver.Events.Clear();
    giverWindow.PointerMove(20, 30);
    Check(Until(giver, () => giver.Events.Contains("drag enter 20 30")) && giver.DragTypes!.SequenceEqual([Uri, "text/plain"])
          && giver.OfferedActions == (WlDataDeviceManager.DndActionEnum.Copy | WlDataDeviceManager.DndActionEnum.Move),
        $"prevlačenje: prozor ispod pokazivača dobija ponudu sa vrstama i radnjama ({string.Join("; ", giver.Events)})");
    giverWindow.PointerMove(22, 31);
    Check(Until(giver, () => giver.Events.Contains("drag motion 22 31")) && !giver.Events.Any(e => e.StartsWith("motion") || e.StartsWith("enter")),
        "prevlačenje: dok traje stiže drag motion, ne običan miš");

    // prelazak na drugi prozor: prvi dobija leave, drugi enter
    giver.Events.Clear();
    taker.Events.Clear();
    takerWindow.PointerMove(5, 6);
    Check(Until(taker, () => taker.Events.Contains("drag enter 5 6")) && Until(giver, () => giver.Events.Contains("drag leave")) && taker.DragTypes!.Contains(Uri),
        $"prevlačenje: prelazak na drugi prozor ({string.Join("; ", giver.Events)} | {string.Join("; ", taker.Events)})");
    taker.AcceptDrag(Uri);
    Check(Until(giver, () => drag.Targets.Contains(Uri) && drag.Action == WlDataDeviceManager.DndActionEnum.Copy)
          && Until(taker, () => taker.ChosenAction == WlDataDeviceManager.DndActionEnum.Copy), $"prevlačenje: odredište prihvata, izvor saznaje vrstu i radnju ({string.Join(",", drag.Targets)}, {drag.Action})");

    // spuštanje: odredište čita podatke, pa javlja kraj
    takerWindow.PointerButton(0x110, false);
    Check(Until(taker, () => taker.Events.Contains("drag drop")) && Until(giver, () => drag.Dropped) && !drag.Cancelled && Wait(() => !host.IsDragging),
        "prevlačenje: puštanje dugmeta spušta sadržaj na odredište");
    var dropped = taker.ReceiveDrag(Uri);
    Check(Until(giver, () => dropped.IsCompleted) && dropped.Result == Dragged && drag.Sent.Contains(Uri), "prevlačenje: odredište čita podatke izvora");
    taker.FinishDrag();
    Check(Until(giver, () => drag.Finished), "prevlačenje: izvor saznaje da je odredište završilo");

    // posle prevlačenja miš opet radi obično
    giver.Events.Clear();
    giverWindow.PointerMove(12, 13);
    Check(Until(giver, () => giver.Events.Contains("enter 12 13")), $"prevlačenje: posle njega se pokazivač vraća programima ({string.Join("; ", giver.Events)})");

    // odredište koje ne prihvata: puštanje prekida
    giverWindow.PointerButton(0x110, true);
    Until(giver, () => giver.Events.Any(e => e.StartsWith("button")));
    var secondDrag = giver.StartDrag(Dragged, Uri);
    Wait(() => host.IsDragging);
    taker.Events.Clear();
    takerWindow.PointerMove(8, 8);
    Until(taker, () => taker.Events.Any(e => e.StartsWith("drag enter")));
    takerWindow.PointerButton(0x110, false);
    Check(Until(giver, () => secondDrag.Cancelled) && Until(taker, () => taker.Events.Contains("drag leave")) && !taker.Events.Contains("drag drop") && !secondDrag.Dropped
          && Wait(() => !host.IsDragging), $"prevlačenje: bez prihvatanja puštanje prekida ({string.Join("; ", taker.Events)})");

    // pokazivač napusti prozor: odredište dobija leave; izvor koji nestane usred prevlačenja ga završava
    giverWindow.PointerMove(12, 13);
    giverWindow.PointerButton(0x110, true);
    Until(giver, () => giver.Events.Count(e => e.StartsWith("button")) >= 2);
    var thirdDrag = giver.StartDrag(Dragged, Uri);
    Wait(() => host.IsDragging);
    taker.Events.Clear();
    takerWindow.PointerMove(9, 9);
    Until(taker, () => taker.Events.Any(e => e.StartsWith("drag enter")));
    takerWindow.PointerLeave();
    Check(Until(taker, () => taker.Events.Contains("drag leave")) && host.IsDragging, "prevlačenje: napuštanje prozora javlja leave, prevlačenje traje");
    thirdDrag.Resource.Destroy();
    giver.Display.Flush();
    Check(Wait(() => !host.IsDragging), "prevlačenje: izvor koji nestane završava prevlačenje");
    giverWindow.PointerButton(0x110, false);
    giver.Dispose();
    taker.Dispose();
}

// ---- prevlačenje fajla iz desktopa (naši Fajlovi) u program ----
{
    var (catcher, catcherWindow) = Show("prima fajl");
    bool? fileDone = null;
    host.BeginFileDrag(["/home/marko/Dokumenti/izveštaj 1.pdf"], dropped => fileDone = dropped);
    Check(Wait(() => host.IsDragging), "prevlačenje iz desktopa: počinje bez programa kao izvora");
    catcher.Events.Clear();
    catcherWindow.PointerMove(15, 16);
    Check(Until(catcher, () => catcher.Events.Contains("drag enter 15 16")) && catcher.DragTypes!.SequenceEqual(["text/uri-list", "text/plain;charset=utf-8"])
          && catcher.OfferedActions == WlDataDeviceManager.DndActionEnum.Copy, $"prevlačenje iz desktopa: program dobija ponudu fajla ({string.Join("; ", catcher.Events)})");
    catcher.AcceptDrag("text/uri-list");
    Until(catcher, () => catcher.ChosenAction == WlDataDeviceManager.DndActionEnum.Copy);
    host.EndDrag(drop: true);
    Check(Until(catcher, () => catcher.Events.Contains("drag drop")) && Wait(() => !host.IsDragging), "prevlačenje iz desktopa: spuštanje na program");
    var fileList = catcher.ReceiveDrag("text/uri-list");
    Check(Until(catcher, () => fileList.IsCompleted) && fileList.Result == "file:///home/marko/Dokumenti/izve%C5%A1taj%201.pdf\r\n", $"prevlačenje iz desktopa: program čita adresu fajla ({(fileList.IsCompleted ? fileList.Result.Trim() : "nije stiglo")})");
    catcher.FinishDrag();
    Check(Wait(() => fileDone == true), "prevlačenje iz desktopa: desktop saznaje da je program preuzeo fajl");

    // prekid: program dobija leave, desktop saznaje da nije spušteno
    fileDone = null;
    host.BeginFileDrag(["/tmp/a.txt"], dropped => fileDone = dropped);
    Wait(() => host.IsDragging);
    catcher.Events.Clear();
    catcherWindow.PointerMove(20, 20);
    Until(catcher, () => catcher.Events.Any(e => e.StartsWith("drag enter")));
    host.EndDrag(drop: false);
    Check(Until(catcher, () => catcher.Events.Contains("drag leave")) && Wait(() => fileDone == false) && !host.IsDragging, "prevlačenje iz desktopa: prekid javlja leave i ništa ne spušta");
    catcher.Dispose();
}

// ---- prevlačenje fajla iz programa u desktop (naši Fajlovi primaju) ----
{
    var (sender, senderWindow) = Show("šalje fajl");
    var (other, otherWindow) = Show("drugi prozor");
    const string List = "# iz programa\r\nfile:///home/marko/Slike/more%201.png\r\nfile:///tmp/b.txt\r\n";

    // tekst (bez spiska fajlova): desktop ga ne prima
    senderWindow.PointerMove(10, 10);
    Until(sender, () => sender.Entered == sender.Surface);
    senderWindow.PointerButton(0x110, true);
    Until(sender, () => sender.Events.Any(e => e.StartsWith("button")));
    var textDrag = sender.StartDrag("samo tekst", "text/plain");
    Wait(() => host.IsDragging);
    Check(!host.DragHasFiles, "prevlačenje u desktop: prevlačenje bez fajlova se ne nudi Fajlovima");
    host.DragOverDesktop(true);
    IReadOnlyList<string>? nothing = null;
    host.DropOnDesktop((paths, _) => nothing = paths);
    Check(Wait(() => nothing is { Count: 0 }) && Until(sender, () => textDrag.Cancelled) && !textDrag.Dropped && Wait(() => !host.IsDragging),
        "prevlačenje u desktop: bez fajlova puštanje prekida i desktop ne dobija ništa");
    senderWindow.PointerButton(0x110, false);

    // fajlovi: nad našim prozorom izvor saznaje da ima odredište i da se kopira
    senderWindow.PointerMove(12, 12);
    Until(sender, () => sender.Entered == sender.Surface);
    senderWindow.PointerButton(0x110, true);
    Until(sender, () => sender.Events.Count(e => e.StartsWith("button")) >= 2);
    var fileDrag = sender.StartDrag(List, "text/uri-list", "text/plain");
    Check(Wait(() => host.IsDragging && host.DragHasFiles), "prevlačenje u desktop: program koji prevlači fajlove se prepoznaje");
    other.Events.Clear();
    otherWindow.PointerMove(7, 7);
    Until(other, () => other.Events.Any(e => e.StartsWith("drag enter")));
    host.DragOverDesktop(true);
    Check(Until(sender, () => fileDrag.Targets.LastOrDefault() == "text/uri-list" && fileDrag.Action == WlDataDeviceManager.DndActionEnum.Copy)
          && Until(other, () => other.Events.Contains("drag leave")),
        $"prevlačenje u desktop: nad Fajlovima izvor dobija odredište i radnju, a prozor programa leave ({string.Join(",", fileDrag.Targets)}, {fileDrag.Action})");

    // napuštanje Fajlova: odredišta više nema
    host.DragOverDesktop(false);
    Check(Until(sender, () => fileDrag.Action == WlDataDeviceManager.DndActionEnum.None) && host.IsDragging, "prevlačenje u desktop: napuštanje Fajlova skida odredište, prevlačenje traje");

    // spuštanje: desktop čita spisak adresa, izvor saznaje kraj
    host.DragOverDesktop(true);
    IReadOnlyList<string>? received = null;
    var receivedMove = true;
    host.DropOnDesktop((paths, move) => (received, receivedMove) = (paths, move));
    // izvor piše spisak tek kad obradi "send", pa se čeka uz obradu njegovih poruka
    Check(Until(sender, () => received is not null) && received!.SequenceEqual(["/home/marko/Slike/more 1.png", "/tmp/b.txt"]) && !receivedMove,
        $"prevlačenje u desktop: desktop dobija putanje fajlova ({(received is null ? "nije stiglo" : string.Join(" | ", received))})");
    Check(Until(sender, () => fileDrag.Dropped && fileDrag.Finished) && !fileDrag.Cancelled && fileDrag.Sent.Contains("text/uri-list") && Wait(() => !host.IsDragging),
        "prevlačenje u desktop: izvor saznaje da je spušteno i da je desktop završio");
    senderWindow.PointerButton(0x110, false);

    // posle toga miš opet radi obično
    sender.Events.Clear();
    senderWindow.PointerMove(14, 15);
    Check(Until(sender, () => sender.Events.Contains("enter 14 15")), $"prevlačenje u desktop: posle njega se pokazivač vraća programima ({string.Join("; ", sender.Events)})");

    // veza iz Firefoxa: adresa pa naslov kao _NETSCAPE_URL, bez text/uri-list (tako nudi vezu ka fajlu iz spiska foldera)
    sender.Events.Clear();
    senderWindow.PointerButton(0x110, true);
    Until(sender, () => sender.Events.Any(e => e.StartsWith("button")));
    var linkDrag = sender.StartDrag("file:///home/marko/Preuzimanja/a%20b.txt\nNaslov veze", "text/x-moz-url", "_NETSCAPE_URL", "text/plain");
    Check(Wait(() => host.IsDragging && host.DragHasFiles), "prevlačenje u desktop: veza iz pregledača (_NETSCAPE_URL) se prepoznaje kao fajl");
    host.DragOverDesktop(true);
    Check(Until(sender, () => linkDrag.Targets.LastOrDefault() == "_NETSCAPE_URL"), $"prevlačenje u desktop: izvoru se javlja vrsta koju nudi ({string.Join(",", linkDrag.Targets)})");
    IReadOnlyList<string>? linked = null;
    host.DropOnDesktop((paths, _) => linked = paths);
    Check(Until(sender, () => linked is not null) && linked!.SequenceEqual(["/home/marko/Preuzimanja/a b.txt"]) && linkDrag.Sent.Contains("_NETSCAPE_URL"),
        $"prevlačenje u desktop: iz veze se čita putanja fajla, naslov se preskače ({(linked is null ? "nije stiglo" : string.Join(" | ", linked))})");
    Until(sender, () => linkDrag.Finished);
    senderWindow.PointerButton(0x110, false);
    sender.Dispose();
    other.Dispose();
}

// ---- greška u viewporteru ----
using (var wrong = new TestClient(socket))
{
    wrong.Viewport(wrong.Surface).SetDestination(0, 5);
    Check(Wait(() => wrong.Display.Roundtrip() < 0), "greška: neispravna veličina u viewporteru");
}

// ---- raspored za programe odgovara rasporedu desktopa ----
using (var keymap = new Keymap())
{
    var wrong = new List<string>();
    var compared = 0;
    foreach (var (layout, index) in KeyboardLayout.All.Select((l, i) => (l, (uint)i)))
    foreach (var code in Enumerable.Range(1, 90).Select(c => (uint)c))
    {
        if (!layout.TryGet((int)code, out var letters)) continue;
        foreach (var (shift, altgr, expected) in new[]
                 {
                     (false, false, letters.Normal), (true, false, letters.Shifted), (false, true, letters.AltGr),
                     (true, true, letters.ShiftAltGr ?? letters.AltGr),
                 })
        {
            if (expected is null) continue;
            keymap.ReleaseAll();
            keymap.SetLayout(index);
            if (shift) keymap.Update(42, true);
            if (altgr) keymap.Update(100, true);
            var got = keymap.Letter(code);
            compared++;
            if (got != expected) wrong.Add($"{layout.Name} {code}{(shift ? " Shift" : "")}{(altgr ? " AltGr" : "")}: '{got}' umesto '{expected}'");
        }
    }

    Check(wrong.Count == 0, $"raspored: programi dobijaju ista slova kao desktop ({compared} poređenja) {string.Join("; ", wrong.Take(8))}");
    keymap.ReleaseAll();
    keymap.SetLayout(0);
    Check(keymap.Letter(30) == "a" && keymap.Letter(21) == "y", "raspored: US");
    keymap.Update(58, true);
    keymap.Update(58, false);
    keymap.ReleaseAll();
    Check(keymap.Letter(30) == "A", "raspored: Caps Lock ostaje posle gubitka fokusa");
}

// ---- rasporedi iz xkeyboard-config-a (pravi xkbcommon) ----
{
    var de = KeyboardLayout.FromXkb("de(nodeadkeys)");
    var fr = KeyboardLayout.FromXkb("fr");
    var ru = KeyboardLayout.FromXkb("ru");
    var rs = KeyboardLayout.FromXkb("rs(latin)");
    Check(de is not null && fr is not null && ru is not null && rs is not null && KeyboardLayout.FromXkb("nema-takvog") is null,
        "xkb: rasporedi se učitavaju, nepoznat ne");
    string Of(KeyboardLayout layout, int code, bool shift = false, bool altGr = false) =>
        layout.TryGet(code, out var x) ? (altGr ? shift ? x.ShiftAltGr ?? x.AltGr : x.AltGr : shift ? x.Shifted : x.Normal) ?? "" : "";
    Check(Of(de!, 21) == "z" && Of(de!, 44) == "y" && Of(de!, 16, altGr: true) == "@" && Of(de!, 16, shift: true) == "Q" && Of(de!, 3, shift: true) == "\"",
        "xkb: nemački (z i y zamenjuju mesta, AltGr+q je @)");
    Check(Of(fr!, 16) == "a" && Of(fr!, 30) == "q" && Of(fr!, 2) == "&" && Of(fr!, 2, shift: true) == "1", "xkb: francuski (AZERTY)");
    Check(Of(ru!, 16) == "й" && Of(ru!, 30) == "ф" && Of(ru!, 16, shift: true) == "Й", "xkb: ruski");
    Check(Of(rs!, 26) == "š" && Of(rs!, 21) == "z" && Of(rs!, 44) == "y", "xkb: srpska latinica");
    Check(Of(KeyboardLayout.FromXkb("de")!, 13) == "´" && Of(KeyboardLayout.FromXkb("de")!, 13, shift: true) == "`", "xkb: mrtvi taster daje sam znak");

    // programi dobijaju ista slova kao desktop i za ove rasporede (grupe su po redu uključenih)
    // (najviše 4 grupe: toliko xkbcommon dozvoljava)
    var wrong = new List<string>();
    var compared = 0;
    foreach (var mixed in new IReadOnlyList<KeyboardLayout>[] { [KeyboardLayout.Serbian, de!, KeyboardLayout.Us, fr!], [ru!, KeyboardLayout.SerbianUs, rs!, KeyboardLayout.Us] })
    {
        using var keymap = new Keymap(mixed);
        foreach (var (layout, index) in mixed.Select((l, i) => (l, (uint)i)))
        foreach (var code in Enumerable.Range(1, 90).Select(c => (uint)c))
        {
            if (!layout.TryGet((int)code, out var letters)) continue;
            foreach (var (shift, altgr, expected) in new[]
                     {
                         (false, false, letters.Normal), (true, false, letters.Shifted), (false, true, letters.AltGr),
                         (true, true, layout.XkbId is not null ? letters.ShiftAltGr : letters.ShiftAltGr ?? letters.AltGr),
                     })
            {
                if (expected is null) continue;
                keymap.ReleaseAll();
                keymap.SetLayout(index);
                if (shift) keymap.Update(42, true);
                if (altgr) keymap.Update(100, true);
                var got = keymap.Letter(code);
                // mrtvi taster: programi ga spajaju sa sledećim slovom, a desktop upisuje sam znak
                if (layout.XkbId is not null && got == "" && "`´^~¯˘˙¨˚˝ˇ¸˛".Contains(expected)) continue;
                // taster pored levog Shift-a (86): kad ga prvi raspored određuje, drugi bez svoje definicije dobijaju njegova slova
                // (ponašanje xkb-a pri spajanju rasporeda), pa se tu desktop i programi razilaze
                if (layout.XkbId is not null && code == 86) continue;

                compared++;
                if (got != expected) wrong.Add($"{layout.Name} {code}{(shift ? " Shift" : "")}{(altgr ? " AltGr" : "")}: '{got}' umesto '{expected}'");
            }
        }
    }

    Check(wrong.Count == 0 && compared > 500, $"xkb: grupe po redu uključenih daju ista slova kao desktop ({compared} poređenja) {string.Join("; ", wrong.Take(8))}");

    // spisak uključenih rasporeda se menja u hodu: programi dobijaju novi raspored
    var live = new KeyboardLayoutService();
    using var liveHost = WaylandHost.TryStart(live, directory, "wayland-rasporedi")!;
    using var liveProgram = new TestClient(Path.Combine(directory, "wayland-rasporedi"));
    liveProgram.UseInput();
    Check(Until(liveProgram, () => liveProgram.Keymap.Contains("xkb_keymap") && !liveProgram.Keymap.Contains("\"DE\"")), "xkb: program dobija raspored pri pokretanju");
    live.SetLayouts([.. KeyboardLayout.All, de!]);
    Check(Until(liveProgram, () => liveProgram.Keymap.Contains("\"DE\"") && liveProgram.Keymap.Contains("SR-US")), "xkb: uključen raspored stiže do pokrenutih programa");
    live.SetLayouts([de!, KeyboardLayout.Us]);
    Check(Until(liveProgram, () => !liveProgram.Keymap.Contains("SR-US") && liveProgram.Keymap.Contains("\"DE\"")), "xkb: uklonjeni rasporedi nestaju iz njihove tastature");
}

// ---- ponavljanje tastera, Num Lock i Caps Lock sa uređaja ----
{
    var locks = new KeyboardLocks();
    locks.Set(true, false);
    using var keys = WaylandHost.TryStart(layouts, directory, "wayland-locks", locks)!;
    using var program = new TestClient(Path.Combine(directory, "wayland-locks"));
    var windows = new List<IClientWindow>();
    keys.Opened += w =>
    {
        lock (windows) windows.Add(w);
    };
    program.UseInput();
    program.MakeWindow("tasteri");
    Check(Until(program, () => program.Events.Contains("repeat 25 600")), "tastatura: ponavljanje pre podešavanja");
    keys.SetKeyRepeat(40, 250);
    Check(Until(program, () => program.Events.Contains("repeat 40 250")), "tastatura: novo ponavljanje stiže programu koji radi");
    var (picture, _) = program.Buffer(64, 64, Red);
    program.Surface.Attach(picture, 0, 0);
    program.Surface.Commit();
    Until(program, () =>
    {
        lock (windows) return windows.Count > 0;
    });
    windows[0].Focus(true);
    // Mod2 (Num Lock) je bit 16, Caps Lock bit 2
    Check(Until(program, () => program.Events.Contains("mods 0 16 0")), $"tastatura: program dobija Num Lock ({string.Join("; ", program.Events.Where(e => e.StartsWith("mods")))})");
    locks.Set(true, true);
    Check(Until(program, () => program.Events.Contains("mods 0 18 0")), "tastatura: Caps Lock sa uređaja");
    windows[0].Key(69, true);
    windows[0].Key(69, false);
    locks.Set(false, true);
    Check(Until(program, () => program.Events.Contains("mods 0 2 0")) && program.Events.Contains("key 69 Pressed"),
        $"tastatura: taster Num Lock stiže programu, a stanje je ono sa uređaja ({string.Join("; ", program.Events.Where(e => e.StartsWith("mods")).TakeLast(3))})");
}

GpuBuffer? gpuLast = null;
// ---- grafička kartica: program šalje sliku kao dmabuf, desktop je ne kopira ----
Check(!client.Globals.ContainsKey("zwp_linux_dmabuf_v1"), "dmabuf: bez kartice se protokol ne nudi");
Check(DmabufFormats.DeviceNumber("226:128\n") == 0xE280 && DmabufFormats.DeviceNumber("226") is null && DmabufFormats.Table().Length == DmabufFormats.Pairs.Count * 16,
    "dmabuf: broj uređaja i tabela formata");
host.SetGpu(0xE280);
using (var gpu = new TestClient(socket))
{
    var gpuWindows = new List<IClientWindow>();
    host.Opened += w =>
    {
        lock (gpuWindows) gpuWindows.Add(w);
    };
    Check(gpu.Globals.TryGetValue("zwp_linux_dmabuf_v1", out var gpuOffered) && gpuOffered.Version == 4, "dmabuf: program koji se poveže posle dobija protokol (verzija 4)");
    gpu.UseDmabuf();
    Check(Until(gpu, () => gpu.DmabufDone) && gpu.DmabufDevice == 0xE280 && gpu.DmabufTable is { } gpuTable && gpuTable.SequenceEqual(DmabufFormats.Table())
          && gpu.DmabufFormats?.Length == DmabufFormats.Pairs.Count * 2,
        $"dmabuf: opis formata i uređaj stižu programu ({gpu.DmabufDevice:x}, {gpu.DmabufTable?.Length})");
    gpu.MakeWindow("GPU");
    var (gpuFirst, firstFile) = gpu.DmabufBuffer(320, 200, DmabufFormats.Xrgb8888, GpuBuffer.NoModifier);
    gpu.Surface.Attach(gpuFirst!, 0, 0);
    gpu.Surface.Commit();
    Check(Until(gpu, () =>
    {
        lock (gpuWindows) return gpuWindows.Count == 1;
    }), "dmabuf: prozor sa slikom na kartici se otvara");
    GpuBuffer? gpuShown = null;
    gpuWindows[0].Read(layers => gpuShown = layers[0].Image.Gpu);
    Check(gpuShown is { Width: 320, Height: 200, Format: DmabufFormats.Xrgb8888, Stride: 1280, Opaque: true, IsClosed: false } && gpuWindows[0].Width == 320,
        "dmabuf: sloj prozora nosi bafer kartice, bez kopije piksela");
    gpuWindows[0].Shown();
    gpu.Display.Roundtrip();
    Check(gpu.Released == 0, "dmabuf: bafer koji se prikazuje ostaje kod desktopa");
    var (gpuSecond, _) = gpu.DmabufBuffer(320, 200, DmabufFormats.Argb8888, DmabufFormats.Linear);
    gpu.Surface.Attach(gpuSecond!, 0, 0);
    gpu.Surface.Commit();
    GpuBuffer? gpuNext = null;
    Check(Until(gpu, () =>
    {
        gpuWindows[0].Read(layers => gpuNext = layers[0].Image.Gpu);
        return gpuNext is not null && gpuNext != gpuShown;
    }) && gpuNext is { Opaque: false, Modifier: DmabufFormats.Linear } && gpu.Released == 0, "dmabuf: sledeća slika zamenjuje prvu, koja još nije vraćena");
    gpuWindows[0].Shown();
    Check(Until(gpu, () => gpu.Released == 1), "dmabuf: kad je nova slika prikazana, program dobija stari bafer nazad");
    gpuFirst!.Destroy();
    Check(Until(gpu, () => gpuShown!.IsClosed) && !gpuNext!.IsClosed, "dmabuf: uništen bafer zatvara svoj fajl");
    gpu.DmabufBuffer(64, 64, 0x3231564E /* NV12 */, DmabufFormats.Linear, immediate: false);
    Check(Until(gpu, () => gpu.DmabufFailed == 1), "dmabuf: nepodržan format se odbija bez odjave programa");
    // posle slike sa kartice program sme da se vrati na deljenu memoriju
    var (gpuPlain, _) = gpu.Buffer(64, 64, 0xFF0000FF);
    gpu.Surface.Attach(gpuPlain, 0, 0);
    gpu.Surface.Commit();
    var gpuPixels = 0;
    Check(Until(gpu, () =>
    {
        gpuWindows[0].Read(layers => gpuPixels = layers[0].Image.Gpu is null ? layers[0].Image.Pixels.Length : 0);
        return gpuPixels == 64 * 64 * 4;
    }), "dmabuf: povratak na deljenu memoriju");
    Check(Wait(() => gpuNext!.IsClosed == false), "dmabuf: bafer koji program nije uništio ostaje otvoren dok program radi");
    firstFile.Dispose();
    host.SetGpu(null);
    Check(Wait(() => { using var late = new TestClient(socket); return !late.Globals.ContainsKey("zwp_linux_dmabuf_v1"); }), "dmabuf: isključeno u Podešavanjima, novi program ga ne dobija");
    gpu.Display.Roundtrip();
    gpuLast = gpuNext;
}

Check(Wait(() => gpuLast!.IsClosed), "dmabuf: kad program ode, njegovi baferi se zatvaraju");

host.Dispose();
Check(!File.Exists(socket), "server: gašenje uklanja utičnicu");
Directory.Delete(directory, true);
Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures == 0 ? 0 : 1;
