using System.Diagnostics;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using CloudAndBear.Wayland;
using NWayland.Protocols.Wayland;

// Wayland server desktopa protiv pravog klijenta. Pokretanje (Linux, bez root prava):
//   dotnet publish tests/CloudAndBear.Probe.Wayland -r linux-x64 --self-contained -c Release -o publish-wayland
//   ./publish-wayland/CloudAndBear.Probe.Wayland
// stanja koja prozor uvek ima (priljubljen sa sve četiri strane)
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
var opened = new List<IClientWindow>();
host!.Opened += window =>
{
    lock (opened) opened.Add(window);
};
host.SetScreenSize(1280, 800);

static int OpenFiles() => Directory.GetFiles("/proc/self/fd").Length;
Thread.Sleep(200);

// ---- veza i prozor ----
using var client = new TestClient(socket);
Check(client.Globals.Keys.Order().SequenceEqual(new[]
    {
        "wl_compositor", "wl_data_device_manager", "wl_output", "wl_seat", "wl_shm", "wl_subcompositor", "xdg_wm_base", "zxdg_decoration_manager_v1",
    }) && client.Globals["wl_data_device_manager"].Version == 3 && client.Globals["wl_compositor"].Version == 5,
    $"objave: {string.Join(", ", client.Globals.Select(g => $"{g.Key} {g.Value.Version}"))}");
Check(Until(client, () => client.Mode == (1280, 800)), $"ekran: veličina ({client.Mode})");
Check(client.Capabilities == (WlSeat.CapabilityEnum.Pointer | WlSeat.CapabilityEnum.Keyboard), "sedište: tastatura i miš");
Check(client.Events.Contains("format Argb8888") && client.Events.Contains("format Xrgb8888"), "memorija: oba formata");
client.UseInput();
Check(Until(client, () => client.Keymap.Contains("xkb_keymap") && client.Keymap.Contains("SR-US")), $"tastatura: raspored ({client.Keymap.Length} znakova)");

client.MakeWindow("Proba č ć š");
Check(client.Configured is (0, 0, Tiled) && client.SurfaceConfigure > 0 && client.Decoration == "ServerSide", $"prozor: prvo podešavanje i naš okvir ({client.Configured}, {client.Decoration})");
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
Check(Until(client, () => Layers(window).Count == 2) && Layers(window)[1] == (20, 10, 5, 6, Blue), $"potpovršina: iznad prozora ({string.Join("; ", Layers(window))})");
client.Events.Clear();
client.Entered = null;
window.PointerMove(8, 9);
Check(Until(client, () => client.Entered == child) && client.Events.Contains("enter 3 3"), $"potpovršina: miš je pogađa ({string.Join("; ", client.Events)})");
sub.PlaceBelow(client.Surface);
client.Surface.Commit();
Check(Until(client, () => Layers(window) is [{ W: 20 }, { W: 300 }]), "potpovršina: ispod prozora");
sub.Destroy();
Check(Until(client, () => Layers(window).Count == 1), "potpovršina: uklonjena");
window.PointerLeave();
client.XdgSurface!.SetWindowGeometry(10, 20, 280, 160);
client.Surface.Commit();
Check(Until(client, () => window.Width == 280 && window.Height == 160) && Layers(window)[0] is { X: -10, Y: -20 }, "prozor: deo površine bez senki");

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

host.Dispose();
Check(!File.Exists(socket), "server: gašenje uklanja utičnicu");
Directory.Delete(directory, true);
Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures == 0 ? 0 : 1;
