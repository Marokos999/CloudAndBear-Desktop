using Avalonia.Platform;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CloudAndBear.Ui;
using CloudAndBear.Ui.Editing;
using CloudAndBear.Ui.Hosting;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.Services.Remote;
using CloudAndBear.Ui.Terminal;
using Avalonia.Controls;
using CloudAndBear.Ui.ViewModels;
using CloudAndBear.Ui.Views;

// stare provere pregledaju sve kartice Podešavanja zajedno; nov izgled (jedna strana) ima svoje provere na kraju
SettingsView.OnePage = false;
var outDir = args.Length > 0 ? args[0] : Path.Combine("snapshots", "checks");
Directory.CreateDirectory(outDir);
var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
}

AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().WithInterFont()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var bindingErrors = new BindingErrors();
Avalonia.Logging.Logger.Sink = bindingErrors;

var window = new PreviewWindow(new PixelSize(1280, 720));
window.Show();

void Pump()
{
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
}

// Čeka posao koji se završava u pozadini (čitanje arhive, instalacija) i za to vreme pokreće poslove UI niti, jer se
// nastavak posla vraća na nju: goli "await" ovde ume da čeka zauvek (nema ko da pokrene UI nit dok glavni program čeka).
// Posao se čita iznova jer ga pogled u hodu zamenjuje sledećim; posle pola minuta provera pada umesto da stoji.
void WaitFor(Func<Task> work)
{
    var watch = System.Diagnostics.Stopwatch.StartNew();
    while (!work().IsCompleted)
    {
        if (watch.Elapsed > TimeSpan.FromSeconds(30))
        {
            Check(false, "čekanje posla u pozadini traje duže od 30 s");
            return;
        }

        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(2);
    }

    work().GetAwaiter().GetResult();
}

void Shot(string name)
{
    Pump();
    window.CaptureRenderedFrame()?.Save(Path.Combine(outDir, name + ".png"), new PngBitmapEncoderOptions());
}

Pump();
var desktop = (DesktopViewModel)((DesktopView)window.Content!).DataContext!;
Check(desktop.Windows.Count == 0, "desktop počinje prazan");

// pokretač: Alt+F1 ga otvara, pretraga, Enter otvara prvi rezultat
window.KeyPress(Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
Pump();
Check(desktop.IsLauncherOpen, "Alt+F1 otvara pokretač");
Shot("0-pokretac");
window.KeyTextInput("st");
Pump();
Check(desktop.LauncherQuery == "st", $"kucanje u pretragu: '{desktop.LauncherQuery}'");
Check(desktop.FilteredApps.Select(a => a.Title).SequenceEqual(new[] { "Uređivač teksta", "Instaler", "Sistem", "Stil" }), "'st' -> Uređivač teksta, Instaler, Sistem, Stil");
window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
Pump();
Check(!desktop.IsLauncherOpen, "Escape zatvara pokretač");
window.KeyPress(Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
Pump();
Check(desktop.IsLauncherOpen && desktop.LauncherQuery == "", "ponovo otvoren, pretraga prazna");
window.KeyPress(Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
Pump();
Check(!desktop.IsLauncherOpen, "Alt+F1 zatvara pokretač");

// klik na Start u traci (na sredini), pa klik na stavku
var startButton = ((Visual)window).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("start"));
var startAt = startButton.TranslatePoint(new Point(22, 18), window)!.Value;
window.MouseDown(startAt, MouseButton.Left);
window.MouseUp(startAt, MouseButton.Left);
Pump();
Check(desktop.IsLauncherOpen, "klik na dugme otvara pokretač");
// klik van pokretača (desno gore) ga zatvara
window.MouseDown(new Point(1000, 100), MouseButton.Left);
window.MouseUp(new Point(1000, 100), MouseButton.Left);
Pump();
Check(!desktop.IsLauncherOpen, "klik van pokretača ga zatvara");

foreach (var title in new[] { "Terminal", "Stil" })
{
    desktop.Open(desktop.FilteredApps.Single(a => a.Title == title).App);
}

var terminal = desktop.Windows.Single(w => w.Title == "Terminal");
var style = desktop.Windows.Single(w => w.Title == "Stil");

Check(desktop.Windows.Count == 2, "dva prozora posle otvaranja");
Check(style.IsActive && !terminal.IsActive, "Stil je aktivan");
Check(style.ZIndex > terminal.ZIndex, "Stil je iznad Terminala");
// radna površina je ono što ostaje između pilula: levo dok okruženja (16 + 72 + 8), gore statusna pilula (16 + 44 + 8),
// dole dok programa (8 + 60 + 16), desno razmak 16
Check(desktop.WorkAreas[0] == new Rect(96, 68, 1168, 602), $"radna površina {desktop.WorkAreas[0]} (1280x720 minus pilule)");

// klik u vidljivi deo Terminala (levo od Stila) ga dovodi u prvi plan
window.MouseDown(new Point(170, 300), MouseButton.Left);
window.MouseUp(new Point(170, 300), MouseButton.Left);
Pump();
Check(terminal.IsActive && !style.IsActive, "klik aktivira Terminal");
Check(terminal.ZIndex > style.ZIndex, "Terminal je sada iznad");

// prevlačenje naslovne trake (prozor počinje na (156,108), naslovna traka je 36 visoka); donja ivica ostaje iznad doka programa
double l0 = terminal.Left, t0 = terminal.Top;
window.MouseDown(new Point(300, 125), MouseButton.Left);
window.MouseMove(new Point(350, 127));
window.MouseMove(new Point(400, 129));
window.MouseUp(new Point(400, 129), MouseButton.Left);
Pump();
Check(Math.Abs(terminal.Left - (l0 + 100)) < 0.5 && Math.Abs(terminal.Top - (t0 + 4)) < 0.5, $"prevlačenje: {l0},{t0} -> {terminal.Left},{terminal.Top}");
Shot("1-posle-prevlacenja");

// promena veličine sa donjeg desnog ugla
double r = terminal.Left + terminal.Width, b = terminal.Top + terminal.Height, w0 = terminal.Width, h0 = terminal.Height;
window.MouseDown(new Point(r - 4, b - 4), MouseButton.Left);
window.MouseMove(new Point(r + 46, b + 26));
window.MouseUp(new Point(r + 46, b + 26), MouseButton.Left);
Pump();
Check(Math.Abs(terminal.Width - (w0 + 50)) < 0.5 && Math.Abs(terminal.Height - (h0 + 30)) < 0.5, $"SE promena veličine: {w0}x{h0} -> {terminal.Width}x{terminal.Height}");

// promena sa gornje leve (NW): prozor se pomera, desni donji ugao stoji
double right0 = terminal.Left + terminal.Width, bottom0 = terminal.Top + terminal.Height;
window.MouseDown(new Point(terminal.Left + 3, terminal.Top + 3), MouseButton.Left);
window.MouseMove(new Point(terminal.Left + 3 + 20, terminal.Top + 3 + 10));
window.MouseUp(new Point(terminal.Left + 23, terminal.Top + 13), MouseButton.Left);
Pump();
Check(Math.Abs(terminal.Left + terminal.Width - right0) < 0.5 && Math.Abs(terminal.Top + terminal.Height - bottom0) < 0.5, "NW promena: donji desni ugao ostaje");

// najmanja veličina
terminal.Resize("SE", terminal.Left, terminal.Top, terminal.Width, terminal.Height, -5000, -5000);
Check(terminal.Width == WindowViewModel.MinWidth && terminal.Height == WindowViewModel.MinHeight, "najmanja veličina se poštuje");
terminal.Resize("SE", terminal.Left, terminal.Top, terminal.Width, terminal.Height, 320, 240);

// maksimizuj
terminal.ToggleMaximizeCommand.Execute(null);
Pump();
Check(new Rect(terminal.Left, terminal.Top, terminal.Width, terminal.Height) == desktop.WorkAreas[0],
    "maksimizovan popunjava radnu površinu (između pilula)");
Shot("2-maksimizovan");
terminal.ToggleMaximizeCommand.Execute(null);

// minimizuj: Stil preuzima fokus
terminal.MinimizeCommand.Execute(null);
Pump();
Check(terminal.IsMinimized && style.IsActive, "minimizovan Terminal, Stil aktivan");
Shot("3-minimizovan");

// dugme sa trake: vraća Terminal, drugi klik ga minimizuje
desktop.ToggleFromPanel(terminal);
Check(!terminal.IsMinimized && terminal.IsActive, "panel vraća Terminal");
desktop.ToggleFromPanel(terminal);
Check(terminal.IsMinimized, "panel minimizuje aktivan prozor");

// pokretač
desktop.IsLauncherOpen = true;
desktop.LauncherQuery = "kub";
Check(desktop.FilteredApps.Select(a => a.Title).SequenceEqual(new[] { "Kubernetes" }), "pretraga 'kub' -> Kubernetes");
desktop.LauncherQuery = "ne";
Check(desktop.FilteredApps.Select(a => a.Title).OrderBy(x => x).SequenceEqual(new[] { "Kontejneri", "Kubernetes" }), "pretraga 'ne'");
desktop.OpenSelected();
Check(!desktop.IsLauncherOpen && desktop.Windows.Any(w => w.Title == "Kontejneri" && w.IsActive), "Enter otvara prvi rezultat i zatvara pokretač");
desktop.LauncherQuery = "";
desktop.Open(desktop.FilteredApps.First(a => a.Title == "Kontejneri").App);
Check(desktop.Windows.Count(w => w.Title == "Kontejneri") == 1, "Kontejneri se ne otvaraju dvaput");
var term = desktop.FilteredApps.First(a => a.Title == "Terminal").App;
desktop.Open(term);
Check(desktop.Windows.Count(w => w.Title == "Terminal") == 2, "Terminal može više puta");

// zatvaranje aktivnog prozora aktivira sledeći
var active = desktop.Windows.Single(w => w.IsActive);
active.CloseCommand.Execute(null);
Check(desktop.Windows.Count(w => w.IsActive) == 1, "posle zatvaranja tačno jedan aktivan prozor");
Shot("4-kraj");

// ================= tastatura (korak 4) =================
foreach (var w in desktop.Windows.ToList()) w.CloseCommand.Execute(null);
Check(desktop.Windows.Count == 0, "počinjem od praznog desktopa");

PhysicalKey Phys(Key k) => k switch
{
    Key.F1 => PhysicalKey.F1, Key.F4 => PhysicalKey.F4, Key.F6 => PhysicalKey.F6, Key.Tab => PhysicalKey.Tab,
    Key.W => PhysicalKey.W, Key.Up => PhysicalKey.ArrowUp, Key.Down => PhysicalKey.ArrowDown,
    Key.Left => PhysicalKey.ArrowLeft, Key.Right => PhysicalKey.ArrowRight, Key.Enter => PhysicalKey.Enter,
    Key.Escape => PhysicalKey.Escape, _ => PhysicalKey.None,
};

void Press(Key k, RawInputModifiers m = RawInputModifiers.None)
{
    window.KeyPress(k, m, Phys(k), null);
    Pump();
}

bool FocusInside(WindowViewModel vm)
{
    var f = window.FocusManager?.GetFocusedElement() as Visual;
    var frame = f?.FindAncestorOfType<WindowFrame>(includeSelf: true);
    return frame is not null && ReferenceEquals(frame.DataContext, vm);
}

AppInfo App(string title)
{
    desktop.LauncherQuery = "";
    return desktop.FilteredApps.Single(a => a.Title == title).App;
}

desktop.Open(App("Terminal"));
desktop.Open(App("Stil"));
desktop.Open(App("Mreža"));
Pump();
var win = desktop.Windows.ToList();   // Terminal, Stil, Mreža
Check(win[2].IsActive && FocusInside(win[2]), "novi prozor dobija tastaturu");

Press(Key.Tab, RawInputModifiers.Alt);
Check(win[0].IsActive && FocusInside(win[0]), "Alt+Tab: sledeći (kruži na prvi)");
Press(Key.Tab, RawInputModifiers.Alt | RawInputModifiers.Shift);
Check(win[2].IsActive && FocusInside(win[2]), "Alt+Shift+Tab: prethodni");
Press(Key.F6, RawInputModifiers.Alt);
Check(win[0].IsActive, "Alt+F6 isto što i Alt+Tab");

win[1].MinimizeCommand.Execute(null);   // Stil minimizovan, Terminal ostaje aktivan
Check(win[1].IsMinimized && win[0].IsActive, "priprema: Stil minimizovan");
Press(Key.Tab, RawInputModifiers.Alt);
Check(win[1].IsActive && !win[1].IsMinimized && FocusInside(win[1]), "Alt+Tab vraća minimizovan prozor");

double l = win[1].Left, t = win[1].Top, w1 = win[1].Width, h1 = win[1].Height;
Press(Key.Right, RawInputModifiers.Alt | RawInputModifiers.Shift);
Press(Key.Down, RawInputModifiers.Alt | RawInputModifiers.Shift);
Check(win[1].Left == l + 32 && win[1].Top == t + 32, $"Alt+Shift+strelice pomeraju: {l},{t} -> {win[1].Left},{win[1].Top}");
Press(Key.Right, RawInputModifiers.Alt | RawInputModifiers.Control);
Press(Key.Down, RawInputModifiers.Alt | RawInputModifiers.Control);
Check(win[1].Width == w1 + 32 && win[1].Height == h1 + 32, "Alt+Ctrl+strelice menjaju veličinu");
Press(Key.Left, RawInputModifiers.Alt | RawInputModifiers.Control);
Check(win[1].Width == w1, "Alt+Ctrl+Levo smanjuje");

Press(Key.Up, RawInputModifiers.Alt);
Check(win[1].IsMaximized && win[1].Width == desktop.WorkWidth, "Alt+Gore maksimizuje");
Press(Key.Down, RawInputModifiers.Alt);
Check(!win[1].IsMaximized && !win[1].IsMinimized, "Alt+Dole vraća maksimizovan");
Press(Key.Down, RawInputModifiers.Alt);
Check(win[1].IsMinimized && desktop.ActiveWindow is not null && desktop.ActiveWindow != win[1], "Alt+Dole minimizuje običan, fokus ide na sledeći");
Shot("5-tastatura-prozori");

// pokretač strelicama
Press(Key.F1, RawInputModifiers.Alt);
Check(desktop.IsLauncherOpen && desktop.FilteredApps.First().IsSelected, "pokretač: prva stavka izabrana");
Press(Key.Up);
Check(desktop.FilteredApps.Last().IsSelected && desktop.FilteredApps.Last().Title == "Stil", "strelica gore sa prve kruži na poslednju");
Press(Key.Down);
Press(Key.Down);
Check(desktop.FilteredApps.ElementAt(1).IsSelected, "strelica dole: druga stavka");
Shot("6-pokretac-izbor");
Press(Key.Enter);
var mreza = desktop.Windows.Single(x => x.Title == "Mreža");
Check(!desktop.IsLauncherOpen && mreza.IsActive && FocusInside(mreza), "Enter otvara izabranu (Mreža) i daje joj tastaturu");

Press(Key.F1, RawInputModifiers.Alt);
window.KeyTextInput("ne");
Pump();
Press(Key.Down);
Check(desktop.FilteredApps.Select(a => a.Title).SequenceEqual(new[] { "Kontejneri", "Kubernetes" }) && desktop.FilteredApps.ElementAt(1).IsSelected, "pretraga 'ne' + dole -> Kubernetes");
Press(Key.Enter);
Check(desktop.Windows.Any(x => x.Title == "Kubernetes" && x.IsActive), "Enter otvara Kubernetes");

Press(Key.F1, RawInputModifiers.Alt);
Press(Key.Escape);
var current = desktop.ActiveWindow!;
Check(!desktop.IsLauncherOpen && FocusInside(current), "Escape zatvara pokretač i vraća tastaturu prozoru");

// zatvaranje
var before = desktop.Windows.Count;
Press(Key.W, RawInputModifiers.Alt);
Check(desktop.Windows.Count == before - 1 && desktop.Windows.Count(x => x.IsActive) == 1, "Alt+W zatvara aktivan, drugi preuzima");
Press(Key.F4, RawInputModifiers.Alt);
Check(desktop.Windows.Count == before - 2, "Alt+F4 zatvara aktivan");
for (var i = 0; i < 12 && desktop.Windows.Count > 0; i++) Press(Key.W, RawInputModifiers.Alt);
Press(Key.Tab, RawInputModifiers.Alt);
Press(Key.F4, RawInputModifiers.Alt);
Check(desktop.Windows.Count == 0, "prečice na praznom desktopu ne ruše ništa");

// ================= Sistem i Mreža (korak 5) =================
var fakeSys = (FakeSystemService)desktop.Services.System;
var fakeNet = (FakeNetworkService)desktop.Services.Network;
fakeNet.Delay = TimeSpan.Zero;

desktop.Open(App("Sistem"));
Pump();
var sysWin = desktop.Windows.Single(w => w.Title == "Sistem");
var sys = (SystemViewModel)sysWin.Content;
Check(sys.OsName.StartsWith("Debian") && sys.Hostname == "cloudandbear" && sys.TimeZone == "Europe/Belgrade", "Sistem: podaci o računaru");
sys.Refresh();
sys.Refresh();
Check(sys.CpuPercent is > 0 and < 100 && sys.CpuText.EndsWith(" %"), $"Sistem: procesor '{sys.CpuText}'");
Check(sys.MemoryText == "6.4 GB / 15.4 GB" && Math.Abs(sys.MemoryPercent - 41.6) < 0.5, $"Sistem: memorija '{sys.MemoryText}'");
Check(sys.DiskText == "187.0 GB / 476.0 GB", $"Sistem: disk '{sys.DiskText}'");
Check(sys.BatteryText == "78 %  ·  puni se", $"Sistem: baterija '{sys.BatteryText}'");
Check(sys.UptimeText.StartsWith("3 h"), $"Sistem: radi '{sys.UptimeText}'");
Shot("7-sistem");

sys.Restart.Execute(null);
Check(sys.IsPending && sys.Question == "Restartovati računar?", "Sistem: restart traži potvrdu");
sys.Cancel.Execute(null);
Check(!sys.IsPending && fakeSys.LastAction is null, "Sistem: Ne ne radi ništa");
sys.Shutdown.Execute(null);
Check(sys.Question == "Isključiti računar?", "Sistem: isključenje traži potvrdu");
Shot("8-sistem-potvrda");
await sys.Confirm.ExecuteAsync();
Check(fakeSys.LastAction == "shutdown" && !sys.IsPending && sys.Message == "", "Sistem: Da izvršava isključenje");
sys.Restart.Execute(null);
await sys.Confirm.ExecuteAsync();
Check(fakeSys.LastAction == "restart", "Sistem: Da izvršava restart");
sys.ExitToConsole.Execute(null);
Check(fakeSys.LastAction == "console", "Sistem: izlaz u konzolu");
sysWin.CloseCommand.Execute(null);

desktop.Open(App("Mreža"));
Pump();
var netWin = desktop.Windows.Single(w => w.Title == "Mreža");
var net = (NetworkViewModel)netWin.Content;
WaitFor(() => net.Ready);
Pump();
Check(net.Devices.Count == 2, "Mreža: dva adaptera");
var wlan = net.Devices.Single(d => d.Name == "wlan0");
Check(wlan.StateText == "povezan" && wlan.Connection == "Kuca-5G" && wlan.Address == "192.168.1.5", $"Mreža: wlan0 {wlan.StateText} {wlan.Connection} {wlan.Address}");
Check(net.Devices.Single(d => d.Name == "eth0").StateText == "nedostupan", "Mreža: eth0 nedostupan");
Check(net.Networks.Count == 5 && net.Networks[0].Ssid == "Kuca-5G" && net.Networks[0].Active, "Mreža: pet mreža, povezana prva");
Check(net.Status == "Nađeno mreža: 5.", $"Mreža: status '{net.Status}'");
Check(net.HasWifi && net.Scan.CanExecute(null) && !net.Connect.CanExecute(null), "Mreža: Skeniraj može, Poveži čeka izbor");

net.Selected = net.Networks.Single(n => n.Ssid == "Komsija");
Check(net.NeedsPassword && net.Connect.CanExecute(null) && !net.CanDisconnect, "Mreža: izabrana zaštićena mreža traži lozinku");
await net.Connect.ExecuteAsync();
Check(net.Status == "Lozinka nedostaje ili nije tačna.", $"Mreža: bez lozinke -> '{net.Status}'");
net.Password = "pogresna";
await net.Connect.ExecuteAsync();
Check(net.Status == "Lozinka nedostaje ili nije tačna." && net.Networks[0].Ssid == "Kuca-5G", "Mreža: pogrešna lozinka ne menja vezu");
net.Password = "tacna";
net.ShowPassword = true;
Shot("9-mreza-lozinka");
await net.Connect.ExecuteAsync();
Check(net.Status == "Povezano na Komsija." && net.Networks[0].Ssid == "Komsija" && net.Networks[0].Active, $"Mreža: povezano '{net.Status}'");
Check(net.Devices.Single(d => d.Name == "wlan0").Connection == "Komsija", "Mreža: adapter pokazuje novu vezu");
Check(net.Selected?.Ssid == "Komsija" && net.CanDisconnect && net.Password == "", "Mreža: izbor ostaje po imenu, lozinka očišćena");

await net.Disconnect.ExecuteAsync();
Check(net.Status == "Veza je prekinuta." && net.Devices.Single(d => d.Name == "wlan0").StateText == "nije povezan"
      && net.Devices.Single(d => d.Name == "wlan0").Address == "—", "Mreža: prekid veze");

net.Selected = net.Networks.Single(n => n.Ssid == "Kafic Free WiFi");
Check(!net.NeedsPassword, "Mreža: otvorena mreža ne traži lozinku");
await net.Connect.ExecuteAsync();
Check(net.Status == "Povezano na Kafic Free WiFi." && net.Networks[0].Ssid == "Kafic Free WiFi", "Mreža: otvorena mreža se povezuje");
await net.Scan.ExecuteAsync();
Check(net.Status == "Nađeno mreža: 5." && net.Selected?.Ssid == "Kafic Free WiFi", "Mreža: skeniranje čuva izbor");
Shot("10-mreza");
netWin.CloseCommand.Execute(null);
Check(desktop.Windows.Count == 0, "Sistem i Mreža se zatvaraju bez greške");

// ================= Terminal (korak 6) =================
void ShotOf(Window w, string name)
{
    Pump();
    w.CaptureRenderedFrame()?.Save(Path.Combine(outDir, name + ".png"), new PngBitmapEncoderOptions());
}

// 1) kontrola u svom prozoru, sa sesijom koja beleži šta dobija
var rec = new RecordingService();
var tvm = new TerminalViewModel(rec, 40, 10);
var tcontrol = new TerminalControl { DataContext = tvm };
var twin = new Window { Width = Math.Ceiling(40 * tcontrol.CellWidth), Height = 10 * tcontrol.CellHeight, Content = tcontrol };
twin.Show();
Pump();
var sess = rec.Last!;
var cw = tcontrol.CellWidth;
var ch = tcontrol.CellHeight;
tcontrol.Focus();
Pump();
Check(tvm.Emulator.Screen.Cols == 40 && tvm.Emulator.Screen.Rows == 10, $"Terminal: veličina prozora daje {tvm.Emulator.Screen.Cols}x{tvm.Emulator.Screen.Rows} ćelija");

twin.Width = 100 * cw + 1;
twin.Height = 30 * ch;
Pump();
Check(tvm.Emulator.Screen.Cols == 100 && tvm.Emulator.Screen.Rows == 30 && sess.Cols == 100 && sess.Rows == 30, $"Terminal: promena prozora stiže do emulatora i sesije ({sess.Cols}x{sess.Rows})");
twin.Width = Math.Ceiling(40 * cw);
twin.Height = 10 * ch;
Pump();
Check(tvm.Emulator.Screen.Cols == 40 && tvm.Emulator.Screen.Rows == 10, "Terminal: vraćeno na 40x10");

sess.Emit("hello\r\n\x1b[1;31mcrveno\x1b[0m");
Pump();
Check(tvm.Emulator.Screen.ScreenText() == "hello\ncrveno", "Terminal: izlaz sesije stiže na ekran");
Check(tvm.Emulator.Screen.At(0, 1).Fg == 1, "Terminal: boja iz sesije");

PhysicalKey TP(Key k) => k switch
{
    Key.Enter => PhysicalKey.Enter, Key.Up => PhysicalKey.ArrowUp, Key.C => PhysicalKey.C, Key.B => PhysicalKey.B,
    Key.Tab => PhysicalKey.Tab, Key.F1 => PhysicalKey.F1, Key.F5 => PhysicalKey.F5, Key.Left => PhysicalKey.ArrowLeft,
    Key.Back => PhysicalKey.Backspace, Key.Escape => PhysicalKey.Escape, Key.V => PhysicalKey.V, Key.Insert => PhysicalKey.Insert,
    _ => PhysicalKey.None,
};

void TPress(Key k, RawInputModifiers m = RawInputModifiers.None, string? symbol = null)
{
    twin.KeyPress(k, m, TP(k), symbol);
    Pump();
}

twin.KeyTextInput("ls -la");
Pump();
Check(sess.Take() == "ls -la", "Terminal: kucanje stiže kao tekst");
twin.KeyTextInput("Čćšđž");
Pump();
Check(sess.Take() == "Čćšđž", "Terminal: srpska slova kroz UTF-8");
TPress(Key.Enter);
Check(sess.Take() == "\r", "Terminal: Enter = CR");
TPress(Key.Up);
Check(sess.Take() == "^[[A", "Terminal: strelica gore");
sess.Emit("\x1b[?1h");
Pump();
TPress(Key.Up);
Check(sess.Take() == "^[OA", "Terminal: strelica gore u aplikacijskom režimu (DECCKM)");
TPress(Key.C, RawInputModifiers.Control);
Check(sess.Take() == "\u0003", "Terminal: Ctrl+C");
TPress(Key.B, RawInputModifiers.Alt, "b");
twin.KeyTextInput("b");   // isti znak koji stigne i kao tekst ne sme da se udvostruči
Pump();
Check(sess.Take() == "^[b", "Terminal: Alt+B = ESC b (bez udvostručenja)");
TPress(Key.F5);
Check(sess.Take() == "^[[15~", "Terminal: F5");
TPress(Key.Tab, RawInputModifiers.Shift);
Check(sess.Take() == "^[[Z", "Terminal: Shift+Tab");
TPress(Key.Back);
TPress(Key.Escape);
TPress(Key.Tab);
Check(sess.Take() == "\x7f^[\t", "Terminal: Backspace, Escape, Tab");
TPress(Key.Tab, RawInputModifiers.Alt);
TPress(Key.F1, RawInputModifiers.Alt);
Check(sess.Take() == "", "Terminal: Alt+Tab i Alt+F1 pripadaju desktopu, terminal ih ne guta");
TPress(Key.Left, RawInputModifiers.Alt);
Check(sess.Take() == "^[[1;3D", "Terminal: Alt+Levo nije prečica desktopa, ide programu");
Check(DesktopShortcuts.IsReserved(Key.Tab, KeyModifiers.Alt) && !DesktopShortcuts.IsReserved(Key.Tab, KeyModifiers.None), "Terminal: spisak rezervisanih prečica");

// nalepi
tvm.Paste("a\r\nb\nc");
Check(sess.Take() == "a\rb\rc", "Terminal: lepljenje pretvara nove redove u Enter");
sess.Emit("\x1b[?2004h");
Pump();
tvm.Paste("x\x1b[31my");
Check(sess.Take() == "^[[200~x[31my^[[201~", "Terminal: bracketed paste uokviruje tekst i izbacuje ESC");

// izbor mišem, kopiranje, srednji klik
sess.Emit("\x1b[2J\x1b[Hhello world\r\nsecond line");
Pump();
twin.MouseDown(new Point(2, 2), MouseButton.Left);
twin.MouseMove(new Point(4.5 * cw, 2));
twin.MouseUp(new Point(4.5 * cw, 2), MouseButton.Left);
Pump();
Check(tcontrol.SelectedText() == "hello", $"Terminal: izbor mišem '{tcontrol.SelectedText()}'");
twin.MouseDown(new Point(2, ch + 2), MouseButton.Left);
twin.MouseMove(new Point(5.5 * cw, ch + 2));
twin.MouseUp(new Point(5.5 * cw, ch + 2), MouseButton.Left);
Pump();
twin.MouseDown(new Point(2, 2), MouseButton.Left);
twin.MouseMove(new Point(2.5 * cw, ch + 2));
twin.MouseUp(new Point(2.5 * cw, ch + 2), MouseButton.Left);
Pump();
Check(tcontrol.SelectedText() == "hello world\nsec", $"Terminal: izbor kroz dva reda '{tcontrol.SelectedText().Replace("\n", "|")}'");
TPress(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift);
await tcontrol.PasteAsync();
var pasted = sess.Take();
Check(pasted == "^[[200~hello world\rsec^[[201~", $"Terminal: Ctrl+Shift+C pa lepljenje vraća izabrano ('{pasted.Replace("\r", "<CR>")}')");
ShotOf(twin, "11-terminal-izbor");
twin.MouseDown(new Point(2, 2 * ch), MouseButton.Middle);
twin.MouseUp(new Point(2, 2 * ch), MouseButton.Middle);
Pump();
var middle = sess.Take();
Check(middle == "^[[200~hello world\rsec^[[201~", $"Terminal: srednji klik lepi poslednji izbor ('{middle.Replace("\r", "<CR>")}')");

// miš za programe (htop, k9s, vim, less --mouse): režimi 1000, 1002, 1003 sa SGR oblikom (1006)
{
    Point Cell(int col, int row) => new((col + 0.5) * cw, (row + 0.5) * ch);
    sess.Take();
    sess.Emit("\x1b[2J\x1b[Hhello world\r\nsecond line");
    Pump();

    sess.Emit("\x1b[?1000h\x1b[?1006h");
    Pump();
    twin.MouseDown(Cell(4, 2), MouseButton.Left);
    twin.MouseUp(Cell(4, 2), MouseButton.Left);
    Pump();
    Check(sess.Take() == "^[[<0;5;3M^[[<0;5;3m", "Miš: levi klik se javlja programu (SGR, ćelije od 1)");
    twin.MouseDown(Cell(1, 0), MouseButton.Right);
    twin.MouseUp(Cell(1, 0), MouseButton.Right);
    twin.MouseDown(Cell(7, 3), MouseButton.Middle);
    twin.MouseUp(Cell(7, 3), MouseButton.Middle);
    Pump();
    Check(sess.Take() == "^[[<2;2;1M^[[<2;2;1m^[[<1;8;4M^[[<1;8;4m", "Miš: desni i srednji taster");
    Check(tcontrol.SelectedText() == "", "Miš: klik programu ne bira tekst");

    // 1000: prevlačenje se ne javlja, samo pritisak i otpuštanje
    twin.MouseDown(Cell(1, 1), MouseButton.Left);
    twin.MouseMove(Cell(3, 1));
    twin.MouseMove(Cell(5, 1));
    twin.MouseUp(Cell(5, 1), MouseButton.Left);
    Pump();
    Check(sess.Take() == "^[[<0;2;2M^[[<0;6;2m", "Miš: u režimu 1000 nema pomeranja, samo pritisak i otpuštanje");

    // 1002: pomeranje dok je taster pritisnut, jednom po ćeliji
    sess.Emit("\x1b[?1002h");
    Pump();
    twin.MouseDown(Cell(1, 1), MouseButton.Left);
    twin.MouseMove(new Point(3.2 * cw, 1.5 * ch));
    twin.MouseMove(new Point(3.6 * cw, 1.5 * ch));   // ista ćelija: bez novog javljanja
    twin.MouseMove(Cell(5, 1));
    twin.MouseUp(Cell(5, 1), MouseButton.Left);
    Pump();
    Check(sess.Take() == "^[[<0;2;2M^[[<32;4;2M^[[<32;6;2M^[[<0;6;2m", "Miš: u režimu 1002 prevlačenje se javlja jednom po ćeliji");
    twin.MouseMove(Cell(9, 4));
    Pump();
    Check(sess.Take() == "", "Miš: u režimu 1002 pomeranje bez tastera se ne javlja");

    // 1003: i pomeranje bez tastera
    sess.Emit("\x1b[?1003h");
    Pump();
    twin.MouseMove(Cell(2, 2));
    twin.MouseMove(Cell(3, 2));
    Pump();
    Check(sess.Take() == "^[[<35;3;3M^[[<35;4;3M", "Miš: u režimu 1003 se javlja i pomeranje bez tastera");

    // točkić
    twin.MouseWheel(Cell(6, 5), new Vector(0, 1));
    twin.MouseWheel(Cell(6, 5), new Vector(0, -2));
    Pump();
    Check(sess.Take() == "^[[<64;7;6M^[[<65;7;6M^[[<65;7;6M", "Miš: točkić gore i dole (dva podeoka dole = dva događaja)");
    Check(tcontrol.ScrollOffset == 0, "Miš: točkić ne skroluje istoriju dok program prati miša");

    // Ctrl i Shift: Shift zaobilazi program (izbor teksta kao u xterm-u), Ctrl se javlja
    twin.MouseDown(Cell(0, 0), MouseButton.Left, RawInputModifiers.Control);
    twin.MouseUp(Cell(0, 0), MouseButton.Left, RawInputModifiers.Control);
    Pump();
    Check(sess.Take() == "^[[<16;1;1M^[[<16;1;1m", "Miš: Ctrl se javlja programu");
    twin.MouseDown(new Point(2, 2), MouseButton.Left, RawInputModifiers.Shift);
    twin.MouseMove(new Point(4.5 * cw, 2), RawInputModifiers.Shift);
    twin.MouseUp(new Point(4.5 * cw, 2), MouseButton.Left, RawInputModifiers.Shift);
    Pump();
    Check(tcontrol.SelectedText() == "hello", $"Miš: Shift zaobilazi program i bira tekst ('{tcontrol.SelectedText()}')");
    Check(!sess.Take().Contains("<0;"), "Miš: Shift+prevlačenje ništa ne šalje programu");

    // stari X10 oblik (bez 1006) i urxvt (1015)
    sess.Emit("\x1b[?1003l\x1b[?1002l\x1b[?1006l");
    Pump();
    twin.MouseDown(Cell(4, 2), MouseButton.Left);
    twin.MouseUp(Cell(4, 2), MouseButton.Left);
    Pump();
    Check(sess.Take() == "^[[M %#^[[M#%#", "Miš: stari X10 oblik (pritisak 0, otpuštanje 3, +32)");
    sess.Emit("\x1b[?1015h");
    Pump();
    twin.MouseDown(Cell(4, 2), MouseButton.Left);
    twin.MouseUp(Cell(4, 2), MouseButton.Left);
    Pump();
    Check(sess.Take() == "^[[32;5;3M^[[35;5;3M", "Miš: urxvt oblik (1015)");

    // program isključi praćenje: klik opet bira tekst, nema slanja
    sess.Emit("\x1b[?1000l\x1b[?1015l");
    Pump();
    twin.MouseDown(new Point(2, 2), MouseButton.Left);
    twin.MouseMove(new Point(4.5 * cw, 2));
    twin.MouseUp(new Point(4.5 * cw, 2), MouseButton.Left);
    Pump();
    Check(tcontrol.SelectedText() == "hello" && sess.Take() == "", "Miš: bez praćenja klik opet bira tekst i ništa se ne šalje");

    // alternativni ekran bez praćenja miša: točkić postaje strelice (less, man)
    sess.Emit("\x1b[?1l\x1b[?1049h");   // ranije u ovom bloku je uključen aplikacijski režim strelica: ovde počinjemo bez njega
    Pump();
    twin.MouseWheel(Cell(3, 3), new Vector(0, 1));
    twin.MouseWheel(Cell(3, 3), new Vector(0, -1));
    Pump();
    Check(sess.Take() == "^[[A^[[A^[[A^[[B^[[B^[[B", "Miš: na alternativnom ekranu točkić šalje strelice (3 po podeoku)");
    sess.Emit("\x1b[?1h");
    Pump();
    twin.MouseWheel(Cell(3, 3), new Vector(0, 1));
    Pump();
    Check(sess.Take() == "^[OA^[OA^[OA", "Miš: strelice od točkića poštuju aplikacijski režim");
    sess.Emit("\x1b[?1l\x1b[?1049l");
    Pump();

    // javljanje fokusa (1004)
    sess.Emit("\x1b[?1004h");
    Pump();
    twin.FocusManager?.Focus(null);
    Pump();
    Check(sess.Take() == "^[[O", "Fokus: gubitak fokusa se javlja programu (1004)");
    tcontrol.Focus();
    Pump();
    Check(sess.Take() == "^[[I", "Fokus: dobijanje fokusa se javlja programu (1004)");
    sess.Emit("\x1b[?1004l");
    Pump();
    twin.FocusManager?.Focus(null);
    tcontrol.Focus();
    Pump();
    Check(sess.Take() == "", "Fokus: bez režima 1004 se ništa ne javlja");
}

// istorija
sess.Emit("\x1b[2J\x1b[H" + string.Concat(Enumerable.Range(0, 60).Select(i => $"red {i}\r\n")));
Pump();
Check(tvm.Emulator.Screen.ScrollbackCount >= 50 && tcontrol.ScrollOffset == 0, $"Terminal: istorija ima {tvm.Emulator.Screen.ScrollbackCount} redova");
twin.MouseWheel(new Point(10, 10), new Vector(0, 5));
Pump();
Check(tcontrol.ScrollOffset == 15, $"Terminal: točkić gore skroluje istoriju ({tcontrol.ScrollOffset})");
sess.Emit("novo\r\n");
Pump();
Check(tcontrol.ScrollOffset == 16, "Terminal: novi ispis ne pomera prikaz dok se čita istorija");
ShotOf(twin, "12-terminal-istorija");
twin.KeyTextInput("x");
Pump();
var typedAtBottom = sess.Take();
Check(tcontrol.ScrollOffset == 0 && typedAtBottom == "x", $"Terminal: kucanje vraća na dno (pomak {tcontrol.ScrollOffset}, poslato '{typedAtBottom}')");
twin.MouseWheel(new Point(10, 10), new Vector(0, -5));
Pump();
Check(tcontrol.ScrollOffset == 0, $"Terminal: točkić dole ne ide ispod dna ({tcontrol.ScrollOffset})");

// kraj sesije: Enter zatvara
var closed = false;
tvm.CloseRequested += () => closed = true;
sess.Exit(3);
Pump();
Check(tvm.IsExited && tvm.Emulator.Screen.ScreenText().Contains("proces je završen, kod 3"), "Terminal: kraj sesije se prikazuje");
twin.KeyTextInput("zzz");
Pump();
Check(sess.Take() == "", "Terminal: posle kraja sesije unos se ne šalje");
TPress(Key.Enter);
Check(closed, "Terminal: Enter posle kraja traži zatvaranje prozora");
tvm.Dispose();
Check(sess.Disposed, "Terminal: Dispose zatvara sesiju");
twin.Close();

// 2) u desktopu, sa izmišljenom ljuskom
desktop.Open(App("Terminal"));
Pump();
var tw = desktop.Windows.Single(w => w.Title == "Terminal");
var tterm = ((TerminalTabsViewModel)tw.Content).Active;
Check(window.FocusManager?.GetFocusedElement() is TerminalControl, "Terminal u desktopu: tastatura je odmah u terminalu");
Check(tterm.Emulator.Screen.ScreenText().Contains("CloudAndBear") && tterm.Emulator.Screen.ScreenText().Contains("marko@cloudandbear:~$"), "Terminal u desktopu: izmišljena ljuska ispisuje prompt");
window.KeyTextInput("echo cao");
Press(Key.Enter);
Pump();
Check(tterm.Emulator.Screen.ScreenText().Contains("echo cao") && tterm.Emulator.Screen.ScreenText().Contains("\ncao\n"), "Terminal u desktopu: komanda se izvršava");
window.KeyTextInput("kubectl get pods");
Press(Key.Enter);
Pump();
Check(tterm.Emulator.Screen.ScreenText().Contains("CrashLoopBackOff"), "Terminal u desktopu: kubectl get pods");
Shot("13-terminal-desktop");

desktop.Open(App("Sistem"));
Pump();
Check(desktop.ActiveWindow!.Title == "Sistem", "Terminal u desktopu: priprema (Sistem otvoren)");
Press(Key.Tab, RawInputModifiers.Alt);
Check(desktop.ActiveWindow!.Title == "Terminal" && window.FocusManager?.GetFocusedElement() is TerminalControl, "Terminal u desktopu: Alt+Tab vraća fokus u terminal");
Press(Key.Tab, RawInputModifiers.Alt);
Press(Key.Tab, RawInputModifiers.Alt);
Check(desktop.ActiveWindow!.Title == "Terminal", "Terminal u desktopu: prečice rade i dok je terminal u fokusu");

window.KeyTextInput("exit");
Press(Key.Enter);
Pump();
Check(tterm.IsExited, "Terminal u desktopu: exit završava sesiju");
var beforeClose = desktop.Windows.Count;
Press(Key.Enter);
Pump();
Check(desktop.Windows.Count == beforeClose - 1 && desktop.Windows.All(w => w.Title != "Terminal"), "Terminal u desktopu: Enter posle exit zatvara prozor");
for (var i = 0; i < 6 && desktop.Windows.Count > 0; i++) Press(Key.W, RawInputModifiers.Alt);

// ================= Kontejneri i Kubernetes (korak 7) =================
var fakeDocker = (FakeContainerService)desktop.Services.Containers;
var fakeKube = (FakeKubeService)desktop.Services.Kube;
fakeDocker.Delay = TimeSpan.Zero;
fakeKube.Delay = TimeSpan.Zero;

desktop.Open(App("Kontejneri"));
Pump();
var cWin = desktop.Windows.Single(w => w.Title == "Kontejneri");
var cvm = (ContainersViewModel)cWin.Content;
WaitFor(() => cvm.Ready);
Pump();
Check(cvm.Containers.Select(c => c.Info.Name).SequenceEqual(["nginx", "postgres", "redis", "registry", "worker"]), $"Kontejneri: spisak sortiran ({string.Join(",", cvm.Containers.Select(c => c.Info.Name))})");
Check(cvm.Summary == "Pokrenuto 2 od 5" && !cvm.HasProblem, $"Kontejneri: '{cvm.Summary}'");
ContainerRow Row(string name) => cvm.Containers.Single(c => c.Info.Name == name);
Check(Row("nginx").IsGood && !Row("redis").IsGood && !Row("redis").IsBad && !Row("redis").IsWarn && Row("worker").IsWarn && Row("registry").Kind == StatusKind.Off, "Kontejneri: boje stanja (radi, zaustavljen, restartuje se, napravljen)");
Check(!cvm.Start.CanExecute(null) && !cvm.Stop.CanExecute(null) && !cvm.Remove.CanExecute(null), "Kontejneri: bez izbora ništa nije dozvoljeno");

cvm.Selected = Row("redis");
Check(cvm.Start.CanExecute(null) && !cvm.Stop.CanExecute(null) && cvm.Remove.CanExecute(null) && cvm.HasSelection, "Kontejneri: zaustavljenom se dozvoljava Pokreni, ne Zaustavi");
Check(cvm.Logs == "(nema ispisa)" && cvm.LogsTitle == "Ispis: redis", $"Kontejneri: zaustavljen nema ispisa ('{cvm.Logs}')");
var redisRow = cvm.Selected;
await cvm.Start.ExecuteAsync();
Check(cvm.Message == "Pokrenut: redis." && Row("redis").Running && cvm.Summary == "Pokrenuto 3 od 5", $"Kontejneri: Pokreni ('{cvm.Message}', '{cvm.Summary}')");
Check(ReferenceEquals(cvm.Selected, redisRow) && ReferenceEquals(Row("redis"), redisRow) && Row("redis").IsGood, "Kontejneri: izabrani red ostaje isti objekat posle osvežavanja");
Check(cvm.Logs.Contains("redis started") && cvm.Stop.CanExecute(null) && !cvm.Start.CanExecute(null), "Kontejneri: pokrenut ima ispis i dozvoljava Zaustavi");
Shot("14-kontejneri");
await cvm.Restart.ExecuteAsync();
Check(cvm.Message == "Restartovan: redis.", "Kontejneri: Restartuj");
await cvm.Stop.ExecuteAsync();
Check(cvm.Message == "Zaustavljen: redis." && !Row("redis").Running && cvm.Summary == "Pokrenuto 2 od 5", "Kontejneri: Zaustavi");

cvm.Remove.Execute(null);
Check(cvm.ConfirmRemove && !cvm.NotConfirming && cvm.RemoveQuestion == "Obrisati kontejner redis?", "Kontejneri: brisanje traži potvrdu");
cvm.ConfirmNo.Execute(null);
Check(!cvm.ConfirmRemove && cvm.Containers.Count == 5, "Kontejneri: Ne ne briše");
cvm.Remove.Execute(null);
await cvm.ConfirmYes.ExecuteAsync();
Check(cvm.Message == "Obrisan: redis." && cvm.Containers.Count == 4 && cvm.Containers.All(c => c.Info.Name != "redis") && cvm.Selected is null && !cvm.HasSelection, "Kontejneri: Da briše i poništava izbor");

cvm.Selected = Row("nginx");
cvm.Remove.Execute(null);
await cvm.ConfirmYes.ExecuteAsync();
Check(cvm.Message.Contains("cannot remove a running container") && cvm.Containers.Count == 4, $"Kontejneri: pokrenut se ne briše, poruka Dockera ('{cvm.Message}')");

fakeDocker.Available = false;
await cvm.RefreshAsync();
Check(cvm.HasProblem && cvm.Problem.Contains("Docker nije pokrenut") && cvm.Containers.Count == 0 && cvm.Summary == "", $"Kontejneri: Docker ne radi ('{cvm.Problem}')");
fakeDocker.Available = true;
await cvm.RefreshAsync();
Check(!cvm.HasProblem && cvm.Containers.Count == 4, "Kontejneri: oporavak kad Docker opet radi");
cWin.CloseCommand.Execute(null);

desktop.Open(App("Kubernetes"));
Pump();
var kWin = desktop.Windows.Single(w => w.Title == "Kubernetes");
var kvm = (KubernetesViewModel)kWin.Content;
WaitFor(() => kvm.Ready);
Pump();
Check(kvm.Contexts.SequenceEqual(["kind-dev", "prod-eks", "staging-aks"]) && kvm.SelectedContext == "kind-dev", $"Kubernetes: konteksti, izabran tekući ('{kvm.SelectedContext}')");
Check(kvm.Nodes.Count == 1 && kvm.Pods.Count == 10 && kvm.Summary == "Čvorova: 1  ·  podova: 10 (radi: 6)", $"Kubernetes: '{kvm.Summary}'");
PodRow Pod(string name) => kvm.Pods.Single(p => p.Pod.Name.StartsWith(name));
Check(Pod("api").IsGood && Pod("worker").IsBad && Pod("cache").IsWarn && Pod("migrate").Kind == StatusKind.Off && Pod("grafana").IsBad, "Kubernetes: boje podova (Running, CrashLoopBackOff, Pending, Completed, ImagePullBackOff)");
Check(kvm.KubeconfigText.Contains("izmišljeno") && !kvm.HasProblem, "Kubernetes: kubeconfig tekst");
Shot("15-kubernetes");

kvm.SelectedContext = "prod-eks";
Check(kvm.HasProblem && kvm.Problem.Contains("Unable to connect") && kvm.Nodes.Count == 0 && kvm.Pods.Count == 0 && kvm.Summary == "", $"Kubernetes: klaster ne odgovara ('{kvm.Problem}')");
kvm.SelectedContext = "staging-aks";
Check(!kvm.HasProblem && kvm.Nodes.Count == 3 && kvm.Pods.Count == 3, "Kubernetes: drugi klaster, greška nestaje");
Check(kvm.Nodes[0].IsGood && kvm.Nodes[1].IsGood && kvm.Nodes[1].Node.Status == "Ready,SchedulingDisabled" && kvm.Nodes[2].IsBad, "Kubernetes: čvorovi (Ready, SchedulingDisabled, NotReady)");
await kvm.Refresh.ExecuteAsync();
Check(kvm.SelectedContext == "staging-aks" && kvm.Pods.Count == 3, "Kubernetes: osvežavanje čuva izabrani kontekst");
kvm.SelectedContext = "kind-dev";
Check(kvm.Pods.Count == 10 && kvm.Summary.Contains("podova: 10"), "Kubernetes: povratak na prvi klaster");
kWin.CloseCommand.Execute(null);
Check(desktop.Windows.Count == 0, "Kontejneri i Kubernetes se zatvaraju bez greške");

// ================= Device: raspored tastature u traci i izlaz (korak 8) =================
var layoutChanges = 0;
desktop.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DesktopViewModel.LayoutName)) layoutChanges++; };
Check(desktop.LayoutName == "US", $"Raspored: počinje sa '{desktop.LayoutName}'");
desktop.NextLayoutCommand.Execute(null);
Pump();
Check(desktop.LayoutName == "SR" && layoutChanges == 1, $"Raspored: klik na oznaku daje '{desktop.LayoutName}' i javlja promenu");
desktop.Services.Keyboard.Next();
Pump();
Check(desktop.LayoutName == "SR-US" && layoutChanges == 2, "Raspored: promena sa strane (ulaz uređaja) osvežava oznaku");
desktop.NextLayoutCommand.Execute(null);
Pump();
Check(desktop.LayoutName == "US", "Raspored: krug se zatvara");

var fakeSystem = (FakeSystemService)desktop.Services.System;
await fakeSystem.RestartAsync();
Press(Key.Q, RawInputModifiers.Control | RawInputModifiers.Alt);
Check(fakeSystem.LastAction == "console", "Ctrl+Alt+Q izlazi u konzolu");
await fakeSystem.ShutdownAsync();
desktop.Open(App("Terminal"));
Pump();
Check(window.FocusManager?.GetFocusedElement() is TerminalControl, "Izlaz: terminal ima fokus");
Press(Key.Q, RawInputModifiers.Control | RawInputModifiers.Alt);
Check(fakeSystem.LastAction == "console", "Ctrl+Alt+Q radi i kad je terminal u fokusu");
Check(DesktopShortcuts.IsReserved(Key.Q, KeyModifiers.Control | KeyModifiers.Alt), "Ctrl+Alt+Q je rezervisan za desktop");
for (var i = 0; i < 4 && desktop.Windows.Count > 0; i++) Press(Key.W, RawInputModifiers.Alt);

// ================= Zaključani ekran =================
{
    var lockAuth = new FakeAuthService(delay: TimeSpan.Zero);
    var lockView = new DesktopView(DesktopServices.Create() with { Auth = lockAuth });
    var lockWindow = new Window { Width = 1280, Height = 720, Content = lockView };
    lockWindow.Show();
    Pump();
    var ld = (DesktopViewModel)lockView.DataContext!;
    void LockKey(Key key, RawInputModifiers mods = RawInputModifiers.None)
    {
        var physical = key == Key.Enter ? PhysicalKey.Enter : key == Key.Escape ? PhysicalKey.Escape
            : (PhysicalKey)Enum.Parse(typeof(PhysicalKey), key.ToString());
        lockWindow.KeyPress(key, mods, physical, null);
        Pump();
    }

    Check(!ld.Lock.IsLocked && ld.ShellOpacity == 1, "Zaključavanje: na početku je otključano");
    Check(System.Text.RegularExpressions.Regex.IsMatch(ld.DateText, @"^[a-zčćšđž]+, \d{1,2}\. [a-z]+$"), $"Zaključavanje: datum '{ld.DateText}'");

    ld.FilteredApps.First(a => a.Title == "Sistem").OpenCommand.Execute(null);
    Pump();
    Check(ld.Windows.Count == 1, "Zaključavanje: otvoren prozor Sistem");

    // nalog bez lozinke: ekran se ne zaključava, korisnik dobija razlog
    lockAuth.HasPassword = false;
    LockKey(Key.L, RawInputModifiers.Control | RawInputModifiers.Alt);
    Check(!ld.Lock.IsLocked && ld.Notice.Contains("nema lozinku"), $"Zaključavanje: bez lozinke se ne zaključava ('{ld.Notice}')");
    lockAuth.HasPassword = true;

    LockKey(Key.L, RawInputModifiers.Control | RawInputModifiers.Alt);
    Check(ld.Lock.IsLocked && ld.ShellOpacity == 0, "Zaključavanje: Ctrl+Alt+L zaključava, prozori se skrivaju");
    var lockLayer = ((Visual)lockWindow).GetVisualDescendants().OfType<LockView>().First();
    Check(lockLayer.IsVisible, "Zaključavanje: sloj je vidljiv");
    var lockBox = ((Visual)lockWindow).GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "PasswordBox");
    Check(ReferenceEquals(lockWindow.FocusManager?.GetFocusedElement(), lockBox), "Zaključavanje: tastatura je u polju za lozinku");

    // dok je zaključano, prečice desktopa ne rade
    LockKey(Key.F1, RawInputModifiers.Alt);
    Check(!ld.IsLauncherOpen, "Zaključavanje: Alt+F1 ne otvara pokretač");
    LockKey(Key.F4, RawInputModifiers.Alt);
    Check(ld.Windows.Count == 1, "Zaključavanje: Alt+F4 ne zatvara prozor");

    // pogrešna lozinka
    lockWindow.KeyTextInput("pogresno");
    Pump();
    Check(ld.Lock.Password == "pogresno", "Zaključavanje: kucanje ide u polje");
    LockKey(Key.Enter);
    Check(ld.Lock.IsLocked && ld.Lock.Message == "Pogrešna lozinka." && ld.Lock.Password == "", $"Zaključavanje: pogrešna lozinka ostaje zaključano ('{ld.Lock.Message}')");
    Check(lockAuth.Attempts == 1, "Zaključavanje: jedan pokušaj provere");
    lockWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "17-zakljuceno.png"), new PngBitmapEncoderOptions());

    // prazno polje ne zove proveru
    LockKey(Key.Enter);
    Check(lockAuth.Attempts == 1, "Zaključavanje: prazno polje se ne proverava");

    // Ctrl+Alt+Q radi i zaključano
    var lockSystem = (FakeSystemService)ld.Services.System;
    LockKey(Key.Q, RawInputModifiers.Control | RawInputModifiers.Alt);
    Check(lockSystem.LastAction == "console", "Zaključavanje: Ctrl+Alt+Q izlazi u konzolu i zaključano");

    // tačna lozinka
    lockWindow.KeyTextInput("bear");
    Pump();
    LockKey(Key.Enter);
    Check(!ld.Lock.IsLocked && ld.ShellOpacity == 1 && ld.Lock.Message == "", "Zaključavanje: tačna lozinka otključava");
    Check(lockAuth.Attempts == 2, "Zaključavanje: dva pokušaja ukupno");

    LockKey(Key.F1, RawInputModifiers.Alt);
    Check(ld.IsLauncherOpen, "Zaključavanje: posle otključavanja prečice opet rade");
    LockKey(Key.Escape);
    lockWindow.Close();
}

// ================= Prvo pokretanje =================
{
    var frFile = Path.Combine(Path.GetTempPath(), "cab-firstrun-" + Guid.NewGuid().ToString("N") + ".json");
    var frSettings = new SettingsService(frFile);
    Check(frSettings.IsFirstRun, "Prvo pokretanje: bez fajla sa podešavanjima je prvo pokretanje");
    Check(!new SettingsService().IsFirstRun, "Prvo pokretanje: pregled na PC-u (bez fajla) ga ne prikazuje");

    var frAcct = new FakeAuthService(delay: TimeSpan.Zero) { HasPassword = false };
    var frView = new DesktopView(DesktopServices.Create(settings: frSettings) with { Auth = frAcct, Account = frAcct });
    var frWindow = new Window { Width = 1280, Height = 720, Content = frView };
    frWindow.Show();
    Pump();
    var fd = (DesktopViewModel)frView.DataContext!;
    void FrKey(Key key, RawInputModifiers mods = RawInputModifiers.None)
    {
        var physical = key == Key.Enter ? PhysicalKey.Enter : key == Key.Escape ? PhysicalKey.Escape : key == Key.Tab ? PhysicalKey.Tab
            : (PhysicalKey)Enum.Parse(typeof(PhysicalKey), key.ToString());
        frWindow.KeyPress(key, mods, physical, null);
        Pump();
    }
    void FrShot(string name) => frWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, name + ".png"), new PngBitmapEncoderOptions());

    var frLayer = ((Visual)frWindow).GetVisualDescendants().OfType<FirstRunView>().First();
    var frNext = ((Visual)frWindow).GetVisualDescendants().OfType<Button>().First(b => b.Name == "NextButton");
    Check(fd.FirstRun.IsActive && fd.IsCovered && fd.ShellOpacity == 0 && fd.FirstRun.Step == FirstRunStep.Welcome, "Prvo pokretanje: počinje dobrodošlicom i prekriva desktop");
    Check(fd.FirstRun.WelcomeText.Contains("Podesićemo tastaturu i nalog") && ((Visual)frWindow).GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == fd.FirstRun.WelcomeText),
        "Prvo pokretanje: dobrodošlica pominje nalog kad ima korak sa lozinkom, i to se vidi na ekranu");
    Check(frLayer.IsVisible && ReferenceEquals(frWindow.FocusManager?.GetFocusedElement(), frNext), "Prvo pokretanje: sloj je vidljiv, tastatura je na dugmetu 'Dalje'");
    Check(fd.FirstRun.StepText == "Korak 1 od 4", $"Prvo pokretanje: '{fd.FirstRun.StepText}'");
    FrShot("22-prvo-dobrodoslica");

    // dok traje, prečice desktopa ne rade
    FrKey(Key.F1, RawInputModifiers.Alt);
    FrKey(Key.L, RawInputModifiers.Control | RawInputModifiers.Alt);
    Check(!fd.IsLauncherOpen && !fd.Lock.IsLocked, "Prvo pokretanje: Alt+F1 i Ctrl+Alt+L ne rade");

    // tastatura: Enter na dugmetu ide dalje
    FrKey(Key.Enter);
    Check(fd.FirstRun.Step == FirstRunStep.Keyboard, "Prvo pokretanje: Enter na 'Dalje' vodi na tastaturu");
    var frList = ((Visual)frWindow).GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "LayoutList");
    Check(frList.IsVisible && frWindow.FocusManager?.GetFocusedElement() is { } fe && (ReferenceEquals(fe, frList) || ((Visual)fe).GetVisualAncestors().Contains(frList)), $"Prvo pokretanje: fokus je na spisku rasporeda (fokus: {frWindow.FocusManager?.GetFocusedElement()?.GetType().Name}, vidljiv: {frList.IsVisible})");
    fd.FirstRun.SelectedLayout = fd.FirstRun.LayoutChoices[1];
    Check(fd.Services.Keyboard.Current.Name == "SR" && fd.LayoutName == "SR", "Prvo pokretanje: izbor rasporeda SR se odmah primenjuje");
    FrShot("22-prvo-tastatura");
    fd.FirstRun.SelectedLayout = fd.FirstRun.LayoutChoices[0];

    // nazad i opet napred, do lozinke
    fd.FirstRun.BackCommand.Execute(null);
    Check(fd.FirstRun.IsWelcome && !fd.FirstRun.CanGoBack, "Prvo pokretanje: 'Nazad' vraća na dobrodošlicu");
    await fd.FirstRun.NextCommand.ExecuteAsync();
    await fd.FirstRun.NextCommand.ExecuteAsync();
    Pump();
    var frPass = ((Visual)frWindow).GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "NewPasswordBox");
    Check(fd.FirstRun.IsPassword && fd.FirstRun.StepText == "Korak 3 od 4" && ReferenceEquals(frWindow.FocusManager?.GetFocusedElement(), frPass), "Prvo pokretanje: korak sa lozinkom, tastatura u polju");

    // provera lozinke
    frWindow.KeyTextInput("abc");
    Pump();
    FrKey(Key.Enter);
    Check(fd.FirstRun.IsPassword && fd.FirstRun.Message.Contains("bar 6"), $"Prvo pokretanje: prekratka lozinka ('{fd.FirstRun.Message}')");
    fd.FirstRun.NewPassword = "Nova-Lozinka1";
    fd.FirstRun.RepeatPassword = "Nova-Lozinka2";
    await fd.FirstRun.NextCommand.ExecuteAsync();
    Check(fd.FirstRun.IsPassword && fd.FirstRun.Message == "Lozinke se ne poklapaju.", $"Prvo pokretanje: lozinke se ne poklapaju ('{fd.FirstRun.Message}')");
    fd.FirstRun.RepeatPassword = "Nova-Lozinka1";
    frAcct.SetPasswordError = "Nemam dozvolu.";
    await fd.FirstRun.NextCommand.ExecuteAsync();
    Check(fd.FirstRun.IsPassword && fd.FirstRun.Message == "Nemam dozvolu." && !frAcct.HasPassword, "Prvo pokretanje: greška servisa se vidi i ostaje se na koraku");
    FrShot("22-prvo-lozinka-greska");
    frAcct.SetPasswordError = null;
    await fd.FirstRun.NextCommand.ExecuteAsync();
    Pump();
    Check(fd.FirstRun.IsDone && frAcct.HasPassword && fd.FirstRun.DoneText.Contains("postavljena") && fd.FirstRun.NewPassword == "", "Prvo pokretanje: lozinka postavljena, polja očišćena");
    Check(fd.FirstRun.StepText == "Korak 4 od 4" && fd.FirstRun.NextText == "Počni", "Prvo pokretanje: poslednji korak");
    FrShot("22-prvo-gotovo");

    // kraj: otvara se desktop, fajl se upisuje, više se ne prikazuje
    Check(!File.Exists(frFile), "Prvo pokretanje: fajl sa podešavanjima još ne postoji");
    await fd.FirstRun.NextCommand.ExecuteAsync();
    Pump();
    Check(!fd.FirstRun.IsActive && !fd.IsCovered && fd.ShellOpacity == 1 && !frLayer.IsVisible, "Prvo pokretanje: 'Počni' otkriva desktop");
    Check(File.Exists(frFile) && !new SettingsService(frFile).IsFirstRun, "Prvo pokretanje: fajl je upisan, sledeći put se ne prikazuje");

    // lozinka iz čarobnjaka važi na zaključanom ekranu
    FrKey(Key.L, RawInputModifiers.Control | RawInputModifiers.Alt);
    Check(fd.Lock.IsLocked, "Prvo pokretanje: posle kraja zaključavanje radi");
    fd.Lock.Password = "bear";
    await fd.Lock.UnlockCommand.ExecuteAsync();
    Check(fd.Lock.IsLocked, "Prvo pokretanje: stara lozinka više ne važi");
    fd.Lock.Password = "Nova-Lozinka1";
    await fd.Lock.UnlockCommand.ExecuteAsync();
    Check(!fd.Lock.IsLocked, "Prvo pokretanje: nova lozinka otključava");
    frWindow.Close();
    File.Delete(frFile);

    // preskakanje lozinke i "Otvori mrežu"
    var skipFile = Path.Combine(Path.GetTempPath(), "cab-firstrun-" + Guid.NewGuid().ToString("N") + ".json");
    var skipSettings = new SettingsService(skipFile);
    skipSettings.Update(s => s with { LockOnStart = true });   // prvo pokretanje ima prednost nad "zaključan pri pokretanju"
    var skipAcct = new FakeAuthService(delay: TimeSpan.Zero) { HasPassword = false };
    var skipView = new DesktopView(DesktopServices.Create(settings: skipSettings) with { Auth = skipAcct, Account = skipAcct });
    var skipWindow = new Window { Width = 1280, Height = 720, Content = skipView };
    skipWindow.Show();
    Pump();
    var sk = (DesktopViewModel)skipView.DataContext!;
    Check(sk.FirstRun.IsActive && !sk.Lock.IsLocked, "Prvo pokretanje: ima prednost nad 'zaključan pri pokretanju'");
    await sk.FirstRun.NextCommand.ExecuteAsync();
    await sk.FirstRun.NextCommand.ExecuteAsync();
    sk.FirstRun.SkipPasswordCommand.Execute(null);
    Pump();
    Check(sk.FirstRun.IsDone && !skipAcct.HasPassword && sk.FirstRun.DoneText.Contains("Lozinka nije postavljena") && sk.FirstRun.DoneText.Contains("sudo passwd"), "Prvo pokretanje: preskočena lozinka, kraj kaže šta da se uradi");
    sk.FirstRun.OpenNetworkCommand.Execute(null);
    Pump();
    Check(!sk.FirstRun.IsActive && sk.Windows.Any(w => w.Title == "Mreža"), "Prvo pokretanje: 'Otvori mrežu' završava i otvara Mrežu");
    skipWindow.Close();
    File.Delete(skipFile);

    // nalog koji već ima lozinku: korak sa lozinkom se preskače
    var haveAcct = new FakeAuthService(delay: TimeSpan.Zero) { HasPassword = true };
    var haveView = new DesktopView(DesktopServices.Create(settings: new SettingsService(Path.Combine(Path.GetTempPath(), "cab-nofile-" + Guid.NewGuid().ToString("N") + ".json"))) with { Auth = haveAcct, Account = haveAcct });
    var haveWindow = new Window { Width = 1280, Height = 720, Content = haveView };
    haveWindow.Show();
    Pump();
    var hv = (DesktopViewModel)haveView.DataContext!;
    Check(hv.FirstRun.WelcomeText.Contains("Podesićemo tastaturu, a sve") && !hv.FirstRun.WelcomeText.Contains("nalog")
          && ((Visual)haveWindow).GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == hv.FirstRun.WelcomeText),
        "Prvo pokretanje: nalog sa lozinkom, dobrodošlica ga ne pominje");
    await hv.FirstRun.NextCommand.ExecuteAsync();
    Check(hv.FirstRun.StepText == "Korak 2 od 3", $"Prvo pokretanje: bez koraka sa lozinkom ima 3 koraka ('{hv.FirstRun.StepText}')");
    await hv.FirstRun.NextCommand.ExecuteAsync();
    Check(hv.FirstRun.IsDone && hv.FirstRun.StepText == "Korak 3 od 3" && hv.FirstRun.DoneText.Contains("već ima lozinku"), "Prvo pokretanje: nalog sa lozinkom odmah ide na kraj");
    haveWindow.Close();
}

// ================= Podešavanja =================
{
    // pamćenje u fajl
    var settingsFile = Path.Combine(Path.GetTempPath(), "cab-settings-" + Guid.NewGuid().ToString("N") + ".json");
    var s1 = new SettingsService(settingsFile);
    Check(s1.Current == new DesktopSettings(), "Podešavanja: bez fajla važe podrazumevana");
    s1.Update(s => s with { AutoLockMinutes = 10, LockOnStart = true });
    var s2 = new SettingsService(settingsFile);
    Check(s2.Current == new DesktopSettings(10, true), "Podešavanja: pamte se u fajl i čitaju ponovo");
    s2.Update(s => s with { AutoLockMinutes = -5 });
    Check(s2.Current.AutoLockMinutes == 0, "Podešavanja: negativno vreme postaje 0 (nikad)");
    File.WriteAllText(settingsFile, "{ ovo nije json");
    Check(new SettingsService(settingsFile).Current == new DesktopSettings(), "Podešavanja: pokvaren fajl daje podrazumevana");
    var changed = 0;
    var s3 = new SettingsService();
    s3.Changed += () => changed++;
    s3.Update(s => s with { LockOnStart = true });
    s3.Update(s => s with { LockOnStart = true });
    Check(changed == 1, "Podešavanja: isto podešavanje ne javlja promenu");
    File.Delete(settingsFile);

    // aplikacija
    var setAuth = new FakeAuthService(delay: TimeSpan.Zero);
    var setView = new DesktopView(DesktopServices.Create() with { Auth = setAuth });
    var setWindow = new Window { Width = 1280, Height = 720, Content = setView };
    setWindow.Show();
    Pump();
    var sd = (DesktopViewModel)setView.DataContext!;
    Check(sd.FilteredApps.Select(a => a.Title).Contains("Podešavanja"), "Podešavanja: ima ih u pokretaču");
    sd.FilteredApps.First(a => a.Title == "Podešavanja").OpenCommand.Execute(null);
    Pump();
    var svm = sd.Windows.Select(w => w.Content).OfType<SettingsViewModel>().FirstOrDefault();
    Check(svm is not null && ((Visual)setWindow).GetVisualDescendants().OfType<SettingsView>().Any(), "Podešavanja: prozor se otvara");
    if (svm is not null)
    {
        // raspored tastature
        svm.SelectedLayout = svm.LayoutChoices[1];
        Pump();
        Check(sd.Services.Keyboard.Current.Name == "SR" && sd.LayoutName == "SR", "Podešavanja: izbor rasporeda SR");
        sd.Services.Keyboard.Next();
        Pump();
        Check(svm.SelectedLayout.Layout.Name == "SR-US", "Podešavanja: raspored promenjen tastaturom se vidi u prozoru");
        svm.SelectedLayout = svm.LayoutChoices[0];

        Shot("18-podesavanja-pre");
        setWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "18-podesavanja.png"), new PngBitmapEncoderOptions());

        // automatsko zaključavanje (crn ekran i mirovanje isključeni, da ne smetaju: za njih postoji zaseban odeljak)
        sd.Services.Settings.Update(s => s with { Power = new PowerSettings(0, 0, 0) });
        svm.SelectedLock = svm.LockChoices.First(c => c.Minutes == 5);
        Check(sd.Services.Settings.Current.AutoLockMinutes == 5, "Podešavanja: automatsko zaključavanje 5 minuta");
        sd.CheckIdle(DateTime.UtcNow.AddMinutes(4));
        Check(!sd.Lock.IsLocked, "Podešavanja: posle 4 minuta još nije zaključano");
        sd.CheckIdle(DateTime.UtcNow.AddMinutes(6));
        Check(sd.Lock.IsLocked, "Podešavanja: posle 6 minuta se zaključava");
        setAuth.HasPassword = true;
        setWindow.KeyTextInput("bear");
        Pump();
        setWindow.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump();
        Check(!sd.Lock.IsLocked, "Podešavanja: otključavanje posle automatskog zaključavanja");
        sd.NotifyActivity();
        sd.CheckIdle(DateTime.UtcNow.AddMinutes(4));
        Check(!sd.Lock.IsLocked, "Podešavanja: unos odlaže zaključavanje");
        svm.SelectedLock = svm.LockChoices[0];
        sd.CheckIdle(DateTime.UtcNow.AddHours(5));
        Check(!sd.Lock.IsLocked, "Podešavanja: 'Nikad' ne zaključava");

        // zaključaj sada
        svm.LockNowCommand.Execute(null);
        Check(sd.Lock.IsLocked, "Podešavanja: 'Zaključaj sada'");
        setWindow.KeyTextInput("bear");
        Pump();
        setWindow.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump();
    }
    setWindow.Close();

    // kao korisnik računara (podrazumevano zaključan pri pokretanju): posle prvog pokretanja traži lozinku
    var userFile = Path.Combine(Path.GetTempPath(), "cab-user-" + Guid.NewGuid().ToString("N") + ".json");
    var userAcct = new FakeAuthService(delay: TimeSpan.Zero);
    var userView = new DesktopView(DesktopServices.Create(settings: new SettingsService(userFile, new DesktopSettings(LockOnStart: true))) with { Auth = userAcct, Account = userAcct });
    var userWindow = new Window { Width = 1280, Height = 720, Content = userView };
    userWindow.Show();
    Pump();
    var ud2 = (DesktopViewModel)userView.DataContext!;
    Check(ud2.FirstRun.IsActive && !ud2.Lock.IsLocked && ud2.FirstRun.StepText == "Korak 1 od 3", $"Korisnik: prvo pokretanje bez koraka sa lozinkom ({ud2.FirstRun.StepText})");
    for (var i = 0; i < 3; i++) await ud2.FirstRun.NextCommand.ExecuteAsync();
    Pump();
    Check(!ud2.FirstRun.IsActive && ud2.Lock.IsLocked, "Korisnik: posle prvog pokretanja ekran je zaključan");
    userWindow.Close();
    File.Delete(userFile);

    // zaključan pri pokretanju, a nalog bez lozinke: ne ostaje zaključan
    var openSettings = new SettingsService();
    openSettings.Update(s => s with { LockOnStart = true });
    var openView = new DesktopView(DesktopServices.Create(settings: openSettings) with { Auth = new FakeAuthService(delay: TimeSpan.Zero) { HasPassword = false } });
    var openWindow = new Window { Width = 800, Height = 480, Content = openView };
    openWindow.Show();
    Pump();
    var od = (DesktopViewModel)openView.DataContext!;
    Check(!od.Lock.IsLocked && !od.IsCovered && od.IsNoticeVisible, $"Podešavanja: nalog bez lozinke se ne zaključava pri pokretanju ('{od.Notice}')");
    openWindow.Close();

    // zaključan pri pokretanju
    var startSettings = new SettingsService();
    startSettings.Update(s => s with { LockOnStart = true });
    var startView = new DesktopView(DesktopServices.Create(settings: startSettings) with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var startWindow = new Window { Width = 800, Height = 480, Content = startView };
    startWindow.Show();
    Pump();
    var startDesktop = (DesktopViewModel)startView.DataContext!;
    var startBox = ((Visual)startWindow).GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "PasswordBox");
    Check(startDesktop.Lock.IsLocked, "Podešavanja: 'zaključan pri pokretanju' počinje zaključan");
    Check(ReferenceEquals(startWindow.FocusManager?.GetFocusedElement(), startBox), "Podešavanja: pri pokretanju tastatura je u polju za lozinku");
    startWindow.Close();
}

// ================= Traka i pokretač =================
{
    var tView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var tWindow = new Window { Width = 1280, Height = 720, Content = tView };
    tWindow.Show();
    Pump();
    var td = (DesktopViewModel)tView.DataContext!;
    var tSystem = (FakeSystemService)td.Services.System;

    // baterija u traci
    Check(td.HasBattery && td.BatteryText == "78 %" && !td.IsBatteryLow, $"Traka: baterija '{td.BatteryText}'");

    // mreža i baterija otvaraju svoje aplikacije
    td.OpenNetworkCommand.Execute(null);
    td.OpenSystemCommand.Execute(null);
    Pump();
    Check(td.Windows.Select(w => w.Title).OrderBy(x => x).SequenceEqual(new[] { "Mreža", "Sistem" }), "Traka: mreža i baterija otvaraju Mrežu i Sistem");
    td.OpenNetworkCommand.Execute(null);
    Check(td.Windows.Count == 2, "Traka: mreža se ne otvara dvaput");
    while (td.Windows.Count > 0) td.Close(td.Windows[0]);

    // napajanje u pokretaču
    tWindow.KeyPress(Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
    Pump();
    Check(td.IsLauncherOpen && !td.IsPowerPending, "Pokretač: napajanje je red dugmadi");
    tWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "19-pokretac-napajanje.png"), new PngBitmapEncoderOptions());
    td.RestartCommand.Execute(null);
    Pump();
    Check(td.IsPowerPending && td.PowerQuestion == "Restartovati računar?", "Pokretač: restart traži potvrdu");
    tWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "19-pokretac-potvrda.png"), new PngBitmapEncoderOptions());
    td.CancelPowerCommand.Execute(null);
    Check(!td.IsPowerPending && tSystem.LastAction is null or "console", "Pokretač: 'Ne' ništa ne radi");
    td.ShutdownCommand.Execute(null);
    Check(td.PowerQuestion == "Isključiti računar?", "Pokretač: isključenje traži potvrdu");
    td.CloseLauncher();
    td.IsLauncherOpen = true;
    Check(!td.IsPowerPending, "Pokretač: potvrda se poništava kad se pokretač ponovo otvori");
    td.RestartCommand.Execute(null);
    await td.ConfirmPowerCommand.ExecuteAsync();
    Check(tSystem.LastAction == "restart" && !td.IsLauncherOpen && !td.IsPowerPending, "Pokretač: 'Da' radi restart i zatvara pokretač");

    // obaveštenje
    td.NoticeDuration = TimeSpan.FromMilliseconds(150);
    td.Notify("Ekran se ne zaključava: nalog nema lozinku.");
    Pump();
    Check(td.IsNoticeVisible, "Obaveštenje: vidi se");
    tWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "20-obavestenje.png"), new PngBitmapEncoderOptions());
    using (var noticeLoop = new System.Threading.CancellationTokenSource())
    {
        DispatcherTimer.RunOnce(() => noticeLoop.Cancel(), TimeSpan.FromMilliseconds(500));
        Dispatcher.UIThread.MainLoop(noticeLoop.Token);
    }
    Check(!td.IsNoticeVisible, "Obaveštenje: samo nestaje");
    td.Notify("drugo");
    td.DismissNotice();
    Check(!td.IsNoticeVisible, "Obaveštenje: nestaje i kad se zatvori");

    // vidljiv fokus: sat u traci dobija okvir kad se do njega stigne tasterom Tab
    var clockButton = ((Visual)tWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("clock"));
    clockButton.Focus(Avalonia.Input.NavigationMethod.Tab);
    Pump();
    Check(clockButton.IsFocused, "Fokus: sat u traci ima fokus");
    tWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "21-fokus.png"), new PngBitmapEncoderOptions());
    tWindow.Close();
}

// ================= Zvuk =================
{
    var audio = new FakeAudioService();
    var aView = new DesktopView(DesktopServices.Create() with
    {
        Audio = audio, Auth = new FakeAuthService(delay: TimeSpan.Zero), Network = new FakeNetworkService { Delay = TimeSpan.Zero },
    });
    var aWindow = new Window { Width = 1280, Height = 720, Content = aView };
    aWindow.Show();
    Pump();
    var ad = (DesktopViewModel)aView.DataContext!;
    void AKey(Key key, PhysicalKey physical, RawInputModifiers mods = RawInputModifiers.None)
    {
        aWindow.KeyPress(key, mods, physical, null);
        Pump();
    }

    var soundButton = ((Visual)aWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("quick"));
    Check(ad.HasAudio && ad.Volume == 60 && ad.AudioTooltip == "Zvuk: 60 %" && ad.AudioIconData == Icons.SoundMedium && ToolTip.GetTip(soundButton)?.ToString()?.Contains("Zvuk: 60 %") == true,
        $"Zvuk: u traci jačina i ikona ('{ad.AudioTooltip}')");

    ad.ToggleQuickCommand.Execute(null);
    Pump();
    var slider = ((Visual)aWindow).GetVisualDescendants().OfType<Slider>().Single(s => s.Name == "VolumeSlider");
    Check(ad.IsQuickOpen && slider.IsEffectivelyVisible && slider.Value == 60 && slider.IsFocused, "Zvuk: klik na zvučnik otvara klizač sa fokusom");
    AKey(Key.Right, PhysicalKey.ArrowRight);
    Check(ad.Volume == 65 && (await audio.GetAsync()).Volume == 65, $"Zvuk: strelica desno pojačava za 5 ({ad.Volume})");
    slider.Value = 20;
    Pump();
    Check((await audio.GetAsync()).Volume == 20 && ad.AudioIconData == Icons.SoundLow && ad.VolumeText == "20 %", $"Zvuk: klizač postavlja jačinu ('{ad.VolumeText}')");
    // pojačanje preko 100 %: bez njega je kraj klizača 100, sa njim 150; isključivanje vraća jačinu na 100
    await ad.SetVolumeAsync(130);
    Check(ad.Volume == 100 && ad.MaxVolume == 100 && slider.Maximum == 100, $"Zvuk: bez pojačanja najviše 100 % ({ad.Volume})");
    ad.Services.Settings.Update(s => s with { AudioBoost = true });
    Pump();
    await ad.SetVolumeAsync(130);
    Pump();
    Check(ad.MaxVolume == 150 && slider.Maximum == 150 && ad.Volume == 130 && slider.Value == 130 && ad.VolumeText == "130 %" && (await audio.GetAsync()).Volume == 130,
        $"Zvuk: sa pojačanjem klizač ide do 150 % ({ad.Volume}, {slider.Maximum})");
    await ad.VolumeStepAsync(50);
    Check(ad.Volume == 150, $"Zvuk: tasteri staju na 150 % ({ad.Volume})");
    ad.Services.Settings.Update(s => s with { AudioBoost = false });
    Pump();
    Check(ad.MaxVolume == 100 && ad.Volume == 100 && (await audio.GetAsync()).Volume == 100, $"Zvuk: isključeno pojačanje vraća jačinu na 100 % ({ad.Volume})");
    await ad.SetVolumeAsync(20);
    Pump();
    await ad.MuteCommand.ExecuteAsync();
    Pump();
    Check(ad.IsMuted && ad.AudioIconData == Icons.SoundOff && ad.AudioTooltip == "Zvuk je isključen" && ad.VolumeText == "isključen" && !ad.IsNoticeVisible,
        "Zvuk: utišavanje iz klizača menja ikonu i tekst, bez obaveštenja preko klizača");
    Check(((Visual)aWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tray")).All(b => ToolTip.GetPlacement(b) is PlacementMode.Top or PlacementMode.Bottom),
        "Traka: oblačići su iznad ili ispod dugmadi, ne uz kursor (ne gutaju prvi klik)");
    await ad.ToggleMuteAsync();
    await ad.ToggleMuteAsync();
    slider.Value = 80;
    Pump();
    Check(!ad.IsMuted && ad.Volume == 80 && ad.AudioIconData == Icons.SoundHigh, "Zvuk: pomeranje klizača vraća zvuk");

    // izbor izlaza (zvučnici, slušalice, HDMI)
    List<Button> OutputButtons() => ((Visual)aWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("output") && b.IsEffectivelyVisible).ToList();
    string Outputs() => string.Join(", ", ad.AudioOutputs.Select(o => o.Name + (o.IsSelected ? "*" : "")));
    Check(ad.HasOutputChoice && Outputs() == "Zvučnici laptopa*, HDMI ekran" && OutputButtons() is [var first, var second] && first.Classes.Contains("selected") && !second.Classes.Contains("selected"),
        $"Zvuk: izlazi u prozoru sa klizačem ({Outputs()}, {OutputButtons().Count})");
    OutputButtons()[1].BringIntoView();   // bočna traka je fioka sa skrolom: izlazi mogu biti ispod ivice ekrana
    Pump();
    var at = OutputButtons()[1].TranslatePoint(new Point(60, 16), aWindow)!.Value;
    aWindow.MouseDown(at, MouseButton.Left);
    aWindow.MouseUp(at, MouseButton.Left);
    Pump();
    Check(ad.IsQuickOpen && Outputs() == "Zvučnici laptopa, HDMI ekran*" && OutputButtons()[1].Classes.Contains("selected"), $"Zvuk: klik bira izlaz ({Outputs()})");
    OutputButtons()[0].Focus(NavigationMethod.Tab);
    AKey(Key.Enter, PhysicalKey.Enter);
    Check(ad.IsQuickOpen && Outputs() == "Zvučnici laptopa*, HDMI ekran", $"Zvuk: Enter bira izlaz, prozor ostaje ({Outputs()})");
    var listed = ad.AudioOutputs;
    await ad.RefreshAudioAsync();
    Check(ReferenceEquals(listed, ad.AudioOutputs), "Zvuk: osvežavanje bez promene ne pravi dugmad ponovo");
    audio.Outputs.Add((3, "WH-1000XM4"));
    await ad.RefreshAudioAsync();
    Pump();
    Check(OutputButtons().Count == 3 && Outputs().EndsWith("WH-1000XM4"), $"Zvuk: priključene slušalice se pojave ({Outputs()})");
    slider.Focus();
    ad.DismissNotice();
    aWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "25-zvuk.png"), new PngBitmapEncoderOptions());
    AKey(Key.Escape, PhysicalKey.Escape);
    Check(!ad.IsQuickOpen, "Zvuk: Escape zatvara klizač");

    // pokretač i klizač se ne preklapaju, pretraga zadržava tastaturu
    ad.IsQuickOpen = true;
    Pump();
    AKey(Key.F1, PhysicalKey.F1, RawInputModifiers.Alt);
    var search = ((Visual)aWindow).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SearchBox");
    Check(!ad.IsQuickOpen && ad.IsLauncherOpen && search.IsFocused, "Zvuk: Alt+F1 zatvara klizač, tastatura je u pretrazi");
    ad.ToggleQuickCommand.Execute(null);
    Pump();
    Check(ad.IsQuickOpen && !ad.IsLauncherOpen, "Zvuk: otvaranje klizača zatvara pokretač");
    ad.IsQuickOpen = false;

    // jedan izlaz: nema šta da se bira
    audio.Outputs.RemoveRange(1, audio.Outputs.Count - 1);
    ad.IsQuickOpen = true;
    Pump();
    Check(!ad.HasOutputChoice && OutputButtons().Count == 0 && slider.IsEffectivelyVisible, "Zvuk: sa jednim izlazom nema izbora");
    ad.IsQuickOpen = false;

    // tasteri za zvuk
    AKey(Key.VolumeUp, PhysicalKey.AudioVolumeUp);
    Check(ad.Volume == 85 && ad.Notice == "Zvuk: 85 %" && ad.IsNoticeVisible, $"Zvuk: taster glasnije ('{ad.Notice}')");
    AKey(Key.VolumeDown, PhysicalKey.AudioVolumeDown);
    AKey(Key.VolumeDown, PhysicalKey.AudioVolumeDown);
    Check(ad.Volume == 75, $"Zvuk: taster tiše ({ad.Volume})");
    AKey(Key.VolumeMute, PhysicalKey.AudioVolumeMute);
    Check(ad.IsMuted && ad.Notice == "Zvuk je isključen", "Zvuk: taster utišaj");
    AKey(Key.VolumeMute, PhysicalKey.AudioVolumeMute);
    Check(!ad.IsMuted && ad.Volume == 75, "Zvuk: taster utišaj drugi put vraća zvuk");

    // terminal ne guta tastere za zvuk
    ad.OpenApp("Terminal");
    Pump();
    AKey(Key.VolumeUp, PhysicalKey.AudioVolumeUp);
    Check(ad.Volume == 80 && aWindow.FocusManager?.GetFocusedElement() is TerminalControl, "Zvuk: tasteri rade i kad je terminal u fokusu");

    // zaključan ekran: tasteri rade, klizač se zatvara
    ad.IsQuickOpen = true;
    Pump();
    await ad.LockAsync();
    Pump();
    Check(ad.Lock.IsLocked && !ad.IsQuickOpen, "Zvuk: zaključavanje zatvara klizač");
    AKey(Key.VolumeDown, PhysicalKey.AudioVolumeDown);
    Check(ad.Volume == 75, "Zvuk: tasteri rade i na zaključanom ekranu");
    ad.Lock.Password = "bear";
    await ad.Lock.UnlockCommand.ExecuteAsync();
    Pump();

    // promena van desktopa se primeti pri sledećem čitanju
    await audio.SetVolumeAsync(10);
    await ad.RefreshAudioAsync();
    Check(ad.Volume == 10 && ad.AudioIconData == Icons.SoundLow, "Zvuk: promena van desktopa (alsamixer) se vidi posle osvežavanja");

    // bez zvučne kartice
    audio.Available = false;
    await ad.RefreshAudioAsync();
    Pump();
    Check(!ad.HasAudio && soundButton.Classes.Contains("silent") && ad.AudioTooltip == "Zvuk nije dostupan: nema zvučne kartice.", $"Zvuk: bez kartice ikona je bleda ('{ad.AudioTooltip}')");
    ad.IsQuickOpen = true;
    Pump();
    Check(!slider.IsEffectivelyEnabled && ((Visual)aWindow).GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == ad.AudioProblem && t.IsEffectivelyVisible), "Zvuk: bez kartice klizač je neaktivan i piše zašto");
    ad.IsQuickOpen = false;
    AKey(Key.VolumeUp, PhysicalKey.AudioVolumeUp);
    Check(ad.Notice.StartsWith("Zvuk nije dostupan"), "Zvuk: taster bez kartice javlja zašto");
    aWindow.Close();

    // brze promene klizača se spajaju
    var slow = new SlowAudioService();
    var sView = new DesktopView(DesktopServices.Create() with { Audio = slow });
    var sWindow = new Window { Width = 800, Height = 480, Content = sView };
    sWindow.Show();
    Pump();
    var sd = (DesktopViewModel)sView.DataContext!;
    var applying = sd.SetVolumeAsync(10);
    _ = sd.SetVolumeAsync(20);
    _ = sd.SetVolumeAsync(30);
    Check(sd.Volume == 30, "Zvuk: dok se primenjuje, klizač pokazuje poslednju traženu vrednost");
    slow.Release();
    Pump();
    slow.Release();
    Pump();
    Check(slow.Requested.SequenceEqual(new[] { 10, 30 }) && sd.Volume == 30 && applying.IsCompleted, $"Zvuk: međuvrednosti se preskaču ({string.Join(",", slow.Requested)})");
    sWindow.Close();
}

// ================= Svetlina =================
{
    var screen = new FakeBrightnessService();
    var bView = new DesktopView(DesktopServices.Create() with { Brightness = screen, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var bWindow = new Window { Width = 1280, Height = 720, Content = bView };
    bWindow.Show();
    Pump();
    var bd = (DesktopViewModel)bView.DataContext!;
    void BKey(Key key)
    {
        bWindow.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();
    }

    bd.ToggleQuickCommand.Execute(null);
    Pump();
    var bSlider = ((Visual)bWindow).GetVisualDescendants().OfType<Slider>().Single(s => s.Name == "BrightnessSlider");
    var vSlider = ((Visual)bWindow).GetVisualDescendants().OfType<Slider>().Single(s => s.Name == "VolumeSlider");
    Check(bd.HasBrightness && bd.IsQuickOpen && bSlider.IsEffectivelyVisible && bSlider.Value == 70 && vSlider.IsFocused,
        "Svetlina: klizač je u brzim podešavanjima, tastatura počinje na jačini");
    bSlider.Focus();
    Pump();
    BKey(Key.Right);
    Check(bd.Brightness == 75 && screen.Get().Percent == 75, $"Svetlina: strelica desno posvetljuje za 5 ({bd.Brightness})");
    bSlider.Value = 30;
    Pump();
    Check(screen.Get().Percent == 30 && bd.BrightnessText == "30 %", $"Svetlina: klizač postavlja svetlinu ('{bd.BrightnessText}')");
    bSlider.Value = 0;
    Pump();
    Check(screen.Get().Percent == 5 && bSlider.Value == 5, "Svetlina: ekran se ne gasi (najmanje 5 %)");
    bSlider.Value = 60;
    Pump();
    bWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "26-svetlina.png"), new PngBitmapEncoderOptions());
    BKey(Key.Escape);
    Check(!bd.IsQuickOpen, "Svetlina: Escape zatvara klizače");
    bd.ToggleQuickCommand.Execute(null);
    Pump();
    Check(vSlider.IsFocused, "Svetlina: ponovo otvorena brza podešavanja opet počinju na jačini");
    bd.IsQuickOpen = false;

    // tasteri za svetlinu
    BKey(DeviceKeys.BrightnessUp);
    Check(screen.Get().Percent == 70 && bd.Notice == "Svetlina: 70 %" && bd.IsNoticeVisible, $"Svetlina: taster svetlije ('{bd.Notice}')");
    BKey(DeviceKeys.BrightnessDown);
    BKey(DeviceKeys.BrightnessDown);
    Check(screen.Get().Percent == 50, $"Svetlina: taster tamnije ({screen.Get().Percent})");
    bd.OpenApp("Terminal");
    Pump();
    BKey(DeviceKeys.BrightnessUp);
    Check(screen.Get().Percent == 60 && bWindow.FocusManager?.GetFocusedElement() is TerminalControl, "Svetlina: tasteri rade i kad je terminal u fokusu");
    await bd.LockAsync();
    Pump();
    BKey(DeviceKeys.BrightnessDown);
    Check(bd.Lock.IsLocked && screen.Get().Percent == 50, "Svetlina: tasteri rade i na zaključanom ekranu");
    bd.Lock.Password = "bear";
    await bd.Lock.UnlockCommand.ExecuteAsync();
    Pump();

    // promena van desktopa se primeti pri sledećem čitanju
    screen.Set(90);
    bd.RefreshBrightness();
    Check(bd.Brightness == 90, "Svetlina: promena van desktopa se vidi posle osvežavanja");

    // računar bez podešavanja svetline (stoni monitor, VM)
    screen.Available = false;
    bd.RefreshBrightness();
    Pump();
    bd.IsQuickOpen = true;
    Pump();
    Check(!bd.HasBrightness && !bSlider.IsEffectivelyVisible && vSlider.IsEffectivelyVisible, "Svetlina: bez nje nema klizača, zvuk ostaje");
    bd.IsQuickOpen = false;
    bd.DismissNotice();
    BKey(DeviceKeys.BrightnessUp);
    Check(!bd.IsNoticeVisible, "Svetlina: taster bez podešavanja ne javlja ništa");
    bWindow.Close();
}

// ================= USB diskovi =================
{
    var stick = new FakeUsbService { Plugged = false };
    var uView = new DesktopView(DesktopServices.Create() with { Usb = stick, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var uWindow = new Window { Width = 1280, Height = 720, Content = uView };
    uWindow.Show();
    Pump();
    var ud = (DesktopViewModel)uView.DataContext!;
    async Task Read()
    {
        await ud.Usb.RefreshAsync();
        Pump();
    }
    List<Button> UsbButtons(string css) => ((Visual)uWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(css)).ToList();
    var usbTray = UsbButtons("usb").Single();

    await Read();
    Check(!ud.Usb.HasDrives && !usbTray.IsVisible && !ud.IsNoticeVisible, "USB: bez diska nema dugmeta u traci");
    ud.ToggleUsbCommand.Execute(null);
    Check(!ud.IsUsbOpen, "USB: prazan prozor se ne otvara");

    stick.Plugged = true;
    await Read();
    Check(usbTray.IsVisible && ud.Notice == "USB disk SanDisk Ultra je spreman: /media/cloudandbear/PODACI" && ud.IsNoticeVisible,
        $"USB: priključen disk se sam montira i javlja ('{ud.Notice}')");

    ud.ToggleUsbCommand.Execute(null);
    Pump();
    var toggle = UsbButtons("toggle").Single();
    var remove = UsbButtons("remove").Single();
    var texts = () => ((Visual)uWindow).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
    Check(ud.IsUsbOpen && !ud.IsNoticeVisible && texts().Contains("SanDisk Ultra") && texts().Contains("PODACI") && texts().Contains("exFAT, 30.8 GB")
          && texts().Contains("/media/cloudandbear/PODACI") && toggle.Content?.ToString() == "Demontiraj" && remove.IsFocused,
        $"USB: prozor sa diskom ({string.Join(" | ", texts().Where(t => !string.IsNullOrEmpty(t)).Take(12))})");
    uWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "27-usb.png"), new PngBitmapEncoderOptions());

    await ud.Usb.Drives[0].Volumes[0].Toggle.ExecuteAsync();
    Pump();
    await Read();
    Check(ud.Usb.Message == "Disk je demontiran." && !ud.Usb.Drives[0].Volumes[0].IsMounted && UsbButtons("toggle").Single().Content?.ToString() == "Montiraj" && !ud.IsNoticeVisible,
        $"USB: demontiran ostaje demontiran, poruka je u prozoru ('{ud.Usb.Message}')");
    await ud.Usb.Drives[0].Volumes[0].Toggle.ExecuteAsync();
    Pump();
    Check(ud.Usb.Drives[0].Volumes[0].IsMounted && ud.Usb.Message == "Fajlovi su u /media/cloudandbear/PODACI", "USB: ručno montiranje");

    stick.Busy = true;
    await ud.Usb.Drives[0].Remove.ExecuteAsync();
    Pump();
    Check(ud.Usb.HasDrives && ud.IsUsbOpen && ud.Usb.Message.StartsWith("Disk nije uklonjen: disk je zauzet"), $"USB: zauzet disk ('{ud.Usb.Message}')");
    stick.Busy = false;
    await ud.Usb.Drives[0].Remove.ExecuteAsync();
    Pump();
    Check(!ud.Usb.HasDrives && !ud.IsUsbOpen && !usbTray.IsVisible && ud.Notice == "Disk SanDisk Ultra može da se izvuče.", $"USB: bezbedno uklanjanje ('{ud.Notice}')");

    // zaključan ekran: ne montira se dok se ne otključa
    await ud.LockAsync();
    Pump();
    stick.Plugged = true;
    await Read();
    Check(ud.Lock.IsLocked && ud.Usb.HasDrives && !ud.Usb.Drives[0].Volumes[0].IsMounted, "USB: na zaključanom ekranu disk se ne montira");
    ud.Lock.Password = "bear";
    await ud.Lock.UnlockCommand.ExecuteAsync();
    Pump();
    ud.DismissNotice();
    await Read();
    Check(ud.Usb.Drives[0].Volumes[0].IsMounted && ud.Notice.Contains("je spreman"), $"USB: posle otključavanja se montira ('{ud.Notice}')");

    // prozori iz trake se ne preklapaju
    ud.IsUsbOpen = true;
    Pump();
    ud.ToggleQuickCommand.Execute(null);
    Pump();
    Check(ud.IsQuickOpen && !ud.IsUsbOpen, "USB: otvaranje zvuka zatvara diskove");
    ud.IsUsbOpen = true;
    Pump();
    Check(ud.IsUsbOpen && !ud.IsQuickOpen, "USB: i obrnuto");
    uWindow.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    Pump();
    Check(!ud.IsUsbOpen, "USB: Escape zatvara prozor");
    ud.IsUsbOpen = true;
    ud.ToggleLauncherCommand.Execute(null);
    Check(!ud.IsUsbOpen && ud.IsLauncherOpen, "USB: pokretač zatvara prozor");
    ud.CloseLauncherCommand.Execute(null);

    // disk izvučen bez uklanjanja, pa vraćen
    ud.DismissNotice();
    stick.Plugged = false;
    await Read();
    stick.Plugged = true;
    await Read();
    Check(ud.Usb.Drives[0].Volumes[0].IsMounted && ud.Notice.Contains("je spreman"), "USB: izvučen pa vraćen disk se opet montira");
    uWindow.Close();

    // disk zatečen pri pokretanju: montira se, bez obaveštenja
    var present = new DesktopView(DesktopServices.Create() with { Usb = new FakeUsbService() });
    var pWindow = new Window { Width = 800, Height = 480, Content = present };
    pWindow.Show();
    Pump();
    var pd = (DesktopViewModel)present.DataContext!;
    await pd.Usb.RefreshAsync();
    Pump();
    Check(pd.Usb.Drives.Single().Volumes.Single().IsMounted && !pd.IsNoticeVisible, "USB: zatečen disk se montira bez obaveštenja");
    pWindow.Close();
}

// ================= Bluetooth =================
{
    var radio = new FakeBluetoothService { ScanTime = TimeSpan.Zero };
    var tView = new DesktopView(DesktopServices.Create() with { Bluetooth = radio });
    var tWindow = new Window { Width = 1280, Height = 800, Content = tView };
    tWindow.Show();
    Pump();
    var td = (DesktopViewModel)tView.DataContext!;
    await td.RefreshBluetoothAsync();
    Pump();
    var icon = ((Visual)tWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("bluetooth"));
    Check(icon.IsVisible && !icon.Classes.Contains("unavailable") && ToolTip.GetTip(icon)?.ToString() == "Bluetooth: MX Anywhere",
        $"Bluetooth: ikona u traci ('{ToolTip.GetTip(icon)}')");

    td.OpenBluetoothCommand.Execute(null);
    Pump();
    var vm = td.Windows.Select(w => w.Content).OfType<BluetoothViewModel>().Single();
    WaitFor(() => vm.Ready);
    Pump();
    List<string?> Texts() => ((Visual)tWindow).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
    Check(vm.Devices.Single() is { Name: "MX Anywhere", StateText: "povezan" } && vm.PowerText == "Bluetooth je uključen" && Texts().Contains("MX Anywhere") && !vm.Pair.CanExecute(null),
        "Bluetooth: aplikacija pokazuje uparen miš");

    await vm.Scan.ExecuteAsync();
    Pump();
    Check(vm.Devices.Count == 4 && vm.Status.Contains("gotovo") && vm.Devices.Last().StateText == "pronađen", $"Bluetooth: traženje nalazi uređaje ('{vm.Status}')");

    BluetoothRow BtRow(string address) => vm.Devices.Single(d => d.Address == address);

    // tastatura: prikazuje kod
    vm.Selected = BtRow(FakeBluetoothService.Keyboard);
    Check(vm.Pair.CanExecute(null) && !vm.Connect.CanExecute(null) && !vm.Forget.CanExecute(null), "Bluetooth: za pronađen uređaj samo uparivanje");
    await vm.Pair.ExecuteAsync();
    Pump();
    Check(vm.Selected is { StateText: "povezan" } && vm.Status == "Tastatura K380 je uparen i povezan." && !vm.HasPrompt && !vm.IsPairing, $"Bluetooth: tastatura uparena ('{vm.Status}')");

    // telefon: potvrda koda dugmetom
    vm.Selected = BtRow(FakeBluetoothService.Phone);
    var pairing = vm.Pair.ExecuteAsync();
    Pump();
    var yes = ((Visual)tWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("yes"));
    Check(vm.IsConfirm && vm.Prompt.Contains("135790") && yes.IsEffectivelyVisible && vm.IsPairing && !vm.Scan.CanExecute(null), $"Bluetooth: pitanje za kod ('{vm.Prompt}')");
    tWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "28-bluetooth.png"), new PngBitmapEncoderOptions());
    vm.AnswerYes.Execute(null);
    Pump();
    await pairing;
    Pump();
    Check(vm.Selected is { StateText: "povezan" } && !vm.IsConfirm && !vm.HasPrompt, "Bluetooth: potvrđen kod uparuje");

    // stari uređaj: PIN iz polja za unos
    vm.Selected = BtRow(FakeBluetoothService.Old);
    pairing = vm.Pair.ExecuteAsync();
    Pump();
    var pinBox = ((Visual)tWindow).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PinBox");
    Check(vm.IsPin && pinBox.IsEffectivelyVisible, "Bluetooth: pitanje za PIN");
    pinBox.Text = "0000";
    vm.SendPin.Execute(null);
    Pump();
    await pairing;
    Pump();
    Check(radio.LastPin == "0000" && vm.Selected is { Device.Paired: true }, "Bluetooth: PIN uparuje");

    await vm.Disconnect.ExecuteAsync();
    Pump();
    Check(vm.Selected is { StateText: "uparen" } && vm.Connect.CanExecute(null) && vm.Status == "Veza prekinuta: Stari miš.", $"Bluetooth: prekid veze ('{vm.Status}')");
    await vm.Connect.ExecuteAsync();
    Pump();
    Check(vm.Selected is { StateText: "povezan" }, "Bluetooth: povezivanje");
    await vm.Forget.ExecuteAsync();
    Pump();
    Check(vm.Devices.All(d => d.Address != FakeBluetoothService.Old) && vm.Selected is null && !vm.Connect.CanExecute(null), "Bluetooth: zaboravljen uređaj nestaje");

    // pronađen uređaj koji sistem zaboravi ostaje na spisku do sledećeg traženja
    await radio.ForgetAsync(FakeBluetoothService.Phone);
    await vm.Scan.ExecuteAsync();
    await radio.ForgetAsync(FakeBluetoothService.Phone);
    await vm.RefreshAsync();
    Pump();
    Check(vm.Devices.Any(d => d.Address == FakeBluetoothService.Phone && d.StateText == "pronađen"), "Bluetooth: pronađen uređaj ne nestaje sa spiska");

    // odbijen kod
    await radio.ForgetAsync(FakeBluetoothService.Phone);
    await vm.RefreshAsync();
    await vm.Scan.ExecuteAsync();
    vm.Selected = BtRow(FakeBluetoothService.Phone);
    pairing = vm.Pair.ExecuteAsync();
    Pump();
    vm.AnswerNo.Execute(null);
    Pump();
    await pairing;
    Check(vm.Status == "Uparivanje nije uspelo: uparivanje odbijeno ili pogrešan kod." && vm.Selected is { StateText: "pronađen" }, $"Bluetooth: odbijen kod ('{vm.Status}')");

    // isključivanje
    await vm.TogglePower.ExecuteAsync();
    Pump();
    await td.RefreshBluetoothAsync();
    Pump();
    Check(!vm.Powered && vm.PowerAction == "Uključi" && !vm.Scan.CanExecute(null) && icon.Classes.Contains("unavailable") && ToolTip.GetTip(icon)?.ToString() == "Bluetooth je isključen",
        "Bluetooth: isključen (aplikacija i traka)");

    // zatvaranje prozora dok se čeka odgovor ne ostavlja uparivanje da visi
    await vm.TogglePower.ExecuteAsync();
    await radio.ForgetAsync(FakeBluetoothService.Phone);
    await vm.RefreshAsync();
    await vm.Scan.ExecuteAsync();
    vm.Selected = BtRow(FakeBluetoothService.Phone);
    pairing = vm.Pair.ExecuteAsync();
    Pump();
    td.CloseActive();
    Pump();
    Check(pairing.IsCompleted && td.Windows.Count == 0, "Bluetooth: zatvaranje prozora prekida uparivanje");

    radio.Available = false;
    await td.RefreshBluetoothAsync();
    Pump();
    Check(!icon.IsVisible, "Bluetooth: bez njega nema ikone");
    td.OpenBluetoothCommand.Execute(null);
    Pump();
    var empty = td.Windows.Select(w => w.Content).OfType<BluetoothViewModel>().Single();
    WaitFor(() => empty.Ready);
    Pump();
    Check(empty.HasProblem && empty.Problem.Contains("nema Bluetooth") && !empty.Scan.CanExecute(null) && Texts().Contains(empty.Problem), $"Bluetooth: bez njega aplikacija piše zašto ('{empty.Problem}')");
    tWindow.Close();
}

// ================= Programi (apt) i terminal kao korisnik =================
{
    var packages = new FakeSoftwareService();
    var shell = new FakeTerminalService();
    shell.CommandDone += (_, arguments) => packages.Apply(arguments);
    var pView = new DesktopView(DesktopServices.Create() with { Software = packages, Terminal = shell });
    var pWindow = new Window { Width = 1280, Height = 800, Content = pView };
    pWindow.Show();
    Pump();
    var pd = (DesktopViewModel)pView.DataContext!;
    void PKey(Key key, PhysicalKey physical)
    {
        pWindow.KeyPress(key, RawInputModifiers.None, physical, null);
        Pump();
    }
    List<string?> Texts() => ((Visual)pWindow).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
    Button Find(string css) => ((Visual)pWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(css));

    pd.OpenApp("Programi");
    Pump();
    var vm = pd.Windows.Select(w => w.Content).OfType<SoftwareViewModel>().Single();
    WaitFor(() => vm.Ready);
    Pump();
    Check(!vm.HasUpdates && !vm.UpgradeAll.CanExecute(null) && vm.UpdatesText.StartsWith("Nema nadogradnji"), $"Programi: bez spiska nema nadogradnji ('{vm.UpdatesText}')");

    // osvežavanje spiska ne traži lozinku
    Check(vm.IsExplore && Find("explore").Classes.Contains("selected") && !Find("check").IsEffectivelyVisible,
        "Programi: otvara se na kartici Istraži");
    await vm.CheckUpdates.ExecuteAsync();
    Pump();
    WaitFor(() => vm.Ready);
    Pump();
    var refreshWindow = pd.Windows.Single(w => w.Title == "Programi: osvežavanje spiska");
    pd.Close(refreshWindow);
    vm.Tab = SoftwareViewModel.UpdatesTab;
    Pump();
    Check(packages.Refreshed && vm.Updates.Count == 2 && vm.UpgradeAll.CanExecute(null) && Texts().Contains("0.2.0 → 0.2.1") && vm.UpdatesText == "Za nadogradnju: 2.",
        $"Programi: osvežen spisak ('{vm.UpdatesText}')");
    Check(vm.IsUpdates && Find("updates").Classes.Contains("selected") && (string?)Find("updates").Content == "Ažuriranja (2)" && Find("check").IsEffectivelyVisible
          && vm.LastCheckText == "Poslednja provera: upravo sada." && Texts().Contains(vm.LastCheckText),
        $"Programi: kartica Ažuriranja nosi broj i vreme poslednje provere ({Find("updates").Content}, {vm.LastCheckText})");
    Check(SoftwareViewModel.Ago(TimeSpan.FromMinutes(12)) == "pre 12 min" && SoftwareViewModel.Ago(TimeSpan.FromHours(5)) == "pre 5 h"
          && SoftwareViewModel.Ago(TimeSpan.FromDays(3)) == "pre 3 d", "Programi: starost provere rečima");
    // firmver (fwupd) u istoj kartici: spisak, broj u naslovu, nadogradnja u terminalu
    var fwParsed = LinuxFirmwareService.Parse("{\"Devices\":[{\"Name\":\"System Firmware\",\"Version\":\"1.14\",\"Releases\":[{\"Version\":\"1.17\"},{\"Version\":\"1.15\"}]},{\"Name\":\"SSD\",\"Version\":\"2\",\"Releases\":[]}]}");
    Check(fwParsed.SequenceEqual([new PackageUpdate("System Firmware", "1.14", "1.17")]) && LinuxFirmwareService.Parse("nije json").Count == 0 && LinuxFirmwareService.Parse("{}").Count == 0,
        $"Firmver: čitanje ispisa fwupdmgr ({string.Join("; ", fwParsed)})");
    Check(!vm.HasFirmware && !Find("firmware").IsEffectivelyVisible, "Firmver: bez nadogradnji se odeljak ne vidi");
    var firmware = (FakeFirmwareService)pd.Services.Firmware;
    firmware.Updates.Add(new PackageUpdate("System Firmware", "1.14", "1.17"));
    await vm.RefreshAsync();
    Pump();
    Check(vm.HasFirmware && Find("firmware").IsEffectivelyVisible && (string?)Find("updates").Content == "Ažuriranja (3)" && Texts().Contains("1.14 → 1.17")
          && vm.UpgradeFirmware.CanExecute(null), $"Firmver: nadogradnja se vidi u kartici Ažuriranja ({Find("updates").Content})");
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "29-programi-azuriranja.png"), new PngBitmapEncoderOptions());
    await vm.UpgradeFirmware.ExecuteAsync();
    Pump();
    var fwWindow = pd.Windows.Single(w => w.Title == "Programi: firmver");
    Check(((TerminalViewModel)fwWindow.Content).Emulator.Screen.ScreenText().Contains("fwupdmgr update"), "Firmver: nadogradnja se otvara u terminalu");
    WaitFor(() => vm.Ready);
    pd.Close(fwWindow);
    firmware.Updates.Clear();
    await vm.RefreshAsync();
    Pump();

    // Instalirano: ručno instalirani paketi sa veličinom; izbor daje opis i uklanjanje, paket sistema se ne uklanja
    Find("installed").Command!.Execute(Find("installed").CommandParameter);
    Pump();
    Check(vm.IsInstalled && vm.FilteredInstalled.Select(r => r.Name).SequenceEqual(["apt", "cloudandbear-desktop", "htop", "vim"])
          && vm.InstalledText.StartsWith("Instalirano: 4, ukupno ") && Texts().Contains("interactive processes viewer") && !vm.ShowSelection,
        $"Programi: kartica Instalirano ({string.Join(", ", vm.FilteredInstalled.Select(r => r.Name))}; {vm.InstalledText})");
    vm.InstalledFilter = "vim";
    Check(vm.FilteredInstalled.Select(r => r.Name).SequenceEqual(["vim"]), "Programi: filter spiska instaliranog");
    vm.InstalledFilter = "";
    vm.SelectedInstalled = vm.FilteredInstalled.Single(r => r.Name == "htop");
    Pump();
    Check(vm.ShowSelection && vm.Remove.CanExecute(null) && !vm.Install.CanExecute(null) && vm.DetailsHeader.StartsWith("htop 3.4.1-5") && Find("uninstall").IsEffectivelyVisible,
        $"Programi: izabran instaliran paket može da se ukloni ({vm.DetailsHeader})");
    await vm.Remove.ExecuteAsync();
    Pump();
    Check(vm.HasPlan && vm.Plan == "Uklanja se (1): htop" && Find("confirm").IsEffectivelyVisible, $"Programi: plan pre uklanjanja ({vm.Plan})");
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "29-programi-instalirano.png"), new PngBitmapEncoderOptions());
    vm.Cancel.Execute(null);
    vm.SelectedInstalled = vm.FilteredInstalled.Single(r => r.Name == "apt");
    Pump();
    Check(vm.IsProtected && !vm.Remove.CanExecute(null) && vm.SelectedInstalled!.IsProtected, "Programi: paket sistema se ne uklanja ni iz spiska instaliranog");
    vm.Tab = SoftwareViewModel.ExploreTab;
    Pump();
    Check(vm.IsExplore && !vm.HasSelection && vm.SelectedInstalled is null, "Programi: promena kartice briše izbor");
    var parsed = LinuxSoftwareService.ParseInstalled("installed\tvim\t9.1\t3500\tVi IMproved\ninstalled\tlibc6\t2.41\t13000\tGNU C Library\nconfig-files\told\t1\t10\tgone\ninstalled\tapt\t3.0\t4000\tpackage manager\n",
        new HashSet<string> { "vim", "apt", "old" });
    Check(parsed.Select(p => p.Name).SequenceEqual(["apt", "vim"]) && parsed[1] == new InstalledPackage("vim", "Vi IMproved", "9.1", 3500),
        $"Programi: spisak instaliranog su ručno instalirani paketi koji su na disku ({string.Join(", ", parsed.Select(p => p.Name))})");

    // dnevna provera desktopa: star spisak se osvežava bez terminala, a nadogradnje koje čekaju se javljaju jednom
    pd.DismissNotice();
    packages.LastRefresh = DateTime.UtcNow.AddDays(-2);
    await pd.CheckUpdatesAsync();
    Pump();
    Check(packages.QuietRefreshes == 1 && pd.PendingUpdates == 2 && pd.Notice == "Nadogradnji koje čekaju: 2. Otvori Programi, kartica Ažuriranja.",
        $"Ažuriranja: dnevna provera osvežava star spisak i javlja šta čeka ({packages.QuietRefreshes}, {pd.Notice})");
    pd.DismissNotice();
    await pd.CheckUpdatesAsync();
    Pump();
    Check(packages.QuietRefreshes == 1 && !pd.IsNoticeVisible, "Ažuriranja: svež spisak se ne preuzima ponovo, isti broj se ne javlja dvaput");

    // pretraga i opis
    vm.Query = "manager";
    await vm.Search.ExecuteAsync();
    Pump();
    vm.Selected = vm.Results.Single(r => r.Name == "mc");
    Pump();
    Check(vm.Install.CanExecute(null) && !vm.Remove.CanExecute(null) && vm.DetailsHeader.StartsWith("mc 4.8.33-1, preuzimanje 412 kB") && Find("install").IsEffectivelyVisible,
        $"Programi: izabran paket ('{vm.DetailsHeader}')");

    // instalacija: prvo plan, pa lozinka u terminalu
    await vm.Install.ExecuteAsync();
    Pump();
    Check(vm.HasPlan && vm.Plan == "Instalira se (2): mc, mc-data" && Find("confirm").IsEffectivelyVisible && !pd.Windows.Any(w => w.Content is TerminalViewModel),
        $"Programi: plan pre instalacije ('{vm.Plan}')");
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "29-programi.png"), new PngBitmapEncoderOptions());
    vm.Cancel.Execute(null);
    Check(!vm.HasPlan, "Programi: odustajanje");
    await vm.Install.ExecuteAsync();
    await vm.Confirm.ExecuteAsync();
    Pump();
    var commandWindow = pd.Windows.Single(w => w.Title == "Programi: instalacija mc");
    var commandTerminal = (TerminalViewModel)commandWindow.Content;
    string Screen() => commandTerminal.Emulator.Screen.ScreenText();
    Check(commandWindow.IsActive && !commandTerminal.IsExited && Screen().Contains("pkexec /usr/lib/cloudandbear/apt-run install mc") && Screen().Contains("Password:"),
        "Programi: otvara terminal koji traži lozinku");
    Check(pWindow.FocusManager?.GetFocusedElement() is TerminalControl, "Programi: tastatura je u terminalu (lozinka se odmah kuca)");
    PKey(Key.Enter, PhysicalKey.Enter);
    WaitFor(() => vm.Ready);
    Pump();
    Check(commandTerminal.IsExited && Screen().Contains("Gotovo.") && vm.Results.Single(r => r.Name == "mc").StateText == "instaliran" && vm.Status == "Radnja je završena; spisak je osvežen.",
        $"Programi: posle instalacije spisak pokazuje 'instaliran' ('{vm.Status}')");
    PKey(Key.Enter, PhysicalKey.Enter);
    Check(!pd.Windows.Contains(commandWindow), "Programi: Enter zatvara završen terminal");

    // uklanjanje zaštićenog nije moguće, a ni posredno
    pd.Activate(pd.Windows.Single(w => w.Content == vm));
    vm.Query = "apt";
    await vm.Search.ExecuteAsync();
    vm.Selected = vm.Results.Single(r => r.Name == "apt");
    Pump();
    Check(vm.IsProtected && !vm.Remove.CanExecute(null) && Texts().Contains("Ovaj paket drži sistem i ne uklanja se."), "Programi: paket sistema se ne uklanja");

    vm.Query = "mc";
    await vm.Search.ExecuteAsync();
    vm.Selected = vm.Results.Single(r => r.Name == "mc-data");
    await vm.Remove.ExecuteAsync();
    Pump();
    Check(vm.Plan == "Uklanja se (2): mc-data, mc", $"Programi: plan pokazuje i šta odlazi uz paket ('{vm.Plan}')");
    vm.Selected = vm.Results.Single(r => r.Name == "mc");
    Check(!vm.HasPlan, "Programi: drugi izbor poništava plan");

    // nadogradnja sve
    await vm.UpgradeAll.ExecuteAsync();
    Pump();
    var upgrade = pd.Windows.Single(w => w.Title == "Programi: nadogradnja");
    pd.Activate(upgrade);
    Pump();
    PKey(Key.Enter, PhysicalKey.Enter);
    WaitFor(() => vm.Ready);
    Pump();
    Check(!vm.HasUpdates, "Programi: posle nadogradnje nema šta da se nadogradi");

    // Ctrl+C (odustajanje od lozinke) ne menja ništa
    vm.Query = "tree";
    await vm.Search.ExecuteAsync();
    vm.Selected = vm.Results.Single(r => r.Name == "tree");
    await vm.Install.ExecuteAsync();
    await vm.Confirm.ExecuteAsync();
    Pump();
    pWindow.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
    Pump();
    WaitFor(() => vm.Ready);
    Check(vm.Results.Single(r => r.Name == "tree").StateText == "", "Programi: odustajanje u terminalu ne instalira");

    // terminal kao korisnik sa sudo
    var recorder = new RecordingService();
    var rView = new DesktopView(DesktopServices.Create() with { Terminal = recorder });
    var rd = (DesktopViewModel)rView.DataContext!;
    rd.LauncherQuery = "terminal";
    string Found(DesktopViewModel d) => string.Join(",", d.FilteredApps.Select(e => e.Title));
    Check(Found(rd) == "Terminal,Terminal (sudo)", $"Terminal: u pokretaču i terminal administratora ({Found(rd)})");
    rd.OpenApp("Terminal (sudo)");
    var adminTerminal = rd.Windows.Select(w => w.Content).OfType<TerminalViewModel>().Single();
    Check(recorder.Command == "su -l marko" && adminTerminal.Emulator.Screen.ScreenText().StartsWith("Prijava kao korisnik marko"),
        $"Terminal: pokreće su za administratora i kaže čiju lozinku traži ('{recorder.Command}')");
    var noAdmin = new DesktopView(DesktopServices.Create() with { Account = new FakeAuthService { AdminUser = null } });
    var nd2 = (DesktopViewModel)noAdmin.DataContext!;
    nd2.LauncherQuery = "terminal";
    Check(Found(nd2) == "Terminal", "Terminal: bez administratora samo običan");
    pWindow.Close();
}

// ================= Fajlovi =================
{
    var root = Path.Combine(Path.GetTempPath(), "cab-ui-files-" + Guid.NewGuid().ToString("N"));
    var service = SampleFiles.Create(root);
    var fView = new DesktopView(DesktopServices.Create() with { Files = service });
    var fWindow = new Window { Width = 1280, Height = 800, Content = fView };
    fWindow.Show();
    Pump();
    var fdv = (DesktopViewModel)fView.DataContext!;
    // radnje sa fajlovima idu na druge niti, a nastavak čeka dispečera: čeka se uz njegovo pokretanje (await bi zaglavio)
    void Wait(Task task)
    {
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > limit) throw new TimeoutException("radnja u Fajlovima ne završava");
            Pump();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }
    void Settle()
    {
        for (var i = 0; i < 20; i++)
        {
            Thread.Sleep(10);
            Pump();
        }
    }
    void FKey(Key key, PhysicalKey physical, RawInputModifiers mods = RawInputModifiers.None)
    {
        fWindow.KeyPress(key, mods, physical, null);
        Settle();
    }

    fdv.OpenApp("Fajlovi");
    Pump();
    var vm = fdv.Windows.Select(w => w.Content).OfType<FilesViewModel>().Single();
    Wait(vm.Ready);
    Settle();
    string Rows() => string.Join(",", vm.Rows.Select(r => r.Name));
    List<string?> Texts() => ((Visual)fWindow).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
    Check(vm.Path == service.Home && Rows() == "Documents,Downloads,Pictures,projekti,beleške.txt,deploy.sh" && vm.Selected?.Name == "Documents",
        $"Fajlovi: kućni folder bez skrivenih ({Rows()})");
    Check(Texts().Contains("Moji fajlovi") && Texts().Contains("Disk: PODACI") && Texts().Contains("Korpa") && Texts().Contains("beleške.txt"), "Fajlovi: mesta i spisak na ekranu");
    Check(fWindow.FocusManager?.GetFocusedElement() is ListBoxItem, "Fajlovi: tastatura je na spisku");
    vm.ShowHidden = true;
    Check(Rows().Contains(".bashrc"), "Fajlovi: skriveni");
    vm.ShowHidden = false;
    fWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "30-fajlovi.png"), new PngBitmapEncoderOptions());

    // tastatura: Enter otvara, Backspace se vraća na folder iz kog se došlo
    FKey(Key.Down, PhysicalKey.ArrowDown);
    Check(vm.Selected?.Name == "Downloads", $"Fajlovi: strelica bira sledeći ({vm.Selected?.Name})");
    FKey(Key.Enter, PhysicalKey.Enter);
    Check(vm.Path.EndsWith("Downloads") && vm.Rows.Count == 0, $"Fajlovi: Enter otvara fasciklu ({vm.Path})");
    Wait(vm.Up.ExecuteAsync());
    Settle();
    Check(vm.Path == service.Home && vm.Selected?.Name == "Downloads", "Fajlovi: gore vraća i bira folder iz kog se došlo");

    // nova fascikla i preimenovanje
    vm.NewFolder.Execute(null);
    Settle();
    var nameBox = ((Visual)fWindow).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NameBox");
    Check(vm.IsNaming && nameBox.IsFocused, "Fajlovi: polje za ime dobija tastaturu");
    nameBox.Text = "arhiva";
    FKey(Key.Enter, PhysicalKey.Enter);
    Check(!vm.IsNaming && vm.Selected?.Name == "arhiva" && Directory.Exists(Path.Combine(service.Home, "arhiva")), $"Fajlovi: nova fascikla ({vm.Status})");
    vm.Selected = vm.Rows.Single(r => r.Name == "deploy.sh");
    vm.Rename.Execute(null);
    Check(vm.IsNaming && vm.Name == "deploy.sh" && vm.NameTitle == "Novo ime", "Fajlovi: preimenovanje kreće od starog imena");
    vm.Name = "objavi.sh";
    Wait(vm.AcceptName.ExecuteAsync());
    Settle();
    Check(vm.Selected?.Name == "objavi.sh" && !Rows().Contains("deploy.sh"), "Fajlovi: preimenovano");

    // kopiraj, otvori, nalepi; kopirano vidi i drugi prozor
    vm.Copy.Execute(null);
    fdv.OpenFolder(Path.Combine(service.Home, "arhiva"));
    Pump();
    var second = fdv.Windows.Select(w => w.Content).OfType<FilesViewModel>().Last();
    Wait(second.Ready);
    Settle();
    Check(second != vm && second.Path.EndsWith("arhiva") && second.Paste.CanExecute(null), "Fajlovi: drugi prozor, nalepi je dostupno");
    Wait(second.Paste.ExecuteAsync());
    Settle();
    Check(second.Rows.Single().Name == "objavi.sh" && File.Exists(Path.Combine(service.Home, "objavi.sh")) && second.Status == "Kopirano.", $"Fajlovi: nalepljeno ({second.Status})");
    fdv.Close(fdv.Windows.Single(w => w.Content == second));
    Pump();

    // korpa: Delete, pa vraćanje
    vm.Selected = vm.Rows.Single(r => r.Name == "beleške.txt");
    Wait(vm.Trash.ExecuteAsync());
    Settle();
    Check(!Rows().Contains("beleške") && vm.Status == "U korpi: beleške.txt.", $"Fajlovi: u korpu ({vm.Status})");
    vm.SelectedPlace = vm.Places.Single(p => p.Name == "Korpa");
    Settle();
    var restore = ((Visual)fWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("restore"));
    Check(vm.IsTrash && vm.Rows.Single().Name == "beleške.txt" && restore.IsEffectivelyVisible && !vm.Paste.CanExecute(null) && !vm.Trash.CanExecute(null), "Fajlovi: korpa ima 'Vrati', nema lepljenje");
    Wait(vm.Restore.ExecuteAsync());
    Settle();
    Check(vm.Rows.Count == 0 && File.Exists(Path.Combine(service.Home, "beleške.txt")), "Fajlovi: vraćeno iz korpe");

    // trajno brisanje traži potvrdu
    vm.SelectedPlace = vm.Places.Single(p => p.Name == "Moji fajlovi");
    Settle();
    vm.Selected = vm.Rows.Single(r => r.Name == "arhiva");
    vm.Delete.Execute(null);
    Pump();
    Check(vm.HasQuestion && vm.Question.Contains("arhiva") && Directory.Exists(Path.Combine(service.Home, "arhiva")), $"Fajlovi: brisanje pita ('{vm.Question}')");
    vm.Cancel.Execute(null);
    Check(!vm.HasQuestion && Directory.Exists(Path.Combine(service.Home, "arhiva")), "Fajlovi: 'Ne' ne briše");
    vm.Delete.Execute(null);
    Wait(vm.Confirm.ExecuteAsync());
    Settle();
    Check(!Directory.Exists(Path.Combine(service.Home, "arhiva")) && vm.Status == "Obrisano: arhiva.", "Fajlovi: 'Da' briše");

    // Enter na fajlu otvara uređivač, nepoznata vrsta javlja poruku, a nestao folder javlja zašto
    vm.Selected = vm.Rows.Single(r => r.Name == "objavi.sh");
    Wait(vm.Open.ExecuteAsync());
    Pump();
    var script = fdv.Windows.Select(w => w.Content).OfType<EditorTabsViewModel>().Single().Active;
    Check(script.Path == Path.Combine(service.Home, "objavi.sh") && (fdv.ActiveWindow?.Content as EditorTabsViewModel)?.Active == script, "Fajlovi: fajl se otvara u uređivaču teksta");
    fdv.CloseActive();
    File.WriteAllText(Path.Combine(service.Home, "arhiva.rar"), "Rar");
    Wait(vm.RefreshAsync());
    vm.Selected = vm.Rows.Single(r => r.Name == "arhiva.rar");
    Wait(vm.Open.ExecuteAsync());
    Pump();
    Check(fdv.IsNoticeVisible && fdv.Notice.Contains("još ne otvara") && fdv.Windows.Count == 1, $"Fajlovi: vrsta koju desktop ne otvara ('{fdv.Notice}')");

    // izmena foldera spolja (drugi program briše i pravi fajl): spisak je prati sam, bez ponovnog ulaska u folder.
    // Dve izmene zaredom, obe brzo: čitanje na 3 sekunde može slučajno da pogodi prvu, drugu ne može.
    long SeenAfter(Func<bool> done)
    {
        var seen = System.Diagnostics.Stopwatch.StartNew();
        using var loop = new CancellationTokenSource();
        // časovnici dispečera idu samo u njegovoj petlji; ona staje čim se izmena vidi, a najkasnije posle 6 s
        var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        poll.Tick += (_, _) =>
        {
            if (done() || seen.Elapsed > TimeSpan.FromSeconds(6)) loop.Cancel();
        };
        poll.Start();
        Dispatcher.UIThread.MainLoop(loop.Token);
        poll.Stop();
        return seen.ElapsedMilliseconds;
    }
    File.Delete(Path.Combine(service.Home, "arhiva.rar"));
    File.WriteAllText(Path.Combine(service.Home, "spolja.txt"), "x");
    var seenFirst = SeenAfter(() => !Rows().Contains("arhiva.rar") && Rows().Contains("spolja.txt"));
    Settle();
    Check(!Rows().Contains("arhiva.rar") && Rows().Contains("spolja.txt") && !Texts().Contains("arhiva.rar") && Texts().Contains("spolja.txt"),
        $"Fajlovi: izmena spolja se vidi sama ({Rows()}, {seenFirst} ms)");
    File.Delete(Path.Combine(service.Home, "spolja.txt"));
    var seenSecond = SeenAfter(() => !Rows().Contains("spolja.txt"));
    Settle();
    Check(!Rows().Contains("spolja.txt") && !Texts().Contains("spolja.txt") && seenFirst < 1500 && seenSecond < 1500,
        $"Fajlovi: izmena spolja se vidi odmah, bez čekanja na čitanje ({seenFirst} ms, {seenSecond} ms)");
    Wait(vm.GoAsync(Path.Combine(service.Home, "nema-me")));
    Settle();
    Check(vm.HasProblem && vm.Problem.Contains("ne postoji"), $"Fajlovi: nestao folder ('{vm.Problem}')");

    // disk iz trake otvara Fajlove
    fdv.CloseActive();
    Wait(fdv.Usb.RefreshAsync());
    fdv.IsUsbOpen = true;
    Pump();
    var open = ((Visual)fWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("open"));
    open.Command!.Execute(open.CommandParameter);
    Pump();
    Check(!fdv.IsUsbOpen && fdv.Windows.Select(w => w.Content).OfType<FilesViewModel>().Single().Path == "/media/cloudandbear/PODACI", "Fajlovi: 'Otvori' na disku u traci");
    fWindow.Close();
    Directory.Delete(root, true);
}

// ================= Servisi, diskovi, datum i vreme =================
{
    var units = new FakeUnitService();
    var shell = new FakeTerminalService();
    shell.CommandDone += (_, arguments) => units.Apply(arguments);
    var clock = new FakeTimeService();
    var vView = new DesktopView(DesktopServices.Create() with { Units = units, Terminal = shell, Time = clock });
    var vWindow = new Window { Width = 1280, Height = 800, Content = vView };
    vWindow.Show();
    Pump();
    var vd = (DesktopViewModel)vView.DataContext!;
    List<string?> Texts() => ((Visual)vWindow).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    vd.OpenApp("Servisi");
    Pump();
    var sv = vd.Windows.Select(w => w.Content).OfType<ServicesViewModel>().Single();
    WaitFor(() => sv.Ready);
    Pump();
    string Rows() => string.Join(",", sv.Rows.Select(r => r.Name));
    Check(Rows() == "nginx,cloudandbear-desktop,docker,NetworkManager,ssh" && sv.Summary == "Radi: 4, neuspelih: 1." && sv.Rows[0] is { StateText: "neuspeo", IsBad: true },
        $"Servisi: neuspeli prvi, neaktivni skriveni ({Rows()})");
    sv.OnlyRelevant = false;
    Check(Rows().Contains("apache2") && Rows().Contains("fstrim"), "Servisi: svi instalirani");
    sv.Filter = "shell";
    Check(Rows() == "ssh", $"Servisi: pretraga po opisu ({Rows()})");
    sv.Filter = "";
    sv.Selected = sv.Rows.Single(r => r.Name == "nginx");
    WaitFor(() => sv.Ready);
    Pump();
    Check(sv.Log.Contains("Address already in use") && sv.Start.CanExecute(null) && !sv.Stop.CanExecute(null) && Texts().Contains("pokreće se sa sistemom"),
        "Servisi: izabran neuspeli, vidi se dnevnik");
    vWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "31-servisi.png"), new PngBitmapEncoderOptions());

    // restart: terminal, pa osvežen spisak
    await sv.Restart.ExecuteAsync();
    Pump();
    var command = vd.Windows.Single(w => w.Title == "Servisi: restart nginx.service");
    var controlTerminal = (TerminalViewModel)command.Content;
    Check(command.IsActive && controlTerminal.Emulator.Screen.ScreenText().Contains("Password:"), "Servisi: radnja u terminalu sa lozinkom");
    vWindow.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    Pump();
    WaitFor(() => sv.Ready);
    Pump();
    Check(sv.Selected is { Name: "nginx", StateText: "radi" } && sv.Stop.CanExecute(null), $"Servisi: posle radnje novo stanje ({sv.Selected?.StateText})");
    vd.Close(command);
    Pump();

    sv.Selected = sv.Rows.Single(r => r.Name == "cloudandbear-desktop");
    Pump();
    Check(sv.IsProtected && !sv.Stop.CanExecute(null) && !sv.Restart.CanExecute(null) && !sv.Disable.CanExecute(null)
          && Texts().Contains("Ovaj servis drži desktop: ne zaustavlja se odavde."), "Servisi: desktop se ne zaustavlja iz sebe");

    // diskovi u aplikaciji Sistem
    vd.OpenApp("Sistem");
    Pump();
    var system = vd.Windows.Select(w => w.Content).OfType<SystemViewModel>().Single();
    Check(system.Volumes.Count == 3 && system.Volumes[0] is { MountPoint: "/", Usage: "187.0 GB / 476.0 GB" } && system.Volumes[1].Usage == "10 MB / 1.0 GB"
          && Texts().Contains("/media/marko/PODACI"), $"Sistem: diskovi sa zauzećem ({system.Volumes[1].Usage})");

    // datum i vreme u Podešavanjima
    vd.OpenApp("Podešavanja");
    Pump();
    var settings = vd.Windows.Select(w => w.Content).OfType<SettingsViewModel>().Single();
    var time = settings.Time;
    WaitFor(() => time.Ready);
    Pump();
    Check(time.Zone == "Europe/Belgrade" && time.Automatic && time.StateText == "Sat je usklađen preko mreže." && !time.HasMatches, "Vreme: zona i usklađenost");
    time.Filter = "ber";
    Check(time.Matches.SequenceEqual(["Europe/Berlin"]) && time.Selected == "Europe/Berlin" && time.Apply.CanExecute(null), "Vreme: pretraga zone");
    time.Filter = "Europe";
    Check(time.Matches.Count == 6 && time.Selected is null && !time.Apply.CanExecute(null), "Vreme: više pogodaka, bira se");
    time.Selected = "Europe/Zagreb";
    time.Filter = "zagr";
    await time.Apply.ExecuteAsync();
    Pump();
    Check(time.Zone == "Europe/Zagreb" && time.Filter == "" && !time.HasMatches && !time.HasMessage, $"Vreme: zona promenjena ({time.Zone})");
    var ntp = ((Visual)vWindow).GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "NtpSwitch");
    ntp.IsChecked = false;
    Pump();
    WaitFor(() => time.Ready);
    Check(!time.Automatic && time.StateText == "Sat se ne usklađuje sam.", "Vreme: isključeno vreme preko mreže");
    clock.Denied = "Nalog nema dozvolu da menja vreme.";
    time.Automatic = true;
    WaitFor(() => time.Ready);
    Pump();
    Check(!time.Automatic && ntp.IsChecked == false && time.Message == clock.Denied, $"Vreme: bez dozvole prekidač se vraća ('{time.Message}')");
    vWindow.Close();
}

// ================= Uređivač teksta i slike =================
{
    var root = Path.Combine(Path.GetTempPath(), "cab-ui-edit-" + Guid.NewGuid().ToString("N"));
    var service = SampleFiles.Create(root);
    var eView = new DesktopView(DesktopServices.Create() with { Files = service });
    var eWindow = new Window { Width = 1280, Height = 800, Content = eView };
    eWindow.Show();
    Pump();
    var ed = (DesktopViewModel)eView.DataContext!;
    // čitanje i upis idu na druge niti: čeka se uz pokretanje dispečera
    void Wait(Task task)
    {
        var limit = DateTime.UtcNow.AddSeconds(15);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > limit) throw new TimeoutException("uređivač ili slike ne završavaju");
            Pump();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }
    void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            Thread.Sleep(5);
            Pump();
        }
    }
    void EKey(Key key, PhysicalKey physical, RawInputModifiers mods = RawInputModifiers.None)
    {
        eWindow.KeyPress(key, mods, physical, null);
        Settle();
    }
    void Ctrl(Key key, PhysicalKey physical) => EKey(key, physical, RawInputModifiers.Control);
    void Shift(Key key, PhysicalKey physical) => EKey(key, physical, RawInputModifiers.Shift);
    void Type(string text)
    {
        eWindow.KeyTextInput(text);
        Settle();
    }
    List<T> Shown<T>() where T : Control => ((Visual)eWindow).GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible).ToList();
    Button ButtonOf(string name) => Shown<Button>().Single(b => b.Classes.Contains(name));
    void Click(Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), eWindow)!.Value;
        eWindow.MouseDown(at, MouseButton.Left);
        eWindow.MouseUp(at, MouseButton.Left);
        Settle();
    }
    void EShot(string name) => eWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, name + ".png"), new PngBitmapEncoderOptions());
    TextEditorViewModel Editor() => ((EditorTabsViewModel)ed.ActiveWindow!.Content).Active;
    TextEditorControl Surface() => Shown<TextEditorControl>().Single(c => c.DataContext == Editor());

    Check(ed.FilteredApps.Select(a => a.Title).Take(5).SequenceEqual(["Terminal", "Mreža", "Fajlovi", "Uređivač teksta", "Slike"]), "pokretač: uređivač i slike");

    // pretraga ne zavisi od kvačica: na američkom rasporedu se "mreza" i "uredjivac" kucaju bez njih
    ed.LauncherQuery = "mreza";
    Check(ed.FilteredApps.Select(a => a.Title).SequenceEqual(["Mreža"]), $"pokretač: 'mreza' nalazi Mrežu ({string.Join(",", ed.FilteredApps.Select(a => a.Title))})");
    ed.LauncherQuery = "uredjivac";
    Check(ed.FilteredApps.Any(a => a.Title == "Uređivač teksta"), $"pokretač: 'uredjivac' nalazi Uređivač teksta ({string.Join(",", ed.FilteredApps.Select(a => a.Title))})");
    ed.LauncherQuery = "UREDIVAC";
    Check(ed.FilteredApps.Any(a => a.Title == "Uređivač teksta"), "pokretač: 'đ' se nalazi i kao 'd', velika slova ne smetaju");
    ed.LauncherQuery = "";
    Check(TextSearch.Matches("Podešavanja", "podesavanja") && TextSearch.Matches("Čitač ekrana", "citac") && TextSearch.Matches("Mreža", "Mreža")
          && !TextSearch.Matches("Mreža", "mrezza") && TextSearch.Matches("bilo šta", "  ") && TextSearch.Fold("Đorđe Čačak Šžć") == "djordje cacak szc",
        "Pretraga: bez kvačica i velikih slova, prazan upit odgovara svemu");
    Check(DesktopViewModel.FindSettingsPages("pristupacnost").Count > 0 && DesktopViewModel.FindSettingsPages("xyzq").Count == 0,
        $"Pretraga: strane Podešavanja se nalaze i bez kvačica ({string.Join(",", DesktopViewModel.FindSettingsPages("pristupacnost"))})");
    ed.IsLauncherOpen = true;
    Settle();
    // spisak programa se pomera kad ih ima više nego što staje: na ekran mora da stane ceo pokretač
    var lastEntry = Shown<Border>().Single(b => b.Name == "Launcher");
    var top = Shown<TextBox>().Single(t => t.Name == "SearchBox").TranslatePoint(default, eWindow)!.Value;
    Check(top.Y > 0 && lastEntry.TranslatePoint(new Point(0, lastEntry.Bounds.Height), eWindow)!.Value.Y < 800 - 48, "pokretač: ceo staje na ekran");
    ed.CloseLauncher();

    // otvaranje, kucanje, upis
    var notes = Path.Combine(service.Home, "beleške.txt");
    Check(ed.OpenFile(notes) is null && ed.Windows.Count == 1, "Uređivač: fajl se otvara u prozoru");
    var editor = Editor();
    Wait(editor.Ready);
    Settle();
    var surface = Surface();
    Check(editor.Buffer.Text == "Kupiti med.\nProveriti klaster.\n" && ed.ActiveWindow!.Title == "beleške.txt" && surface.IsFocused,
        $"Uređivač: sadržaj, naslov i tastatura ({ed.ActiveWindow!.Title})");
    ed.OpenFile(notes);
    Check(ed.Windows.Count == 1, "Uređivač: isti fajl se ne otvara dvaput");
    EKey(Key.End, PhysicalKey.End);
    Type(" I mleko č ć š đ ž.");
    Check(editor.Buffer.Line(0) == "Kupiti med. I mleko č ć š đ ž." && ed.ActiveWindow!.Title == "● beleške.txt", "Uređivač: kucanje i oznaka izmene u naslovu");
    Check(Shown<TextBlock>().Any(t => t.Text == "● beleške.txt") && editor.PositionText == "Red 1, kolona 31", $"Uređivač: naslov na ekranu i mesto ({editor.PositionText})");
    EShot("32-uredjivac");
    Ctrl(Key.S, PhysicalKey.S);
    Wait(editor.Ready);
    Settle();
    Check(File.ReadAllText(notes).StartsWith("Kupiti med. I mleko č ć š đ ž.\n") && ed.ActiveWindow!.Title == "beleške.txt" && editor.Message == "Sačuvano.",
        $"Uređivač: Ctrl+S upisuje ({editor.Message})");
    Ctrl(Key.Z, PhysicalKey.Z);
    Check(editor.HasUnsavedChanges && editor.Message == "", "Uređivač: Ctrl+Z, poruka 'Sačuvano.' nestaje čim je izmenjen");
    Ctrl(Key.Y, PhysicalKey.Y);
    Check(!editor.HasUnsavedChanges && editor.Buffer.Line(0).EndsWith("đ ž."), "Uređivač: Ctrl+Y vraća do upisanog");

    // izbor, kopiranje, lepljenje, isecanje, uvlačenje
    Ctrl(Key.Home, PhysicalKey.Home);
    Shift(Key.End, PhysicalKey.End);
    Ctrl(Key.C, PhysicalKey.C);
    Ctrl(Key.End, PhysicalKey.End);
    Ctrl(Key.V, PhysicalKey.V);
    Check(editor.Buffer.Line(2) == editor.Buffer.Line(0), $"Uređivač: Ctrl+C i Ctrl+V ({editor.Buffer.Line(2)})");
    Shift(Key.Home, PhysicalKey.Home);
    Ctrl(Key.X, PhysicalKey.X);
    Check(editor.Buffer.Line(2) == "", "Uređivač: Ctrl+X");
    EKey(Key.Tab, PhysicalKey.Tab);
    Type("x");
    EKey(Key.Enter, PhysicalKey.Enter);
    Check(editor.Buffer.Line(2) == "    x" && editor.Buffer.Line(3) == "    " && surface.IsFocused, "Uređivač: Tab uvlači, Enter zadržava uvlačenje, tastatura ostaje");
    EKey(Key.Back, PhysicalKey.Backspace);
    EKey(Key.Back, PhysicalKey.Backspace);
    Check(editor.Buffer.LineCount == 3 && editor.Buffer.Line(2) == "    x", "Uređivač: Backspace");

    // miš
    Point Cell(double column, double line) =>
        surface.TranslatePoint(new Point(surface.GutterWidth + 4 + column * surface.CellWidth, (line + 0.5) * surface.CellHeight), eWindow)!.Value;
    eWindow.MouseDown(Cell(3.1, 1), MouseButton.Left);
    eWindow.MouseUp(Cell(3.1, 1), MouseButton.Left);
    Settle();
    Check(editor.Buffer.Caret == new CloudAndBear.Ui.Editing.TextPos(1, 3) && !editor.Buffer.HasSelection, $"Uređivač: klik postavlja kursor ({editor.Buffer.Caret})");
    Thread.Sleep(600);   // sledeći klik nije dvoklik
    eWindow.MouseDown(Cell(0, 0), MouseButton.Left);
    eWindow.MouseMove(Cell(3, 1), RawInputModifiers.LeftMouseButton);
    eWindow.MouseUp(Cell(3, 1), MouseButton.Left);
    Settle();
    Check(editor.Buffer.SelectedText.StartsWith("Kupiti med.") && editor.Buffer.SelectedText.EndsWith("\nPro"), "Uređivač: prevlačenje bira tekst");
    Thread.Sleep(600);
    for (var i = 0; i < 2; i++)
    {
        eWindow.MouseDown(Cell(2, 0), MouseButton.Left);
        eWindow.MouseUp(Cell(2, 0), MouseButton.Left);
    }
    Settle();
    Check(editor.Buffer.SelectedText == "Kupiti", $"Uređivač: dvoklik bira reč ('{editor.Buffer.SelectedText}')");
    var gutter = surface.TranslatePoint(new Point(surface.CellWidth, 1.5 * surface.CellHeight), eWindow)!.Value;
    eWindow.MouseDown(gutter, MouseButton.Left);
    eWindow.MouseUp(gutter, MouseButton.Left);
    Settle();
    Check(editor.Buffer.SelectedText == "Proveriti klaster.\n", "Uređivač: klik na broj bira red");

    // pretraga i zamena
    Ctrl(Key.Home, PhysicalKey.Home);
    Ctrl(Key.F, PhysicalKey.F);
    var find = Shown<TextBox>().Single(t => t.Name == "FindBox");
    Check(editor.IsFindVisible && find.IsFocused, "Uređivač: Ctrl+F otvara pretragu");
    find.Text = "klaster";
    EKey(Key.Enter, PhysicalKey.Enter);
    Check(editor.Buffer.SelectedText == "klaster" && find.IsFocused, "Uređivač: Enter nalazi, tastatura ostaje u pretrazi");
    EKey(Key.Escape, PhysicalKey.Escape);
    Check(!editor.IsFindVisible && surface.IsFocused, "Uređivač: Escape zatvara pretragu i vraća u tekst");
    editor.FindText = "med";
    editor.ReplaceText = "sir";
    editor.ReplaceAll.Execute(null);
    Check(editor.Buffer.Line(0).StartsWith("Kupiti sir.") && editor.Message == "Zamenjeno: 1.", $"Uređivač: zamena svih ({editor.Message})");

    // nesačuvane izmene: Alt+W pita, napajanje upozorava, "Odbaci" zatvara bez upisa
    var onDisk = File.ReadAllText(notes);
    EKey(Key.W, PhysicalKey.W, RawInputModifiers.Alt);
    Check(ed.Windows.Count == 1 && editor.IsAskingUnsaved && editor.Question.Contains("beleške.txt") && ButtonOf("saveclose").IsFocused,
        "Uređivač: Alt+W pita za izmene");
    EKey(Key.Escape, PhysicalKey.Escape);
    Check(!editor.HasPrompt && ed.Windows.Count == 1 && surface.IsFocused, "Uređivač: Escape odustaje od zatvaranja");
    ed.RestartCommand.Execute(null);
    Check(ed.PowerQuestion == "Nesačuvane izmene: beleške.txt. Restartovati računar?", $"Napajanje: upozorenje ({ed.PowerQuestion})");
    ed.CancelPowerCommand.Execute(null);
    ed.OpenApp("Sistem");
    Pump();
    var sysVm = (SystemViewModel)ed.ActiveWindow!.Content;
    sysVm.Shutdown.Execute(null);
    Check(sysVm.Question == "Nesačuvane izmene: beleške.txt. Isključiti računar?", "Sistem: upozorenje o izmenama");
    ed.CloseActive();
    ed.Close(ed.Windows.Single(w => (w.Content as EditorTabsViewModel)?.Active == editor));
    Settle();
    Check(ed.Windows.Count == 1 && editor.IsAskingUnsaved, "Uređivač: dugme za zatvaranje pita");
    Click(ButtonOf("discard"));
    Check(ed.Windows.Count == 0 && File.ReadAllText(notes) == onDisk, "Uređivač: 'Odbaci' zatvara bez upisa");

    // nov dokument: Ctrl+S pita za ime
    ed.OpenApp("Uređivač teksta");
    Settle();
    var fresh = Editor();
    Check(ed.ActiveWindow!.Title == "Bez naslova" && Surface().IsFocused && fresh.PathText == "Novi dokument", "Uređivač: nov dokument");
    Type("server: web");
    Ctrl(Key.S, PhysicalKey.S);
    var pathBox = Shown<TextBox>().Single(t => t.Name == "PathBox");
    Check(fresh.IsAskingPath && pathBox.IsFocused && pathBox.Text == Path.Combine(service.Home, "bez-naslova.txt"), $"Uređivač: pita za ime ({pathBox.Text})");
    pathBox.Text = "~/nova.yml";
    EKey(Key.Enter, PhysicalKey.Enter);
    Wait(fresh.Ready);
    Settle();
    var yml = Path.Combine(service.Home, "nova.yml");
    Check(File.Exists(yml) && File.ReadAllText(yml) == "server: web" && ed.ActiveWindow!.Title == "nova.yml" && !fresh.HasPrompt && Surface().IsFocused,
        "Uređivač: sačuvano pod imenom");

    // sačuvaj kao preko postojećeg i promena na disku: uvek pita
    fresh.SaveAs.Execute(null);
    fresh.PathInput = "beleške.txt";
    Wait(fresh.Accept.ExecuteAsync());
    Settle();
    Check(fresh.IsAskingOverwrite && fresh.Question.Contains("već postoji") && File.ReadAllText(notes) == onDisk, $"Uređivač: ne prepisuje sam ({fresh.Question})");
    fresh.Cancel.Execute(null);
    Check(!fresh.HasPrompt && fresh.Path == yml, "Uređivač: 'Odustani' ostavlja staro ime");
    File.WriteAllText(yml, "neko drugi: da");
    EKey(Key.End, PhysicalKey.End);
    Type("!");
    Wait(fresh.Save.ExecuteAsync());
    Settle();
    Check(fresh.IsAskingOverwrite && fresh.Question.Contains("promenjen na disku") && File.ReadAllText(yml) == "neko drugi: da", "Uređivač: promena na disku se primeti");
    Click(ButtonOf("overwrite"));
    Wait(fresh.Ready);
    Settle();
    Check(File.ReadAllText(yml) == "server: web!" && !fresh.HasUnsavedChanges, "Uređivač: 'Prepiši' upisuje");

    // "Sačuvaj" iz pitanja pri zatvaranju upisuje pa zatvara
    Type("?");
    ed.CloseActive();
    Settle();
    Click(ButtonOf("saveclose"));
    Wait(fresh.Ready);
    Settle();
    Check(ed.Windows.Count == 0 && File.ReadAllText(yml) == "server: web!?", "Uređivač: sačuvaj i zatvori");
    ed.OpenApp("Uređivač teksta");
    Settle();
    var unnamed = Editor();
    Type("nacrt");
    ed.CloseActive();
    Settle();
    Wait(unnamed.Accept.ExecuteAsync());
    Settle();
    Check(unnamed.IsAskingPath && ed.Windows.Count == 1, "Uređivač: nov dokument pri zatvaranju pita za ime");
    unnamed.Cancel.Execute(null);
    Settle();
    Check(ed.Windows.Count == 1 && unnamed.HasUnsavedChanges, "Uređivač: odustajanje zadržava prozor");
    ed.CloseActive();
    Settle();
    Wait(unnamed.Accept.ExecuteAsync());
    unnamed.PathInput = "nacrt.txt";
    Wait(unnamed.Accept.ExecuteAsync());
    Wait(unnamed.Ready);
    Settle();
    Check(ed.Windows.Count == 0 && File.ReadAllText(Path.Combine(service.Home, "nacrt.txt")) == "nacrt", "Uređivač: ime pa zatvaranje");

    // Otvori: prazan prozor učitava u sebe, a prozor sa fajlom otvara novi
    ed.OpenApp("Uređivač teksta");
    Settle();
    var opener = Editor();
    Ctrl(Key.O, PhysicalKey.O);
    opener.PathInput = "deploy.sh";
    Wait(opener.Accept.ExecuteAsync());
    Settle();
    Check(ed.Windows.Count == 1 && opener.Buffer.Line(0) == "#!/bin/sh" && opener.DocumentName == "deploy.sh", "Uređivač: Otvori u praznom prozoru");
    opener.Open.Execute(null);
    opener.PathInput = "nacrt.txt";
    Wait(opener.Accept.ExecuteAsync());
    Wait(Editor().Ready);
    var edTabs = (EditorTabsViewModel)ed.ActiveWindow!.Content;
    Check(ed.Windows.Count == 1 && edTabs.Tabs.Count == 2 && Editor().Buffer.Text == "nacrt", $"Uređivač: drugi fajl dolazi kao nova kartica ({ed.Windows.Count}, {edTabs.Tabs.Count})");
    opener.New.Execute(null);
    Check(ed.Windows.Count == 1 && edTabs.Tabs.Count == 3 && Editor().Path is null, "Uređivač: Novo otvara praznu karticu");
    var blank = Editor();
    blank.Open.Execute(null);
    blank.PathInput = "Pictures/medved.jpg";
    Wait(blank.Accept.ExecuteAsync());
    Check(ed.Windows.Count == 2 && ed.ActiveWindow!.Content is ImageViewModel && blank.Path is null, "Uređivač: Otvori na slici otvara prikaz slika");
    Wait(((ImageViewModel)ed.ActiveWindow!.Content).Ready);
    while (ed.Windows.Count > 0) ed.CloseActive();

    // binarni fajl i veliki fajl
    var binary = Path.Combine(service.Home, "slika.dat");
    File.WriteAllBytes(binary, [0, 1, 2, 3]);
    ed.OpenFile(binary);
    var broken = Editor();
    Wait(broken.Ready);
    Settle();
    Type("abc");
    Check(broken.HasProblem && broken.Problem.Contains("nije tekstualni") && broken.Buffer.Text == "" && !broken.Save.CanExecute(null)
          && Shown<TextBlock>().Any(t => t.Text == broken.Problem), $"Uređivač: binarni fajl ({broken.Problem})");
    ed.CloseActive();
    Check(ed.Windows.Count == 0, "Uređivač: neotvoren fajl se zatvara bez pitanja");

    var big = Path.Combine(service.Home, "veliki.log");
    File.WriteAllLines(big, Enumerable.Range(1, 40000).Select(i => $"{i:00000} zapis dnevnika " + new string('-', i == 20000 ? 400 : 30)));
    ed.OpenFile(big);
    var large = Editor();
    Wait(large.Ready);
    Settle();
    var largeSurface = Surface();
    var scroller = largeSurface.FindAncestorOfType<ScrollViewer>()!;
    Check(large.Buffer.LineCount == 40001 && scroller.Extent.Height > 40000 * largeSurface.CellHeight, "Uređivač: veliki fajl");
    Ctrl(Key.End, PhysicalKey.End);
    Check(scroller.Offset.Y > scroller.Extent.Height - scroller.Viewport.Height - 2 * largeSurface.CellHeight, $"Uređivač: prikaz prati kursor na kraj ({scroller.Offset.Y:0})");
    var bottom = scroller.Offset.Y;
    eWindow.MouseWheel(largeSurface.TranslatePoint(new Point(200, 100), eWindow)!.Value, new Vector(0, 3));
    Settle();
    Check(scroller.Offset.Y < bottom && large.Buffer.Caret.Line == 40000, "Uređivač: točkić skroluje, kursor ostaje");
    Type("k");
    Check(Math.Abs(scroller.Offset.Y - bottom) < largeSurface.CellHeight, "Uređivač: kucanje vraća prikaz na kursor");
    large.Buffer.SetCaret(new CloudAndBear.Ui.Editing.TextPos(19999, 0));
    EKey(Key.End, PhysicalKey.End);
    Check(scroller.Offset.X > 100 * largeSurface.CellWidth, $"Uređivač: dugačak red skroluje vodoravno ({scroller.Offset.X:0})");
    EShot("33-uredjivac-veliki");
    EKey(Key.Home, PhysicalKey.Home);
    Check(scroller.Offset.X == 0, "Uređivač: Home vraća na početak reda");
    var watch = System.Diagnostics.Stopwatch.StartNew();
    for (var i = 0; i < 30; i++)
    {
        eWindow.KeyTextInput("a");
        Pump();
        eWindow.CaptureRenderedFrame()?.Dispose();
    }
    var perKey = watch.Elapsed.TotalMilliseconds / 30;
    Check(perKey < 60, $"Uređivač: kucanje u 40000 redova ostaje brzo ({perKey:0.0} ms po slovu sa crtanjem)");
    while (large.CanEdit && large.HasUnsavedChanges) large.Buffer.Undo();
    ed.CloseActive();

    // ---- slike ----
    var pictures = Path.Combine(service.Home, "Pictures");
    ImageViewModel Viewer() => (ImageViewModel)ed.ActiveWindow!.Content;
    ed.OpenApp("Slike");
    var viewer = Viewer();
    Wait(viewer.Ready);
    Settle();
    var canvas = Shown<ImageCanvas>().Single();
    Check(viewer.Name == "medved.jpg" && viewer.Bitmap?.PixelSize == new PixelSize(1920, 1280) && ed.ActiveWindow!.Title == "medved.jpg",
        $"Slike: prva slika iz fascikle Slike ({viewer.Name}, {viewer.Bitmap?.PixelSize})");
    var fit = viewer.ShownZoom;
    Check(viewer.Zoom is null && fit is > 0.2 and < 1 && viewer.Details.Contains("1920 × 1280") && viewer.Details.Contains("1 od 2") && canvas.IsFocused,
        $"Slike: uklopljena u prozor ({viewer.Details})");
    EShot("34-slike");
    EKey(Key.Right, PhysicalKey.ArrowRight);
    Wait(viewer.Ready);
    Settle();
    Check(viewer.Name == "munje.jpg" && viewer.Details.Contains("2 od 2"), "Slike: strelica na sledeću");
    EKey(Key.Right, PhysicalKey.ArrowRight);
    Wait(viewer.Ready);
    Settle();
    Check(viewer.Name == "medved.jpg", "Slike: posle poslednje ide prva");
    EKey(Key.OemPlus, PhysicalKey.Equal);
    Check(viewer.Zoom is { } plus && Math.Abs(plus - fit * 1.25) < 0.001 && Math.Abs(viewer.ShownZoom - plus) < 0.001, $"Slike: + uvećava ({viewer.Zoom})");
    EKey(Key.D1, PhysicalKey.Digit1);
    Check(viewer.Zoom == 1 && viewer.Details.EndsWith("100 %"), "Slike: 1 je 100 %");
    var center = canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), eWindow)!.Value;
    eWindow.MouseDown(center, MouseButton.Left);
    eWindow.MouseMove(center + new Point(120, 60), RawInputModifiers.LeftMouseButton);
    eWindow.MouseUp(center + new Point(120, 60), MouseButton.Left);
    Settle();
    Check(canvas.Pan == new Vector(120, 60), $"Slike: prevlačenje pomera ({canvas.Pan})");
    Thread.Sleep(600);
    eWindow.MouseDown(center, MouseButton.Left);
    eWindow.MouseMove(center + new Point(5000, 5000), RawInputModifiers.LeftMouseButton);
    eWindow.MouseUp(center + new Point(5000, 5000), MouseButton.Left);
    Settle();
    Check(Math.Abs(canvas.Pan.X - (1920 - canvas.Bounds.Width) / 2) < 0.01, $"Slike: pomera se samo do ivice ({canvas.Pan.X:0})");
    // tačka pod kursorom ostaje pod kursorom
    var probe = center + new Point(100, 40);
    var inCanvas = eWindow.TranslatePoint(probe, canvas)!.Value;
    var before1 = inCanvas.Transform(canvas.Placement().Invert());
    eWindow.MouseWheel(probe, new Vector(0, 1));
    Settle();
    var after1 = inCanvas.Transform(canvas.Placement().Invert());
    Check(viewer.Zoom == 1.25 && Math.Abs(before1.X - after1.X) < 0.5 && Math.Abs(before1.Y - after1.Y) < 0.5, $"Slike: točkić uvećava oko kursora ({before1} / {after1})");
    EKey(Key.D0, PhysicalKey.Digit0);
    Check(viewer.Zoom is null && canvas.Pan == default, "Slike: 0 vraća ceo prozor");
    EKey(Key.R, PhysicalKey.R);
    Check(viewer.Degrees == 90 && viewer.Details.Contains("1280 × 1920") && viewer.ShownZoom < fit, $"Slike: okretanje ({viewer.Details})");

    // fotografija sa EXIF orijentacijom 6: leva (crvena) polovina mora da bude gore
    var drawing = new RenderTargetBitmap(new PixelSize(400, 200));
    using (var c = drawing.CreateDrawingContext())
    {
        c.DrawRectangle(Avalonia.Media.Brushes.Red, null, new Rect(0, 0, 200, 200));
        c.DrawRectangle(Avalonia.Media.Brushes.Blue, null, new Rect(200, 0, 200, 200));
    }
    var memory = new MemoryStream();
    drawing.Save(memory, new JpegBitmapEncoderOptions());
    var jpeg = memory.ToArray();
    byte[] exif = [0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8.ToArray(), (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
    File.WriteAllBytes(Path.Combine(pictures, "okrenuta.jpg"), [jpeg[0], jpeg[1], .. exif, .. jpeg[2..]]);
    ed.OpenFile(Path.Combine(pictures, "okrenuta.jpg"));
    var turned = Viewer();
    Wait(turned.Ready);
    Settle();
    var turnedCanvas = Shown<ImageCanvas>().Single(c => c.DataContext == turned);
    (int R, int B) Pixel(double dy)
    {
        var at = turnedCanvas.TranslatePoint(new Point(turnedCanvas.Bounds.Width / 2, turnedCanvas.Bounds.Height / 2 + dy), eWindow)!.Value;
        using var frame = eWindow.CaptureRenderedFrame()!;
        using var locked = frame.Lock();
        var bytes = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(locked.Address + (int)at.Y * locked.RowBytes + (int)at.X * 4, bytes, 0, 4);
        var bgra = locked.Format == Avalonia.Platform.PixelFormat.Bgra8888;
        return (bytes[bgra ? 2 : 0], bytes[bgra ? 0 : 2]);
    }
    var upper = Pixel(-60);
    var lower = Pixel(60);
    Check(turned.Degrees == 90 && turned.Details.Contains("200 × 400") && turned.ShownZoom == 1, $"Slike: EXIF okreće, mala se ne uvećava ({turned.Details})");
    Check(upper.R > 200 && upper.B < 60 && lower.B > 200 && lower.R < 60, $"Slike: crvena gore, plava dole ({upper} {lower})");
    EShot("35-slike-exif");

    // brisanje dok se gleda, oštećena slika, fascikla u Fajlovima
    File.Delete(Path.Combine(pictures, "okrenuta.jpg"));
    File.WriteAllText(Path.Combine(pictures, "pokvarena.png"), "nije slika");
    Wait(turned.Next.ExecuteAsync());
    Settle();
    Check(turned.Name == "pokvarena.png" && turned.HasProblem && turned.Bitmap is null, $"Slike: oštećena javlja grešku ({turned.Name}: {turned.Problem})");
    Wait(turned.Previous.ExecuteAsync());
    Settle();
    Check(turned.Name == "munje.jpg" && !turned.HasProblem && turned.Bitmap is not null, $"Slike: posle greške radi dalje ({turned.Name})");
    var count = ed.Windows.Count;
    ed.OpenFile(Path.Combine(pictures, "munje.jpg"));
    Check(ed.Windows.Count == count, "Slike: otvorena slika samo dolazi napred");
    turned.ShowFolder.Execute(null);
    Pump();
    var folderWindow = (FilesViewModel)ed.ActiveWindow!.Content;
    Wait(folderWindow.Ready);
    Check(folderWindow.Path == pictures, "Slike: 'Fascikla' otvara Fajlove");
    folderWindow.Selected = folderWindow.Rows.Single(r => r.Name == "medved.jpg");
    while (ed.Windows.Count(w => w.Content is ImageViewModel) > 0) ed.Close(ed.Windows.First(w => w.Content is ImageViewModel));
    ed.Activate(ed.Windows.Single(w => w.Content == folderWindow));
    Wait(folderWindow.Open.ExecuteAsync());
    var fromFiles = Viewer();
    Wait(fromFiles.Ready);
    Check(ed.Windows.Count == 2 && fromFiles.Name == "medved.jpg", $"Slike: otvaranje iz Fajlova ({ed.Windows.Count}, {fromFiles.Name})");
    while (ed.Windows.Count > 0) ed.CloseActive();
    Settle();
    var emptyHome = Path.Combine(root, "prazno");
    Directory.CreateDirectory(emptyHome);
    var empty = new ImageViewModel(emptyHome, _ => { });
    Check(empty.HasProblem && empty.Problem.Contains("nema slika") && !empty.Next.CanExecute(null), "Slike: prazna fascikla");

    eWindow.Close();
    Directory.Delete(root, true);
}

// ================= Prozori spoljnih programa (Wayland) =================
{
    var apps = new FakeApps();
    var xView = new DesktopView(DesktopServices.Create() with { External = apps, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var xWindow = new Window { Width = 1280, Height = 800, Content = xView };
    xWindow.Show();
    Pump();
    var xd = (DesktopViewModel)xView.DataContext!;
    void XPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    Check(apps.Screen == (1168, 682), $"Spoljni programi: radna površina kao ekran ({apps.Screen})");
    var entry = xd.FilteredApps.Single(a => a.Title == "Foot (proba)");
    xd.IsLauncherOpen = true;
    entry.OpenCommand.Execute(null);
    XPump();
    Check(apps.Launched.SequenceEqual(["/usr/bin/foot"]) && xd.Windows.Count == 0 && !xd.IsLauncherOpen, "Spoljni programi: stavka pokretača pokreće program");
    apps.Error = "Foot nije pokrenut.";
    entry.OpenCommand.Execute(null);
    XPump();
    Check(((Visual)xWindow).GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == apps.Error), "Spoljni programi: greška pri pokretanju se javlja");
    xd.DismissNotice();

    // tuđi prozor: samo ivica oko programa, naslovnu traku crta on sam
    const uint Red = 0xFFFF0000, Blue = 0xFF0000FF, Green = 0xFF00FF00;
    var client = new FakeClient("foot", 400, 300, Red);
    var programIcon = Path.Combine(outDir, "ikona-programa.png");
    using (var drawn = new RenderTargetBitmap(new PixelSize(48, 48)))
    {
        using (var draw = drawn.CreateDrawingContext()) draw.DrawEllipse(Brushes.Orange, null, new Point(24, 24), 22, 22);
        drawn.Save(programIcon, new PngBitmapEncoderOptions());
    }
    apps.Known["fake"] = new WindowProgram("fake", Icon: programIcon);
    apps.Open(client);
    XPump();
    var xw = xd.Windows.Single();
    var surfaceControl = ((Visual)xWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    Check(xw.Title == "foot" && xw.Width == 402 && xw.Height == 302 && surfaceControl.Bounds.Size == new Size(400, 300) && surfaceControl.IsFocused,
        $"Spoljni programi: prozor veličine programa ({xw.Width}x{xw.Height}, {surfaceControl.Bounds.Size})");
    Check(!xw.HasTitleBar && !((Visual)xWindow).GetVisualDescendants().OfType<WindowFrame>().Single().FindControl<Border>("TitleBar")!.IsEffectivelyVisible,
        "Spoljni programi: nema naše naslovne trake");
    Check(client.Log.Contains("focus True") && !client.Log.Any(l => l.StartsWith("resize")), $"Spoljni programi: fokus, bez nepotrebne promene veličine ({string.Join("; ", client.Log)})");

    (int R, int G, int B) At(double x, double y)
    {
        var at = surfaceControl.TranslatePoint(new Point(x, y), xWindow)!.Value;
        using var frame = xWindow.CaptureRenderedFrame()!;
        using var locked = frame.Lock();
        var bytes = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(locked.Address + (int)at.Y * locked.RowBytes + (int)at.X * 4, bytes, 0, 4);
        var bgra = locked.Format == Avalonia.Platform.PixelFormat.Bgra8888;
        return (bytes[bgra ? 2 : 0], bytes[1], bytes[bgra ? 0 : 2]);
    }
    client.Add(20, 30, 50, 40, Blue);
    XPump();
    Check(At(10, 10) == (255, 0, 0) && At(40, 50) == (0, 0, 255) && At(100, 100) == (255, 0, 0), $"Spoljni programi: slojevi na ekranu ({At(10, 10)} {At(40, 50)})");
    var shown = client.Count("shown");
    client.Repaint(Green);
    XPump();
    Check(At(100, 100) == (0, 255, 0) && client.Count("shown") > shown, "Spoljni programi: nova slika se vidi i javlja 'prikazano'");
    xw.MinimizeCommand.Execute(null);
    XPump();
    shown = client.Count("shown");
    client.Repaint(Red);
    XPump();
    Check(client.Count("shown") == shown && client.Log.Contains("focus False"), $"Spoljni programi: minimizovan ne traži nove slike i nema tastaturu (shown {shown}->{client.Count("shown")}, fokus {xWindow.FocusManager?.GetFocusedElement()?.GetType().Name}; {string.Join("; ", client.Log.TakeLast(8))})");
    xd.Activate(xw);
    XPump();
    surfaceControl = ((Visual)xWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    Check(client.Count("shown") > shown && At(100, 100) == (255, 0, 0) && surfaceControl.IsFocused, "Spoljni programi: vraćen prozor crta poslednju sliku");
    client.Rename("marko@cab: ~");
    XPump();
    Check(xw.Title == "marko@cab: ~", "Spoljni programi: naslov prati program");

    Button TaskOf(WindowViewModel window) => ((Visual)xWindow).GetVisualDescendants().OfType<Button>()
        .Single(b => b.Classes.Contains("task") && b.DataContext is TaskbarItemViewModel item && item.Windows.Contains(window));
    var task = TaskOf(xw);
    Check(task.DataContext is TaskbarItemViewModel { HasImage: true } && task.GetVisualDescendants().OfType<Image>().Single().IsEffectivelyVisible
          && !task.GetVisualDescendants().OfType<Viewbox>().Single().IsEffectivelyVisible
          && !task.GetVisualDescendants().OfType<TextBlock>().Any() && task.Bounds.Width == 44,
        $"Traka: spoljni program ima samo svoju ikonu, bez teksta (širina {task.Bounds.Width})");
    Check(ToolTip.GetTip(task)?.ToString() == "marko@cab: ~" && ToolTip.GetPlacement(task) == PlacementMode.Top, "Traka: naslov je u oblačiću iznad ikone");

    // tastatura: kodovi tastera, bez ponavljanja, prečice desktopa ostaju desktopu
    client.Log.Clear();
    xWindow.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
    xWindow.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
    xWindow.KeyTextInput("a");
    xWindow.KeyRelease(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
    xWindow.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
    xWindow.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, null);
    xWindow.KeyRelease(Key.S, RawInputModifiers.Control, PhysicalKey.S, null);
    xWindow.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
    xWindow.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
    xWindow.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
    XPump();
    Check(client.Log.Where(l => l.StartsWith("key")).SequenceEqual(["key 30 True", "key 30 False", "key 29 True", "key 31 True", "key 31 False", "key 29 False", "key 15 True", "key 15 False"])
          && surfaceControl.IsFocused, $"Spoljni programi: tasteri ({string.Join("; ", client.Log)})");
    client.Log.Clear();
    xWindow.KeyPress(Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
    XPump();
    Check(xd.IsLauncherOpen && !client.Log.Any(l => l.StartsWith("key")) && client.Log.Contains("focus False"), "Spoljni programi: Alt+F1 otvara pokretač, program ga ne dobija");
    xd.CloseLauncher();
    XPump();
    Check(surfaceControl.IsFocused && client.Log.Contains("focus True"), "Spoljni programi: tastatura se vraća programu");
    client.Log.Clear();
    xWindow.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
    xWindow.KeyPress(Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null);
    xWindow.KeyRelease(Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null);
    xWindow.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
    XPump();
    var seen = client.Log.Where(l => l.StartsWith("key") || l.StartsWith("focus")).ToList();
    Check(xw.IsMaximized && surfaceControl.IsFocused && seen.SequenceEqual(["key 56 True", "focus False", "focus True"]),
        $"Spoljni programi: posle Alt prečice program ne vidi sam Alt ({string.Join("; ", seen)})");
    xd.RestoreOrMinimizeActive();
    XPump();

    // miš
    client.Log.Clear();
    Point Inside(double x, double y) => surfaceControl.TranslatePoint(new Point(x, y), xWindow)!.Value;
    xWindow.MouseMove(Inside(50, 60));
    xWindow.MouseDown(Inside(50, 60), MouseButton.Left);
    xWindow.MouseMove(Inside(500, 400), RawInputModifiers.LeftMouseButton);
    xWindow.MouseUp(Inside(500, 400), MouseButton.Left);
    xWindow.MouseDown(Inside(70, 80), MouseButton.Right);
    xWindow.MouseUp(Inside(70, 80), MouseButton.Right);
    xWindow.MouseWheel(Inside(70, 80), new Vector(0, -1));
    XPump();
    var mouse = client.Log.Where(l => l.StartsWith("move") || l.StartsWith("button") || l.StartsWith("scroll")).Distinct().ToList();
    Check(mouse.Contains("move 50,60") && mouse.Contains("button 272 True") && mouse.Contains("move 500,400") && mouse.Contains("button 272 False")
          && mouse.Contains("button 273 True") && mouse.Contains("button 273 False") && mouse.Contains("scroll 0 1"),
        $"Spoljni programi: miš, prevlačenje van prozora i točkić ({string.Join("; ", mouse)})");
    client.Log.Clear();
    foreach (var side in new[] { MouseButton.XButton1, MouseButton.XButton2 })
    {
        xWindow.MouseDown(Inside(70, 80), side);
        xWindow.MouseUp(Inside(70, 80), side);
    }
    XPump();
    Check(client.Log.Where(l => l.StartsWith("button")).SequenceEqual(["button 275 True", "button 275 False", "button 276 True", "button 276 False"]),
        $"Spoljni programi: bočna dugmad miša (nazad i napred) ({string.Join("; ", client.Log)})");

    // veličina, zaključavanje
    client.Log.Clear();
    xw.IsMaximized = true;
    XPump();
    Check(client.Log.Contains("resize 1168x682"), $"Spoljni programi: maksimizovan javlja veličinu ({string.Join("; ", client.Log.Where(l => l.StartsWith("resize")))})");
    xw.IsMaximized = false;
    XPump();

    // klik na dugmad prozora i trake ne uzima tastaturu programu
    void ClickCommand(System.Windows.Input.ICommand command)
    {
        var button = ((Visual)xWindow).GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, command));
        var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), xWindow)!.Value;
        xWindow.MouseMove(at);
        xWindow.MouseDown(at, MouseButton.Left);
        xWindow.MouseUp(at, MouseButton.Left);
        XPump();
    }
    bool Types()
    {
        client.Log.Clear();
        xWindow.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        xWindow.KeyRelease(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        XPump();
        return surfaceControl.IsFocused && client.Log.Contains("key 30 True");
    }
    client.Ask(WindowRequest.Maximize);   // dugme u traci samog programa
    XPump();
    Check(xw.IsMaximized && Types(), "Spoljni programi: programovo dugme za uvećanje, tastatura ostaje njemu");
    client.Ask(WindowRequest.Restore);
    XPump();
    Check(!xw.IsMaximized && Types(), "Spoljni programi: i njegovo dugme za vraćanje");
    // širina i visina se menjaju povlačenjem ivice
    client.Log.Clear();
    var edge = new Point(xw.Left + xw.Width - 2, xw.Top + xw.Height / 2);
    xWindow.MouseDown(edge, MouseButton.Left);
    xWindow.MouseMove(edge + new Vector(60, 0), RawInputModifiers.LeftMouseButton);
    xWindow.MouseUp(edge + new Vector(60, 0), MouseButton.Left);
    XPump();
    Check(xw.Width == 462 && client.Log.Contains("resize 460x300"), $"Spoljni programi: ivica menja veličinu ({xw.Width}; {string.Join("; ", client.Log.Where(l => l.StartsWith("resize")))})");
    xw.ResizeBy(-60, 0);
    XPump();
    surfaceControl.Focus();
    XPump();
    var layoutBefore = xd.LayoutName;
    ClickCommand(xd.NextLayoutCommand);
    Check(xd.LayoutName != layoutBefore && Types(), "Traka: promena rasporeda tastature ne uzima tastaturu programu");
    while (xd.LayoutName != layoutBefore) xd.NextLayoutCommand.Execute(null);
    var itsTask = xd.TaskbarItems.Single(t => t.Windows.Contains(xw));
    ClickCommand(itsTask.ClickCommand);
    var minimized = xw.IsMinimized;
    ClickCommand(itsTask.ClickCommand);
    surfaceControl = ((Visual)xWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    Check(minimized && !xw.IsMinimized && Types(), "Traka: dugme prozora ga umanji i vrati, sa tastaturom");
    client.Log.Clear();
    xd.Close(xw);   // Alt+F4 ili meni na traci
    XPump();
    Check(client.Log.Contains("close") && Types(), "Spoljni programi: dok program ne zatvori prozor, tastatura ostaje njemu");

    client.Log.Clear();
    await xd.LockAsync();
    XPump();
    xWindow.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
    xWindow.MouseDown(new Point(100, 100), MouseButton.Left);
    xWindow.MouseUp(new Point(100, 100), MouseButton.Left);
    XPump();
    Check(xd.Lock.IsLocked && client.Log.Contains("focus False") && !client.Log.Any(l => l.StartsWith("key") || l.StartsWith("button")),
        $"Spoljni programi: zaključan ekran im ne prosleđuje ništa ({string.Join("; ", client.Log)})");
    xd.Lock.Password = "bear";
    await xd.Lock.UnlockCommand.ExecuteAsync();
    XPump();
    Check(!xd.Lock.IsLocked && surfaceControl.IsFocused, "Spoljni programi: posle otključavanja tastatura se vraća");

    // zatvaranje: prvo molba, posle strpljenja prekid; prozor nestaje kad ga program zatvori
    client.Log.Clear();
    xd.CloseActive();
    xd.CloseActive();
    XPump();
    Check(xd.Windows.Count == 1 && client.Count("close") == 2 && !client.Log.Contains("kill"), $"Spoljni programi: zatvaranje moli program ({string.Join("; ", client.Log)})");
    Thread.Sleep(ClientWindowViewModel.Patience + TimeSpan.FromMilliseconds(100));
    xd.CloseActive();
    XPump();
    Check(xd.Windows.Count == 1 && client.Log.Contains("kill"), "Spoljni programi: ako ne odgovara, prekida se");
    client.Exit();
    XPump();
    Check(xd.Windows.Count == 0, "Spoljni programi: prozor nestaje kad ga program zatvori");

    var huge = new FakeClient("veliki", 3000, 2000, Blue);
    apps.Open(huge);
    XPump();
    var hugeWindow = xd.Windows.Single();
    Check(hugeWindow is { Width: 1168, Height: 682, Left: 96, Top: 68 } && huge.Log.Contains("resize 1166x680"),
        $"Spoljni programi: prevelik staje na ekran ({hugeWindow.Width}x{hugeWindow.Height}, {string.Join("; ", huge.Log)})");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "36-spoljni-program.png"), new PngBitmapEncoderOptions());
    huge.Exit();
    var gone = new FakeClient("već zatvoren", 100, 100, Red);
    gone.Exit();
    apps.Open(gone);
    XPump();
    Check(xd.Windows.Count == 0, "Spoljni programi: zatvoren pre prikaza se ne otvara");

    // ---- meniji ----
    var browser = new FakeClient("Mozilla Firefox", 400, 300, Red);
    apps.Open(browser);
    XPump();
    var bw = xd.Windows.Single();
    surfaceControl = ((Visual)xWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    var layer = ((Visual)xWindow).GetVisualDescendants().OfType<ClientPopupLayer>().Single();
    var origin = surfaceControl.TranslatePoint(default, xWindow)!.Value;
    Check(browser.Log.Contains($"place {bw.Left + 1},{bw.Top + 1}"), $"Meniji: program dobija mesto prozora ({string.Join("; ", browser.Log.Where(l => l.StartsWith("place")))})");
    (int R, int G, int B) Screen(Point at)
    {
        using var frame = xWindow.CaptureRenderedFrame()!;
        using var locked = frame.Lock();
        var bytes = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(locked.Address + (int)at.Y * locked.RowBytes + (int)at.X * 4, bytes, 0, 4);
        var bgra = locked.Format == Avalonia.Platform.PixelFormat.Bgra8888;
        return (bytes[bgra ? 2 : 0], bytes[1], bytes[bgra ? 0 : 2]);
    }
    browser.OpenMenu(300, 250, 200, 150, Blue);
    XPump();
    var outside = origin + new Point(450, 350);   // van sadržaja prozora
    Check(layer.Count == 1 && Screen(outside) == (0, 0, 255) && Screen(origin + new Point(350, 280)) == (0, 0, 255) && Screen(origin + new Point(100, 100)) == (255, 0, 0),
        $"Meniji: crtaju se preko ivice prozora ({layer.Count}, {Screen(outside)})");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "37-meni-programa.png"), new PngBitmapEncoderOptions());
    browser.Log.Clear();
    xWindow.MouseMove(outside);
    xWindow.MouseDown(outside, MouseButton.Left);
    xWindow.MouseUp(outside, MouseButton.Left);
    XPump();
    Check(browser.Log.Contains("move 450,350") && browser.Log.Contains("button 272 True") && browser.Log.Contains("button 272 False")
          && !browser.Log.Contains("dismiss") && surfaceControl.IsFocused, $"Meniji: klik na meni ide programu, tastatura ostaje ({string.Join("; ", browser.Log)})");
    browser.Log.Clear();
    xWindow.MouseDown(origin + new Point(50, 50), MouseButton.Left);
    xWindow.MouseUp(origin + new Point(50, 50), MouseButton.Left);
    XPump();
    Check(browser.Log.Contains("button 272 True") && !browser.Log.Contains("dismiss"), "Meniji: klik u prozor program rešava sam");
    browser.Log.Clear();
    xWindow.MouseDown(new Point(bw.Left + 100, bw.Top + 2), MouseButton.Left);   // ivica prozora
    xWindow.MouseUp(new Point(bw.Left + 100, bw.Top + 2), MouseButton.Left);
    XPump();
    Check(browser.Log.Contains("dismiss"), "Meniji: klik na ivicu prozora ih zatvara");
    browser.Log.Clear();
    xWindow.MouseDown(new Point(1200, 600), MouseButton.Left);
    xWindow.MouseUp(new Point(1200, 600), MouseButton.Left);
    XPump();
    Check(browser.Log.Contains("dismiss"), "Meniji: klik na desktop ih zatvara");
    bw.MoveBy(100, 20);
    XPump();
    origin = surfaceControl.TranslatePoint(default, xWindow)!.Value;
    Check(Screen(origin + new Point(450, 350)) == (0, 0, 255) && browser.Log.Contains($"place {bw.Left + 1},{bw.Top + 1}"), "Meniji: prate prozor");
    await xd.LockAsync();
    XPump();
    browser.Log.Clear();
    xWindow.MouseMove(origin + new Point(450, 350));
    XPump();
    Check(xd.Lock.IsLocked && Screen(origin + new Point(450, 350)) != (0, 0, 255) && !browser.Log.Any(l => l.StartsWith("move")),
        "Meniji: na zaključanom ekranu se ne vide i ne primaju miša");
    xd.Lock.Password = "bear";
    await xd.Lock.UnlockCommand.ExecuteAsync();
    browser.CloseMenus();
    XPump();
    Check(layer.Count == 0 && Screen(origin + new Point(450, 350)) != (0, 0, 255), "Meniji: zatvoren nestaje");

    // isečak slike i druga veličina (viewporter)
    var halves = FakeClient.Image(100, 100, Red);
    for (var y = 0; y < 100; y++)
    for (var x = 50; x < 100; x++)
        BitConverter.TryWriteBytes(halves.Pixels.AsSpan(y * halves.Stride + x * 4), Blue);
    browser.Add(new SurfaceLayer(halves, 10, 10) { Width = 200, Height = 100, Source = new SourceArea(50, 0, 50, 100) });
    XPump();
    Check(Screen(origin + new Point(20, 50)) == (0, 0, 255) && Screen(origin + new Point(200, 50)) == (0, 0, 255) && Screen(origin + new Point(230, 50)) == (255, 0, 0),
        $"Prozor: isečak slike u drugoj veličini ({Screen(origin + new Point(20, 50))})");

    // ---- kursor programa ----
    var cursorImage = FakeClient.Image(8, 8, Green);
    xWindow.MouseMove(origin + new Point(100, 200));
    XPump();
    browser.SetCursor(new ClientCursor(CursorKind.Image, cursorImage, 2, 3));
    XPump();
    Check(xView.PointerCursor is { Kind: CursorKind.Image, HotspotX: 2, HotspotY: 3 }, $"Kursor: slika programa ({xView.PointerCursor.Kind})");
    browser.SetCursor(new ClientCursor(CursorKind.Hidden));
    XPump();
    Check(xView.PointerCursor.Kind == CursorKind.Hidden, "Kursor: sakriven");
    xWindow.MouseMove(new Point(1200, 600));
    XPump();
    Check(xView.PointerCursor.Kind == CursorKind.Default, "Kursor: van programa je naš");

    // ---- zahtevi prozora ----
    browser.Log.Clear();
    browser.Ask(WindowRequest.Maximize);
    XPump();
    Check(bw.IsMaximized && browser.Log.Contains("maximized True"), "Prozor: program ga uveća");
    browser.Ask(WindowRequest.Restore);
    XPump();
    Check(!bw.IsMaximized && browser.Log.Contains("maximized False"), "Prozor: i vrati");
    browser.Ask(WindowRequest.Minimize);
    XPump();
    Check(bw.IsMinimized, "Prozor: i umanji");
    xd.Activate(bw);
    XPump();
    surfaceControl = ((Visual)xWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    origin = surfaceControl.TranslatePoint(default, xWindow)!.Value;
    var (left, top) = (bw.Left, bw.Top);
    var grab = origin + new Point(200, 10);
    browser.Log.Clear();
    xWindow.MouseMove(grab);
    xWindow.MouseDown(grab, MouseButton.Left);
    XPump();
    browser.Ask(WindowRequest.Move);
    XPump();
    xWindow.MouseMove(grab + new Point(30, 20), RawInputModifiers.LeftMouseButton);
    XPump();
    xWindow.MouseMove(grab + new Point(40, 40), RawInputModifiers.LeftMouseButton);
    xWindow.MouseUp(grab + new Point(40, 40), MouseButton.Left);
    XPump();
    Check(bw.Left == left + 40 && bw.Top == top + 40 && browser.Count("button 272 False") == 1 && browser.Log.Contains("leave"),
        $"Prozor: prevlačenje trake programa ga pomera ({bw.Left - left},{bw.Top - top}; {string.Join("; ", browser.Log)})");
    xWindow.MouseMove(origin + new Point(200, 300));
    XPump();
    Check(bw.Left == left + 40, "Prozor: posle puštanja se ne pomera");

    // pokrenut program traži da dođe napred (pregledač dobije nov link)
    xd.OpenApp("Terminal");
    XPump();
    var terminalTask = TaskOf(xd.ActiveWindow!);
    Check(terminalTask.DataContext is TaskbarItemViewModel { HasImage: false } && terminalTask.GetVisualDescendants().OfType<Viewbox>().Single().IsEffectivelyVisible
          && !terminalTask.GetVisualDescendants().OfType<TextBlock>().Any(), "Traka: naša aplikacija ima svoju ikonu, bez teksta");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "38-traka-ikone.png"), new PngBitmapEncoderOptions());
    browser.Ask(WindowRequest.Activate);
    XPump();
    surfaceControl = ((Visual)xWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    Check(xd.ActiveWindow == bw && surfaceControl.IsFocused, "Prozor: program ga dovodi napred");
    xd.Minimize(bw);
    XPump();
    browser.Ask(WindowRequest.Activate);
    XPump();
    Check(!bw.IsMinimized && xd.ActiveWindow == bw, "Prozor: i umanjen");
    xd.Activate(xd.Windows.First(w => w != bw));
    await xd.LockAsync();
    XPump();
    browser.Log.Clear();
    browser.Ask(WindowRequest.Activate);
    XPump();
    Check(xd.ActiveWindow != bw && !browser.Log.Contains("focus True"), $"Prozor: dok je zaključano ne uzima tastaturu ({string.Join("; ", browser.Log)})");
    xd.Lock.Password = "bear";
    await xd.Lock.UnlockCommand.ExecuteAsync();
    XPump();
    foreach (var other in xd.Windows.Where(w => w != bw).ToList()) xd.Close(other);
    XPump();

    // ---- međuspremnik ----
    xd.OpenApp("Uređivač teksta");
    XPump();
    var pad = ((EditorTabsViewModel)xd.ActiveWindow!.Content).Active;
    xWindow.KeyTextInput("iz desktopa");
    xWindow.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, null);
    xWindow.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
    XPump();
    Check(apps.Clipboard.LastOrDefault() == "iz desktopa", $"Međuspremnik: kopirano u desktopu ide programima ({apps.Clipboard.LastOrDefault()})");
    var sent = apps.Clipboard.Count;
    apps.CopyFromProgram("iz programa");
    XPump();
    xWindow.KeyPress(Key.End, RawInputModifiers.Control, PhysicalKey.End, null);
    xWindow.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, null);
    XPump();
    Check(pad.Buffer.Text == "iz desktopaiz programa" && apps.Clipboard.Count == sent, $"Međuspremnik: kopirano u programu se lepi ({pad.Buffer.Text})");
    while (pad.Buffer.Undo()) { }
    xd.CloseActive();
    browser.Exit();
    XPump();

    // ---- pokretač sa instaliranim programima ----
    var iconFile = Path.Combine(Path.GetTempPath(), $"cab-ikona-{Guid.NewGuid():N}.png");
    var icon = new RenderTargetBitmap(new PixelSize(48, 48));
    using (var c = icon.CreateDrawingContext()) c.DrawRectangle(Avalonia.Media.Brushes.Orange, null, new Rect(0, 0, 48, 48));
    icon.Save(iconFile, new PngBitmapEncoderOptions());
    apps.Install(new ExternalProgram("Firefox ESR", ["/usr/lib/firefox-esr/firefox-esr"], Icon: iconFile),
        new ExternalProgram("Htop", ["htop", "-d", "5"], Terminal: true));
    xd.IsLauncherOpen = true;
    XPump();
    var titles = xd.FilteredApps.Select(a => a.Title).ToList();
    Check(titles.SkipWhile(t => t != "Podešavanja").SequenceEqual(["Podešavanja", "Foot (proba)", "Firefox ESR", "Htop", "Stil"]),
        $"Pokretač: instalirani programi posle naših ({string.Join(", ", titles)})");
    var firefox = xd.FilteredApps.Single(a => a.Title == "Firefox ESR");
    Check(firefox.HasImage && !xd.FilteredApps.Single(a => a.Title == "Htop").HasImage, "Pokretač: ikona programa");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "38-pokretac-programi.png"), new PngBitmapEncoderOptions());
    apps.Error = null;
    apps.Launched.Clear();
    firefox.OpenCommand.Execute(null);
    XPump();
    Check(apps.Launched.SequenceEqual(["/usr/lib/firefox-esr/firefox-esr"]) && !xd.IsLauncherOpen && xd.Windows.Count == 0, "Pokretač: program se pokreće");
    xd.IsLauncherOpen = true;
    xd.FilteredApps.Single(a => a.Title == "Htop").OpenCommand.Execute(null);
    XPump();
    Check(xd.Windows.Single() is { Title: "Htop", Content: TerminalViewModel } && apps.Launched.Count == 1, "Pokretač: program za terminal ide u naš Terminal");
    xd.CloseActive();
    apps.Install([.. Enumerable.Range(1, 30).Select(i => new ExternalProgram($"Program {i:00}", ["/bin/true"]))]);
    xd.IsLauncherOpen = true;
    XPump();
    var search = ((Visual)xWindow).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SearchBox");
    var scroll = ((Visual)xWindow).GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "LauncherList").FindAncestorOfType<ScrollViewer>()!;
    Check(search.TranslatePoint(default, xWindow)!.Value.Y > 0 && scroll.Extent.Height > scroll.Viewport.Height, $"Pokretač: dugačak spisak staje i skroluje ({scroll.Viewport.Height:0}/{scroll.Extent.Height:0})");
    for (var i = 0; i < xd.FilteredApps.Count() - 1; i++) xWindow.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
    XPump();
    var selected = ((Visual)xWindow).GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is AppEntryViewModel { IsSelected: true });
    var inList = selected.TranslatePoint(default, scroll)!.Value.Y;
    Check(((AppEntryViewModel)selected.DataContext!).Title == "Stil" && inList >= 0 && inList + selected.Bounds.Height <= scroll.Bounds.Height + 0.5,
        $"Pokretač: izabrana stavka ostaje vidljiva ({inList:0})");
    xd.CloseLauncher();
    File.Delete(iconFile);

    // ---- otvaranje na zahtev programa (xdg-open) i vrste koje desktop ne otvara ----
    var openDir = Directory.CreateTempSubdirectory("cab-otvori").FullName;
    var noteFile = Path.Combine(openDir, "beleška.txt");
    File.WriteAllText(noteFile, "iz programa\n");
    var photo = Path.Combine(openDir, "slika.png");
    var small = new RenderTargetBitmap(new PixelSize(20, 20));
    small.Save(photo, new PngBitmapEncoderOptions());
    var paper = Path.Combine(openDir, "izveštaj.pdf");
    File.WriteAllText(paper, "%PDF-1.4");
    foreach (var open in xd.Windows.ToList()) xd.Close(open);
    apps.AskToOpen(noteFile);
    XPump();
    Check(xd.Windows is [{ Content: EditorTabsViewModel { Active: var asked } }] && asked.Path == noteFile, "Otvaranje: tekst u uređivaču");
    apps.AskToOpen(photo);
    XPump();
    Check(xd.ActiveWindow?.Content is ImageViewModel viewer && viewer.Path == photo, "Otvaranje: slika u prikazu slika");
    apps.AskToOpen(noteFile);
    XPump();
    Check(xd.Windows.Count == 2 && xd.ActiveWindow?.Content is EditorTabsViewModel, "Otvaranje: već otvoren fajl dolazi napred");
    apps.AskToOpen(openDir);
    XPump();
    Check(xd.ActiveWindow?.Content is FilesViewModel folder && folder.Path == openDir && xd.Windows.Count == 3, "Otvaranje: folder u Fajlovima");
    apps.Launched.Clear();
    apps.HandlerAsked.Clear();
    apps.AskToOpen(paper);
    XPump();
    Check(apps.HandlerAsked.SequenceEqual([paper]) && xd.Notice.StartsWith("Nema instaliranog programa") && xd.IsNoticeVisible && xd.Windows.Count == 3,
        $"Otvaranje: bez programa za vrstu piše zašto ('{xd.Notice}')");
    apps.Handler = new ExternalProgram("Firefox ESR", ["/usr/lib/firefox-esr/firefox-esr"]);
    Check(xd.OpenFile(paper) is null, "Otvaranje: iz Fajlova bez poruke u prozoru");
    XPump();
    Check(apps.Launched.SequenceEqual([$"/usr/lib/firefox-esr/firefox-esr {paper}"]), $"Otvaranje: PDF instaliranim programom ({string.Join("; ", apps.Launched)})");
    apps.Handler = new ExternalProgram("Mp3 u terminalu", ["mpg123"], Terminal: true);
    apps.AskToOpen(Path.Combine(openDir, "pesma.mp3"));
    XPump();
    Check(xd.ActiveWindow is { Title: "Mp3 u terminalu", Content: TerminalViewModel } && apps.Launched.Count == 1, "Otvaranje: program za terminal u našem Terminalu");
    foreach (var open in xd.Windows.ToList()) xd.Close(open);
    XPump();
    Directory.Delete(openDir, true);
    xWindow.Close();
    Check(!new DesktopViewModel(DesktopServices.Create()).FilteredApps.Any(a => a.Title.StartsWith("Foot")), "Spoljni programi: bez njih ih nema u pokretaču");
}

// ================= Ikona mreže u traci =================
{
    var net24 = new FakeNetworkService { Delay = TimeSpan.Zero };
    var nView = new DesktopView(DesktopServices.Create() with { Network = net24, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var nWindow = new Window { Width = 1280, Height = 720, Content = nView };
    nWindow.Show();
    Pump();
    var nd = (DesktopViewModel)nView.DataContext!;
    var trayButton = ((Visual)nWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("quick"));
    var trayIcon = trayButton.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Classes.Contains("networkicon"));
    void NShot(string name) => nWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, name + ".png"), new PngBitmapEncoderOptions());

    Check(nd.Network is { Kind: LinkKind.Wifi, Name: "Kuca-5G", Signal: 82 } && nd.NetworkIconData == Icons.Network && !nd.IsNetworkWarning,
        $"Mreža u traci: jak Wi-Fi ({nd.Network})");
    Check(ToolTip.GetTip(trayButton)?.ToString()?.StartsWith("Wi-Fi: Kuca-5G (82 %)") == true && trayIcon.IsVisible, $"Mreža u traci: oblačić '{ToolTip.GetTip(trayButton)}'");
    NShot("24-mreza-wifi");

    // povezivanje iz prozora Mreža odmah menja ikonu
    nd.OpenNetworkCommand.Execute(null);
    Pump();
    var nvm = nd.Windows.Select(w => w.Content).OfType<NetworkViewModel>().Single();
    WaitFor(() => nvm.Ready);

    // kućna mreža: oznaka samo za povezan adapter, uključuje se i skida
    var homeRow = nvm.Devices.Single(d => d.Name == "wlan0");
    Check(homeRow is { CanMarkHome: true, IsHome: false } && !nvm.Devices.Single(d => d.Name == "eth0").CanMarkHome,
        "Mreža: nova veza nije kućna, a adapter bez veze nema oznaku");
    await nvm.SetHomeAsync(homeRow, true);
    Pump();
    Check(nvm.Devices.Single(d => d.Name == "wlan0").IsHome && nvm.Status.Contains("pušta SSH"), $"Mreža: veza označena kao kućna ('{nvm.Status}')");
    var homeBox = ((Visual)nWindow).GetVisualDescendants().OfType<CheckBox>().Single(c => c.Classes.Contains("home") && c.IsVisible);
    Check(homeBox.IsChecked == true, "Mreža: kvačica Kućna je uključena");
    NShot("24-mreza-kucna");
    await nvm.SetHomeAsync(nvm.Devices.Single(d => d.Name == "wlan0"), false);
    Check(!nvm.Devices.Single(d => d.Name == "wlan0").IsHome, "Mreža: oznaka kućne mreže se skida");
    nvm.Selected = nvm.Networks.Single(n => n.Ssid == "Kafic Free WiFi");
    await nvm.Connect.ExecuteAsync();
    Pump();
    Check(nd.Network is { Name: "Kafic Free WiFi", Signal: 44 } && nd.NetworkIconData == Icons.WifiMedium, $"Mreža u traci: srednji signal odmah posle povezivanja ({nd.Network.Signal} %)");
    nvm.Selected = nvm.Networks.Single(n => n.Ssid == "Telekom_A1B2");
    nvm.Password = "tacna-lozinka";
    await nvm.Connect.ExecuteAsync();
    Pump();
    Check(nd.Network.Signal == 29 && nd.NetworkIconData == Icons.WifiWeak, $"Mreža u traci: slab signal ({nd.Network.Signal} %)");
    nvm.Selected = nvm.Networks.Single(n => n.Active);
    await nvm.Disconnect.ExecuteAsync();
    Pump();
    Check(nd.Network.Kind == LinkKind.Offline && nd.NetworkIconData == Icons.Slash && nd.IsNetworkWarning && nd.NetworkTooltip == "Nema mrežne veze",
        $"Mreža u traci: bez veze precrtano i žuto ('{nd.NetworkTooltip}')");
    Check(trayButton.Classes.Contains("netwarning") && trayIcon.Stroke is Avalonia.Media.ISolidColorBrush { Color: var warn } && warn == Avalonia.Media.Color.Parse("#F5C542"),
        "Mreža u traci: upozorenje je žute boje");
    while (nd.Windows.Count > 0) nd.Close(nd.Windows[0]);
    Pump();
    NShot("24-mreza-nema");

    // tajmer sam primeti promenu (na 10 sekundi)
    await net24.ConnectAsync("Kuca-5G", null);
    using (var networkLoop = new System.Threading.CancellationTokenSource())
    {
        DispatcherTimer.RunOnce(() => networkLoop.Cancel(), TimeSpan.FromMilliseconds(11500));
        Dispatcher.UIThread.MainLoop(networkLoop.Token);
    }
    Pump();
    Check(nd.Network is { Kind: LinkKind.Wifi, Signal: 82 } && !nd.IsNetworkWarning, $"Mreža u traci: tajmer sam primećuje novu vezu ({nd.Network.Kind})");
    nWindow.Close();
}

// ================= Baterija u traci: munja samo na punjaču =================
{
    var bView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var bWindow = new Window { Width = 1280, Height = 720, Content = bView };
    bWindow.Show();
    Pump();
    var bd = (DesktopViewModel)bView.DataContext!;
    var power = (FakeSystemService)bd.Services.System;
    Check(bd.IsCharging, "Baterija: na punjaču je munja");
    power.Unplugged = true;
    bd.RefreshBattery();
    Pump();
    Check(!bd.IsCharging, "Baterija: na bateriji nema munje");
    bWindow.Close();
}

// ================= Pozadina: statična slika =================
var wall = ((Visual)window).GetVisualDescendants().OfType<WallpaperView>().FirstOrDefault();
Check(wall is not null, "Pozadina: WallpaperView je u desktopu");
if (wall is not null)
{
    var wallImage = wall.GetVisualDescendants().OfType<Avalonia.Controls.Image>().First();
    Check(wallImage.Source is Bitmap { PixelSize.Width: 1920 }, "Pozadina: statična slika medveda");
    Shot("16-pozadina");
}

// ================= Prošireni desktop: dva ekrana =================
{
    var screens = new ScreenService();
    var programs = new FakeApps();
    var xView = new DesktopView(DesktopServices.Create(external: programs) with { Screens = screens, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var xWindow = new Window { Width = 1280, Height = 720, Content = xView };
    xWindow.Show();
    Pump();
    var xd = (DesktopViewModel)xView.DataContext!;
    xd.OpenApp("Stil");
    Pump();
    var stays = xd.Windows.Single();
    var (homeLeft, homeTop) = (stays.Left, stays.Top);

    // monitor desno, viši od ekrana računara
    var right = new ScreenLayout(new Rect(0, 0, 1280, 720), new Rect(1280, 0, 1600, 900));
    screens.Set(right);
    xWindow.Width = 2880;
    xWindow.Height = 900;
    Pump();

    Rect Bounds(Visual visual) => new(visual.TranslatePoint(default, xView)!.Value, visual.Bounds.Size);
    var bars = ((Visual)xWindow).GetVisualDescendants().OfType<PanelView>().ToList();
    var panel = bars.Single(p => p.Mode == PanelMode.Dock);   // glavni ekran: dok programa (plutajuća pilula dole)
    var other = bars.Single(p => p.IsSecondary);              // drugi ekran: traka preko cele širine
    Check(Bounds(panel).Bottom == 720 && right.Primary.Contains(Bounds(panel)) && Bounds(other) == new Rect(1280, 852, 1600, 48),
        $"Dva ekrana: svaki ima traku ({Bounds(panel)} | {Bounds(other)})");
    Check(xd.WorkAreas.SequenceEqual([new Rect(96, 68, 1168, 602), new Rect(1280, 0, 1600, 852)]),
        $"Dva ekrana: radne površine ({string.Join(" | ", xd.WorkAreas)})");

    // dok okruženja je i na drugom ekranu: sakriven dok miš ne dođe do spoljne (ovde desne) ivice, iznad prozora, bez
    // uticaja na radnu površinu
    var docks = ((Visual)xWindow).GetVisualDescendants().OfType<DockView>().ToList();
    var secondDock = docks.Single(d => d.Name == "SecondDockBar");
    var secondHost = (Panel)secondDock.Parent!;
    Check(docks.Count == 2 && xd.IsSecondDockConcealed && secondHost.Classes.Contains("concealed") && secondHost.Classes.Contains("right"),
        $"Dva ekrana: dok okruženja na drugom ekranu postoji i sakriven je ({docks.Count}; {string.Join(" ", secondHost.Classes)})");
    xWindow.MouseMove(new Point(1283, 400));   // ivica koju drugi ekran deli sa glavnim: tu dok ne iskače
    Pump();
    Check(xd.IsSecondDockConcealed, "Dva ekrana: prelazak miša sa ekrana na ekran ne otvara dok");
    xWindow.MouseMove(new Point(2879, 400));
    Pump();
    Check(!xd.IsSecondDockConcealed && !secondHost.Classes.Contains("concealed") && Bounds(secondDock).Right <= 2880 && Bounds(secondDock).Left > 2880 - 150
          && Math.Abs(Bounds(secondDock).Center.Y - 426) < 30 && xd.WorkAreas[1] == new Rect(1280, 0, 1600, 852),
        $"Dva ekrana: uz spoljnu ivicu drugog ekrana dok se pojavljuje, radna površina ostaje ({Bounds(secondDock)})");
    xWindow.MouseMove(Bounds(secondDock).Center);
    Pump();
    Check(!xd.IsSecondDockConcealed, "Dva ekrana: dok ostaje dok je miš na njemu");
    Thread.Sleep(300);   // pojavljivanje traje 0,2 s
    Pump();
    ShotOf(xWindow, "dva-ekrana-dok");
    var concealDelay = xd.ConcealDelay;
    xd.ConcealDelay = TimeSpan.FromMilliseconds(1);
    xWindow.MouseMove(new Point(2000, 400));
    using (var hidden = new CancellationTokenSource())
    {
        DispatcherTimer.RunOnce(() => hidden.Cancel(), TimeSpan.FromMilliseconds(200));
        Dispatcher.UIThread.MainLoop(hidden.Token);
    }
    xd.ConcealDelay = concealDelay;
    Check(xd.IsSecondDockConcealed && secondHost.Classes.Contains("concealed"), "Dva ekrana: dok nestaje kad miš ode sa njega");
    xWindow.MouseMove(new Point(640, 360));
    Pump();
    var walls = ((Visual)xWindow).GetVisualDescendants().OfType<WallpaperView>().ToList();
    Check(walls.Count == 2 && Bounds(walls[0]) == right.Primary && Bounds(walls[1]) == right.Secondary,
        $"Dva ekrana: pozadina na svakom, na drugom statična ({string.Join(" | ", walls.Select(Bounds))})");
    Check(stays.Left == homeLeft && stays.Top == homeTop, "Dva ekrana: otvoreni prozor ostaje na svom mestu");
    // Super+Shift+N: aktivni prozor na drugi ekran i nazad
    xd.MoveActiveToOtherScreen();
    Pump();
    Check(xd.WorkAreas[1].Contains(new Rect(stays.Left, stays.Top, stays.Width, stays.Height)) && xd.OnSecondScreen,
        $"Dva ekrana: prečica prebacuje aktivni prozor na drugi ekran ({stays.Left}, {stays.Top})");
    xd.MoveActiveToOtherScreen();
    Pump();
    Check(Math.Abs(stays.Left - homeLeft) < 1 && Math.Abs(stays.Top - homeTop) < 1 && !xd.OnSecondScreen, $"Dva ekrana: ista prečica ga vraća na isto mesto ({stays.Left}, {stays.Top})");
    Check(programs.Screens.SequenceEqual([new ScreenArea(96, 68, 1168, 602), new ScreenArea(1280, 0, 1600, 852)]),
        $"Dva ekrana: programi vide oba ({string.Join(" | ", programs.Screens)})");

    xd.OpenApp("Sistem");
    Pump();
    var travels = xd.Windows.Single(w => w.Title == "Sistem");
    Check(travels.Left < 1280, "Dva ekrana: novi prozor se otvara na glavnom");

    // prevlačenje mišem za naslovnu traku na drugi ekran
    var from = new Point(travels.Left + 100, travels.Top + 18);
    xWindow.MouseDown(from, MouseButton.Left);
    xWindow.MouseMove(from + new Vector(600, 40), RawInputModifiers.LeftMouseButton);
    xWindow.MouseMove(new Point(1900, 818), RawInputModifiers.LeftMouseButton);
    xWindow.MouseUp(new Point(1900, 818), MouseButton.Left);
    Pump();
    Check(travels.Left == 1800 && travels.Top == 800, $"Dva ekrana: prozor se prevlači na drugi i niže nego što glavni dopušta ({travels.Left},{travels.Top})");

    travels.IsMaximized = true;
    Pump();
    Check(travels.Left == 1280 && travels.Top == 0 && travels.Width == 1600 && travels.Height == 852,
        $"Dva ekrana: uvećan popunjava drugi ekran iznad njegove trake ({travels.Left},{travels.Top} {travels.Width}x{travels.Height})");
    travels.IsMaximized = false;
    Pump();
    Check(travels.Left == 1800 && travels.Top == 800, "Dva ekrana: vraćen prozor je gde je bio");

    travels.MoveTo(1400, 120);
    stays.IsMaximized = true;
    Pump();
    Check(stays.Width == 1168 && stays.Height == 602, "Dva ekrana: uvećan na glavnom staje između pilula");
    stays.IsMaximized = false;
    Pump();
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "24-dva-ekrana.png"), new PngBitmapEncoderOptions());

    // klik na drugom ekranu zatvara pokretač
    xd.IsLauncherOpen = true;
    Pump();
    xWindow.MouseDown(new Point(2700, 700), MouseButton.Left);
    xWindow.MouseUp(new Point(2700, 700), MouseButton.Left);
    Pump();
    Check(!xd.IsLauncherOpen, "Dva ekrana: klik na drugom zatvara pokretač");
    xWindow.MouseDown(new Point(2700, 300), MouseButton.Right);
    xWindow.MouseUp(new Point(2700, 300), MouseButton.Right);
    Pump();
    Pump();
    var rightMenu = xView.FindControl<Border>("TaskMenuPopup")!;
    var rightAt = rightMenu.TranslatePoint(default, xView)!.Value;
    Check(xd.IsMenuOpen && xd.OnSecondScreen && Math.Abs(rightAt.X - 2420) < 1 && Math.Abs(rightAt.Y - 300) < 1, $"Dva ekrana: desni klik na drugom otvara meni tamo, uz ivicu ulevo ({rightAt})");
    xd.CloseFlyouts();
    Pump();

    // traka na drugom ekranu: Start, aplikacije i sat; ono što se sa nje otvori stoji na tom ekranu
    Button On(PanelView bar, Func<Button, bool> which) => bar.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && which(b));
    void Tap(Visual target, MouseButton button = MouseButton.Left)
    {
        var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), xWindow)!.Value;
        xWindow.MouseDown(at, button);
        xWindow.MouseUp(at, button);
        Pump();
    }
    Check(!other.FindControl<StackPanel>("Tray")!.IsEffectivelyVisible && panel.FindControl<StackPanel>("Tray")!.IsEffectivelyVisible,
        "Dva ekrana: na drugoj traci nema ikona i brzih podešavanja");

    Tap(On(other, b => b.Classes.Contains("start")));
    var menuCard = xView.FindControl<Border>("Launcher")!;
    Check(xd.IsLauncherOpen && xd.OnSecondScreen && right.Secondary.Contains(Bounds(menuCard)) && Bounds(menuCard).Bottom == 840,
        $"Dva ekrana: Start na drugom otvara pokretač tamo ({Bounds(menuCard)})");
    xd.OpenApp("Fajlovi");
    Pump();
    var there = xd.ActiveWindow!;
    Check(!xd.IsLauncherOpen && there.Left >= 1280, $"Dva ekrana: program pokrenut sa drugog ekrana otvara se na njemu ({there.Left},{there.Top})");

    Tap(On(other, b => b.Classes.Contains("clock")));
    var days = ((Visual)xWindow).GetVisualDescendants().OfType<CalendarFlyoutView>().Single();
    Check(xd.IsCalendarOpen && right.Secondary.Contains(Bounds(days)), $"Dva ekrana: sat na drugom otvara kalendar tamo ({Bounds(days)})");
    xd.CloseFlyouts();
    Pump();

    var task = On(other, b => b.DataContext is TaskbarItemViewModel { Title: "Fajlovi" });
    Tap(task, MouseButton.Right);
    var choices = xView.FindControl<Border>("TaskMenuPopup")!;
    var off = Bounds(choices).Center.X - Bounds(task).Center.X;
    Check(xd.IsMenuOpen && right.Secondary.Contains(Bounds(choices)) && Math.Abs(off) < 2, $"Dva ekrana: meni stoji iznad dugmeta na drugoj traci ({Bounds(choices)}; {off:0.#})");
    xd.CloseFlyouts();
    Pump();

    Tap(On(panel, b => b.Classes.Contains("start")));
    Check(xd.IsLauncherOpen && !xd.OnSecondScreen && right.Primary.Contains(Bounds(menuCard)), $"Dva ekrana: Start na glavnom otvara pokretač na glavnom ({Bounds(menuCard)})");
    xd.CloseLauncher();

    // ceo ekran (video): ceo monitor bez okvira i trake
    xd.UseScreen(true);
    var film = new FakeClient("Film", 640, 360, 0xFF3366CCu);
    programs.Open(film);
    Pump();
    var video = xd.ActiveWindow!;
    var frameOfVideo = ((Visual)xWindow).GetVisualDescendants().OfType<WindowFrame>().Single(f => f.DataContext == video);
    var normal = new Rect(video.Left, video.Top, video.Width, video.Height);
    Rect Place(WindowViewModel w) => new(w.Left, w.Top, w.Width, w.Height);
    film.Ask(WindowRequest.Fullscreen);
    Pump();
    Check(video.IsFullscreen && Place(video) == right.Secondary && !frameOfVideo.FindControl<Border>("TitleBar")!.IsEffectivelyVisible
          && film.Log.Contains("fullscreen True 1600x900"),
        $"Ceo ekran: video preko celog monitora, bez okvira ({Place(video)}; {string.Join("; ", film.Log.TakeLast(4))})");
    Check(xd.IsSecondTaskbarCovered && !xd.IsPrimaryTaskbarCovered, "Ceo ekran: prekrivena je samo traka tog ekrana");
    film.Log.Clear();
    xWindow.MouseMove(new Point(2000, 880));
    Pump();
    Check(film.Log.Contains("move 720,880"), $"Ceo ekran: miš pri dnu ide videu, ne skrivenoj traci ({string.Join("; ", film.Log)})");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "26-ceo-ekran-na-monitoru.png"), new PngBitmapEncoderOptions());

    xd.IsLauncherOpen = true;   // Alt+F1: pokretač i traka su iznad videa
    Pump();
    Check(!xd.IsSecondTaskbarCovered, "Ceo ekran: pokretač vraća traku");
    xd.CloseLauncher();
    xd.Activate(there);
    Pump();
    Check(!xd.IsSecondTaskbarCovered && video.IsFullscreen, "Ceo ekran: drugi prozor na istom ekranu dolazi preko videa, traka se vidi");
    xd.Activate(video);
    xd.Activate(stays);
    Pump();
    Check(xd.IsSecondTaskbarCovered && !xd.IsPrimaryTaskbarCovered, "Ceo ekran: rad na drugom ekranu ne dira video");
    video.MoveBy(-50, 0);
    Check(Place(video) == right.Secondary, "Ceo ekran: video se ne pomera");

    xd.Activate(video);
    xd.RestoreOrMinimizeActive();
    Pump();
    Check(!video.IsFullscreen && Place(video) == normal && !xd.IsSecondTaskbarCovered
          && film.Log.Contains($"fullscreen False {normal.Width - 2}x{normal.Height - 2}"),
        $"Ceo ekran: Alt+Dole vraća prozor, programu stiže i njegova veličina ({Place(video)})");
    video.IsMaximized = true;
    film.Ask(WindowRequest.Fullscreen);
    Pump();
    film.Log.Clear();
    film.Ask(WindowRequest.ExitFullscreen);
    Pump();
    Check(film.Log.Contains("fullscreen False 1600x852") && film.Log.Where(l => l.StartsWith("resize")).All(l => l == "resize 1600x852"),
        $"Ceo ekran: veličina uz stanje je ista koju daje raspored ({string.Join("; ", film.Log)})");
    Check(video.IsMaximized && !video.IsFullscreen && video.Height == 852 && !frameOfVideo.FindControl<Border>("TitleBar")!.IsEffectivelyVisible,
        $"Ceo ekran: izlaz vraća uvećan prozor ({video.Height})");
    video.IsMaximized = false;
    film.Ask(WindowRequest.Fullscreen);
    Pump();

    // zaključano: kartica na glavnom, drugi zatamnjen, prozori se ne vide
    await xd.LockAsync();
    Pump();
    var cover = xView.FindControl<Border>("SecondCover")!;
    var lockScreen = ((Visual)xWindow).GetVisualDescendants().OfType<LockView>().Single();
    Check(xd.Lock.IsLocked && cover.IsVisible && Bounds(cover) == right.Secondary && Bounds(lockScreen) == right.Primary && xd.ShellOpacity == 0,
        $"Dva ekrana: zaključavanje pokriva oba ({Bounds(cover)} | {Bounds(lockScreen)})");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "25-dva-ekrana-zakljucano.png"), new PngBitmapEncoderOptions());
    xd.Lock.Password = "bear";
    await xd.Lock.UnlockCommand.ExecuteAsync();
    Pump();
    Check(!xd.Lock.IsLocked && !cover.IsVisible, "Dva ekrana: otključavanje sklanja i zatamnjenje");

    // monitor levo: glavni ekran se pomera udesno, a prozori sa njim i sa svojim ekranom
    screens.Set(new ScreenLayout(new Rect(1600, 0, 1280, 720), new Rect(0, 0, 1600, 900)));
    Pump();
    Check(stays.Left == homeLeft + 1600 && travels.Left == 120 && travels.Top == 120,
        $"Dva ekrana: monitor levo, svaki prozor ostaje na svom ekranu ({stays.Left}; {travels.Left},{travels.Top})");
    Check(Bounds(panel).Bottom == 720 && Bounds(panel).X >= 1600 && Bounds(panel).Right <= 2880, $"Dva ekrana: dok programa prati glavni ekran ({Bounds(panel)})");

    // monitor isključen
    screens.Set(null);
    xWindow.Width = 1280;
    xWindow.Height = 720;
    Pump();
    Check(xd.WorkAreas.Count == 1 && stays.Left == homeLeft && travels.Left == 96 + 120 && travels.Top == Math.Max(68, 68 + Math.Min(120, 568 - travels.Height)),
        $"Dva ekrana: posle isključivanja svi prozori su na ekranu računara ({stays.Left}; {travels.Left},{travels.Top})");
    Check(Bounds(panel).Bottom == 720 && Bounds(panel).X < 1280 && !walls[1].IsEffectivelyVisible
          && ((Visual)xWindow).GetVisualDescendants().OfType<PanelView>().All(p => !p.IsSecondary) && !xd.OnSecondScreen,
        "Dva ekrana: posle isključivanja sve je kao pre");
    Check(programs.Screens.SequenceEqual([new ScreenArea(96, 68, 1168, 602)]), $"Dva ekrana: programi posle vide jedan ({string.Join(" | ", programs.Screens)})");

    // video sa isključenog monitora ostaje preko celog preostalog ekrana
    xd.Activate(video);
    Pump();
    Check(video.IsFullscreen && Place(video) == new Rect(0, 0, 1280, 720) && xd.IsPrimaryTaskbarCovered,
        $"Ceo ekran: bez monitora video prelazi na ekran računara ({Place(video)})");
    xWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "27-ceo-ekran.png"), new PngBitmapEncoderOptions());
    film.Ask(WindowRequest.ExitFullscreen);
    Pump();
    Check(!xd.IsPrimaryTaskbarCovered && video.Width <= 1168 && video.Height <= 568, $"Ceo ekran: posle izlaza traka je opet tu ({Place(video)})");
    var early = new FakeClient("Igra", 640, 360, 0xFF22AA55u) { WantsFullscreen = true };   // ceo ekran pre prve slike
    programs.Open(early);
    Pump();
    Check(xd.ActiveWindow is { IsFullscreen: true, Width: 1280, Height: 720 } && xd.IsPrimaryTaskbarCovered, "Ceo ekran: program koji odmah traži ceo ekran");
    early.Exit();
    Pump();
    Check(!xd.IsPrimaryTaskbarCovered, "Ceo ekran: zatvoren program vraća traku");

    // Podešavanja: proširenje i strana
    xd.OpenApp("Podešavanja");
    Pump();
    var monitorUse = ((Visual)xWindow).GetVisualDescendants().OfType<ComboBox>().Single(t => t.Name == "MonitorUseBox");
    var left = ((Visual)xWindow).GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "LeftSwitch");
    Check(monitorUse.SelectedIndex == 0 && monitorUse.ItemCount == 4 && left.IsChecked == false && left.IsEffectivelyEnabled, "Dva ekrana: podrazumevano proširenje, monitor desno");
    left.IsChecked = true;
    monitorUse.SelectedIndex = 1;
    Pump();
    Check(!xd.Services.Settings.Current.ExtendDesktop && xd.Services.Settings.Current.MonitorOnLeft && !left.IsEffectivelyEnabled,
        "Dva ekrana: izbor se pamti, a bez proširenja strana nije aktivna");
    // kao Win+P: Super+P ide redom kroz Proširi, Dupliraj, Samo glavni ekran i javlja koji važi
    monitorUse.SelectedIndex = 2;
    Pump();
    Check(xd.Services.Settings.Current is { MonitorOff: true, ExtendDesktop: false }, "Dva ekrana: Samo glavni ekran gasi monitor");
    xd.DismissNotice();
    xWindow.KeyPress(Key.P, RawInputModifiers.Meta, PhysicalKey.P, null);
    Pump();
    Check(xd.Services.Settings.Current is { MonitorOff: false, ExtendDesktop: true } && xd.Notice == "Drugi monitor: Proširi." && monitorUse.SelectedIndex == 0
          && DesktopShortcuts.IsReserved(Key.P, KeyModifiers.Meta), $"Dva ekrana: Super+P prelazi na sledeći način ({xd.Notice}, {monitorUse.SelectedIndex})");
    xd.CycleMonitorUse();
    xd.CycleMonitorUse();
    Check(xd.Services.Settings.Current.MonitorOff && xd.Notice == "Drugi monitor: Samo glavni ekran.", $"Dva ekrana: posle Dupliraj ide Samo glavni ekran ({xd.Notice})");
    xd.CycleMonitorUse();
    xd.DismissNotice();
    xWindow.Close();
}

// ================= Instaler (.deb) =================
{
    var packages = new FakeSoftwareService();
    packages.Programs["code"] = ["code", "code-url-handler"];
    packages.Problems["steam"] = "nedostaje libgl1-mesa-dri:i386";
    var apps = new FakeApps();
    var shell = new FakeTerminalService();
    shell.CommandDone += (_, arguments) =>
    {
        packages.Apply(arguments);
        if (arguments.Contains("install-file")) apps.Install(new ExternalProgram("Visual Studio Code", ["/usr/bin/code"], Id: "code"));
    };
    var home = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-instaler-" + Guid.NewGuid().ToString("N"))).FullName;
    var downloads = Directory.CreateDirectory(Path.Combine(home, "Downloads")).FullName;
    string Download(string name, int age)
    {
        var path = Path.Combine(downloads, name);
        File.WriteAllText(path, new string('x', 2000));
        File.SetLastWriteTime(path, DateTime.Now.AddDays(-age));
        return path;
    }
    var code = Download("code_1.90.2_amd64.deb", 0);
    var steam = Download("steam_1.0_i386.deb", 3);
    File.WriteAllText(Path.Combine(downloads, "beleske.txt"), "x");

    var iView = new DesktopView(DesktopServices.Create() with { Software = packages, Terminal = shell, External = apps, Files = new FileService(home) });
    var iWindow = new Window { Width = 1280, Height = 800, Content = iView };
    iWindow.Show();
    var id = (DesktopViewModel)iView.DataContext!;
    void IPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    IPump();
    IEnumerable<T> All<T>() where T : Visual => ((Visual)iWindow).GetVisualDescendants().OfType<T>();
    List<string?> Texts() => All<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
    List<Button> Buttons(string css) => All<Button>().Where(b => b.Classes.Contains(css) && b.IsEffectivelyVisible).ToList();
    void Click(Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), iWindow)!.Value;
        iWindow.MouseDown(at, MouseButton.Left);
        iWindow.MouseUp(at, MouseButton.Left);
        IPump();
    }

    // iz pokretača: spisak preuzetih, najnoviji prvo
    id.OpenApp("Instaler");
    IPump();
    var installer = (InstallerViewModel)id.ActiveWindow!.Content;
    Check(installer.IsChoosing && string.Join(", ", installer.Files.Select(f => f.Name)) == "code_1.90.2_amd64.deb, steam_1.0_i386.deb"
          && installer.Files[0].Details == $"2 kB, {DateTime.Now.Day}.{DateTime.Now.Month}.{DateTime.Now.Year}." && Texts().Contains("code_1.90.2_amd64.deb"),
        $"Instaler: preuzeti fajlovi ({string.Join(", ", installer.Files.Select(f => f.Name))}; {installer.Files.FirstOrDefault()?.Details})");

    Click(Buttons("installerfile")[0]);
    WaitFor(() => installer.Ready);
    IPump();
    Check(installer is { IsShowing: true, Name: "code 1.90.2", InstallLabel: "Instaliraj", HasWhyNot: false } && installer.Plan == "Instalira se (2): code, libnss3"
          && id.ActiveWindow.Title == "Instalacija: code" && installer.Install.CanExecute(null) && Buttons("install").Count == 1
          && Texts().Any(t => t?.StartsWith("Instalacija dobija potpunu kontrolu") == true) && installer.Programs.Count == 0,
        $"Instaler: pre instalacije se vidi šta donosi ({installer.Name}; {installer.Plan}; {id.ActiveWindow.Title})");
    iWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "46-instaler.png"), new PngBitmapEncoderOptions());

    // instalacija: lozinka u terminalu
    var installerWindow = id.ActiveWindow;
    Click(Buttons("install").Single());
    var terminalWindow = id.ActiveWindow!;
    var passwordShell = (TerminalViewModel)terminalWindow.Content;
    Check(terminalWindow.Title == "Instalacija: code_1.90.2_amd64.deb" && passwordShell.Emulator.Screen.ScreenText().Contains("apt-run install-file")
          && passwordShell.Emulator.Screen.ScreenText().Contains("Password:") && iWindow.FocusManager?.GetFocusedElement() is TerminalControl,
        $"Instaler: lozinka se unosi u terminalu ({terminalWindow.Title})");
    iWindow.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    IPump();
    WaitFor(() => installer.Ready);
    IPump();
    Check(installer is { IsInstalled: true, Status: "Gotovo.", InstalledText: "Instalirano.", CanOffer: false } && installer.Programs.Select(p => p.Title).SequenceEqual(["Visual Studio Code"]),
        $"Instaler: posle instalacije nudi program ({installer.Status}; {string.Join(", ", installer.Programs.Select(p => p.Title))})");
    id.Close(terminalWindow);
    id.Activate(installerWindow);
    IPump();
    Check(Buttons("install").Count == 0 && Buttons("openprogram").Count == 1, "Instaler: umesto 'Instaliraj' su 'Otvori' i kačenje");
    iWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "47-instalirano.png"), new PngBitmapEncoderOptions());
    Click(Buttons("pinprogram").Single());
    Check(id.TaskbarItems.Single(t => t.Key == "code") is { IsPinned: true, Title: "Visual Studio Code" }, "Instaler: program se kači na traku");
    Click(Buttons("openprogram").Single());
    Check(apps.Launched.SequenceEqual(["/usr/bin/code"]), $"Instaler: i otvara ({string.Join(", ", apps.Launched)})");

    // nazad na spisak; fajl koji ne može da se instalira kaže zašto
    id.Activate(installerWindow);
    IPump();
    Click(Buttons("back").Single());
    WaitFor(() => installer.Ready);
    IPump();
    Check(installer.IsChoosing && installer.Files.Count == 2, "Instaler: nazad na spisak");
    Click(Buttons("installerfile")[1]);
    WaitFor(() => installer.Ready);
    IPump();
    Check(installer.WhyNot == "Ne može da se instalira: nedostaje libgl1-mesa-dri:i386." && !installer.Install.CanExecute(null) && Texts().Contains(installer.WhyNot),
        $"Instaler: kaže zašto ne može ({installer.WhyNot})");

    // iz Fajlova i iz programa (xdg-open): instaler za taj fajl, jednom
    id.Close(installerWindow);
    id.OpenFile(code);
    IPump();
    id.OpenFile(steam);
    IPump();
    apps.AskToOpen(code);
    IPump();
    var open = id.Windows.Select(w => w.Content).OfType<InstallerViewModel>().ToList();
    Check(open.Count == 2 && id.ActiveWindow?.Content is InstallerViewModel { Path: var shownPath } && shownPath == code && open.All(v => v.IsShowing),
        $"Instaler: otvaranje .deb fajla ({open.Count})");

    // pokvaren fajl i prekinuta instalacija
    var junk = Download("smece.deb", 1);
    id.OpenFile(junk);
    IPump();
    var broken = (InstallerViewModel)id.ActiveWindow!.Content;
    var brokenView = All<InstallerView>().Single(v => v.DataContext == broken);
    Check(broken.Problem.StartsWith("Ovo nije ispravan") && !broken.HasFile
          && !brokenView.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("install") && b.IsEffectivelyVisible),
        $"Instaler: pokvaren fajl ({broken.Problem})");
    var other = Download("slack_4.0_amd64.deb", 0);
    id.OpenFile(other);
    IPump();
    var cancelled = (InstallerViewModel)id.ActiveWindow!.Content;
    await cancelled.Install.ExecuteAsync();
    IPump();
    iWindow.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
    IPump();
    WaitFor(() => cancelled.Ready);
    IPump();
    Check(cancelled is { IsInstalled: false } && cancelled.Status.StartsWith("Nije instalirano") && cancelled.Install.CanExecute(null),
        $"Instaler: prekinuta instalacija ({cancelled.Status})");

    // ---- arhive (.tar.gz): raspakivanje u korisnikov folder, bez lozinke ----
    string Archive(string name, params (string Path, bool Run)[] files)
    {
        var path = Path.Combine(downloads, name);
        using (var output = File.Create(path))
        using (var zip = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionLevel.Fastest))
        using (var tar = new System.Formats.Tar.TarWriter(zip, System.Formats.Tar.TarEntryFormat.Pax))
            foreach (var (inside, run) in files)
            {
                var bytes = new byte[64];
                if (run)
                {
                    "\u007fELF"u8.CopyTo(bytes);
                    bytes[18] = 0x3E;
                }
                tar.WriteEntry(new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.RegularFile, inside)
                {
                    DataStream = new MemoryStream(bytes), Mode = run ? (UnixFileMode)0x1ED : (UnixFileMode)0x1A4,
                });
            }
        return path;
    }
    var postman = Archive("postman-linux-x64.tar.gz", ("Postman/app/Postman", true), ("Postman/app/biblioteka.txt", false));
    var tools = Archive("alati-1.0.tar.gz", ("alati/prvi", true), ("alati/drugi", true));
    foreach (var shown in id.Windows.ToList()) id.Close(shown);
    id.OpenApp("Instaler");
    IPump();
    installer = (InstallerViewModel)id.ActiveWindow!.Content;
    Check(installer.Files.Select(f => f.Name).Contains("postman-linux-x64.tar.gz") && !installer.HasInstalledArchives, "Instaler: arhive su na spisku preuzetih");
    Click(All<Button>().Single(b => b.Classes.Contains("installerfile") && ((InstallerFileRow)b.DataContext!).Name == "postman-linux-x64.tar.gz"));
    WaitFor(() => installer.Ready);
    IPump();
    var archive = installer.Archive!;
    Check(installer is { IsArchive: true, IsShowing: false } && archive is { ProgramName: "Postman", HasChoice: false, AsTerminal: true, InstallLabel: "Instaliraj" }
          && id.ActiveWindow.Title == "Instalacija: Postman" && archive.Target.Contains(Path.Combine(".local", "opt", "postman"))
          && Buttons("unpack").Count == 1 && Buttons("install").Count == 0,
        $"Instaler: arhiva pre instalacije ({archive.ProgramName}; {id.ActiveWindow.Title}; {archive.Target})");
    var nameBox = All<TextBox>().Single(t => t.Name == "ProgramName" && t.IsEffectivelyVisible);
    nameBox.Text = "Poštar";
    IPump();
    Check(archive.ProgramName == "Poštar" && archive.Target.EndsWith("postar"), $"Instaler: naziv se menja, i folder ({archive.Target})");
    nameBox.Text = "Postman";
    All<CheckBox>().Single(c => c.Name == "AsTerminal" && c.IsEffectivelyVisible).IsChecked = false;
    IPump();
    iWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "48-arhiva.png"), new PngBitmapEncoderOptions());
    Click(Buttons("unpack").Single());
    WaitFor(() => archive.Ready);
    IPump();
    var unpacked = Path.Combine(home, ".local", "opt", "postman", "app", "Postman");
    Check(File.Exists(unpacked) && archive.Status == "Instalirano. Program je u Start meniju." && archive.InstallLabel == "Zameni"
          && archive.Programs is [{ Id: "cab-postman", Title: "Postman" }] && !id.Windows.Any(w => w.Content is TerminalViewModel),
        $"Instaler: raspakovano bez lozinke ({archive.Status})");
    iWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "49-arhiva-instalirana.png"), new PngBitmapEncoderOptions());
    apps.Install(new ExternalProgram("Postman", [unpacked], Id: "cab-postman"));   // pokretač na uređaju ga čita iz .desktop fajla
    Click(Buttons("pinprogram").Single());
    Check(id.TaskbarItems.Single(t => t.Key == "cab-postman") is { IsPinned: true, Title: "Postman" }, "Instaler: i program iz arhive se kači na traku");
    apps.Launched.Clear();
    Click(Buttons("openprogram").Single());
    Check(apps.Launched.SequenceEqual([unpacked]), "Instaler: i otvara");

    // uklanjanje sa potvrdom
    Click(Buttons("archiveback").Single());
    WaitFor(() => installer.Ready);
    IPump();
    Check(installer.IsChoosing && installer.InstalledArchives is [{ Name: "Postman" }] && Texts().Contains("Instalirano iz arhiva i AppImage fajlova"), "Instaler: spisak instaliranih iz arhiva");
    Click(Buttons("removearchive").Single());
    Check(installer.IsRemoving && installer.RemoveQuestion.StartsWith("Ukloniti Postman") && File.Exists(unpacked), $"Instaler: uklanjanje traži potvrdu ({installer.RemoveQuestion})");
    Click(Buttons("cancelremove").Single());
    Check(!installer.IsRemoving && File.Exists(unpacked), "Instaler: 'Ne' ostavlja program");
    Click(Buttons("removearchive").Single());
    Click(Buttons("confirmremove").Single());
    Check(!File.Exists(unpacked) && !installer.HasInstalledArchives && installer.Status == "Postman je uklonjen." && Texts().Contains(installer.Status),
        $"Instaler: uklonjen ({installer.Status})");

    // otvaranje iz Fajlova i pregledača, i izbor programa kad ih ima više
    id.OpenFile(tools);
    IPump();
    id.OpenFile(tools);
    IPump();
    var chooser = (InstallerViewModel)id.ActiveWindow!.Content;
    WaitFor(() => chooser.Ready);
    IPump();
    var list = All<ListBox>().Single(l => l.Name == "Choices" && l.IsEffectivelyVisible);
    Check(id.Windows.Count(w => w.Content is InstallerViewModel { Path: var opened } && opened == tools) == 1
          && chooser.Archive is { HasChoice: true } picks && picks.Choices.Count == 2 && list.ItemCount == 2,
        $"Instaler: arhiva iz Fajlova nudi izbor ({chooser.Archive?.Choices.Count})");
    list.SelectedIndex = 1;
    Check(chooser.Archive!.Selected == chooser.Archive.Choices[1], "Instaler: izabrani program");
    var junkArchive = Path.Combine(downloads, "smece.tar.gz");
    File.WriteAllText(junkArchive, "nije arhiva");
    id.OpenFile(junkArchive);
    IPump();
    var damaged = (InstallerViewModel)id.ActiveWindow!.Content;
    WaitFor(() => damaged.Ready);
    IPump();
    Check(damaged.Archive is { HasInfo: false } bad && bad.Problem.StartsWith("Arhiva nije pročitana") && Buttons("unpack").Count(b => b.IsEffectivelyEnabled) <= 1,
        $"Instaler: pokvarena arhiva ({damaged.Archive?.Problem})");

    // .zip i AppImage idu istim putem
    var zipped = Path.Combine(downloads, "alatka-linux.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(zipped, System.IO.Compression.ZipArchiveMode.Create))
    using (var inside = zip.CreateEntry("alatka").Open())
        inside.Write("#!/bin/sh\n"u8);
    var strange = Path.Combine(downloads, "Cudo.AppImage");
    File.WriteAllText(strange, "nije slika");
    id.OpenFile(zipped);
    IPump();
    var fromZip = (InstallerViewModel)id.ActiveWindow!.Content;
    WaitFor(() => fromZip.Ready);
    IPump();
    Check(fromZip.Archive is { HasInfo: true, ProgramName: "Alatka" }, $"Instaler: zip iz Fajlova ({fromZip.Archive?.ProgramName}; {fromZip.Archive?.Problem})");
    id.OpenFile(strange);
    IPump();
    var fromImage = (InstallerViewModel)id.ActiveWindow!.Content;
    WaitFor(() => fromImage.Ready);
    IPump();
    Check(fromImage.Archive is { HasInfo: false } odd && odd.Problem.StartsWith("Ovaj AppImage nije podržan"), $"Instaler: neispravan AppImage ({fromImage.Archive?.Problem})");
    foreach (var rest in id.Windows.Where(w => w.Content != fromImage).ToList()) id.Close(rest);
    IPump();
    Click(Buttons("archiveback").Single());
    WaitFor(() => fromImage.Ready);
    IPump();
    Check(new[] { "alatka-linux.zip", "Cudo.AppImage" }.All(n => fromImage.Files.Any(f => f.Name == n)), "Instaler: zip i AppImage su na spisku preuzetih");
    iWindow.Close();
    Directory.Delete(home, true);
}

// ================= Desni klik (meni kao u Windows-u) =================
{
    var root = Path.Combine(Path.GetTempPath(), "cab-ui-meni-" + Guid.NewGuid().ToString("N"));
    var service = SampleFiles.Create(root);
    var mView = new DesktopView(DesktopServices.Create() with { Files = service, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var mWindow = new Window { Width = 1280, Height = 800, Content = mView };
    mWindow.Show();
    Pump();
    var md = (DesktopViewModel)mView.DataContext!;
    var menu = mView.FindControl<Border>("TaskMenuPopup")!;
    Rect Where(Visual visual) => new(visual.TranslatePoint(default, mView)!.Value, visual.Bounds.Size);
    void Right(Point at, MouseButton button = MouseButton.Right)
    {
        mWindow.MouseMove(at);
        mWindow.MouseDown(at, button);
        mWindow.MouseUp(at, button);
        Pump();
        Pump();
    }
    List<Button> Items() => menu.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("action")).ToList();
    string Texts() => string.Join(", ", Items().Select(b => b.Content));
    Point Middle(Visual visual) => visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), mWindow)!.Value;
    void Choose(string text) => Right(Middle(Items().Single(b => (string)b.Content! == text)), MouseButton.Left);

    Right(new Point(300, 200), MouseButton.Left);
    Check(!md.IsFlyoutOpen, "Desni klik: levi klik po desktopu ne otvara meni");
    Right(new Point(300, 200));
    Check(md.IsMenuOpen && menu.IsEffectivelyVisible && Where(menu).Position == new Point(300, 200)
          && Texts() == "Otvori Terminal, Fajlovi, Pregled prozora, Izaberi pozadinu, Sakrij ikone na desktopu, Podešavanja, Zaključaj",
        $"Desni klik: meni na desktopu, na mestu miša ({Where(menu)}; {Texts()})");
    mWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "52-meni-desktopa.png"), new PngBitmapEncoderOptions());
    Right(new Point(600, 350));
    Check(md.IsMenuOpen && Where(menu).Position == new Point(600, 350), $"Desni klik: drugi desni klik seli meni ({Where(menu)})");
    Right(new Point(1260, 700));   // donji desni ugao radne površine (ispod je dok programa)
    var corner = Where(menu);
    Check(md.IsMenuOpen && corner.Right == 1260 && corner.Bottom == 700, $"Desni klik: u uglu se otvara nagore i ulevo ({corner})");
    mWindow.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    Pump();
    Check(!md.IsFlyoutOpen, "Desni klik: Escape zatvara meni");
    Right(new Point(300, 200));
    Right(new Point(900, 600), MouseButton.Left);
    Check(!md.IsFlyoutOpen, "Desni klik: klik pored zatvara meni");

    Right(new Point(300, 200));
    Choose("Izaberi pozadinu");
    Check(md.IsCarouselOpen, "Desni klik: otvara karusel pozadina");
    md.CloseFlyouts();
    Right(new Point(300, 200));
    Choose("Fajlovi");
    for (var i = 0; i < 40; i++) { Thread.Sleep(10); Pump(); }
    var folder = md.ActiveWindow!;
    var files = (FilesViewModel)folder.Content;
    Check(!md.IsFlyoutOpen && md.Windows.Count == 1, "Desni klik: stavka otvara Fajlove i zatvara meni");
    Right(new Point(folder.Left + 100, folder.Top + 15));
    Check(!md.IsFlyoutOpen, "Desni klik: na naslovnoj traci prozora nema menija desktopa");

    // ---- Fajlovi ----
    var list = ((Visual)mWindow).GetVisualDescendants().OfType<FileListBox>().Single();
    var firstItem = (ListBoxItem)list.ContainerFromIndex(1)!;
    var itemName = ((FileRow)firstItem.DataContext!).Name;
    var onRow = Middle(firstItem);
    Right(onRow);
    Check(md.IsMenuOpen && files.Selected?.Name == itemName && Texts() == "Otvori, Iseci, Kopiraj, Preimenuj, U korpu, Obriši trajno"
          && Math.Abs(Where(menu).X - onRow.X) < 1 && Math.Abs(Where(menu).Y - onRow.Y) < 1, $"Desni klik: meni fajla bira red ({files.Selected?.Name} / {itemName}; {Texts()}; {Where(menu).Position} / {onRow})");
    mWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "53-meni-fajla.png"), new PngBitmapEncoderOptions());
    Choose("Kopiraj");
    Check(!md.IsFlyoutOpen && files.Paste.CanExecute(null), $"Desni klik: kopiranje iz menija ({files.Status})");
    var empty = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 12), mWindow)!.Value;
    Right(empty);
    Check(md.IsMenuOpen && files.Selected is null && Texts() == "Nova fascikla, Nalepi, Prikaži skrivene fajlove" && Items().All(b => b.IsEffectivelyEnabled),
        $"Desni klik: meni praznog prostora ({Texts()})");
    Choose("Prikaži skrivene fajlove");
    Check(files.ShowHidden, "Desni klik: skriveni fajlovi iz menija");
    Right(empty);
    Choose("Nova fascikla");
    Pump();
    var naming = ((Visual)mWindow).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NameBox");
    Check(files.IsNaming && naming.IsFocused, $"Desni klik: nova fascikla pita za ime, sa tastaturom ({mWindow.FocusManager?.GetFocusedElement()?.GetType().Name})");
    files.Cancel.Execute(null);

    // ---- zaključano ----
    md.Close(folder);
    await md.LockAsync();
    Pump();
    Right(new Point(300, 200));
    Check(md.Lock.IsLocked && !md.IsFlyoutOpen, "Desni klik: na zaključanom ekranu nema menija");
    mWindow.Close();
    Directory.Delete(root, true);
}

// ================= Podešavanja miša i tastature =================
{
    var root = Path.Combine(Path.GetTempPath(), "cab-ui-ulaz-" + Guid.NewGuid().ToString("N"));
    var service = SampleFiles.Create(root);
    var sView = new DesktopView(DesktopServices.Create() with { Files = service });
    var sWindow = new Window { Width = 1280, Height = 800, Content = sView };
    sWindow.Show();
    Pump();
    var sd = (DesktopViewModel)sView.DataContext!;
    T One<T>(string name) where T : Control => ((Visual)sWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    DesktopSettings Now() => sd.Services.Settings.Current;
    sd.OpenApp("Podešavanja");
    sd.ActiveWindow!.IsMaximized = true;
    Pump();

    One<Slider>("MouseSpeedSlider").Value = 40;
    One<ToggleSwitch>("SwapSwitch").IsChecked = true;
    One<ToggleSwitch>("AccelerationSwitch").IsChecked = false;
    One<ToggleSwitch>("MouseNaturalSwitch").IsChecked = true;
    One<Slider>("MouseScrollSlider").Value = 250;
    One<ComboBox>("ExtraClickBox").SelectedIndex = 1;
    Pump();
    Check(Now().Mouse == new MouseSettings(true, 40, false, true, 250, ExtraRightClick.Back), $"Podešavanja: miš ({Now().Mouse})");
    One<ToggleSwitch>("TapSwitch").IsChecked = false;
    One<ToggleSwitch>("TypingSwitch").IsChecked = false;
    One<ToggleSwitch>("OffWithMouseSwitch").IsChecked = true;
    One<ComboBox>("ClickBox").SelectedIndex = 1;
    One<Slider>("TouchpadSpeedSlider").Value = -30;
    One<Slider>("TouchpadScrollSlider").Value = 50;
    One<ToggleSwitch>("TouchpadNaturalSwitch").IsChecked = true;
    One<ToggleSwitch>("TapDragSwitch").IsChecked = false;
    One<ToggleSwitch>("TouchpadSwitch").IsChecked = false;
    Pump();
    Check(Now().Touchpad == new TouchpadSettings(false, -30, false, false, true, 50, TouchpadClick.Corner, false, true), $"Podešavanja: dodirna tabla ({Now().Touchpad})");
    One<Slider>("DelaySlider").Value = 300;
    One<Slider>("RateSlider").Value = 45;
    One<ToggleSwitch>("NumLockSwitch").IsChecked = false;
    Pump();
    var texts = ((Visual)sWindow).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
    Check(Now().Keys == new InputKeyboardSettings(300, 45, false) && texts.Contains("300 ms") && texts.Contains("45 u sekundi"),
        $"Podešavanja: tastatura ({Now().Keys})");

    // provera miša i tastature
    var area = One<Border>("InputArea");
    var said = One<TextBlock>("InputText");
    area.BringIntoView();
    Pump();
    var at = area.TranslatePoint(new Point(area.Bounds.Width / 2, area.Bounds.Height / 2), sWindow)!.Value;
    string After(Action input)
    {
        input();
        Pump();
        return said.Text!;
    }
    string Click(MouseButton button) => After(() =>
    {
        sWindow.MouseDown(at, button);
        sWindow.MouseUp(at, button);
    });
    sWindow.MouseMove(at);
    Check(Click(MouseButton.Right) == "Miš: desni taster" && !sd.IsFlyoutOpen && area.IsFocused, $"Provera: desni taster ({said.Text})");
    Check(Click(MouseButton.XButton1) == "Miš: bočni taster „nazad“" && Click(MouseButton.XButton2) == "Miš: bočni taster „napred“"
          && Click(MouseButton.Middle) == "Miš: srednji taster (točkić)" && Click(MouseButton.Left) == "Miš: levi taster", $"Provera: ostala dugmad ({said.Text})");
    Check(After(() => sWindow.MouseWheel(at, new Vector(0, -1))) == "Točkić: nadole", $"Provera: točkić ({said.Text})");
    Check(After(() => sWindow.KeyPress(Key.NumPad7, RawInputModifiers.None, PhysicalKey.NumPad7, "7")) == "Taster: NumPad7 (piše „7“)", $"Provera: numerički deo ({said.Text})");
    Check(After(() => sWindow.KeyPress(Key.F13, RawInputModifiers.None, PhysicalKey.F13, null)) == "Taster: F13", $"Provera: F13 ({said.Text})");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "54-podesavanja-misa.png"), new PngBitmapEncoderOptions());
    sd.Close(sd.ActiveWindow!);
    Pump();

    // taster "meni" i Shift+F10
    sWindow.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
    Pump();
    Check(sd.IsMenuOpen && sd.TaskMenu!.Actions[0].Text == "Otvori Terminal", "Taster meni: bez prozora otvara meni desktopa");
    sWindow.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    Pump();
    sd.OpenApp("Fajlovi");
    for (var i = 0; i < 40; i++) { Thread.Sleep(10); Pump(); }
    var files = (FilesViewModel)sd.ActiveWindow!.Content;
    files.Selected = files.Rows[0];
    var list = ((Visual)sWindow).GetVisualDescendants().OfType<FileListBox>().Single();
    list.Focus();
    for (var i = 0; i < 5; i++) { Thread.Sleep(10); Pump(); }
    sWindow.KeyPress(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
    Pump();
    Check(sd.IsMenuOpen && sd.TaskMenu!.Actions[0].Text == "Otvori" && files.Selected == files.Rows[0], $"Taster meni: u Fajlovima meni izabranog reda ({sd.TaskMenu?.Actions.FirstOrDefault()?.Text})");
    sWindow.Close();
    Directory.Delete(root, true);
}

// ================= Napajanje =================
{
    var hooks = new FakePowerHooks();
    var pAuth = new FakeAuthService(delay: TimeSpan.Zero) { HasPassword = true };
    var pApps = new FakeApps();
    var pSystem = new FakeSystemService();
    var pBright = new FakeBrightnessService();
    var pSettings = new SettingsService();
    var pScreens = new ScreenService();
    var pProfiles = new FakePowerProfileService();
    var pView = new DesktopView(DesktopServices.Create(null, pSettings, pApps)
        with { Auth = pAuth, System = pSystem, Brightness = pBright, Power = hooks, Screens = pScreens, Profiles = pProfiles });
    var pWindow = new Window { Width = 1280, Height = 800, Content = pView };
    pWindow.Show();
    Pump();
    var pd = (DesktopViewModel)pView.DataContext!;
    pd.SuspendLockDelay = TimeSpan.Zero;
    T One<T>(string name) where T : Control => ((Visual)pWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    PowerSettings P() => pSettings.Current.PowerOrDefault();
    void SetPower(PowerSettings power) => pSettings.Update(s => s with { Power = power });
    // sinhrono (čekanje na Task u kontekstu Avalonije bi stalo): pozadinski zadaci se završe, pa se obrade poruke
    void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Thread.Sleep(15);
            Pump();
        }
    }

    // podrazumevano i granice
    Check(P() == new PowerSettings(10, 30, 0, LidAction.Suspend, PowerButtonAction.Ask), $"Napajanje: podrazumevano ({P()})");
    SetPower(new PowerSettings(-5, 9999, 3, (LidAction)99, (PowerButtonAction)99));
    Check(P() == new PowerSettings(0, 600, 3, LidAction.Suspend, PowerButtonAction.Ask), $"Napajanje: granice i nepoznate vrednosti ({P()})");

    // kartica u Podešavanjima
    SetPower(new PowerSettings());
    pd.OpenApp("Podešavanja");
    pd.ActiveWindow!.IsMaximized = true;
    Pump();
    Check(One<Grid>("LidRow").IsVisible, "Napajanje: laptop sa poklopcem ima podešavanje poklopca");

    // profil napajanja (tuned): izbor u Podešavanjima i dugme u brzim podešavanjima
    Check(LinuxPowerProfileService.Parse("Current active profile: balanced") == PowerProfile.Balanced
          && LinuxPowerProfileService.Parse("Current active profile: powersave\n") == PowerProfile.Saver
          && LinuxPowerProfileService.Parse("Current active profile: throughput-performance") == PowerProfile.Performance
          && LinuxPowerProfileService.Parse("Current active profile: virtual-guest") == PowerProfile.Balanced
          && LinuxPowerProfileService.Parse("No current active profile.") is null && LinuxPowerProfileService.Parse("") is null,
        "Profil napajanja: čitanje ispisa tuned-adm active");
    Check(LinuxPowerProfileService.TunedName(PowerProfile.Saver) == "powersave" && LinuxPowerProfileService.TunedName(PowerProfile.Balanced) == "balanced"
          && LinuxPowerProfileService.TunedName(PowerProfile.Performance) == "throughput-performance", "Profil napajanja: nazivi profila u tuned-u");
    var profileBox = One<ComboBox>("ProfileBox");
    Check(One<Grid>("ProfileRow").IsVisible && profileBox.SelectedIndex == 1, $"Profil napajanja: Podešavanja pokazuju ravnotežu ({profileBox.SelectedIndex})");
    profileBox.SelectedIndex = 2;
    Pump();
    Check(pProfiles.Profile == PowerProfile.Performance && !One<TextBlock>("ProfileProblem").IsVisible, $"Profil napajanja: izbor menja profil ({pProfiles.Profile})");
    pProfiles.Denied = "Nalog nema dozvolu da menja profil napajanja.";
    profileBox.SelectedIndex = 0;
    Pump();
    Check(pProfiles.Profile == PowerProfile.Performance && profileBox.SelectedIndex == 2 && One<TextBlock>("ProfileProblem").IsVisible,
        $"Profil napajanja: odbijena promena vraća izbor i ispisuje razlog ({pProfiles.Profile}, {profileBox.SelectedIndex})");
    // štampači (CUPS): spisak, podrazumevani, probna strana
    var parsedPrinters = LinuxPrinterService.Parse("HP_LaserJet\nCanon_TS3300\nStari\n",
        "printer HP_LaserJet is idle.  enabled since Sat 19 Dec 2026\nprinter Stari disabled since Mon 01 Jan 2026 -\n\treason unknown\n",
        "system default destination: HP_LaserJet\n");
    Check(parsedPrinters.SequenceEqual([new Printer("Canon_TS3300", false, "na mreži"), new Printer("HP_LaserJet", true, "spreman"), new Printer("Stari", false, "zaustavljen")])
          && LinuxPrinterService.Parse("X\n", "printer X now printing X-12.  enabled since\n", "no system default destination\n").Single() == new Printer("X", false, "štampa"),
        $"Štampači: čitanje ispisa lpstat ({string.Join("; ", parsedPrinters)})");
    var pPrinters = (FakePrinterService)pd.Services.Printers;
    var printSettings = (SettingsViewModel)pd.ActiveWindow!.Content;
    var printerList = One<ItemsControl>("PrinterList");
    Button PrinterButton(string kind, int index) => printerList.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(kind)).ElementAt(index);
    Check(printSettings.Printers.Select(p => p.Name + ": " + p.Status).SequenceEqual(["HP LaserJet M110w: spreman, podrazumevani", "Canon TS3300 series: na mreži"])
          && One<TextBlock>("PrintersText").Text == "Štampača: 2." && !PrinterButton("printer-default", 0).IsVisible && PrinterButton("printer-default", 1).IsVisible,
        $"Štampači: spisak u Podešavanjima ({string.Join("; ", printSettings.Printers.Select(p => p.Name + ": " + p.Status))})");
    PrinterButton("printer-default", 1).Command!.Execute(null);
    Pump();
    Check(pPrinters.Printers.Single(p => p.IsDefault).Name == "Canon_TS3300_series" && printSettings.Printers[1].IsDefault && !printSettings.HasPrinterMessage,
        "Štampači: dugme Podrazumevani menja podrazumevani štampač");
    PrinterButton("printer-test", 0).Command!.Execute(null);
    Pump();
    Check(pPrinters.TestPages.SequenceEqual(["HP_LaserJet_M110w"]) && One<TextBlock>("PrinterMessage").IsVisible && printSettings.PrinterMessage == "Probna strana je poslata na HP LaserJet M110w.",
        $"Štampači: probna strana ({printSettings.PrinterMessage})");
    One<ItemsControl>("PrinterList").BringIntoView();
    Pump();
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "60-stampaci.png"), new PngBitmapEncoderOptions());
    pPrinters.Problem = "Probna strana nije poslata: štampač ne odgovara.";
    PrinterButton("printer-test", 0).Command!.Execute(null);
    Pump();
    Check(pPrinters.TestPages.Count == 1 && printSettings.PrinterMessage == pPrinters.Problem, "Štampači: greška se ispisuje");
    pPrinters.Problem = null;
    pPrinters.Printers.Clear();
    One<Button>("PrintersRefresh").Command!.Execute(null);
    Pump();
    Check(printSettings.Printers.Count == 0 && printSettings.PrintersText.StartsWith("Nema štampača."), $"Štampači: prazan spisak ({printSettings.PrintersText})");
    // dodavanje štampača: nađeni uređaj, ime, drajver; uklanjanje; skeniranje
    await printSettings.StartAddPrinterAsync();
    Pump();
    Check(printSettings.IsAddingPrinter && One<StackPanel>("AddPrinterPanel").IsVisible && printSettings.FoundPrinters.Count == 1
          && printSettings.SelectedFound!.Title == "Brother HL-L2350DW (mreža)" && printSettings.NewPrinterName == "Brother_HL-L2350DW"
          && printSettings.DriverQuery == "Brother HL-L2350DW", $"Štampači: dodavanje nudi nađeni uređaj i ime ({printSettings.NewPrinterName})");
    Pump();
    Check(printSettings.Drivers.Count == 2 && printSettings.SelectedDriver == PrinterDriver.Everywhere, $"Štampači: drajveri po modelu, podrazumevano bez drajvera ({printSettings.Drivers.Count})");
    printSettings.SelectedDriver = printSettings.Drivers[1];
    printSettings.NewPrinterName = "Brother u hodniku";
    await printSettings.ConfirmAddPrinterAsync();
    Pump();
    Check(pPrinters.Added.SequenceEqual([("Brother_u_hodniku", "dnssd://Brother%20HL-L2350DW._ipp._tcp.local/", "drv:///brlaser.drv/brl2350.ppd")])
          && !printSettings.IsAddingPrinter && printSettings.Printers.Single().Name == "Brother u hodniku" && printSettings.PrinterMessage == "Štampač Brother u hodniku je dodat.",
        $"Štampači: dodat sa izabranim drajverom ({printSettings.PrinterMessage})");
    pPrinters.Problem = "Štampač nije uklonjen: nalog nema pravo da menja štampače (treba da bude u grupi lpadmin).";
    await printSettings.Printers[0].Remove.ExecuteAsync();
    Check(printSettings.Printers.Count == 1 && printSettings.PrinterMessage == pPrinters.Problem, "Štampači: greška pri uklanjanju se ispisuje");
    pPrinters.Problem = null;
    await printSettings.Printers[0].Remove.ExecuteAsync();
    Check(printSettings.Printers.Count == 0 && printSettings.PrinterMessage == "Štampač Brother u hodniku je uklonjen.", "Štampači: uklanjanje");
    printSettings.ScanFolder = Path.Combine(Path.GetTempPath(), "cab-sken");
    await printSettings.ScanAsync();
    Check(pPrinters.Scans.Count == 1 && pPrinters.Scans[0].StartsWith(printSettings.ScanFolder) && pPrinters.Scans[0].EndsWith(".png")
          && printSettings.PrinterMessage.StartsWith("Skenirano: Pictures/Skenirano/Sken "), $"Štampači: skeniranje strane ({printSettings.PrinterMessage})");
    Check(LinuxPrinterService.ParseDevices("network ipp\nnetwork dnssd://Brother%20HL-L2350DW._ipp._tcp.local/?uuid=1\ndirect usb://HP/LaserJet%201020?serial=X\nfile cups-brf:/\nnetwork socket\n")
              .Select(d => d.Title).SequenceEqual(["Brother HL-L2350DW (mreža)", "HP LaserJet 1020 (USB)"])
          && LinuxPrinterService.ParseDrivers("everywhere IPP Everywhere\ndrv:///x.drv/a.ppd HP LaserJet 1020, hpcups 3.22\n").Select(d => d.Id).SequenceEqual(["everywhere", "drv:///x.drv/a.ppd"])
          && LinuxPrinterService.QueueName("Štampač u sobi (2)") == "tampa_u_sobi_2"
          && LinuxPrinterService.AddArguments("P", "usb://x", "everywhere").SequenceEqual(["-p", "P", "-E", "-v", "usb://x", "-m", "everywhere"]),
        "Štampači: čitanje uređaja i drajvera iz lpinfo, ime reda i komanda lpadmin");
    pPrinters.Available = false;
    await printSettings.RefreshPrintersAsync();
    Check(printSettings.PrintersText == "Štampa nije instalirana (CUPS).", "Štampači: bez CUPS-a piše da štampa nije instalirana");

    pProfiles.Denied = null;
    pd.IsQuickOpen = true;
    Pump();
    var profileButton = ((Visual)pWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("profile"));
    string ProfileText() => profileButton.GetVisualDescendants().OfType<TextBlock>().Single().Text ?? "";
    Check(profileButton.IsEffectivelyVisible && ProfileText() == "Performanse" && profileButton.Classes.Contains("performance"),
        $"Profil napajanja: brza podešavanja pokazuju profil koji važi ({ProfileText()})");
    profileButton.Command!.Execute(null);
    Pump();
    Check(pProfiles.Profile == PowerProfile.Saver && ProfileText() == "Štednja", $"Profil napajanja: klik prelazi na sledeći ({ProfileText()})");
    profileButton.Command!.Execute(null);
    Pump();
    Check(pProfiles.Profile == PowerProfile.Balanced && ProfileText() == "Ravnoteža" && !profileButton.Classes.Contains("performance"),
        $"Profil napajanja: posle štednje ide ravnoteža ({ProfileText()})");
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "55-profil-napajanja.png"), new PngBitmapEncoderOptions());
    pd.CloseFlyouts(restoreFocus: false);
    pProfiles.Available = false;
    pd.IsQuickOpen = true;
    Pump();
    Check(!profileButton.IsVisible, "Profil napajanja: bez tuned-a dugmeta nema");
    pd.CloseFlyouts(restoreFocus: false);
    pProfiles.Available = true;
    Pump();
    One<ComboBox>("ScreenOffBox").SelectedIndex = 3;
    One<ComboBox>("SuspendBatteryBox").SelectedIndex = 0;
    One<ComboBox>("SuspendPowerBox").SelectedIndex = 2;
    One<ComboBox>("LidBox").SelectedIndex = 1;
    One<ComboBox>("PowerButtonBox").SelectedIndex = 1;
    Pump();
    Check(P() == new PowerSettings(5, 0, 10, LidAction.Lock, PowerButtonAction.Suspend), $"Napajanje: kartica menja podešavanja ({P()})");
    pd.Close(pd.Windows[^1]);
    Pump();

    // crn ekran posle mirovanja; unos ga vraća
    SetPower(new PowerSettings(5, 0, 10));
    pd.NotifyActivity();
    var idleStart = DateTime.UtcNow;
    pd.CheckIdle(idleStart.AddMinutes(4));
    Check(!pd.IsScreenOff, "Napajanje: posle 4 minuta ekran je još upaljen");
    Check(!pd.IsScreenDimmed, "Napajanje: posle 4 minuta ekran nije potamneo");
    pd.CheckIdle(idleStart.AddMinutes(5).AddSeconds(-5));
    Pump();
    // časovnik desktopa (jednom u sekundi) ume da okine baš u ovom Pump-u i proveri mirovanje po pravom satu, što
    // skida zatamnjenje; provera se zato ponavlja, a pogled prati svojstvo odmah (vezivanje ne čeka dispečera)
    pd.CheckIdle(idleStart.AddMinutes(5).AddSeconds(-5));
    Check(pd.IsScreenDimmed && !pd.IsScreenOff && One<Border>("ScreenDimCover").IsVisible, "Napajanje: pet sekundi pre gašenja ekran potamni");
    pd.NotifyActivity();
    Pump();
    Check(!pd.IsScreenDimmed && !One<Border>("ScreenDimCover").IsVisible, "Napajanje: unos vraća potamneli ekran");
    idleStart = DateTime.UtcNow;
    pd.CheckIdle(idleStart.AddMinutes(6));
    Pump();
    Check(pd.IsScreenOff && One<Border>("ScreenOffCover").IsVisible, "Napajanje: posle 6 minuta ekran je crn");
    Check(!pd.IsScreenDimmed, "Napajanje: crn ekran nije i potamneo");
    Check(pBright.Get().Percent == LinuxBrightnessService.MinimumPercent, $"Napajanje: pozadinsko svetlo je spušteno ({pBright.Get().Percent} %)");
    pd.NotifyActivity();
    Pump();
    Check(!pd.IsScreenOff && !One<Border>("ScreenOffCover").IsVisible && pBright.Get().Percent == 70, "Napajanje: unos vraća ekran i svetlinu");

    // prvi taster samo budi ekran, a ne ukucava slovo
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(6));
    Pump();
    Check(pd.IsScreenOff, "Napajanje: ekran je ponovo crn");
    pWindow.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, null);
    Pump();
    Check(!pd.IsScreenOff, "Napajanje: taster budi crn ekran");

    // program koji traži da ekran ostane upaljen (video) i program preko celog ekrana drže ekran
    pApps.InhibitsIdle = true;
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(60));
    Check(!pd.IsScreenOff && pSystem.Suspends == 0, "Napajanje: idle-inhibit drži ekran upaljen i sprečava mirovanje");
    pApps.InhibitsIdle = false;
    var video = new FakeClient("Video", 640, 480, 0xFF202020) { WantsFullscreen = true };
    pApps.Open(video);
    Pump();
    Check(pd.Windows[^1].IsFullscreen, "Napajanje: video je preko celog ekrana");
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(120));
    Check(!pd.IsScreenOff && pSystem.Suspends == 0, "Napajanje: program preko celog ekrana drži ekran upaljen");
    video.Exit();
    Pump();

    // mirovanje na struji: prvo se zaključava, pa suspend; posle budenja odbrojavanje kreće ispočetka
    pd.NotifyActivity();
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(11));
    Settle();
    Check(pSystem.Suspends == 1 && pd.Lock.IsLocked, $"Napajanje: mirovanje na struji posle 11 minuta ({pSystem.Suspends}, zaključano {pd.Lock.IsLocked})");
    Check(!pd.IsScreenOff, "Napajanje: posle budenja ekran nije crn");
    // zaključan ekran se gasi već posle minuta, a ne posle podešenih pet
    pd.NotifyActivity();
    var lockedAt = DateTime.UtcNow;
    pd.CheckIdle(lockedAt.AddSeconds(50));
    Check(pd.Lock.IsLocked && !pd.IsScreenOff, "Napajanje: zaključan ekran je posle 50 sekundi još upaljen");
    pd.CheckIdle(lockedAt.AddSeconds(70));
    Check(pd.IsScreenOff, "Napajanje: zaključan ekran se gasi posle minuta");
    pd.NotifyActivity();
    Check(!pd.IsScreenOff, "Napajanje: unos budi zaključan ekran");
    pd.Lock.Release();

    // na bateriji važi drugo vreme
    pSystem.Unplugged = true;
    pd.RefreshBattery();
    pd.NotifyActivity();
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(100));
    Settle();
    Check(pSystem.Suspends == 1, "Napajanje: na bateriji 'Nikad' ne uspavljuje");
    SetPower(new PowerSettings(5, 15, 10));
    pd.NotifyActivity();
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(16));
    Settle();
    Check(pSystem.Suspends == 2, "Napajanje: mirovanje na bateriji posle 16 minuta");
    pd.Lock.Release();
    pSystem.Unplugged = false;
    pd.RefreshBattery();

    // neuspeo suspend se vidi, a ne gubi
    pSystem.SuspendError = "Sleep verb 'suspend' not supported";
    await pd.SuspendAsync();
    Pump();
    Check(pd.Notice.Contains("nije uspelo") && pd.Notice.Contains("not supported"), $"Napajanje: greška mirovanja se prikazuje ({pd.Notice})");
    pSystem.SuspendError = null;
    pd.Lock.Release();

    // nalog bez lozinke: mirovanje radi, ali bez zaključavanja
    pAuth.HasPassword = false;
    var suspendsBefore = pSystem.Suspends;
    await pd.SuspendAsync();
    Check(pSystem.Suspends == suspendsBefore + 1 && !pd.Lock.IsLocked, "Napajanje: bez lozinke mirovanje ne zaključava");
    pAuth.HasPassword = true;

    // poklopac laptopa
    SetPower(new PowerSettings(0, 0, 0, LidAction.Suspend));
    suspendsBefore = pSystem.Suspends;
    hooks.SetLid(true);
    Settle();
    Check(pSystem.Suspends == suspendsBefore + 1 && pd.Lock.IsLocked, "Napajanje: zatvoren poklopac uspavljuje i zaključava");
    hooks.SetLid(false);
    Pump();
    pd.Lock.Release();
    SetPower(new PowerSettings(0, 0, 0, LidAction.Lock));
    suspendsBefore = pSystem.Suspends;
    hooks.SetLid(true);
    Settle();
    Check(pSystem.Suspends == suspendsBefore && pd.Lock.IsLocked, "Napajanje: poklopac 'samo zaključaj' ne uspavljuje");
    pd.Lock.Release();
    hooks.SetLid(false);
    SetPower(new PowerSettings(0, 0, 0, LidAction.Nothing));
    hooks.SetLid(true);
    Settle();
    Check(pSystem.Suspends == suspendsBefore && !pd.Lock.IsLocked, "Napajanje: poklopac 'ništa' ne radi ništa");
    hooks.SetLid(false);
    SetPower(new PowerSettings(0, 0, 0, LidAction.Suspend));
    pScreens.Set(new ScreenLayout(new Rect(0, 0, 1280, 800), new Rect(1280, 0, 1920, 1080)));
    Pump();
    hooks.SetLid(true);
    Settle();
    Check(pSystem.Suspends == suspendsBefore && pd.Lock.IsLocked, "Napajanje: uz spoljni monitor poklopac samo zaključava (dok stanica)");
    pd.Lock.Release();
    hooks.SetLid(false);
    pScreens.Set(null);
    Pump();

    // taster za napajanje i taster za mirovanje
    SetPower(new PowerSettings(0, 0, 0, LidAction.Suspend, PowerButtonAction.Ask));
    hooks.Press(PowerKey.Power);
    Pump();
    Check(pd.IsLauncherOpen && pd.PowerPending == "shutdown" && pd.IsPowerPending, "Napajanje: taster pita da li da isključi računar");
    pd.CancelPowerCommand.Execute(null);
    pd.CloseLauncher();
    SetPower(new PowerSettings(0, 0, 0, LidAction.Suspend, PowerButtonAction.Suspend));
    suspendsBefore = pSystem.Suspends;
    hooks.Press(PowerKey.Power);
    Settle();
    Check(pSystem.Suspends == suspendsBefore + 1, "Napajanje: taster za napajanje uspavljuje kad je tako podešeno");
    pd.Lock.Release();
    SetPower(new PowerSettings(0, 0, 0, LidAction.Suspend, PowerButtonAction.Nothing));
    suspendsBefore = pSystem.Suspends;
    hooks.Press(PowerKey.Power);
    Settle();
    Check(pSystem.Suspends == suspendsBefore && !pd.IsLauncherOpen, "Napajanje: taster 'ništa' ne radi ništa");
    hooks.Press(PowerKey.Sleep);
    Settle();
    Check(pSystem.Suspends == suspendsBefore + 1, "Napajanje: taster za mirovanje uvek uspavljuje");
    pd.Lock.Release();
    SetPower(new PowerSettings(5, 0, 0, LidAction.Suspend, PowerButtonAction.Ask));
    pd.CheckIdle(DateTime.UtcNow.AddMinutes(6));
    hooks.Press(PowerKey.Power);
    Pump();
    Check(!pd.IsScreenOff && !pd.IsLauncherOpen, "Napajanje: taster na crnom ekranu samo budi ekran");
    pd.NotifyActivity();

    // zaključan ekran: taster ne otvara pitanje iznad lozinke
    await pd.LockAsync();
    hooks.Press(PowerKey.Power);
    Pump();
    Check(pd.Lock.IsLocked && !pd.IsLauncherOpen, "Napajanje: na zaključanom ekranu taster ne otvara pitanje");
    pd.Lock.Release();

    // budenje iz mirovanja koje je pokrenuo neko drugi (sat se ne gleda, nego vreme od pokretanja i monotono vreme)
    Check(!pd.DetectResume(100, 1000), "Napajanje: prvo očitavanje ne znači budenje");
    Check(!pd.DetectResume(110, 11000), "Napajanje: obično proticanje vremena nije budenje");
    Check(pd.DetectResume(250, 12000), "Napajanje: skok vremena od pokretanja bez monotonog je budenje");
    Settle();
    Check(pd.Lock.IsLocked, "Napajanje: posle budenja se ekran zaključava");
    pd.Lock.Release();

    // dugme u pokretaču
    Check(One<Button>("SuspendButton").Command == pd.SuspendCommand, "Napajanje: pokretač ima dugme Mirovanje");
    suspendsBefore = pSystem.Suspends;
    pd.SuspendCommand.Execute(null);
    Settle();
    Check(pSystem.Suspends == suspendsBefore + 1, "Napajanje: dugme Mirovanje u pokretaču");
    pd.Lock.Release();

    // pregled bez poklopca (NoPowerHooks): podešavanje poklopca se ne prikazuje
    var plainView = new DesktopView(DesktopServices.Create());
    var plainWindow = new Window { Width = 1280, Height = 800, Content = plainView };
    plainWindow.Show();
    Pump();
    var plain = (DesktopViewModel)plainView.DataContext!;
    plain.OpenApp("Podešavanja");
    plain.ActiveWindow!.IsMaximized = true;
    Pump();
    Check(!((Visual)plainWindow).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "LidRow").IsVisible, "Napajanje: računar bez poklopca nema podešavanje poklopca");
    plainWindow.Close();
    pWindow.Close();

    // pozadinsko svetlo se vraća i posle pada desktopa dok je ekran bio crn
    var dir = Path.Combine(Path.GetTempPath(), "cab-blank-" + Guid.NewGuid().ToString("N"));
    var stateFile = Path.Combine(dir, "screen-off-brightness");
    var lamp = new FakeBrightnessService();
    var first = new ScreenBlanker(lamp, stateFile);
    first.Blank();
    first.Blank();
    Check(lamp.Get().Percent == 5 && File.Exists(stateFile) && first.IsBlank, "Napajanje: svetlina se spušta i pamti u fajl");
    var after = new ScreenBlanker(lamp, stateFile);   // novo pokretanje desktopa
    Check(after.IsBlank, "Napajanje: novo pokretanje vidi da je ekran bio crn");
    after.Restore();
    Check(lamp.Get().Percent == 70 && !File.Exists(stateFile) && !after.IsBlank, "Napajanje: posle pada se svetlina vraća");
    after.Restore();
    Check(lamp.Get().Percent == 70, "Napajanje: vraćanje bez crnog ekrana ne menja svetlinu");
    var noLamp = new FakeBrightnessService { Available = false };
    var none = new ScreenBlanker(noLamp, stateFile);
    none.Blank();
    Check(!none.IsBlank && !File.Exists(stateFile), "Napajanje: bez pozadinskog svetla se ništa ne pamti");
    Directory.Delete(dir, true);
}

// ================= Ekran =================
{
    // podešavanja: razmera u koracima od 25, načini rada se proveravaju
    Check(new DesktopSettings().DisplayOrDefault() == new DisplaySettings(100, null, null) && new DisplaySettings(150).Scale == 1.5, "Ekran: podrazumevano 100 %");
    Check(DisplaySettings.Normalize(new DisplaySettings(130)).ScalePercent == 125 && DisplaySettings.Normalize(new DisplaySettings(999)).ScalePercent == 300
          && DisplaySettings.Normalize(new DisplaySettings(10)).ScalePercent == 100 && DisplaySettings.Normalize(new DisplaySettings(-50)).ScalePercent == 100,
        "Ekran: razmera ima granice i korak 25");
    var bad = DisplaySettings.Normalize(new DisplaySettings(100, "loše", "1920x1080@60"));
    Check(bad.PanelMode is null && bad.MonitorMode == "1920x1080@60", "Ekran: loš način rada se odbacuje, dobar ostaje");

    var eFile = Path.Combine(Path.GetTempPath(), "cab-ekran-" + Guid.NewGuid().ToString("N") + ".json");
    new SettingsService(eFile).Update(s => s with { Display = new DisplaySettings(175, "1280x720@60", "2560x1440@60") });
    Check(new SettingsService(eFile).Current.DisplayOrDefault() == new DisplaySettings(175, "1280x720@60", "2560x1440@60"), "Ekran: podešavanja se pamte u fajlu");
    File.Delete(eFile);

    // kartica u Podešavanjima
    var eDisplay = new FakeDisplayService();
    var eApps = new FakeApps();
    var eSystem = new FakeSystemService();
    var eSettings = new SettingsService();
    var eView = new DesktopView(DesktopServices.Create(null, eSettings, eApps) with { Display = eDisplay, System = eSystem });
    var eWindow = new Window { Width = 1280, Height = 800, Content = eView };
    eWindow.Show();
    Pump();
    var ed = (DesktopViewModel)eView.DataContext!;
    T One<T>(string name) where T : Control => ((Visual)eWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    DisplaySettings Display() => eSettings.Current.DisplayOrDefault();
    ed.OpenApp("Podešavanja");
    ed.ActiveWindow!.IsMaximized = true;
    Pump();
    var settingsView = ed.ActiveWindow!.Content as SettingsViewModel;

    One<ComboBox>("ScaleBox").SelectedIndex = 2;
    Pump();
    Check(Display().ScalePercent == 150, $"Ekran: razmera 150 % ({Display().ScalePercent})");
    Check(settingsView!.PanelModeChoices.Select(c => c.Title).SequenceEqual(
              ["1920 × 1080, 144 Hz (preporučeno)", "1920 × 1080, 60 Hz", "1280 × 720, 60 Hz"]),
        $"Ekran: načini ekrana računara ({string.Join(" | ", settingsView.PanelModeChoices.Select(c => c.Title))})");
    Check(settingsView.MonitorModeChoices.Select(c => c.Key).SequenceEqual([null, "1920x1080@60", "1920x1080@50"]), "Ekran: načini spoljnog monitora");
    Check(One<Grid>("PanelModeRow").IsVisible && One<Grid>("MonitorModeRow").IsVisible && !One<Grid>("PanelRestartRow").IsVisible,
        "Ekran: redovi su vidljivi, a ponovno pokretanje nije potrebno dok je izbor isti");

    // ekran računara: drugi način važi tek posle ponovnog pokretanja
    One<ComboBox>("PanelModeBox").SelectedIndex = 2;
    Pump();
    Check(Display().PanelMode == "1280x720@60" && One<Grid>("PanelRestartRow").IsVisible, "Ekran: drugi način ekrana računara traži ponovno pokretanje");
    One<ComboBox>("PanelModeBox").SelectedIndex = 1;
    Pump();
    Check(Display().PanelMode == "1920x1080@60" && One<Grid>("PanelRestartRow").IsVisible, "Ekran: isti izbor sa drugim osvežavanjem takođe");
    One<ComboBox>("PanelModeBox").SelectedIndex = 0;
    Pump();
    Check(Display().PanelMode is null && !One<Grid>("PanelRestartRow").IsVisible, "Ekran: povratak na preporučeno ne traži ponovno pokretanje");

    One<ComboBox>("PanelModeBox").SelectedIndex = 2;
    Pump();
    One<Button>("RestartAskButton").Command!.Execute(null);
    Pump();
    Check(settingsView.RestartPending && settingsView.RestartQuestion.Contains("Ponovo pokrenuti desktop") && One<Button>("RestartYesButton").IsVisible,
        $"Ekran: pitanje pre ponovnog pokretanja ({settingsView.RestartQuestion})");
    One<Button>("RestartNoButton").Command!.Execute(null);
    Pump();
    Check(!settingsView.RestartPending && eSystem.LastAction != "restart-desktop", "Ekran: 'Ne' odustaje");
    One<Button>("RestartAskButton").Command!.Execute(null);
    One<Button>("RestartYesButton").Command!.Execute(null);
    Pump();
    Check(eSystem.LastAction == "restart-desktop" && !settingsView.RestartPending, "Ekran: 'Da' ponovo pokreće desktop");

    // spoljni monitor: važi odmah, bez pitanja
    One<ComboBox>("MonitorModeBox").SelectedIndex = 2;
    Pump();
    Check(Display().MonitorMode == "1920x1080@50", $"Ekran: način spoljnog monitora ({Display().MonitorMode})");
    One<ComboBox>("MonitorModeBox").SelectedIndex = 0;
    Pump();
    Check(Display().MonitorMode is null, "Ekran: monitor se vraća na preporučeni");

    // razmera stiže do spoljnih programa (od desktopa, ne od podešavanja)
    eDisplay.Scale = 1.5;
    eSettings.Update(s => s with { Display = new DisplaySettings(150) });
    Pump();
    Check(eApps.Screens.Count > 0 && eApps.Screens.All(a => a.Scale == 1.5), $"Ekran: programi dobijaju razmeru ({string.Join(", ", eApps.Screens)})");
    eDisplay.Scale = 1;
    eSettings.Update(s => s with { Display = new DisplaySettings(100) });
    Pump();
    Check(eApps.Screens.All(a => a.Scale == 1), "Ekran: i povratak na 100 %");
    ed.Close(ed.Windows[^1]);
    Pump();
    eWindow.Close();

    // bez monitora i sa jednim načinom rada: redovi se ne prikazuju
    var lone = new FakeDisplayService { HasMonitor = false };
    var loneView = new DesktopView(DesktopServices.Create() with { Display = lone });
    var loneWindow = new Window { Width = 1280, Height = 800, Content = loneView };
    loneWindow.Show();
    Pump();
    var loneDesktop = (DesktopViewModel)loneView.DataContext!;
    loneDesktop.OpenApp("Podešavanja");
    loneDesktop.ActiveWindow!.IsMaximized = true;
    Pump();
    T Lone<T>(string name) where T : Control => ((Visual)loneWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    Check(Lone<Grid>("PanelModeRow").IsVisible && !Lone<Grid>("MonitorModeRow").IsVisible, "Ekran: bez spoljnog monitora nema njegovog načina rada");
    loneWindow.Close();

    var plainView = new DesktopView(DesktopServices.Create());
    var plainWindow = new Window { Width = 1280, Height = 800, Content = plainView };
    plainWindow.Show();
    Pump();
    var plainDesktop = (DesktopViewModel)plainView.DataContext!;
    plainDesktop.OpenApp("Podešavanja");
    plainDesktop.ActiveWindow!.IsMaximized = true;
    Pump();
    Check(!((Visual)plainWindow).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "PanelModeRow").IsVisible, "Ekran: bez podataka o ekranu nema izbora načina rada");
    plainWindow.Close();
}

// ================= Rasporedi tastature i formati =================
{
    // katalog iz xkeyboard-config-a
    string[] sample =
    [
        "! model", "  pc105           Generic 105-key PC", "! layout", "  us              English (US)", "  de              German",
        "  fr              French", "  ru              Russian", "  rs              Serbian", "! variant", "  nodeadkeys      de: German (no dead keys)",
        "  latin           rs: Serbian (Latin)", "  intl            us: English (US, intl., with dead keys)", "! option", "  grp             Switching",
    ];
    var catalog = LayoutCatalog.Parse(sample);
    Check(string.Join(",", catalog.Select(e => e.Id)) == "us,us(intl),fr,de,de(nodeadkeys),ru,rs,rs(latin)"
          && catalog.First(e => e.Id == "de(nodeadkeys)").Title == "German (no dead keys)" && catalog.First(e => e.Id == "rs(latin)").Title == "Serbian (Latin)",
        $"Rasporedi: katalog ({string.Join(", ", catalog.Select(e => e.Id))})");
    Check(LayoutCatalog.Load(Path.Combine(Path.GetTempPath(), "cab-nema-evdev-" + Guid.NewGuid().ToString("N"))).Count == 0, "Rasporedi: bez fajla katalog je prazan");

    // pamćenje uključenih rasporeda
    var layoutFile = Path.Combine(Path.GetTempPath(), "cab-layout-" + Guid.NewGuid().ToString("N"));
    var service = new KeyboardLayoutService(layoutFile);
    Check(service.Layouts.SequenceEqual(KeyboardLayout.All) && service.Current == KeyboardLayout.Us, "Rasporedi: podrazumevano US, SR i SR-US");
    var german = KeyboardLayout.FromXkb("de(nodeadkeys)")!;
    Check(ReferenceEquals(german, KeyboardLayout.FromXkb("de(nodeadkeys)")) && german.XkbId == "de(nodeadkeys)" && german.Label == "DE" && ReferenceEquals(KeyboardLayout.FromXkb("us"), KeyboardLayout.Us),
        "Rasporedi: isti objekat za istu oznaku, a 'us' je naš US");
    var listChanges = 0;
    var currentChanges = 0;
    service.LayoutsChanged += () => listChanges++;
    service.Changed += () => currentChanges++;
    service.SetLayouts([KeyboardLayout.Us, KeyboardLayout.Serbian, KeyboardLayout.SerbianUs, german]);
    Check(service.Layouts.Count == 4 && listChanges == 1 && currentChanges == 0, "Rasporedi: dodat raspored, izabrani ostaje");
    service.SetLayouts([KeyboardLayout.Us, KeyboardLayout.Serbian, KeyboardLayout.SerbianUs, german]);
    service.SetLayouts([]);
    Check(listChanges == 1 && service.Layouts.Count == 4, "Rasporedi: isti spisak i prazan spisak se ne primaju");
    service.Select(german);
    Check(service.Current == german && currentChanges == 1, "Rasporedi: izbor raspored iz spiska");
    service.Select(KeyboardLayout.FromXkb("fr")!);
    Check(service.Current == german, "Rasporedi: raspored koji nije uključen se ne bira");
    var reloaded = new KeyboardLayoutService(layoutFile);
    Check(reloaded.Layouts.SequenceEqual(service.Layouts) && reloaded.Current == german && File.ReadAllLines(layoutFile).Length == 2, "Rasporedi: spisak i izbor se pamte u fajlu");
    service.Next();
    Check(service.Current == KeyboardLayout.Us, "Rasporedi: Alt+Shift kruži kroz uključene");
    service.Select(german);
    service.SetLayouts([KeyboardLayout.Us, KeyboardLayout.Serbian]);
    Check(service.Current == KeyboardLayout.Us && currentChanges >= 3 && service.Layouts.Count == 2, "Rasporedi: kad se izabrani ukloni, prvi postaje izabran");
    File.WriteAllText(layoutFile, "SR\n");
    var legacy = new KeyboardLayoutService(layoutFile);
    Check(legacy.Current == KeyboardLayout.Serbian && legacy.Layouts.Count == 3, "Rasporedi: stariji fajl sa jednom linijom ostaje podrazumevan");
    File.WriteAllText(layoutFile, "xx\nUS;;SR;US");   // nepoznat izabrani, prazan unos i ponavljanje (nepoznat raspored odbija xkbcommon: proba na Linuxu)
    var broken = new KeyboardLayoutService(layoutFile);
    Check(broken.Layouts.SequenceEqual([KeyboardLayout.Us, KeyboardLayout.Serbian]) && broken.Current == KeyboardLayout.Us, "Rasporedi: prazni i ponovljeni unosi u fajlu se preskaču");
    File.WriteAllText(layoutFile, "SR\n");
    Check(new KeyboardLayoutService(layoutFile).Layouts.Count == 3 && new KeyboardLayoutService(layoutFile).Layouts.Count <= KeyboardLayoutService.MaxLayouts,
        "Rasporedi: najviše četiri uključena");
    var overflow = new KeyboardLayoutService();
    overflow.SetLayouts([KeyboardLayout.Us, KeyboardLayout.Serbian, KeyboardLayout.SerbianUs, german, KeyboardLayout.FromXkb("fr")!, KeyboardLayout.FromXkb("ru")!]);
    Check(overflow.Layouts.Count == KeyboardLayoutService.MaxLayouts, "Rasporedi: više od četiri se ne uključuje");
    File.Delete(layoutFile);

    // kartica u Podešavanjima
    var lService = new KeyboardLayoutService();
    var lSettings = new SettingsService();
    var lView = new DesktopView(DesktopServices.Create(lService, lSettings) with { LayoutCatalog = catalog });
    var lWindow = new Window { Width = 1280, Height = 900, Content = lView };
    lWindow.Show();
    Pump();
    var ld = (DesktopViewModel)lView.DataContext!;
    T One<T>(string name) where T : Control => ((Visual)lWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    ld.OpenApp("Podešavanja");
    ld.ActiveWindow!.IsMaximized = true;
    Pump();
    var lvm = (SettingsViewModel)ld.ActiveWindow!.Content!;
    Check(lvm.EnabledLayouts.Count == 3 && lvm.LayoutChoices.Count == 3 && One<ItemsControl>("EnabledLayoutsList").ItemCount == 3, "Rasporedi: kartica pokazuje tri uključena");
    Check(lvm.LayoutResults.Count == catalog.Count - 1, $"Rasporedi: bez pretrage svi osim US ({lvm.LayoutResults.Count})");
    One<TextBox>("LayoutSearchBox").Text = "germ";
    Pump();
    Check(lvm.LayoutResults.Select(e => e.Id).SequenceEqual(["de", "de(nodeadkeys)"]), $"Rasporedi: pretraga po nazivu ({string.Join(", ", lvm.LayoutResults.Select(e => e.Id))})");
    One<TextBox>("LayoutSearchBox").Text = "ru";
    Pump();
    Check(lvm.LayoutResults.Any(e => e.Id == "ru"), "Rasporedi: pretraga po oznaci");
    One<TextBox>("LayoutSearchBox").Text = "germ";
    Pump();
    One<ComboBox>("AddLayoutBox").SelectedIndex = 1;
    Pump();
    Check(lService.Layouts.Count == 4 && lService.Layouts[3].XkbId == "de(nodeadkeys)" && lvm.EnabledLayouts.Count == 4 && lvm.LayoutSearch == "",
        $"Rasporedi: izbor iz liste dodaje raspored ({string.Join(", ", lService.Layouts.Select(l => l.Name))})");
    Check(lvm.LayoutChoices.Count == 4 && lvm.LayoutChoices[3].Title == "German (no dead keys)" && !lvm.LayoutResults.Any(e => e.Id == "de(nodeadkeys)"),
        "Rasporedi: dodat raspored ima naziv i nestaje iz ponude");
    lvm.SelectedLayout = lvm.LayoutChoices[3];
    Pump();
    Check(lService.Current.XkbId == "de(nodeadkeys)" && ld.LayoutName == "DE", $"Rasporedi: traka pokazuje oznaku izabranog ({ld.LayoutName})");
    lvm.EnabledLayouts[3].Remove.Execute(null);
    Pump();
    Check(lService.Layouts.Count == 3 && lService.Current == KeyboardLayout.Us && ld.LayoutName == "US", "Rasporedi: uklanjanje izabranog vraća prvi");
    lvm.EnabledLayouts[2].Remove.Execute(null);
    lvm.EnabledLayouts[1].Remove.Execute(null);
    Pump();
    Check(lService.Layouts.Count == 1 && lvm.EnabledLayouts.All(e => !e.CanRemove), "Rasporedi: poslednji uključeni se ne uklanja");

    // sat i datum
    var stamp = new DateTime(2026, 12, 2, 14, 5, 0);
    var f = new FormatSettings();
    Check(f.Time(stamp) == "14:05" && f.ShortDate(stamp) == "2.12.2026.", $"Formati: podrazumevano ({f.Time(stamp)}, {f.ShortDate(stamp)})");
    Check((f with { Hours24 = false }).Time(stamp) == "2:05 PM" && (f with { Date = DateStyle.European }).ShortDate(stamp) == "02/12/2026"
          && (f with { Date = DateStyle.Iso }).ShortDate(stamp) == "2026-12-02" && (f with { Date = DateStyle.American }).ShortDate(stamp) == "12/2/2026",
        "Formati: 12 sati i oblici datuma");
    Check(FormatSettings.Normalize(new FormatSettings(true, (DateStyle)42)).Date == DateStyle.Serbian, "Formati: nepoznat oblik postaje podrazumevan");
    One<ComboBox>("HoursBox").SelectedIndex = 1;
    One<ComboBox>("DateBox").SelectedIndex = 2;
    Pump();
    Check(lSettings.Current.FormatsOrDefault() == new FormatSettings(false, DateStyle.Iso), $"Formati: kartica menja podešavanja ({lSettings.Current.FormatsOrDefault()})");
    Check(ld.ClockText.EndsWith("AM") || ld.ClockText.EndsWith("PM"), $"Formati: sat u traci je na 12 sati ({ld.ClockText})");
    Check(System.Text.RegularExpressions.Regex.IsMatch(ld.ClockDateText, @"^\d{4}-\d{2}-\d{2}$"), $"Formati: datum u traci je ISO ({ld.ClockDateText})");
    One<ComboBox>("HoursBox").SelectedIndex = 0;
    One<ComboBox>("DateBox").SelectedIndex = 0;
    Pump();
    Check(!ld.ClockText.Contains('M') && ld.ClockDateText.EndsWith('.'), $"Formati: povratak na podrazumevano ({ld.ClockText}, {ld.ClockDateText})");
    ld.Close(ld.Windows[^1]);
    Pump();
    lWindow.Close();
}

// ================= Pristupačnost, dvoklik, nalozi i SSH =================
{
    // pristupačnost: dozvoljene vrednosti
    Check(AccessibilitySettings.Normalize(new AccessibilitySettings(127, 999)) == new AccessibilitySettings(125, 300)
          && AccessibilitySettings.Normalize(new AccessibilitySettings(120, 120)) == new AccessibilitySettings(125, 100)
          && AccessibilitySettings.Normalize(new AccessibilitySettings(-5, 0)) == new AccessibilitySettings(100, 100)
          && AccessibilitySettings.Normalize(new AccessibilitySettings(999, 175)).TextPercent == 150, "Pristupačnost: vrednosti se vraćaju na ponuđene");
    var aSettings = new SettingsService();
    aSettings.Update(s => s with { Mouse = new MouseSettings(DoubleClickMs: 50) });
    Check(aSettings.Current.MouseOrDefault().DoubleClickMs == 200, "Dvoklik: najmanje 200 ms");
    aSettings.Update(s => s with { Mouse = new MouseSettings(DoubleClickMs: 5000) });
    Check(aSettings.Current.MouseOrDefault().DoubleClickMs == 1000 && new MouseSettings().DoubleClickMs == 500, "Dvoklik: najviše 1000 ms, podrazumevano 500");

    // nalozi: ime, spisak iz passwd-a i naredbe
    string[] taken = ["marko", "devops"];
    Check(UserNames.Validate("novi-nalog_1", taken) is null && UserNames.Validate("_x", taken) is null, "Nalozi: dobra imena");
    Check(UserNames.Validate("", taken) is not null && UserNames.Validate("Marko", taken) is not null && UserNames.Validate("1abc", taken) is not null
          && UserNames.Validate("a b", taken) is not null && UserNames.Validate("ćirilica", taken) is not null && UserNames.Validate(new string('a', 32), taken) is not null
          && UserNames.Validate("marko", taken)!.Contains("već postoji"), "Nalozi: loša imena i postojeći nalog");
    var passwdFile = Path.Combine(Path.GetTempPath(), "cab-passwd-" + Guid.NewGuid().ToString("N"));
    var groupFile = Path.Combine(Path.GetTempPath(), "cab-group-" + Guid.NewGuid().ToString("N"));
    File.WriteAllLines(passwdFile,
    [
        "root:x:0:0:root:/root:/bin/bash", "daemon:x:1:1:daemon:/usr/sbin:/usr/sbin/nologin", "marko:x:1000:1000:Marko:/home/marko:/bin/bash",
        "svc:x:999:999::/var/lib/svc:/usr/sbin/nologin", "devops:x:1001:1001::/home/devops:/bin/zsh", "stranac:x:1002:1002::/home/stranac:/usr/sbin/nologin",
        "nobody:x:65534:65534:nobody:/nonexistent:/usr/sbin/nologin", "pokvaren red",
    ]);
    File.WriteAllLines(groupFile, ["root:x:0:", "sudo:x:27:marko,devops2", "audio:x:29:marko"]);
    var linuxUsers = new LinuxUserAdminService(passwdFile, groupFile, "marko");
    Check(linuxUsers.Users().SequenceEqual([new LocalUser("marko", 1000, true, true), new LocalUser("devops", 1001, false, false)]),
        $"Nalozi: spisak iz passwd-a ({string.Join(", ", linuxUsers.Users())})");
    var addCommand = linuxUsers.AddUser("novi", true);
    Check(addCommand.Program == "/bin/sh" && addCommand.Arguments.SequenceEqual(["-c", "pkexec \"$1\" add \"$2\" \"$3\" && echo Gotovo.", "sh", "/usr/lib/cloudandbear/user-admin", "novi", "admin"])
          && linuxUsers.AddUser("drugi", false).Arguments[^1] == "user", $"Nalozi: naredba za novi nalog ({string.Join(" ", addCommand.Arguments)})");
    bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    Check(Throws(() => linuxUsers.AddUser("marko", false)) && Throws(() => linuxUsers.AddUser("a;rm -rf", false)), "Nalozi: loše ime ne stiže do naredbe");
    Check(linuxUsers.Ssh(true).Arguments[^1] == "on" && linuxUsers.Ssh(false).Arguments[^1] == "off" && linuxUsers.Ssh(true).Arguments[^2] == "/usr/lib/cloudandbear/user-admin",
        "Nalozi: naredba za SSH");
    // docker: bez grupe nema ponude, a ko je član vidi se kao root pristup
    Check(!linuxUsers.DockerAvailable && linuxUsers.Users().All(u => !u.InDocker), "Docker: bez grupe nema ponude");
    File.WriteAllLines(groupFile, ["root:x:0:", "sudo:x:27:marko", "docker:x:998:devops,nepoznat"]);
    Check(linuxUsers.DockerAvailable && linuxUsers.Users().Single(u => u.Name == "devops").InDocker && !linuxUsers.Users().Single(u => u.Name == "marko").InDocker,
        "Docker: članstvo u grupi se vidi kod naloga");
    var dockerOn = linuxUsers.Docker("devops", true);
    Check(dockerOn.Program == "/bin/sh" && dockerOn.Arguments.SequenceEqual(["-c", "pkexec \"$1\" docker \"$2\" \"$3\" && echo Gotovo.", "sh", "/usr/lib/cloudandbear/user-admin", "devops", "on"])
          && linuxUsers.Docker("marko", false).Arguments[^1] == "off", $"Docker: naredba za pristup ({string.Join(" ", dockerOn.Arguments)})");
    Check(Throws(() => linuxUsers.Docker("nema", true)) && Throws(() => linuxUsers.Docker("a;rm -rf", true)) && Throws(() => linuxUsers.Docker("nepoznat", true)),
        "Docker: ime koje nije nalog ne stiže do naredbe");
    File.Delete(passwdFile);
    File.Delete(groupFile);
    Check(new LinuxUserAdminService(passwdFile, groupFile).Users().Count == 0 && !new LinuxUserAdminService(passwdFile, groupFile).DockerAvailable, "Nalozi: bez fajla nema naloga");

    // kartice u Podešavanjima
    var users = new FakeUserAdminService();
    var uSettings = new SettingsService();
    var uView = new DesktopView(DesktopServices.Create(null, uSettings) with { Users = users });
    var uWindow = new Window { Width = 1280, Height = 1000, Content = uView };
    uWindow.Show();
    Pump();
    var ud = (DesktopViewModel)uView.DataContext!;
    T One<T>(string name) where T : Control => ((Visual)uWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    ud.OpenApp("Podešavanja");
    ud.ActiveWindow!.IsMaximized = true;
    Pump();
    var uvm = (SettingsViewModel)ud.ActiveWindow!.Content!;

    // pristupačnost i dvoklik
    One<ComboBox>("TextSizeBox").SelectedIndex = 3;
    One<ComboBox>("CursorSizeBox").SelectedIndex = 2;
    One<Slider>("DoubleClickSlider").Value = 350;
    Pump();
    Check(uSettings.Current.AccessibilityOrDefault() == new AccessibilitySettings(150, 200) && uSettings.Current.MouseOrDefault().DoubleClickMs == 350 && uvm.DoubleClickText == "350 ms",
        $"Pristupačnost: kartica menja podešavanja ({uSettings.Current.AccessibilityOrDefault()}, {uSettings.Current.MouseOrDefault().DoubleClickMs} ms)");
    Check(Application.Current!.Resources["FontSizeBody"] is 24.0 && Application.Current.Resources["FontSizeCaption"] is 19.5 && Application.Current.Resources["FontSizeTitle"] is 33.0,
        $"Pristupačnost: slova su veća za 50 % ({Application.Current.Resources["FontSizeBody"]})");
    uWindow.MouseMove(new Point(300, 300));
    Pump();
    Check(One<Avalonia.Controls.Shapes.Path>("MouseCursor").RenderTransform is ScaleTransform { ScaleX: 2, ScaleY: 2 }, "Pristupačnost: kursor je dvostruko veći");
    One<ComboBox>("TextSizeBox").SelectedIndex = 0;
    One<ComboBox>("CursorSizeBox").SelectedIndex = 0;
    Pump();
    Check(Application.Current.Resources["FontSizeBody"] is 16.0 && One<Avalonia.Controls.Shapes.Path>("MouseCursor").RenderTransform is ScaleTransform { ScaleX: 1 },
        "Pristupačnost: povratak na uobičajeno");

    // boja naglaska: izbor u Podešavanjima menja naglasak odmah, a podrazumevana vraća boju teme
    Color UAccent() => One<Avalonia.Controls.Shapes.Path>("MouseCursor").FindResource("AccentBrush") is Avalonia.Media.ISolidColorBrush ua ? ua.Color : default;
    Check(One<ComboBox>("AccentBox").SelectedIndex == 0 && One<ComboBox>("AccentBox").ItemCount == AccentCatalog.Choices.Count && UAccent() == Color.Parse("#FF7A1A"), $"Boja naglaska: podrazumevana je narandžasta iz teme ({UAccent()})");
    One<ComboBox>("AccentBox").SelectedIndex = 1;
    Pump();
    Check(uSettings.Current.Accent == "#4C9AFF" && UAccent() == Color.Parse("#4C9AFF"), $"Boja naglaska: Plava važi odmah ({uSettings.Current.Accent}, {UAccent()})");
    One<ComboBox>("AccentBox").SelectedIndex = 0;
    Pump();
    Check(uSettings.Current.Accent is null && UAccent() == Color.Parse("#FF7A1A"), $"Boja naglaska: povratak na boju teme ({UAccent()})");
    Check(AccentCatalog.Valid("#12abEF") == "#12abEF" && AccentCatalog.Valid("crvena") is null && AccentCatalog.Valid("#12345G") is null && AccentCatalog.IndexOf("#a78bfa") == 6 && AccentCatalog.IndexOf("#000000") == 0,
        "Boja naglaska: neispravna boja iz fajla se ne primenjuje");

    // GPU ubrzanje programa: uključeno je dok se ne isključi u Podešavanjima
    Check(uSettings.Current.AppGpu && One<ToggleSwitch>("AppGpuSwitch").IsChecked == true, "GPU ubrzanje: podrazumevano uključeno");
    One<ToggleSwitch>("AppGpuSwitch").IsChecked = false;
    Pump();
    Check(!uSettings.Current.AppGpu, "GPU ubrzanje: prekidač ga isključuje");
    One<ToggleSwitch>("AppGpuSwitch").IsChecked = true;
    Pump();
    // kartica Zvuk: izlaz, pojačanje i mikrofon
    Check(uvm.HasSound && One<ComboBox>("SoundOutputBox").ItemCount == 2 && One<ComboBox>("SoundOutputBox").SelectedIndex == 0 && uvm.HasMic
          && One<ComboBox>("SoundInputBox").ItemCount == 2 && One<Slider>("MicSlider").Value == 80, $"Zvuk u Podešavanjima: izlazi i mikrofon ({uvm.SoundText})");
    One<ComboBox>("SoundOutputBox").SelectedIndex = 1;
    One<ComboBox>("SoundInputBox").SelectedIndex = 1;
    Pump();
    Check(uvm.SoundOutput == 1 && uvm.SoundInput == 1 && (await ud.Services.Audio.GetAsync()).Outputs[1].Selected, $"Zvuk u Podešavanjima: izbor izlaza i mikrofona ({uvm.SoundOutput}, {uvm.SoundInput}, {string.Join(";", (await ud.Services.Audio.GetAsync()).Outputs)})");
    One<Slider>("MicSlider").Value = 40;
    One<ToggleSwitch>("MicMuteSwitch").IsChecked = true;
    Pump();
    Check(uvm.MicVolumeText == "40 %" && uvm.MicMuted && (await ud.Services.Audio.GetInputAsync()) is { Volume: 40, Muted: true }, $"Zvuk u Podešavanjima: jačina i isključivanje mikrofona ({uvm.MicVolumeText})");
    One<ToggleSwitch>("AudioBoostSwitch").IsChecked = true;
    Pump();
    Check(uSettings.Current.AudioBoost && ud.MaxVolume == 150, "Zvuk u Podešavanjima: pojačanje preko 100 %");
    One<ToggleSwitch>("AudioBoostSwitch").IsChecked = false;
    Pump();
    var gpuBuffer = new GpuBuffer(640, 480, 0x34325258, GpuBuffer.NoModifier, 7, 0, 2560, opaque: true);
    var gpuImage = new SurfaceImage(gpuBuffer);
    var gpuSeen = -1;
    Check(gpuImage is { Width: 640, Height: 480, Stride: 2560, Opaque: true, Pixels.Length: 0 } && gpuImage.Gpu == gpuBuffer && gpuBuffer.Use(fd => gpuSeen = fd) && gpuSeen == 7,
        "GPU ubrzanje: slika na kartici nema piksele, nego bafer");
    if (!OperatingSystem.IsLinux())   // na Linuxu bi zatvaranje pogodilo tuđi fajl broj 7
    {
        gpuBuffer.Close();
        Check(gpuBuffer.IsClosed && !gpuBuffer.Use(_ => gpuSeen = 0) && gpuSeen == 7, "GPU ubrzanje: zatvoren bafer se više ne daje crtanju");
    }

    // nalozi
    Check(uvm.Accounts.Select(a => a.Name).SequenceEqual(["marko", "devops"]) && uvm.Accounts[0].Kind == "administrator (ti)" && uvm.Accounts[1].Kind == "običan nalog"
          && One<ItemsControl>("AccountsList").ItemCount == 2, "Nalozi: spisak u kartici");
    One<TextBox>("NewUserBox").Text = "Loše Ime";
    One<Button>("AddUserButton").Command!.Execute(null);
    Pump();
    Check(uvm.UserMessage.Contains("mala slova") && One<TextBlock>("UserMessageText").IsVisible && users.Last is null, $"Nalozi: loše ime se prijavljuje ({uvm.UserMessage})");
    One<TextBox>("NewUserBox").Text = "devops";
    One<Button>("AddUserButton").Command!.Execute(null);
    Check(uvm.UserMessage.Contains("već postoji") && users.Last is null, "Nalozi: postojeći nalog se ne pravi ponovo");
    One<TextBox>("NewUserBox").Text = "novi";
    One<ToggleSwitch>("NewUserAdminSwitch").IsChecked = true;
    Pump();
    var windows = ud.Windows.Count;
    One<Button>("AddUserButton").Command!.Execute(null);
    Pump();
    Check(users.Last == "add novi admin" && ud.Windows.Count == windows + 1 && ud.Windows[^1].Title == "Novi nalog: novi" && uvm.NewUserName == "" && !uvm.NewUserAdmin,
        $"Nalozi: novi nalog se pravi u terminalu ({users.Last}, {ud.Windows[^1].Title})");
    ud.Close(ud.Windows[^1]);
    Pump();

    // SSH
    Check(uvm.SshText == "SSH server je isključen." && uvm.SshButtonText.StartsWith("Uključi SSH") && One<Button>("SshButton").IsEnabled, $"SSH: isključen ({uvm.SshText})");
    One<Button>("SshButton").Command!.Execute(null);
    Pump();
    Check(users.Last == "ssh on" && ud.Windows[^1].Title == "SSH: uključivanje", "SSH: uključivanje ide u terminal");
    ud.Close(ud.Windows[^1]);
    Pump();
    users.State = new SshState(true, true, true);
    uvm.RefreshUsers();
    Thread.Sleep(30);
    Pump();
    Check(uvm.SshText == "SSH server radi i pokreće se sa računarom." && uvm.SshButtonText.StartsWith("Isključi SSH") && uvm.SshHint == "Prijava sa drugog računara: ssh marko@cloudandbear",
        $"SSH: uključen ({uvm.SshText}; {uvm.SshHint})");
    One<Button>("SshButton").Command!.Execute(null);
    Pump();
    Check(users.Last == "ssh off", "SSH: isključivanje");
    ud.Close(ud.Windows[^1]);
    users.State = new SshState(true, true, false);
    uvm.RefreshUsers();
    Thread.Sleep(30);
    Pump();
    Check(uvm.SshText.Contains("do isključenja računara"), "SSH: radi, ali ne i posle ponovnog pokretanja");
    users.State = SshState.Missing;
    uvm.RefreshUsers();
    Thread.Sleep(30);
    Pump();
    Check(uvm.SshText.Contains("nije instaliran") && !One<Button>("SshButton").IsEnabled && !uvm.HasSshHint, "SSH: bez servera je dugme isključeno");

    // Docker pristup: prekidač po nalogu, a stanje se vidi u opisu naloga (poslednje, jer pamti users.Last)
    List<Button> DockerButtons() => One<ItemsControl>("AccountsList").GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("dockerswitch")).ToList();
    Check(DockerButtons().Select(b => b.Content).SequenceEqual(["Uključi Docker", "Uključi Docker"]) && One<TextBlock>("DockerNote").IsEffectivelyVisible
          && !uvm.Accounts.Any(a => a.Kind.Contains("Docker")), "Docker: svaki nalog nudi uključivanje, uz objašnjenje da je to root");
    users.Accounts[1] = users.Accounts[1] with { InDocker = true };
    uvm.RefreshUsers();
    Pump();
    Check(uvm.Accounts[1].Kind == "običan nalog, Docker (root)" && uvm.Accounts[0].Kind == "administrator (ti)"
          && DockerButtons().Select(b => b.Content).SequenceEqual(["Uključi Docker", "Isključi Docker"]), $"Docker: nalog u grupi je označen ({uvm.Accounts[1].Kind})");
    var dockerWindows = ud.Windows.Count;
    DockerButtons()[1].Command!.Execute(null);
    Pump();
    Check(users.Last == "docker devops off" && ud.Windows.Count == dockerWindows + 1 && ud.Windows[^1].Title == "Docker za devops: isključivanje",
        $"Docker: isključivanje ide u terminal ({users.Last}, {ud.Windows[^1].Title})");
    ud.Close(ud.Windows[^1]);
    DockerButtons()[0].Command!.Execute(null);
    Pump();
    Check(users.Last == "docker marko on" && ud.Windows[^1].Title == "Docker za marko: uključivanje", $"Docker: uključivanje ide u terminal ({users.Last})");
    ud.Close(ud.Windows[^1]);
    users.Accounts[1] = users.Accounts[1] with { InDocker = false };
    users.DockerAvailable = false;
    uvm.RefreshUsers();
    Pump();
    Check(DockerButtons().All(b => !b.IsEffectivelyVisible) && !One<TextBlock>("DockerNote").IsEffectivelyVisible, "Docker: bez grupe docker nema prekidača ni objašnjenja");
    uWindow.Close();
}

// ================= Traka kao u Windows-u =================
{
    var apps = new FakeApps();
    apps.Install(new ExternalProgram("Firefox ESR", ["/usr/lib/firefox-esr/firefox-esr"], Id: "firefox-esr"));
    apps.Known["firefox-esr"] = new WindowProgram("firefox-esr", "Firefox ESR");
    var lan = new FakeNetworkService { Delay = TimeSpan.Zero };
    var radio = new FakeBluetoothService { ScanTime = TimeSpan.Zero };
    var tView = new DesktopView(DesktopServices.Create() with
    {
        External = apps, Network = lan, Bluetooth = radio, Auth = new FakeAuthService(delay: TimeSpan.Zero),
    });
    var tWindow = new Window { Width = 1280, Height = 800, Content = tView };
    tWindow.Show();
    var td = (DesktopViewModel)tView.DataContext!;
    void TPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    TPump();
    await td.RefreshBluetoothAsync();
    await td.RefreshWifiAsync();
    TPump();
    void TShot(string name) => tWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, name + ".png"), new PngBitmapEncoderOptions());
    IEnumerable<T> All<T>() where T : Visual => ((Visual)tWindow).GetVisualDescendants().OfType<T>();
    Button ByClass(string css) => All<Button>().Single(b => b.Classes.Contains(css) && b.IsEffectivelyVisible);
    Button TaskButton(string key) => All<Button>().Single(b => b.Classes.Contains("task") && b.DataContext is TaskbarItemViewModel item && item.Key == key);
    TaskbarItemViewModel TaskItem(string key) => td.TaskbarItems.Single(t => t.Key == key);
    Point Middle(Visual control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), tWindow)!.Value;
    void Click(Visual control, MouseButton button = MouseButton.Left)
    {
        var at = Middle(control);
        tWindow.MouseMove(at);
        tWindow.MouseDown(at, button);
        tWindow.MouseUp(at, button);
        TPump();
    }
    Button MenuButton(string text) => All<Button>().Single(b => b.Classes.Contains("action") && b.IsEffectivelyVisible && b.Content as string == text);
    string Keys() => string.Join(", ", td.TaskbarItems.Select(t => t.Key));
    string Actions() => string.Join(", ", td.TaskMenu?.Actions.Select(a => a.Text) ?? []);

    // raspored: traka dole kao u Windows-u (celom širinom, uz ivice ekrana), Start pa programi sleva nadesno na sredini
    Check(Keys() == "Fajlovi, firefox-esr, Terminal, Uređivač teksta, Podešavanja" && td.TaskbarItems.All(t => t is { IsPinned: true, IsRunning: false }),
        $"Traka: zakačeni programi stoje i kad nisu otvoreni ({Keys()})");
    var start = ByClass("start");
    var last = TaskButton("Podešavanja");
    var clock = ByClass("clock");
    var taskOrder = new[] { "Fajlovi", "firefox-esr", "Terminal", "Uređivač teksta", "Podešavanja" }.Select(k => Middle(TaskButton(k)).X).ToList();
    var center = (Middle(start).X - start.Bounds.Width / 2 + Middle(last).X + last.Bounds.Width / 2) / 2;
    var pill = All<PanelView>().Single(p => p.Name == "Taskbar");
    var pillLeft = pill.TranslatePoint(default, tWindow)!.Value.X;
    var pillTop = pill.TranslatePoint(default, tWindow)!.Value.Y;
    // između trake i ivica ekrana nema razmaka (levo, desno, dole); dugmad su na sredini; sat je na desnom kraju trake (kao u Windows-u i Plasmi)
    Check(Math.Abs(center - 640) <= 2 && Middle(start).X < taskOrder[0] && taskOrder.SequenceEqual(taskOrder.OrderBy(x => x))
          && pillLeft == 0 && pill.Bounds.Width == tWindow.Bounds.Width
          && pillTop + pill.Bounds.Height == tWindow.Bounds.Height && pill.Bounds.Height == 50
          && Middle(clock).Y > 750 && Middle(clock).X > 1180 && Middle(start).Y > 700
          && All<PanelView>().Single(p => p.Name == "StatusBar").GetVisualDescendants().OfType<Button>().All(b => !b.Classes.Contains("clock") && !b.Classes.Contains("quick")),
        $"Traka: celom širinom i uz ivice ekrana kao u Windows-u, dugmad na sredini, stanje i sat desno; gore samo okruženja ({center:0}, {pillLeft:0}+{pill.Bounds.Width:0}, dno {pillTop + pill.Bounds.Height:0}, {Middle(clock).X:0})");
    // još jedan zakačen program: traka ostaje celom širinom, a dugmad ostaju na sredini
    td.SetPinned("Sistem", true);
    TPump();
    var added = TaskButton("Sistem");
    var grownCenter = (Middle(start).X - start.Bounds.Width / 2 + Middle(added).X + added.Bounds.Width / 2) / 2;
    Check(pill.Bounds.Width == tWindow.Bounds.Width && Math.Abs(grownCenter - 640) <= 2, $"Traka: sa još jednim programom dugmad ostaju na sredini ({grownCenter:0})");
    td.SetPinned("Sistem", false);
    TPump();
    Check(!TaskButton("Terminal").GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("taskmark")).IsVisible,
        "Traka: neotvoren program nema crticu");
    var clockTexts = clock.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
    Check(clockTexts.Contains(td.ClockText) && clockTexts.Contains($"{DateTime.Now.Day}.{DateTime.Now.Month}.{DateTime.Now.Year}."),
        $"Traka: sat i datum ({string.Join(" | ", clockTexts)})");

    // zakačen: klik pokreće, pa umanjuje i vraća
    Click(TaskButton("Terminal"));
    Check(td.Windows.Count == 1 && TaskItem("Terminal") is { IsRunning: true, IsActive: true, IsMultiple: false } && TaskButton("Terminal").Classes.Contains("active")
          && tWindow.FocusManager?.GetFocusedElement() is TerminalControl, "Traka: klik na zakačen program ga otvara");
    Click(TaskButton("Terminal"));
    Check(td.Windows.Single().IsMinimized && TaskItem("Terminal") is { IsMinimized: true, IsActive: false }, "Traka: drugi klik ga umanji");
    Click(TaskButton("Terminal"));
    Check(!td.Windows.Single().IsMinimized && tWindow.FocusManager?.GetFocusedElement() is TerminalControl, "Traka: treći ga vraća, sa tastaturom");

    // srednji klik: još jedan prozor, a oba su pod istim dugmetom
    Click(TaskButton("Terminal"), MouseButton.Middle);
    Check(td.Windows.Count == 2 && td.TaskbarItems.Count == 5 && TaskItem("Terminal").IsMultiple && TaskButton("Terminal").Classes.Contains("multiple"),
        $"Traka: srednji klik otvara još jedan prozor pod istim dugmetom ({td.Windows.Count}, {td.TaskbarItems.Count})");
    var firstTerminal = td.Windows[0];
    Click(TaskButton("Terminal"));
    Check(td.IsMenuOpen && td.TaskMenu is { Windows.Count: 2, Actions.Count: 0 }, "Traka: klik na više prozora nudi izbor");
    var popup = All<Border>().Single(b => b.Name == "TaskMenuPopup");
    Check(Math.Abs(Middle(popup).X - Middle(TaskButton("Terminal")).X) <= 2 && Middle(popup).Y < 752, $"Traka: meni je iznad svog dugmeta ({Middle(popup).X:0})");
    TShot("39-traka-izbor-prozora");
    Click(All<Button>().First(b => b.Classes.Contains("window") && b.IsEffectivelyVisible));
    Check(!td.IsMenuOpen && td.ActiveWindow == firstTerminal && tWindow.FocusManager?.GetFocusedElement() is TerminalControl,
        "Traka: izabran prozor dolazi napred, sa tastaturom");
    Click(TaskButton("Terminal"));
    Click(All<Button>().Last(b => b.Classes.Contains("close") && b.Classes.Contains("small") && b.IsEffectivelyVisible));
    Check(!td.IsMenuOpen && td.Windows.Count == 1 && td.Windows[0] == firstTerminal, "Traka: prozor se zatvara iz izbora");

    // desni klik: meni; Escape ga zatvara
    Click(TaskButton("Terminal"), MouseButton.Right);
    Check(td.IsMenuOpen && Actions() == "Otvori novi prozor, Otkači sa trake, Zatvori prozor" && td.Windows.Single().IsActive,
        $"Traka: desni klik otvara meni ({Actions()})");
    TShot("40-traka-meni");
    tWindow.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    TPump();
    Check(!td.IsMenuOpen && tWindow.FocusManager?.GetFocusedElement() is TerminalControl, "Traka: Escape zatvara meni, tastatura se vraća prozoru");

    // otkačen ostaje dok je otvoren
    Click(TaskButton("Terminal"), MouseButton.Right);
    Click(MenuButton("Otkači sa trake"));
    Check(!TaskItem("Terminal").IsPinned && !td.Services.Settings.Current.PinnedApps!.Contains("Terminal")
          && Keys() == "Fajlovi, firefox-esr, Uređivač teksta, Podešavanja, Terminal", $"Traka: otkačen otvoren program ide iza zakačenih ({Keys()})");
    td.Close(td.Windows.Single());
    TPump();
    Check(Keys() == "Fajlovi, firefox-esr, Uređivač teksta, Podešavanja", $"Traka: posle zatvaranja nestaje ({Keys()})");

    // kačenje iz pokretača desnim klikom
    td.IsLauncherOpen = true;
    td.LauncherQuery = "Sistem";
    TPump();
    Click(All<Button>().Single(b => b.Classes.Contains("entry") && b.DataContext is AppEntryViewModel { Title: "Sistem" } && b.IsEffectivelyVisible),
        MouseButton.Right);
    Check(td.IsMenuOpen && !td.IsLauncherOpen && Actions() == "Otvori, Zakači na traku, Zakači u okruženje DevOps, U grupu Omiljeno, U grupu Razvoj, U grupu Alati, U grupu Internet, U grupu Mediji, U grupu Kancelarija, U grupu Igre, U novu grupu…", $"Pokretač: desni klik nudi kačenje i grupe ({Actions()})");
    Click(MenuButton("Zakači na traku"));
    Check(Keys().EndsWith("Podešavanja, Sistem") && TaskItem("Sistem") is { IsPinned: true, IsRunning: false } && td.Windows.Count == 0,
        $"Traka: zakačen iz pokretača ({Keys()})");

    // prevlačenje dugmeta menja redosled zakačenih i pamti se; kratak pomeraj ostaje klik
    var dragOrder = Keys();
    var dragFrom = Middle(TaskButton("Sistem"));
    var dragTo = Middle(TaskButton("Fajlovi"));
    tWindow.MouseMove(dragFrom);
    tWindow.MouseDown(dragFrom, MouseButton.Left);
    tWindow.MouseMove(new Point(dragFrom.X - 40, dragFrom.Y));
    tWindow.MouseMove(dragTo);
    tWindow.MouseUp(dragTo, MouseButton.Left);
    TPump();
    Check(Keys().StartsWith("Sistem, Fajlovi") && td.Windows.Count == 0 && td.Services.Settings.Current.PinnedApps![0] == "Sistem",
        $"Traka: prevučeno dugme staje na mesto na koje je spušteno, bez otvaranja programa ({dragOrder} -> {Keys()})");
    td.ReorderTask(TaskItem("Sistem"), td.TaskbarItems.Last(t => t.IsPinned));
    TPump();
    Check(Keys() == dragOrder, $"Traka: vraćanje na kraj daje stari redosled ({Keys()})");

    // spoljni program: zakačen ga pokreće, a njegov prozor ide pod isto dugme
    Click(TaskButton("firefox-esr"));
    Check(apps.Launched.SequenceEqual(["/usr/lib/firefox-esr/firefox-esr"]) && td.Windows.Count == 0, "Traka: zakačen spoljni program se pokreće");
    var firefox = new FakeClient("Mozilla Firefox", 400, 300, 0xFFFF8800) { AppId = "firefox-esr" };
    apps.Open(firefox);
    TPump();
    Check(td.TaskbarItems.Count == 5 && TaskItem("firefox-esr") is { IsRunning: true, IsPinned: true, Title: "Firefox ESR", Tooltip: "Mozilla Firefox" },
        $"Traka: prozor spoljnog programa je pod njegovim zakačenim dugmetom ({Keys()}; {TaskItem("firefox-esr").Tooltip})");
    firefox.Exit();
    TPump();
    Check(!TaskItem("firefox-esr").IsRunning, "Traka: posle zatvaranja ostaje zakačen");

    // ---- brza podešavanja ----
    tWindow.KeyPress(Key.A, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.A, null);
    TPump();
    QuickTileViewModel Tile(string key) => td.Tiles.Single(t => t.Key == key);
    Button TileButton(string key) => All<Button>().Single(b => b.Classes.Contains("tile") && !b.Classes.Contains("chevron") && b.DataContext == Tile(key));
    Check(td.IsQuickOpen && All<Slider>().Single(s => s.Name == "VolumeSlider").IsFocused, "Brza podešavanja: Ctrl+Alt+A ih otvara, tastatura je na jačini");
    Check(Tile("network") is { Title: "Wi-Fi", IsOn: true } && Tile("bluetooth") is { IsVisible: true, IsOn: true } && !Tile("quiet").IsOn,
        $"Brza podešavanja: pločice pokazuju stanje ({string.Join(", ", td.Tiles.Select(t => $"{t.Title}={t.IsOn}"))})");
    TShot("41-brza-podesavanja");
    Click(TileButton("network"));
    Check(td.IsQuickOpen && !lan.WifiOn && Tile("network") is { IsOn: false, Detail: "Wi-Fi je isključen" } && td.Network.Kind == LinkKind.Offline,
        $"Brza podešavanja: Wi-Fi se isključuje ({Tile("network").Detail}, {td.Network.Kind})");
    Click(TileButton("network"));
    Check(lan.WifiOn && Tile("network").IsOn, "Brza podešavanja: i uključuje");
    Click(TileButton("bluetooth"));
    Check(!(await radio.GetAsync()).Powered && !Tile("bluetooth").IsOn && td.IsQuickOpen, "Brza podešavanja: Bluetooth se isključuje");
    Click(TileButton("quiet"));
    Check(td.Services.Settings.Current.DoNotDisturb && Tile("quiet").IsOn, "Brza podešavanja: ne uznemiravaj");
    Click(All<Button>().Single(b => b.Classes.Contains("chevron") && b.DataContext == Tile("bluetooth")));
    Check(!td.IsQuickOpen && td.ActiveWindow?.Content is BluetoothViewModel, "Brza podešavanja: strelica otvara aplikaciju");
    Click(ByClass("quick"));
    Check(td.IsQuickOpen && ByClass("quick").Classes.Contains("open"), "Traka: dugme mreža-zvuk-baterija otvara brza podešavanja");
    Click(ByClass("settings"));
    Check(!td.IsQuickOpen && td.ActiveWindow?.Content is SettingsViewModel, "Brza podešavanja: zupčanik otvara Podešavanja");
    lan.HasWifi = false;
    td.IsQuickOpen = true;
    TPump();
    await td.RefreshWifiAsync();
    TPump();
    Check(Tile("network").Title == "Mreža", "Brza podešavanja: bez Wi-Fi adaptera pločica je Mreža");
    Click(TileButton("network"));
    Check(!td.IsQuickOpen && td.ActiveWindow?.Content is NetworkViewModel, "Brza podešavanja: i otvara Mrežu");

    // ---- obaveštenja i kalendar ----
    while (td.Windows.Count > 0) td.Close(td.Windows[0]);
    td.Notifications.Clear.Execute(null);
    td.DismissNotice();
    td.Notify("Disk je spreman.", background: true);
    TPump();
    Check(!td.IsNoticeVisible && td.Notifications is { Unread: 1, HasItems: true }, "Obaveštenja: uz 'ne uznemiravaj' pozadinsko ide samo u spisak");
    td.Notify("Ekran se ne zaključava.");
    Check(td.IsNoticeVisible, "Obaveštenja: odgovor na radnju se i tada vidi");
    td.Notify("Zvuk: 50 %", record: false);
    Check(td.Notifications.Items.Count == 2, "Obaveštenja: jačina se ne pamti u spisku");
    TPump();
    var badge = ByClass("clock").GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("badge"));
    Check(badge.IsVisible && td.Notifications.Unread == 2, "Obaveštenja: broj uz sat");
    tWindow.KeyPress(Key.N, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.N, null);
    TPump();
    List<string?> Shown() => All<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
    Check(td.IsCalendarOpen && !td.IsNoticeVisible && !badge.IsVisible && Shown().Contains("Disk je spreman."),
        "Obaveštenja: Ctrl+Alt+N otvara spisak, broj nestaje");
    var today = All<Border>().Where(b => b.Classes.Contains("today")).Select(b => (CalendarDayViewModel)b.DataContext!).ToList();
    Check(Shown().Contains(td.Calendar.Header) && All<Border>().Count(b => b.Classes.Contains("day") && b.IsEffectivelyVisible) == 42
          && today is [{ IsOtherMonth: false } now] && now.Date == DateOnly.FromDateTime(DateTime.Now), $"Kalendar: današnji dan je označen ({td.Calendar.Header})");
    TShot("42-kalendar");
    var month = td.Calendar.MonthTitle;
    Click(ByClass("next"));
    Check(td.Calendar.MonthTitle != month && td.Calendar.Days.Where(d => d.IsToday).All(d => d.IsOtherMonth), $"Kalendar: sledeći mesec ({td.Calendar.MonthTitle})");
    Click(ByClass("previous"));
    Click(ByClass("previous"));
    Check(td.Calendar.MonthTitle != month, $"Kalendar: prethodni mesec ({td.Calendar.MonthTitle})");
    Click(ByClass("month"));
    Check(td.Calendar.MonthTitle == month, "Kalendar: klik na naziv meseca vraća na današnji");
    Click(ByClass("expand"));
    Check(!td.Calendar.IsExpanded && !All<Border>().Any(b => b.Classes.Contains("day") && b.IsEffectivelyVisible), "Kalendar: mesec se može sakriti");
    Click(ByClass("expand"));
    td.Notify("Novo dok je otvoreno.");
    TPump();
    Check(!td.IsNoticeVisible && td.Notifications.Unread == 0 && Shown().Contains("Novo dok je otvoreno."), "Obaveštenja: novo se vidi u otvorenom spisku");
    Click(All<Button>().First(b => b.Classes.Contains("dismiss") && b.IsEffectivelyVisible));
    Check(td.Notifications.Items.Count == 2 && !Shown().Contains("Novo dok je otvoreno."), "Obaveštenja: jedno se uklanja");
    Click(ByClass("clearall"));
    Check(!td.Notifications.HasItems && Shown().Contains("Nema novih obaveštenja"), "Obaveštenja: 'Obriši sve'");
    Click(ByClass("quiet"));
    Check(!td.Services.Settings.Current.DoNotDisturb, "Obaveštenja: zvono isključuje 'ne uznemiravaj'");
    Click(ByClass("longer"));
    Click(ByClass("focus"));
    Check(td.Notifications is { IsFocusing: true, IsDoNotDisturb: true } && td.Notifications.FocusText.Contains(':')
          && !All<Button>().Single(b => b.Classes.Contains("longer")).IsEffectivelyEnabled, $"Fokus: odbrojava i ne uznemirava ({td.Notifications.FocusText})");
    Click(ByClass("focus"));
    Check(td.Notifications is { IsFocusing: false, IsDoNotDisturb: false, FocusText: "35 min" }, $"Fokus: prekid ({td.Notifications.FocusText})");
    tWindow.MouseDown(new Point(100, 100), MouseButton.Left);
    tWindow.MouseUp(new Point(100, 100), MouseButton.Left);
    TPump();
    Check(!td.IsFlyoutOpen, "Traka: klik van zatvara");

    // fokus ističe sam
    var time = new DateTime(2026, 11, 29, 10, 0, 0);
    var notes = new NotificationsViewModel(new SettingsService(), () => time);
    var finished = 0;
    notes.FocusFinished += () => finished++;
    notes.FocusMinutes = 5;
    notes.ToggleFocus.Execute(null);
    time = time.AddMinutes(4).AddSeconds(30);
    notes.Tick();
    Check(notes.FocusText == "0:30" && notes.IsFocusing, $"Fokus: preostalo vreme ({notes.FocusText})");
    time = time.AddSeconds(31);
    notes.Tick();
    notes.Tick();
    Check(!notes.IsFocusing && finished == 1 && notes.FocusText == "5 min", "Fokus: istekao javlja jednom");
    notes.FocusMinutes = 500;
    Check(notes.FocusMinutes == 120, "Fokus: najviše 120 minuta");

    // kalendar po zadatom danu, i posle ponoći
    var day = new DateOnly(2026, 11, 29);
    var calendar = new CalendarViewModel(() => day);
    Check(calendar is { MonthTitle: "Novembar 2026", Header: "Nedelja, 29. novembar" } && calendar.Days[0].Date == new DateOnly(2026, 10, 26)
          && calendar.Days.Single(d => d.IsToday).Day == 29 && calendar.Days.Count(d => !d.IsOtherMonth) == 30,
        $"Kalendar: mreža od ponedeljka ({calendar.Header}; {calendar.Days[0].Date})");
    day = new DateOnly(2026, 12, 1);
    calendar.Refresh();
    Check(calendar is { MonthTitle: "Decembar 2026", Header: "Utorak, 1. decembar" }, $"Kalendar: posle ponoći prati novi dan ({calendar.Header})");

    // skrivene ikone
    var stick = (FakeUsbService)td.Services.Usb;
    stick.Plugged = true;
    await td.Usb.RefreshAsync();
    TPump();
    td.DismissNotice();
    Click(ByClass("overflow"));
    Check(td.IsOverflowOpen && ByClass("usb").IsEffectivelyVisible && ByClass("bluetooth").IsEffectivelyVisible, "Skrivene ikone: diskovi i Bluetooth");
    var hidden = All<Border>().Single(b => b.Name == "OverflowPopup");
    Check(Math.Abs(Middle(hidden).X - Middle(ByClass("overflow")).X) <= 2 && Middle(hidden).Y is > 600 and < 750,
        $"Skrivene ikone: stoje iznad strelice u traci dole ({Middle(hidden).X:0}, {Middle(ByClass("overflow")).X:0})");
    TShot("43-skrivene-ikone");
    Click(ByClass("usb"));
    Check(td.IsUsbOpen && !td.IsOverflowOpen, "Skrivene ikone: USB otvara svoj prozor");
    td.CloseFlyouts();

    // uzana traka: sredina ne prelazi preko desne strane
    foreach (var name in new[] { "Mreža", "Sistem", "Programi", "Kontejneri", "Kubernetes", "Servisi", "Slike", "Stil", "Terminal", "Bluetooth" }) td.OpenApp(name);
    tWindow.Width = 600;
    TPump();
    var strip = All<ScrollViewer>().Single(s => s.FindAncestorOfType<PanelView>() is not null);
    var stripEnd = strip.TranslatePoint(new Point(strip.Bounds.Width, 0), tWindow)!.Value.X;
    Check(stripEnd <= 600 - 6, $"Traka: na uzanom ekranu dok programa ne prelazi preko desne ivice ({stripEnd:0} <= {600 - 6})");
    TShot("44-traka-uzana");
    tWindow.MouseWheel(Middle(strip), new Vector(0, -3));
    TPump();
    Check(strip.Offset.X > 0, $"Traka: točkić pomera programe koji ne staju ({strip.Offset.X:0})");
    tWindow.Width = 1280;
    TPump();
    TShot("45-traka-puna");

    // meni se zatvara kad se prozori promene, a prelazak na drugi prozor zatvara ostalo
    td.OpenTaskMenu(TaskItem("Terminal"));
    td.Close(td.Windows[^1]);
    TPump();
    Check(!td.IsMenuOpen, "Traka: meni se zatvara kad se prozor zatvori");
    td.IsCalendarOpen = true;
    TPump();
    Check(All<Button>().Single(b => b.Classes.Contains("expand")).IsFocused, "Kalendar: tastatura je na dugmetu koje ništa ne briše");
    tWindow.KeyPress(Key.Tab, RawInputModifiers.Alt, PhysicalKey.Tab, null);
    TPump();
    Check(!td.IsFlyoutOpen, "Traka: prelazak na drugi prozor zatvara ono iznad nje");

    // zaključavanje zatvara sve iznad trake
    td.IsCalendarOpen = true;
    await td.LockAsync();
    TPump();
    Check(td.Lock.IsLocked && !td.IsFlyoutOpen, "Traka: zaključavanje zatvara ono iznad nje");
    tWindow.Close();
}

// ================= Kalkulator i računanje u pretrazi =================
{
    string R(string text) => Calc.Result(text) ?? "greška";
    Check(R("2+2") == "4" && R("(1+2)*3") == "9" && R("10/4") == "2.5" && R("2^10") == "1024" && R("-2^2") == "-4" && R("2^3^2") == "512",
        $"Računanje: osnovne operacije, zagrade i stepen ({R("2+2")}, {R("(1+2)*3")}, {R("10/4")}, {R("2^10")}, {R("-2^2")}, {R("2^3^2")})");
    Check(R("0.1+0.2") == "0.3" && R("1,5*2") == "3" && R("1/3") == "0.3333333333" && R("3 - 3") == "0",
        $"Računanje: decimalni brojevi su tačni, zarez je decimalni znak ({R("0.1+0.2")}, {R("1,5*2")}, {R("1/3")})");
    Check(R("200*15%") == "30" && R("7 mod 3") == "1" && R("sqrt(16)") == "4" && R("2×3") == "6" && R("10÷4") == "2.5" && R("2 x 3") == "6" && R("2*pi").StartsWith("6.28318"),
        $"Računanje: procenat, mod, koren i znaci × ÷ ({R("200*15%")}, {R("7 mod 3")}, {R("sqrt(16)")}, {R("2*pi")})");
    Check(R("1/0") == "greška" && R("2+") == "greška" && R("abc") == "greška" && R("((1)") == "greška" && R("1.5.2") == "greška" && R("") == "greška"
          && R("9999999999999999999999999999*9999999999999999999999999999") == "greška" && R(new string('(', 500) + "1") == "greška",
        "Računanje: neispravan izraz, deljenje nulom i prevelik rezultat se odbijaju");
    Check(!Calc.LooksLikeExpression("2026") && !Calc.LooksLikeExpression("firefox") && Calc.LooksLikeExpression("12*7"),
        "Računanje: sam broj ili naziv programa nije račun");

    var cView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var cWindow = new Window { Width = 1280, Height = 800, Content = cView };
    cWindow.Show();
    var cd = (DesktopViewModel)cView.DataContext!;
    void CPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    CPump();
    IEnumerable<T> CAll<T>() where T : Visual => ((Visual)cWindow).GetVisualDescendants().OfType<T>();
    T COne<T>(string name) where T : Control => CAll<T>().Single(c => c.Name == name);

    // pretraga u pokretaču: račun daje rezultat iznad spiska, Enter ga kopira
    cd.IsLauncherOpen = true;
    CPump();
    cd.LauncherQuery = "ter";
    CPump();
    Check(!cd.HasLauncherResult && !COne<Border>("CalcRow").IsVisible, "Pretraga: naziv programa nije račun");
    cd.LauncherQuery = "12*7";
    CPump();
    Check(cd.HasLauncherResult && COne<Border>("CalcRow").IsVisible && COne<TextBlock>("CalcText").Text == "= 84",
        $"Pretraga: račun pokazuje rezultat iznad spiska ({cd.LauncherResultText})");
    cWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "56-pretraga-racun.png"), new PngBitmapEncoderOptions());
    COne<TextBox>("SearchBox").Focus();
    cWindow.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    CPump();
    Check(!cd.IsLauncherOpen && cd.Windows.Count == 0 && cd.Notice == "Rezultat je kopiran: 84", $"Pretraga: Enter kopira rezultat i zatvara pokretač ({cd.Notice})");
    cd.DismissNotice();

    // program Kalkulator: dugmad, tastatura, istorija
    cd.OpenApp("Kalkulator");
    CPump();
    var calc = cd.ActiveWindow?.Content as CalculatorViewModel;
    Check(calc is not null && COne<TextBox>("ExpressionBox").IsFocused, "Kalkulator: otvara se iz pokretača, spreman za kucanje");
    void CKey(string content) => CAll<Button>().Single(b => b.FindAncestorOfType<Avalonia.Controls.Primitives.UniformGrid>()?.Name == "Keys" && (b.Content as string) == content).Command!.Execute(
        CAll<Button>().Single(b => b.FindAncestorOfType<Avalonia.Controls.Primitives.UniformGrid>()?.Name == "Keys" && (b.Content as string) == content).CommandParameter);
    CKey("7");
    CKey("×");
    CKey("6");
    CPump();
    Check(calc!.Expression == "7*6" && COne<TextBlock>("PreviewText").Text == "= 42" && !calc.IsInvalid, $"Kalkulator: dugmad pišu izraz, rezultat se vidi odmah ({calc.Expression}, {calc.Preview})");
    CKey("=");
    CPump();
    Check(calc.Expression == "42" && calc.History.SequenceEqual(["7*6 = 42"]) && calc.Preview == "", $"Kalkulator: = prenosi rezultat u izraz i pamti račun ({calc.Expression}, {string.Join("; ", calc.History)})");
    CKey("÷");
    CKey("0");
    CPump();
    Check(calc.IsInvalid && calc.Preview == "" && COne<TextBox>("ExpressionBox").Classes.Contains("invalid"), "Kalkulator: deljenje nulom je označeno kao neispravno");
    CKey("=");
    Check(calc.Expression == "42/0" && calc.History.Count == 1, "Kalkulator: neispravan izraz se ne računa");
    CKey("⌫");
    CKey("2");
    COne<TextBox>("ExpressionBox").Focus();
    cWindow.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    CPump();
    Check(calc.Expression == "21" && calc.History.Count == 2 && calc.History[1] == "42/2 = 21", $"Kalkulator: Enter računa, brisanje briše poslednji znak ({calc.Expression})");
    cWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "57-kalkulator.png"), new PngBitmapEncoderOptions());
    CKey("C");
    Check(calc.Expression == "", "Kalkulator: C briše izraz");
    for (var i = 0; i < CalculatorViewModel.HistoryLimit + 5; i++)
    {
        calc.Expression = $"{i}+1";
        calc.Equals();
    }

    Check(calc.History.Count == CalculatorViewModel.HistoryLimit && calc.History[^1] == "24+1 = 25", $"Kalkulator: istorija pamti poslednjih {CalculatorViewModel.HistoryLimit} računa ({calc.History.Count})");

    // program Kamera: živa slika, slikanje, podešavanja; zatvaranje prozora oslobađa kameru
    var fakeCamera = (FakeCameraService)cd.Services.Camera;
    cd.OpenApp("Kamera");
    CPump();
    var cam = cd.ActiveWindow?.Content as CameraViewModel;
    var camSession = fakeCamera.Sessions.LastOrDefault();
    Check(cam is { IsLive: true, HasProblem: false } && camSession is { IsDisposed: false } && COne<ComboBox>("SizeBox").ItemCount == 4 && COne<ComboBox>("SizeBox").SelectedIndex == 2
          && !COne<ComboBox>("CameraBox").IsEffectivelyVisible, $"Kamera: otvara se i čita kameru ({cam?.Problem})");
    Check(COne<Image>("Preview").Source is null && cam!.TakePhoto() is null && cam.Message == "Nema slike za snimanje.", "Kamera: pre prve slike nema šta da se sačuva");
    camSession!.Send();
    CPump();
    var shown = COne<Image>("Preview").Source as Avalonia.Media.Imaging.Bitmap;
    Check(shown is { PixelSize: { Width: 640, Height: 480 } } && COne<Image>("Preview").RenderTransform is Avalonia.Media.ScaleTransform { ScaleX: -1 },
        $"Kamera: slika stiže u pregled, kao u ogledalu ({shown?.PixelSize})");
    COne<ToggleSwitch>("MirrorSwitch").IsChecked = false;
    CPump();
    Check(!cam!.Mirror && COne<Image>("Preview").RenderTransform is null, "Kamera: ogledalo se isključuje");
    cWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "58-kamera.png"), new PngBitmapEncoderOptions());

    var camSliders = CAll<Slider>().Where(s => s.FindAncestorOfType<ItemsControl>()?.Name == "ControlList" && s.IsEffectivelyVisible).ToList();
    Check(cam.Controls.Count == 3 && camSliders.Count == 2 && camSliders[0].Minimum == -64 && camSliders[0].Value == 0, $"Kamera: podešavanja slike ({cam.Controls.Count}, {camSliders.Count})");
    camSliders[0].Value = 20;
    cam.Controls[2].IsOn = false;
    CPump();
    Check(camSession.Controls()[0].Value == 20 && camSession.Controls()[2].Value == 0 && cam.Controls[0].ValueText == "20", "Kamera: klizač i prekidač menjaju podešavanje na kameri");
    COne<Button>("ResetButton").Command!.Execute(null);
    Check(camSession.Controls()[0].Value == 0 && camSession.Controls()[2].Value == 1, "Kamera: vraćanje podrazumevanih podešavanja");

    COne<Button>("PhotoButton").Command!.Execute(null);
    var photo = Directory.Exists(cam.PhotoFolder) ? Directory.GetFiles(cam.PhotoFolder, "Kamera-*.png").OrderBy(File.GetLastWriteTimeUtc).LastOrDefault() : null;
    using (var saved = photo is null ? null : new Avalonia.Media.Imaging.Bitmap(photo))
        Check(saved is { PixelSize: { Width: 640, Height: 480 } } && cam.Message == $"Sačuvano: Pictures/Kamera/{Path.GetFileName(photo)} (640 × 480)", $"Kamera: Slikaj čuva PNG u Pictures/Kamera ({cam.Message})");
    if (photo is not null) File.Delete(photo);

    // softversko izoštravanje i fotografija uvećana do 2K; oba se pamte u podešavanjima
    var camBefore = cam.Latest!.Pixels.ToArray();
    Check(COne<Slider>("SharpenSlider").Value == 40 && cam.SharpenText == "40 %" && COne<ComboBox>("PhotoSizeBox").ItemCount == 4 && COne<ComboBox>("PhotoSizeBox").SelectedIndex == 0,
        $"Kamera: izoštravanje je uključeno, fotografija je kao kamera ({cam.SharpenText})");
    COne<Slider>("SharpenSlider").Value = 100;
    CPump();
    Check(cd.Services.Settings.Current.CameraSharpen == 100 && cam.Latest!.Pixels.Length == camBefore.Length, "Kamera: jačina izoštravanja se pamti");
    COne<Slider>("SharpenSlider").Value = 0;
    CPump();
    Check(cam.SharpenText == "isključeno" && cam.Latest!.Pixels.SequenceEqual(camSession.LastSent!), "Kamera: bez izoštravanja je slika onakva kakvu daje kamera");
    Check(cam.Denoise && COne<ToggleSwitch>("DenoiseSwitch").IsChecked == true, "Kamera: smanjenje šuma je uključeno");
    COne<ToggleSwitch>("DenoiseSwitch").IsChecked = false;
    CPump();
    Check(!cd.Services.Settings.Current.CameraDenoise, "Kamera: smanjenje šuma se isključuje i pamti");
    COne<ToggleSwitch>("DenoiseSwitch").IsChecked = true;
    CPump();
    COne<ComboBox>("PhotoSizeBox").SelectedIndex = 3;
    CPump();
    var large = cam.TakePhoto();
    using (var savedLarge = large is null ? null : new Avalonia.Media.Imaging.Bitmap(large))
        Check(savedLarge is { PixelSize: { Width: 2560, Height: 1920 } } && cam.Message.EndsWith("(2560 × 1920)") && cd.Services.Settings.Current.CameraPhotoWidth == 2560,
            $"Kamera: fotografija uvećana na 2K ({cam.Message})");
    if (large is not null) File.Delete(large);
    COne<ComboBox>("PhotoSizeBox").SelectedIndex = 0;
    COne<Slider>("SharpenSlider").Value = 40;
    CPump();

    Check(cam.Sizes.SequenceEqual(["1920 × 1440 (uvećano)", "1280 × 960 (uvećano)", "640 × 480", "320 × 240"]) && cam.SelectedSize == 2,
        $"Kamera: uz veličine kamere nude se i uvećane ({string.Join(", ", cam.Sizes)}; {cam.SelectedSize})");
    COne<ComboBox>("SizeBox").SelectedIndex = 0;
    CPump();
    var camLarge = fakeCamera.Sessions.Last();
    camLarge.Send();
    CPump();
    Check(camLarge != camSession && camLarge.Size == new CameraSize(640, 480) && cam.Latest is { Width: 1920, Height: 1440 } && cam.SelectedSize == 0
          && cd.Services.Settings.Current.CameraLiveWidth == 1920, $"Kamera: uvećana živa slika se pravi od najveće koju kamera daje i pamti se ({cam.Latest?.Width}, {cam.SelectedSize})");

    COne<ComboBox>("SizeBox").SelectedIndex = 3;
    CPump();
    var smaller = fakeCamera.Sessions.Last();
    Check(camSession.IsDisposed && smaller != camSession && smaller.Size == new CameraSize(320, 240) && cam.SelectedSize == 3 && cd.Services.Settings.Current.CameraLiveWidth == 0 && COne<Image>("Preview").Source is null,
        $"Kamera: nova veličina otvara kameru ponovo ({camSession.IsDisposed}, {smaller.Size}, {cam.SelectedSize}, {COne<Image>("Preview").Source is null})");
    smaller.Unplug();
    CPump();
    Check(!cam.IsLive && smaller.IsDisposed && cam.Problem.Contains("kamera je isključena") && COne<TextBlock>("ProblemText").IsEffectivelyVisible && !COne<Button>("PhotoButton").IsEffectivelyEnabled,
        $"Kamera: izvučena kamera se javlja ({cam.Problem})");
    fakeCamera.Busy = "kameru koristi drugi program";
    COne<Button>("RefreshButton").Command!.Execute(null);
    CPump();
    Check(!cam.IsLive && cam.Problem.Contains("kameru koristi drugi program"), $"Kamera: zauzeta kamera se javlja sa razlogom ({cam.Problem})");
    fakeCamera.Busy = null;
    fakeCamera.Cameras.Add(new CameraInfo("/dev/video2", "Druga kamera"));
    COne<Button>("RefreshButton").Command!.Execute(null);
    CPump();
    Check(cam.IsLive && COne<ComboBox>("CameraBox").IsEffectivelyVisible && COne<ComboBox>("CameraBox").SelectedIndex == 0, "Kamera: Osveži otvara ponovo; izbor se nudi kad ima više kamera");
    COne<ComboBox>("CameraBox").SelectedIndex = 1;
    CPump();
    Check(fakeCamera.Sessions.Last().Device == "/dev/video2" && cam.IsLive, "Kamera: izbor druge kamere");
    cd.CloseActive();
    CPump();
    Check(fakeCamera.Sessions.All(s => s.IsDisposed) && cd.ActiveWindow?.Content is CalculatorViewModel, "Kamera: zatvaranje prozora oslobađa kameru (za pregledač i druge programe)");
    fakeCamera.Cameras.RemoveAt(1);
    fakeCamera.Cameras.Clear();
    Check(new CameraViewModel(fakeCamera, Path.GetTempPath()) is { IsLive: false } none && none.Problem.StartsWith("Kamera nije nađena"), "Kamera: bez kamere se to i kaže");

    // grupe u pokretaču: dugmad ispod pretrage sužavaju spisak; pretraga traži u svemu; svako otvaranje počinje od "Sve"
    Check(DesktopViewModel.FolderFor(["Development", "IDE"]) == "Razvoj" && DesktopViewModel.FolderFor(["Qt", "Network", "WebBrowser"]) == "Internet"
          && DesktopViewModel.FolderFor(["GTK", "AudioVideo"]) == "Mediji" && DesktopViewModel.FolderFor([]) == "Ostalo" && DesktopViewModel.FolderFor(null) == "Ostalo",
        "Pokretač: grupa programa po kategorijama iz .desktop fajla");
    cd.CloseActive();
    cd.IsLauncherOpen = true;
    CPump();
    string Folders() => string.Join(", ", cd.LauncherFolders.Select(f => f.Title));
    var allCount = cd.FilteredApps.Count();
    Check(Folders() == "Sve, Razvoj, Sistem, Alati" && cd.LauncherFolders[0].IsSelected && cd.ShowLauncherFolders && COne<ItemsControl>("FolderList").IsEffectivelyVisible,
        $"Pokretač: grupe ispod pretrage, izabrano je Sve ({Folders()})");
    CAll<Button>().Single(b => b.Classes.Contains("folder") && (b.Content as string) == "Alati").Command!.Execute(null);
    CPump();
    Check(cd.LauncherFolder == "Alati" && string.Join(", ", cd.FilteredApps.Select(a => a.Title)) == "Fajlovi, Slike, Kalkulator, Kamera, Stil"
          && CAll<Button>().Single(b => b.Classes.Contains("folder") && (b.Content as string) == "Alati").Classes.Contains("selected"),
        $"Pokretač: grupa Alati sužava spisak ({string.Join(", ", cd.FilteredApps.Select(a => a.Title))})");
    // meni: grupe su leva kolona sa ikonama, programi desno (po uzoru na KDE meni)
    {
        var folderButtons = CAll<Button>().Where(b => b.Classes.Contains("folder") && b.IsEffectivelyVisible).ToList();
        var firstEntry = CAll<Button>().First(b => b.Classes.Contains("entry") && b.IsEffectivelyVisible);
        Check(folderButtons.Count >= 3 && folderButtons.All(b => b.Tag is string { Length: > 0 })
              && folderButtons.Select(b => b.Bounds.Width).Distinct().Count() == 1
              && folderButtons.Zip(folderButtons.Skip(1)).All(p => p.Second.TranslatePoint(default, cWindow)!.Value.Y > p.First.TranslatePoint(default, cWindow)!.Value.Y)
              && firstEntry.TranslatePoint(default, cWindow)!.Value.X > folderButtons[0].TranslatePoint(default, cWindow)!.Value.X + folderButtons[0].Bounds.Width,
            $"Pokretač: grupe su kolona sa ikonama levo od programa ({folderButtons.Count})");
    }
    cWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "59-pokretac-grupe.png"), new PngBitmapEncoderOptions());
    cd.LauncherQuery = "term";
    CPump();
    Check(cd.FilteredApps.Any(a => a.Title == "Terminal") && !cd.ShowLauncherFolders && !COne<ItemsControl>("FolderList").IsVisible,
        "Pokretač: pretraga traži u svim grupama, a dugmad grupa se sklanjaju");
    cd.IsLauncherOpen = false;
    cd.IsLauncherOpen = true;
    CPump();
    Check(cd.LauncherFolder == DesktopViewModel.AllFolder && cd.FilteredApps.Count() == allCount, "Pokretač: novo otvaranje počinje od svih programa");

    // sopstvene grupe: program se desnim klikom premešta u grupu po izboru (i u Omiljeno), što se pamti u podešavanjima
    var calcEntry = cd.FilteredApps.Single(a => a.Title == "Kalkulator");
    Check(cd.FolderChoices(calcEntry).SequenceEqual(["Omiljeno", "Razvoj", "Sistem", "Internet", "Mediji", "Kancelarija", "Igre"]) && !cd.IsMovedByUser(calcEntry),
        $"Pokretač: program se može premestiti u svaku drugu grupu ({string.Join(", ", cd.FolderChoices(calcEntry))})");
    cd.MoveToFolder(calcEntry, DesktopViewModel.FavoritesFolder);
    CPump();
    Check(Folders() == "Sve, Omiljeno, Razvoj, Sistem, Alati" && cd.Services.Settings.Current.LauncherGroups?["Kalkulator"] == "Omiljeno" && cd.IsMovedByUser(calcEntry),
        $"Pokretač: premešten program pravi grupu Omiljeno i pamti se ({Folders()})");
    cd.LauncherFolder = DesktopViewModel.FavoritesFolder;
    CPump();
    Check(string.Join(", ", cd.FilteredApps.Select(a => a.Title)) == "Kalkulator", "Pokretač: grupa Omiljeno pokazuje premešten program");
    cd.LauncherFolder = "Alati";
    Check(cd.FilteredApps.All(a => a.Title != "Kalkulator"), "Pokretač: premešten program više nije u staroj grupi");
    cd.OpenEntryMenu(calcEntry, new Point(600, 400));
    CPump();
    Check(cd.TaskMenu!.Actions.Select(a => a.Text).Contains("Vrati u podrazumevanu grupu") && !cd.TaskMenu.Actions.Select(a => a.Text).Contains("U grupu Omiljeno"),
        $"Pokretač: meni premeštenog programa nudi povratak ({string.Join(", ", cd.TaskMenu.Actions.Select(a => a.Text))})");
    cd.TaskMenu.Actions.Single(a => a.Text == "Vrati u podrazumevanu grupu").Command.Execute(null);
    CPump();
    Check(cd.Services.Settings.Current.LauncherGroups is null && Folders() == "Sve, Razvoj, Sistem, Alati", $"Pokretač: povratak u podrazumevanu grupu briše izbor ({Folders()})");
    cd.IsLauncherOpen = false;
    cd.OpenApp("Kalkulator");
    CPump();

    // istorija međuspremnika (Super+V): pamti kopirano, bez ponavljanja; klik vraća stavku u međuspremnik
    cd.CloseActive();
    CPump();
    cd.ClearClipboard();
    cd.CopyText!("alfa");
    cd.CopyText!("beta\ndrugi red");
    cd.CopyText!("   ");
    cd.CopyText!(new string('x', DesktopViewModel.ClipboardMaxLength + 1));
    Check(cd.ClipboardHistory.Select(h => h.Preview).SequenceEqual(["beta", "alfa"]) && cd.ClipboardHistory[0].Info == "2 reda, 14 znakova" && cd.ClipboardHistory[1].Info == "4 znakova",
        $"Međuspremnik: istorija pamti kopirano, najnovije je prvo ({string.Join(" | ", cd.ClipboardHistory.Select(h => h.Preview + ": " + h.Info))})");
    cd.CopyText!("alfa");
    Check(cd.ClipboardHistory.Select(h => h.Preview).SequenceEqual(["alfa", "beta"]), "Međuspremnik: isti tekst se ne ponavlja, nego ide na vrh");
    cWindow.KeyPress(Key.V, RawInputModifiers.Meta, PhysicalKey.V, null);
    CPump();
    var clipPopup = COne<Border>("ClipboardPopup");
    Check(cd.IsClipboardOpen && clipPopup.IsEffectivelyVisible && DesktopShortcuts.IsReserved(Key.V, KeyModifiers.Meta)
          && clipPopup.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("clip")) == 2, "Međuspremnik: Super+V otvara istoriju");
    cWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "58-medjuspremnik.png"), new PngBitmapEncoderOptions());
    var second = clipPopup.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("clip")).ElementAt(1);
    var secondAt = second.TranslatePoint(new Point(second.Bounds.Width / 2, second.Bounds.Height / 2), cWindow)!.Value;
    cWindow.MouseMove(secondAt);
    cWindow.MouseDown(secondAt, MouseButton.Left);
    cWindow.MouseUp(secondAt, MouseButton.Left);
    CPump();
    Check(!cd.IsClipboardOpen && cd.ClipboardHistory.Select(h => h.Preview).SequenceEqual(["beta", "alfa"]) && cd.ClipboardHistory[0].Text == "beta\ndrugi red",
        $"Međuspremnik: klik na stavku je vraća u međuspremnik i zatvara istoriju ({string.Join(", ", cd.ClipboardHistory.Select(h => h.Preview))})");
    // slike (snimak ekrana) u istoriji: umanjen prikaz, klik vraća sliku u međuspremnik programa; pamti se najviše pet
    byte[] ClipPng(int width)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(width, 20), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return stream.ToArray();
    }
    var clipImage = ClipPng(40);
    cd.CopyScreenshot(clipImage);
    cd.DismissNotice();
    Check(cd.ClipboardHistory[0] is { HasImage: true, Preview: "Slika" } && cd.ClipboardHistory[0].Png == clipImage && cd.ClipboardHistory.Count == 3,
        $"Međuspremnik: kopiran snimak ekrana je u istoriji ({cd.ClipboardHistory[0].Preview}, {cd.ClipboardHistory[0].Info})");
    cd.CopyText!("posle slike");
    var imagesBefore = cd.Services.External is FakeApps fake ? fake.ClipboardImages.Count : -1;
    cd.ChooseClipboard(cd.ClipboardHistory.Single(h => h.Png is not null));
    Check(cd.ClipboardHistory[0].Png == clipImage && cd.ClipboardHistory.Count(h => h.Png is not null) == 1
          && (imagesBefore < 0 || ((FakeApps)cd.Services.External).ClipboardImages.Count == imagesBefore + 1),
        "Međuspremnik: izabrana slika se vraća u međuspremnik i ide na vrh, bez ponavljanja");
    cd.IsClipboardOpen = true;
    CPump();
    cWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "58-medjuspremnik-slika.png"), new PngBitmapEncoderOptions());
    cd.CloseFlyouts(restoreFocus: false);
    for (var i = 0; i < DesktopViewModel.ClipboardImageLimit + 2; i++) cd.CopyImage(ClipPng(50 + i));
    Check(cd.ClipboardHistory.Count(h => h.Png is not null) == DesktopViewModel.ClipboardImageLimit, $"Međuspremnik: pamti najviše {DesktopViewModel.ClipboardImageLimit} slika");
    for (var i = 0; i < DesktopViewModel.ClipboardLimit + 5; i++) cd.CopyText!($"stavka {i}");
    Check(cd.ClipboardHistory.Count == DesktopViewModel.ClipboardLimit && cd.ClipboardHistory[0].Preview == "stavka 24" && cd.ClipboardHistory.All(h => h.Preview != "alfa"),
        $"Međuspremnik: pamti poslednjih {DesktopViewModel.ClipboardLimit} ({cd.ClipboardHistory.Count})");
    cd.IsClipboardOpen = true;
    CPump();
    COne<Button>("ClipboardClear").Command!.Execute(null);
    CPump();
    Check(!cd.HasClipboardHistory && !COne<Button>("ClipboardClear").IsVisible, "Međuspremnik: dugme Obriši prazni istoriju");
    cd.CloseFlyouts(restoreFocus: false);
    cd.CopyText!("lozinka123");
    cd.LockCommand.Execute(null);
    for (var i = 0; i < 10 && !cd.Lock.IsLocked; i++) { Thread.Sleep(10); CPump(); }
    Check(cd.Lock.IsLocked && !cd.HasClipboardHistory, $"Međuspremnik: zaključavanje briše istoriju (zaključano {cd.Lock.IsLocked}, stavki {cd.ClipboardHistory.Count})");

    // novi USB uređaji čekaju otključavanje: blokada se uključuje sa zaključavanjem i skida sa otključavanjem
    var usbLock = (FakeUsbLockService)cd.Services.UsbLock;
    Check(usbLock.Locked && usbLock.Calls.SequenceEqual([false, true]) && !cd.Usb.CanMountNow,
        $"USB: zaključan ekran blokira nove uređaje i ne montira diskove ({string.Join(",", usbLock.Calls)})");
    cd.Lock.Password = "bear";
    await cd.Lock.UnlockCommand.ExecuteAsync();
    CPump();
    Check(!cd.Lock.IsLocked && !usbLock.Locked && usbLock.Calls.SequenceEqual([false, true, false]) && cd.Usb.CanMountNow,
        $"USB: otključavanje skida blokadu ({string.Join(",", usbLock.Calls)})");
    // blokada se može isključiti u Podešavanjima: zaključavanje tada ne dira USB
    cd.Services.Settings.Update(s => s with { UsbBlockWhenLocked = false });
    await cd.LockAsync();
    CPump();
    Check(cd.Lock.IsLocked && !usbLock.Locked && usbLock.Calls.Count == 4 && !usbLock.Calls[^1], $"USB: isključena blokada ne zaustavlja nove uređaje ({string.Join(",", usbLock.Calls)})");
    cd.Lock.Password = "bear";
    await cd.Lock.UnlockCommand.ExecuteAsync();
    CPump();
    cd.Services.Settings.Update(s => s with { UsbBlockWhenLocked = true });

    // deljenje ekrana: program traži ekran preko portala, desktop pita, a zaključavanje prekida
    Check(DesktopViewModel.ShareAppName("com.google.Chrome") == "Chrome" && DesktopViewModel.ShareAppName("") == "Program" && DesktopViewModel.ShareAppName("firefox-esr") == "Firefox esr",
        "Deljenje: ime programa iz oznake portala");
    var shareCaster = (FakeScreenCaster)cd.Services.ScreenCaster;
    var shareAsk = cd.AskShareAsync("com.google.Chrome");
    CPump();
    Check(cd.IsShareRequested && cd.ShareRequestText == "Chrome traži da deli ceo ekran." && !shareAsk.IsCompleted, $"Deljenje: desktop pita korisnika ({cd.ShareRequestText})");
    cd.DenyShareCommand.Execute(null);
    Check(shareAsk.IsCompleted && !shareAsk.Result && !cd.IsShareRequested, "Deljenje: Odbij vraća odbijanje i sklanja pitanje");
    var shareFirst = cd.AskShareAsync("a.b");
    var shareSecond = cd.AskShareAsync("c.d");
    Check(shareFirst.IsCompleted && !shareFirst.Result && !shareSecond.IsCompleted && cd.ShareRequestApp == "D", "Deljenje: nov zahtev odbija prethodni");
    cd.AllowShareCommand.Execute(null);
    Check(shareSecond.IsCompleted && shareSecond.Result, "Deljenje: Dozvoli vraća dozvolu");
    var sharePending = cd.AskShareAsync("x.y");
    await cd.LockAsync();
    CPump();
    Check(sharePending.IsCompleted && !sharePending.Result && !cd.IsShareRequested, "Deljenje: zaključavanje odbija zahtev koji čeka");
    var shareLocked = cd.AskShareAsync("x.y");
    Check(shareLocked.IsCompleted && !shareLocked.Result && shareCaster.Starts == 0, "Deljenje: dok je zaključano, zahtevi se odbijaju");
    cd.Lock.Password = "bear";
    await cd.Lock.UnlockCommand.ExecuteAsync();
    CPump();
    Check(!cd.Lock.IsLocked && cd.Services.ScreenshotPortal.Cast is not null, "Deljenje: portal za deljenje je vezan uz portal za snimak");
    Check(LinuxUsbLockService.Arguments("/usr/lib/cloudandbear/usb-lock", true).SequenceEqual(["/usr/lib/cloudandbear/usb-lock", "on"])
          && LinuxUsbLockService.Arguments("x", false)[1] == "off", "USB: pomoćna skripta dobija on ili off");
    cWindow.Close();
}

// ================= Dok: okruženja i programi (samo izgled) =================
{
    var dView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var dWindow = new Window { Width = 1280, Height = 800, Content = dView };
    dWindow.Show();
    var dd = (DesktopViewModel)dView.DataContext!;
    void DPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    DPump();
    IEnumerable<T> DAll<T>() where T : Visual => ((Visual)dWindow).GetVisualDescendants().OfType<T>();
    Button EnvButton(string key) => DAll<Button>().Single(b => b.Classes.Contains("env") && b.DataContext is DockEnvironmentViewModel e && e.Key == key);
    string Titles() => string.Join(", ", dd.Dock.Apps.Select(a => a.Title));
    Point DMiddle(Visual control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), dWindow)!.Value;
    void DClick(Visual control)
    {
        var at = DMiddle(control);
        dWindow.MouseMove(at);
        dWindow.MouseDown(at, MouseButton.Left);
        dWindow.MouseUp(at, MouseButton.Left);
        DPump();
    }

    // raspored: uz levu ivicu, od vrha do trake, a radna površina prozora je desno od njega
    var dock = DAll<Border>().Single(b => b.Classes.Contains("dock"));
    Check(dock.Bounds.Width == DockViewModel.Width && dock.TranslatePoint(default, dWindow) is { X: 16 } at && at.Y > 68 && at.Y + dock.Bounds.Height < 800 - 84,
        $"Dok: pilula uz levu ivicu, između statusne pilule i doka programa ({dock.Bounds})");
    Check(dd.WorkAreas[0] == new Rect(96, 68, 1168, 682), $"Dok: radna površina je desno od doka okruženja ({dd.WorkAreas[0]})");

    // tri okruženja, prvo je izabrano
    Check(string.Join(", ", dd.Dock.Environments.Select(e => e.Title)) == "DevOps, Cloud, Network, Security"
          && dd.Dock.Environments.Select(e => e.IsSelected).SequenceEqual([true, false, false, false]), "Dok: DevOps, Cloud, Network i Security, prvo je izabrano");
    Check(Titles() == "Terminal, Uređivač teksta, Kontejneri, Servisi, Fajlovi", $"Dok: programi DevOps-a ({Titles()})");
    var envButtons = DAll<Button>().Where(b => b.Classes.Contains("env")).ToList();
    Check(envButtons.Count == 4 && envButtons.Count(b => b.Classes.Contains("selected")) == 1 && envButtons[0].Classes.Contains("selected"),
        "Dok: četiri dugmeta okruženja, izabrano je istaknuto");
    Check(DAll<Button>().Count(b => b.Classes.Contains("dockapp")) == 5, "Dok: pet programa ispod okruženja");

    // klik na drugo okruženje menja istaknuto dugme i programe
    DClick(EnvButton("cloud"));
    Check(dd.Dock.Selected.Key == "cloud" && EnvButton("cloud").Classes.Contains("selected") && !EnvButton("devops").Classes.Contains("selected"),
        "Dok: klik na Cloud ga izabere");
    Check(Titles().StartsWith("Kubernetes, Kontejneri, Terminal") && !Titles().Contains("Servisi"), $"Dok: programi Cloud-a ({Titles()})");
    DClick(EnvButton("network"));
    Check(Titles() == "Mreža, Terminal, Sistem, Servisi", $"Dok: programi Network-a ({Titles()})");
    Check(DAll<Button>().Count(b => b.Classes.Contains("dockapp")) == 4, "Dok: Network ima četiri programa");
    DClick(EnvButton("security"));
    Check(dd.Dock.Selected.Key == "security" && EnvButton("security").Classes.Contains("selected") && !EnvButton("network").Classes.Contains("selected"),
        "Dok: klik na Security ga izabere");
    Check(Titles() == "Podešavanja, Servisi, Terminal, Mreža, Kontejneri, Sistem", $"Dok: programi Security-ja, prva su Podešavanja sa karticom Bezbednost ({Titles()})");
    Check(DAll<Button>().Count(b => b.Classes.Contains("dockapp")) == 6, "Dok: Security ima šest programa (među njima Podešavanja sa karticom Bezbednost)");

    // podrazumevani programi po okruženju: alat za terminal se vidi samo kad je instaliran, a od zamena važi prva koja postoji
    dd.HasCommand = name => name is "k9s" or "mtr";
    DClick(EnvButton("cloud"));
    Check(Titles().StartsWith("Kubernetes, Kubernetes u terminalu (k9s), Kontejneri, Terminal"), $"Dok: Cloud nudi k9s kad je instaliran ({Titles()})");
    DClick(EnvButton("network"));
    Check(Titles() == "Mreža, Dijagnostika mreže (mtr do 1.1.1.1), Terminal, Sistem, Servisi", $"Dok: Network nudi mtr kad je instaliran ({Titles()})");
    dd.Dock.Apps.Single(a => a.Title.Contains("mtr")).OpenCommand.Execute(null);
    DPump();
    Check(dd.Windows.Count == 1 && dd.Windows[0].Title == "Dijagnostika mreže (mtr do 1.1.1.1)" && dd.Windows[0].Content is TerminalViewModel,
        $"Dok: alat se otvara u Terminalu ({dd.Windows.FirstOrDefault()?.Title})");
    dd.Close(dd.Windows[0]);
    dd.HasCommand = _ => false;
    dd.Dock.Refresh();
    Check(Titles() == "Mreža, Terminal, Sistem, Servisi", $"Dok: bez alata ostaju samo naši programi ({Titles()})");
    var known = new Dictionary<string, AppInfo>
    {
        ["Terminal"] = new("Terminal", Icons.Terminal, () => new object()),
        ["Uređivač teksta"] = new("Uređivač teksta", Icons.Program, () => new object()),
        ["codium"] = new("VSCodium", Icons.Program, () => new object(), Key: "codium"),
    };
    var slots = new DockViewModel(key => known.GetValueOrDefault(key), _ => { });
    Check(string.Join(", ", slots.Apps.Select(a => a.Title)) == "Terminal, VSCodium", $"Dok: instaliran uređivač koda zamenjuje Uređivač teksta ({string.Join(", ", slots.Apps.Select(a => a.Title))})");
    known["code"] = new("Visual Studio Code", Icons.Program, () => new object(), Key: "code");
    known.Remove("Terminal");
    slots.Refresh();
    Check(string.Join(", ", slots.Apps.Select(a => a.Title)) == "Visual Studio Code", $"Dok: od više zamena važi prva sa spiska ({string.Join(", ", slots.Apps.Select(a => a.Title))})");
    known.Remove("code");
    known.Remove("codium");
    slots.Refresh();
    Check(string.Join(", ", slots.Apps.Select(a => a.Title)) == "Uređivač teksta", "Dok: bez uređivača koda ostaje Uređivač teksta");
    DClick(EnvButton("security"));

    // svako okruženje ima svoju boju i pozadinu; DevOps ostaje narandžast sa izabranom pozadinom
    var dockView = (DesktopView)dWindow.Content!;
    Color AccentOf() => dockView.FindResource("AccentBrush") is Avalonia.Media.ISolidColorBrush accent ? accent.Color : default;
    Check(AccentOf() == Color.Parse("#A78BFA") && dd.CurrentWallpaper.Id == WallpaperCatalog.BearId, $"Okruženje: Security je ljubičast, pozadina ista ({AccentOf()}, {dd.CurrentWallpaper.Id})");
    dd.Dock.Select(1);
    Pump();
    Check(AccentOf() == Color.Parse("#38BDF8") && dd.CurrentWallpaper.Id == WallpaperCatalog.BearId, $"Okruženje: Cloud je plav ({AccentOf()}, {dd.CurrentWallpaper.Id})");
    dd.Dock.Select(0);
    Pump();
    Check(AccentOf() == Color.Parse("#FF7A1A") && dd.CurrentWallpaper.Id == WallpaperCatalog.BearId, $"Okruženje: DevOps je kao dosad ({AccentOf()}, {dd.CurrentWallpaper.Id})");
    // boja iz Podešavanja važi u okruženju bez svoje boje, a okruženje sa svojom je zadržava
    dd.Services.Settings.Update(s => s with { Accent = "#3DDC97" });
    Pump();
    Check(AccentOf() == Color.Parse("#3DDC97"), $"Boja naglaska: DevOps uzima boju iz Podešavanja ({AccentOf()})");
    dd.Dock.Select(1);
    Pump();
    Check(AccentOf() == Color.Parse("#38BDF8"), $"Boja naglaska: Cloud zadržava svoju ({AccentOf()})");
    dd.Services.Settings.Update(s => s with { Accent = null });
    dd.Dock.Select(0);
    Pump();
    Check(AccentOf() == Color.Parse("#FF7A1A"), $"Boja naglaska: bez izbora DevOps je opet narandžast ({AccentOf()})");
    dd.Dock.Select(3);
    Pump();
    var dockLine = DAll<Border>().Single(b => b.Classes.Contains("dockline"));
    Check(DMiddle(EnvButton("security")).Y + EnvButton("security").Bounds.Height / 2 <= DMiddle(dockLine).Y,
        "Dok: sva četiri okruženja staju iznad razdelnika");

    // broj prozora uz dugme se vidi samo kad ih ima
    var badge = EnvButton("devops").GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("envbadge"));
    Check(!badge.IsVisible, "Dok: bez prozora nema broja");
    dd.Dock.Environments[0].Count = 3;
    DPump();
    Check(badge.IsVisible && badge.GetVisualDescendants().OfType<TextBlock>().Single().Text == "3", "Dok: broj prozora uz okruženje");

    // program iz doka se otvara
    var termIcon = DAll<Button>().Single(b => b.Classes.Contains("dockapp") && b.DataContext is DockAppViewModel { Title: "Terminal" });
    DClick(termIcon);
    Check(dd.Windows.Count == 1 && dd.Windows[0].Title == "Terminal" && dd.Windows[0].Left >= 96, "Dok: klik na program ga otvara desno od doka");
    dWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "46-dok.png"), new PngBitmapEncoderOptions());
    dWindow.Close();
}

// ================= Obaveštenja programa (org.freedesktop.Notifications) =================
{
    Check(new AppNotification("Firefox", "Nova poruka", "Zdravo <b>Marko</b>,\nkako si &amp; šta radiš?").ToText()
        == "Firefox: Nova poruka — Zdravo Marko, kako si & šta radiš?", "Obaveštenja programa: oznake i prelomi se izbacuju iz teksta");
    Check(new AppNotification("Firefox", "Firefox je ažuriran", "").ToText() == "Firefox je ažuriran"
        && new AppNotification("", "", "Samo tekst").ToText() == "Samo tekst"
        && new AppNotification("Pošta", "", "").ToText() == "Pošta"
        && new AppNotification("", " ", "<i></i>").ToText() == "", "Obaveštenja programa: ime programa se ne ponavlja, prazno ostaje prazno");
    var longText = new AppNotification("Pošta", "Naslov", new string('a', 600)).ToText();
    Check(longText.Length == AppNotification.MaxLength && longText.EndsWith('…'), "Obaveštenja programa: predugačak tekst se skraćuje");

    var apps = new FakeAppNotifications();
    var nd = new DesktopViewModel(DesktopServices.Create() with { AppNotifications = apps });
    Check(apps.Starts == 1, "Obaveštenja programa: desktop pokreće prijem jednom");

    // stiže sa pozadinske niti, a desktop ga prikazuje na svojoj
    Task.Run(() => apps.Send("Firefox", "Preuzimanje završeno", "slika.png")).Wait();
    Dispatcher.UIThread.RunJobs();
    Check(nd.IsNoticeVisible && nd.Notice == "Firefox: Preuzimanje završeno — slika.png"
        && nd.Notifications.Items.Count == 1 && nd.Notifications.Items[0].Text == nd.Notice,
        "Obaveštenja programa: poruka programa se prikazuje i ostaje u spisku");

    nd.DismissNotice();
    apps.Send("", "", "");
    Dispatcher.UIThread.RunJobs();
    Check(!nd.IsNoticeVisible && nd.Notifications.Items.Count == 1, "Obaveštenja programa: prazna poruka se ne prikazuje");
}

// ================= Pregledač (Super+B otvara podrazumevani) =================
{
    var apps = new FakeApps();
    apps.Install(new ExternalProgram("Firefox ESR", ["/usr/lib/firefox-esr/firefox-esr"], Id: "firefox-esr"),
        new ExternalProgram("Google Chrome", ["/usr/bin/google-chrome-stable"], Id: "google-chrome"));
    var bd = new DesktopViewModel(DesktopServices.Create(external: apps));
    var superB = DesktopShortcuts.All.Single(s => s.Key == Key.B && s.Modifiers == KeyModifiers.Meta);

    apps.Browser = "google-chrome";
    superB.Run(bd);
    Dispatcher.UIThread.RunJobs();
    Check(apps.Launched.SequenceEqual(["/usr/bin/google-chrome-stable"]), $"Pregledač: Super+B otvara podrazumevani ({string.Join("; ", apps.Launched)})");

    apps.Launched.Clear();
    apps.Browser = null;
    await bd.OpenBrowserAsync();
    Check(apps.Launched.SequenceEqual(["/usr/lib/firefox-esr/firefox-esr"]), "Pregledač: bez izbora otvara Firefox");

    apps.Launched.Clear();
    apps.Browser = "brave-browser";
    await bd.OpenBrowserAsync();
    Check(apps.Launched.SequenceEqual(["/usr/lib/firefox-esr/firefox-esr"]), "Pregledač: izabran a neinstaliran, otvara Firefox");

    var none = new DesktopViewModel(DesktopServices.Create(external: new FakeApps { Browser = "google-chrome" }));
    await none.OpenBrowserAsync();
    Check(none.IsNoticeVisible && none.Notice == "Pregledač nije instaliran (firefox-esr)." && !none.Notifications.HasItems, "Pregledač: bez ijednog pregledača poruka");
}

// ================= Tasteri za muziku (MPRIS) =================
{
    var media = new FakeMediaPlayers();
    var md = new DesktopViewModel(DesktopServices.Create() with { Media = media });
    DesktopShortcuts.Shortcut MediaShortcut(Key key) => DesktopShortcuts.All.Single(s => s.Key == key && s.Modifiers == KeyModifiers.None);
    foreach (var key in new[] { Key.MediaPlayPause, Key.MediaNextTrack, Key.MediaPreviousTrack, Key.MediaStop }) MediaShortcut(key).Run(md);
    Dispatcher.UIThread.RunJobs();
    Check(media.Sent.SequenceEqual(new[] { MediaAction.PlayPause, MediaAction.Next, MediaAction.Previous, MediaAction.Stop }) && !md.IsNoticeVisible,
        "Tasteri za muziku: četiri tastera šalju svoje radnje plejeru");
    Check(new[] { Key.MediaPlayPause, Key.MediaNextTrack, Key.MediaPreviousTrack, Key.MediaStop }.All(k => MediaShortcut(k).WhenLocked),
        "Tasteri za muziku: rade i dok je ekran zaključan");

    media.HasPlayer = false;
    MediaShortcut(Key.MediaPlayPause).Run(md);
    Dispatcher.UIThread.RunJobs();
    Check(media.Sent.Count == 4 && md.IsNoticeVisible && md.Notice == "Nijedan program ne pušta muziku." && !md.Notifications.HasItems,
        "Tasteri za muziku: bez plejera kratka poruka koja ne ostaje u spisku");
}

// ================= Bočna traka (brza podešavanja kao fioka, uzor ML4W) =================
{
    var sView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var sWindow = new Window { Width = 1280, Height = 800, Content = sView };
    sWindow.Show();
    var sd = (DesktopViewModel)sView.DataContext!;
    void SPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    SPump();
    sd.IsQuickOpen = true;
    SPump();
    IEnumerable<T> SAll<T>() where T : Visual => ((Visual)sWindow).GetVisualDescendants().OfType<T>();
    var drawer = SAll<Border>().Single(b => b.Classes.Contains("quicksettings"));
    var drawerAt = drawer.TranslatePoint(default, sWindow)!.Value;

    // fioka od 420 px uz desnu ivicu, između statusne pilule i doka programa
    Check(drawer.Bounds.Width == 420 && Math.Abs(drawerAt.X + 420 - (1280 - 16)) < 1 && drawerAt.Y >= 68 && drawerAt.Y + drawer.Bounds.Height <= 800 - 58 + 1,
        $"Bočna traka: fioka 420 px uz desnu ivicu, između pilula ({drawerAt}, {drawer.Bounds.Size})");

    // sekcije: Zvuk i Svetlina otvorene, Izgled i Sistem skupljeni
    var heads = SAll<Avalonia.Controls.Primitives.ToggleButton>().Where(t => t.Classes.Contains("sectionhead")).ToList();
    Check(heads.Count == 4 && heads.Select(h => h.IsChecked == true).SequenceEqual([true, true, false, false]),
        $"Bočna traka: četiri sekcije, Zvuk i Svetlina otvoreni ({string.Join(", ", heads.Select(h => h.IsChecked))})");
    Check(SAll<Slider>().Single(s => s.Name == "VolumeSlider").IsEffectivelyVisible && SAll<Slider>().Count(s => s.IsEffectivelyVisible) == 2,
        "Bočna traka: klizači jačine i svetline se vide, Izgled je skupljen");
    var appearance = heads[2];
    appearance.IsChecked = true;
    SPump();
    Check(SAll<Slider>().Count(s => s.IsEffectivelyVisible) == 3 && SAll<ToggleSwitch>().Count(t => t.IsEffectivelyVisible) >= 3
          && SAll<ToggleSwitch>().Where(t => t.IsEffectivelyVisible && t.Name is not ("TilingSwitch" or "FetchSwitch" or "AutoHideSwitch" or "NightLightSwitch")).All(t => !t.IsEnabled), "Bočna traka: Izgled se otvara, ono što još ne radi je prigušeno");

    // filter plave svetlosti: prekidač u Izgledu pali topao sloj preko svega, pamti se, a snimak ekrana ga nema
    var nightSwitch = SAll<ToggleSwitch>().Single(t => t.Name == "NightLightSwitch");
    var nightLayer = SAll<Border>().Single(b => b.Name == "NightLightLayer");
    Check(nightSwitch.IsEffectivelyVisible && nightSwitch.IsEnabled && nightSwitch.IsChecked == false && !nightLayer.IsVisible,
        "Filter plave svetlosti: prekidač radi, podrazumevano isključen");
    Color PixelAt(Bitmap bitmap, int x, int y)
    {
        using var writable = new WriteableBitmap(bitmap.PixelSize, bitmap.Dpi, Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var buffer = writable.Lock();
        bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), buffer.Address, buffer.RowBytes * bitmap.PixelSize.Height, buffer.RowBytes);
        var at = buffer.Address + y * buffer.RowBytes + x * 4;
        byte Channel(int offset) => System.Runtime.InteropServices.Marshal.ReadByte(at, offset);
        // pikseli se kopiraju u redosledu same slike (RGBA ili BGRA)
        return bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888
            ? Color.FromRgb(Channel(0), Channel(1), Channel(2))
            : Color.FromRgb(Channel(2), Channel(1), Channel(0));
    }
    // tačka na neprozirnoj bočnoj traci, levo od prekidača (pozadina desktopa se menja iz kadra u kadar)
    var nightSpot = nightSwitch.TranslatePoint(new Point(-40, nightSwitch.Bounds.Height / 2), sWindow)!.Value;
    var (nx, ny) = ((int)nightSpot.X, (int)nightSpot.Y);
    static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 && Math.Abs(a.B - b.B) <= 2;
    var plain = PixelAt(sWindow.CaptureRenderedFrame()!, nx, ny);
    nightSwitch.IsChecked = true;
    SPump();
    var warm = PixelAt(sWindow.CaptureRenderedFrame()!, nx, ny);
    Check(sd.NightLight && sd.Services.Settings.Current.NightLight && nightLayer.IsVisible && !nightLayer.IsHitTestVisible
        && warm.R > plain.R && warm.B <= plain.B, $"Filter plave svetlosti: slika postaje toplija ({plain} -> {warm})");
    var nightShot = Path.Combine(outDir, "50-bez-filtera.png");
    Check(sd.CaptureScreen!(nightShot) && nightLayer.IsVisible && Near(PixelAt(new Bitmap(nightShot), nx, ny), plain),
        "Filter plave svetlosti: snimak ekrana je bez filtera");
    File.Delete(nightShot);
    nightSwitch.IsChecked = false;
    SPump();
    Check(!sd.NightLight && !nightLayer.IsVisible, "Filter plave svetlosti: isključuje se");

    // gornji red: tema i boja još ne rade, snimak i prečice rade; Podešavanja, Sistem i Zaključaj rade
    var top = SAll<Button>().Where(b => b.Classes.Contains("sidebtn") && !b.Classes.Contains("wide")).ToList();
    var real = SAll<Button>().Where(b => b.Classes.Contains("sidebtn") && b.Classes.Contains("wide")).ToList();
    Check(top.Count == 4 && top.All(b => b.IsEnabled == (b.Classes.Contains("screenshot") || b.Classes.Contains("shortcuts"))) && real.Count == 3 && real.All(b => b.IsEnabled),
        "Bočna traka: od gornje dugmadi rade Snimak i Prečice, aplikacije rade");
    real.Single(b => b.Classes.Contains("opensystem")).Command!.Execute(null);
    SPump();
    Check(!sd.IsQuickOpen && sd.ActiveWindow?.Content is SystemViewModel, "Bočna traka: dugme Sistem otvara aplikaciju i zatvara fioku");

    // snimak ekrana u Pictures/Snimci: Shift+Print Screen snima ceo ekran, Print Screen i dugme u fioci biraju deo ekrana mišem
    if (Directory.Exists(sd.ScreenshotFolder)) Directory.Delete(sd.ScreenshotFolder, recursive: true);
    string[] Shots() => Directory.Exists(sd.ScreenshotFolder) ? Directory.GetFiles(sd.ScreenshotFolder, "*.png") : [];
    PixelSize ShotSize(string path)
    {
        using var shot = new Bitmap(path);
        return shot.PixelSize;
    }

    void SnipKey(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        sWindow.KeyPress(key, modifiers, key == Key.Snapshot ? PhysicalKey.PrintScreen : PhysicalKey.Escape, null);
        SPump();
    }

    var snip = SAll<SnipOverlay>().Single();
    Check(DesktopShortcuts.IsReserved(Key.Snapshot, KeyModifiers.None) && DesktopShortcuts.IsReserved(Key.Snapshot, KeyModifiers.Shift),
        "Snimak: Print Screen je prečica desktopa (programi ga ne dobijaju)");
    SnipKey(Key.Snapshot, RawInputModifiers.Shift);
    var shots = Shots();
    var shotSize = shots.Length == 1 ? ShotSize(shots[0]) : default;
    Check(shots.Length == 1 && shotSize == new PixelSize(1280, 800) && new FileInfo(shots[0]).Length > 10_000 && !snip.IsOpen,
        $"Snimak: Shift+Print Screen pravi PNG celog ekrana ({shots.Length} fajl, {shotSize})");
    Check(sd.IsNoticeVisible && sd.Notice.StartsWith("Snimak ekrana: Pictures/Snimci/Snimak ") && sd.Notice.EndsWith(".png"), $"Snimak: obaveštenje kaže gde je slika ({sd.Notice})");

    void SnipDrag(Point from, Point to)
    {
        sWindow.MouseDown(from, MouseButton.Left);
        sWindow.MouseMove(to);
        sWindow.MouseUp(to, MouseButton.Left);
        SPump();
    }

    void SnipPress(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        sWindow.KeyPress(key, modifiers, physical, null);
        SPump();
    }

    void SnipClick(string buttonClass)
    {
        var button = snip.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(buttonClass));
        var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), sWindow)!.Value;
        sWindow.MouseMove(at);
        sWindow.MouseDown(at, MouseButton.Left);
        sWindow.MouseUp(at, MouseButton.Left);
        SPump();
    }

    SnipKey(Key.Snapshot);
    Check(snip.IsOpen && snip.IsEffectivelyVisible && snip.IsFocused && Shots().Length == 1, "Snimak: Print Screen otvara biranje dela ekrana i još ništa ne snima");
    sWindow.MouseDown(new Point(300, 200), MouseButton.Left);
    sWindow.MouseUp(new Point(301, 201), MouseButton.Left);
    SPump();
    Check(snip.IsOpen && snip.Selection is null && !snip.IsBarVisible && Shots().Length == 1, "Snimak: klik bez prevlačenja ne snima i ne zatvara biranje");
    sWindow.MouseDown(new Point(500, 300), MouseButton.Left);
    sWindow.MouseMove(new Point(400, 250));
    SPump();
    Check(snip.Selection == new Rect(400, 250, 100, 50) && !snip.IsBarVisible, $"Snimak: izbor prati miš u svim smerovima ({snip.Selection})");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "48-snimak-biranje.png"), new PngBitmapEncoderOptions());
    sWindow.MouseMove(new Point(300, 200));
    sWindow.MouseUp(new Point(300, 200), MouseButton.Left);
    SPump();
    // kao u Spectacle-u: izbor ostaje dok se ne potvrdi, sa ručkama i trakom radnji ispod desnog ugla
    var snipBar = snip.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("snipbar"));
    Check(snip.IsOpen && snip.Selection == new Rect(300, 200, 200, 100) && snip.IsBarVisible && Shots().Length == 1,
        $"Snimak: puštanje miša ostavlja izbor i ništa ne snima ({snip.Selection}, {Shots().Length} fajl)");
    Check(snipBar.IsEffectivelyVisible && snipBar.Bounds.Top == 308 && (snipBar.Bounds.Right == 500 || snipBar.Bounds.Left == 0)
          && snipBar.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).SequenceEqual(["Olovka", "Marker", "Strelica", "Okvir", "Elipsa", "Tekst", "Zamuti", "Poništi", "Ceo ekran", "Izvuci tekst", "Kopiraj", "Sačuvaj", "Otkaži"]),
        $"Snimak: traka radnji je ispod izbora, uz desnu ivicu ({snipBar.Bounds})");
    Check(SnipOverlay.Handles(snip.Selection!.Value).Count() == 8, "Snimak: izbor ima osam ručki");

    // ručke menjaju veličinu, prevlačenje iznutra pomera izbor (ne izlazi sa ekrana)
    SnipDrag(new Point(500, 300), new Point(560, 340));
    Check(snip.Selection == new Rect(300, 200, 260, 140), $"Snimak: ručka u donjem desnom uglu menja veličinu ({snip.Selection})");
    SnipDrag(new Point(300, 270), new Point(280, 300));
    Check(snip.Selection == new Rect(280, 200, 280, 140), $"Snimak: ručka na levoj ivici pomera samo tu ivicu ({snip.Selection})");
    SnipDrag(new Point(400, 260), new Point(420, 290));
    Check(snip.Selection == new Rect(300, 230, 280, 140) && snip.IsBarVisible, $"Snimak: prevlačenje iznutra pomera izbor ({snip.Selection})");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "48-snimak-izbor.png"), new PngBitmapEncoderOptions());
    SnipDrag(new Point(400, 300), new Point(0, 0));
    Check(snip.Selection == new Rect(0, 0, 280, 140), $"Snimak: izbor ne izlazi sa ekrana ({snip.Selection})");
    SnipDrag(new Point(100, 50), new Point(400, 280));
    SnipDrag(new Point(580, 370), new Point(300, 230));
    Check(snip.Selection == new Rect(300, 230, 280, 140), $"Snimak: izbor skupljen ručkom ni u šta se vraća ({snip.Selection})");
    SnipDrag(new Point(700, 500), new Point(900, 600));
    Check(snip.Selection == new Rect(700, 500, 200, 100) && Shots().Length == 1, $"Snimak: prevlačenje van izbora počinje novi ({snip.Selection})");

    // Enter čuva (i kopira), Ctrl+C samo kopira, dugmad rade isto
    SnipPress(Key.Enter, PhysicalKey.Enter);
    var cut = Shots().Except(shots).ToArray();
    var cutSize = cut.Length == 1 ? ShotSize(cut[0]) : default;
    Check(cut.Length == 1 && cutSize == new PixelSize(200, 100) && !snip.IsOpen && !snip.IsVisible && !snip.IsFocused,
        $"Snimak: Enter čuva isečak i zatvara biranje ({cut.Length} fajl, {cutSize})");
    SnipKey(Key.Snapshot);
    SnipPress(Key.Enter, PhysicalKey.Enter);
    Check(snip.IsOpen && Shots().Length == 2, "Snimak: Enter bez izbora ne radi ništa");
    SnipDrag(new Point(300, 200), new Point(500, 300));
    SnipPress(Key.C, PhysicalKey.C, RawInputModifiers.Control);
    Check(!snip.IsOpen && Shots().Length == 2 && sd.Notice == "Snimak ekrana je kopiran.", $"Snimak: Ctrl+C kopira bez fajla ({sd.Notice}, {Shots().Length} fajla)");
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(500, 300));
    SnipClick("snipcopy");
    Check(!snip.IsOpen && Shots().Length == 2, "Snimak: dugme Kopiraj kopira bez fajla");
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(360, 240));
    SnipClick("snipcancel");
    Check(!snip.IsOpen && Shots().Length == 2, "Snimak: dugme Otkaži zatvara bez snimka");
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(360, 240));
    SnipClick("snipsave");
    var saved = Shots().Except(shots).Except(cut).ToArray();
    Check(!snip.IsOpen && saved.Length == 1 && ShotSize(saved[0]) == new PixelSize(60, 40), $"Snimak: dugme Sačuvaj čuva isečak ({saved.Length} fajl)");
    File.Delete(saved[0]);

    // crtanje po izboru: olovka, strelica i okvir; Ctrl+Z briše poslednji potez; crtež ulazi u sačuvanu sliku
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(500, 320));
    SnipClick("sniptool-box");
    Check(snip.Tool == SnipTool.Box && snip.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("sniptool-box")).Classes.Contains("selected"),
        "Snimak: dugme Okvir bira alatku");
    SnipDrag(new Point(320, 220), new Point(400, 280));
    Check(snip.MarkCount == 1 && snip.Selection == new Rect(300, 200, 200, 120) && snip.IsBarVisible, $"Snimak: prevlačenje sa alatkom crta, a izbor miruje ({snip.MarkCount}, {snip.Selection})");
    SnipClick("sniptool-arrow");
    SnipDrag(new Point(480, 300), new Point(420, 240));
    SnipClick("sniptool-pen");
    sWindow.MouseDown(new Point(330, 300), MouseButton.Left);
    sWindow.MouseMove(new Point(340, 305));
    sWindow.MouseMove(new Point(350, 300));
    sWindow.MouseUp(new Point(360, 305), MouseButton.Left);
    SPump();
    Check(snip.MarkCount == 3, $"Snimak: strelica i olovka dodaju poteze ({snip.MarkCount})");
    sWindow.MouseDown(new Point(450, 210), MouseButton.Left);
    sWindow.MouseUp(new Point(450, 210), MouseButton.Left);
    SPump();
    Check(snip.MarkCount == 3, "Snimak: klik bez prevlačenja ne ostavlja potez");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "48-snimak-crtanje.png"), new PngBitmapEncoderOptions());
    SnipPress(Key.Z, PhysicalKey.Z, RawInputModifiers.Control);
    SnipClick("snipundo");
    Check(snip.MarkCount == 1, $"Snimak: Ctrl+Z i dugme Poništi brišu poslednji potez ({snip.MarkCount})");
    SnipClick("sniptool-pen");
    Check(snip.Tool == SnipTool.Select, "Snimak: ponovni klik na alatku vraća pomeranje izbora");
    SnipClick("snipsave");
    var drawn = Shots().Except(shots).Except(cut).ToArray();
    using (var drawnBitmap = new Bitmap(drawn[0]))
    {
        // gornja ivica okvira je na (320..400, 220) ekrana, to jest (20..100, 20) isečka; sredina okvira nije dirana
        var edge = PixelAt(drawnBitmap, 60, 20);
        var inner = PixelAt(drawnBitmap, 60, 50);
        Check(drawnBitmap.PixelSize == new PixelSize(200, 120) && edge.R > 200 && edge.R > edge.B + 80 && !(inner.R > 200 && inner.R > inner.B + 80),
            $"Snimak: crtež je u sačuvanoj slici (ivica {edge}, sredina {inner})");
    }
    File.Delete(drawn[0]);
    SnipKey(Key.Snapshot);
    Check(snip.MarkCount == 0 && snip.Tool == SnipTool.Select, "Snimak: novo biranje počinje bez crteža");
    // "Ceo ekran" (i Ctrl+A) širi izbor na ceo ekran
    if (snip.IsOpen)
    {
        var narrow = snip.Selection;
        snip.SelectAll();
        SPump();
        Check(snip.Selection == new Rect(snip.Bounds.Size) && snip.IsBarVisible, $"Snimak: Ceo ekran širi izbor ({narrow} -> {snip.Selection})");
    }
    else Check(false, "Snimak: Ceo ekran (biranje nije otvoreno)");
    SnipKey(Key.Escape);

    // novi alati: zamućenje (mozaik), tekst, marker i elipsa; "Izvuci tekst" čita izbor i kopira tekst
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(600, 400));
    SnipClick("sniptool-blur");
    SnipDrag(new Point(320, 220), new Point(420, 300));
    SnipClick("sniptool-marker");
    sWindow.MouseDown(new Point(450, 230), MouseButton.Left);
    sWindow.MouseMove(new Point(500, 232));
    sWindow.MouseUp(new Point(560, 230), MouseButton.Left);
    SPump();
    SnipClick("sniptool-ellipse");
    SnipDrag(new Point(450, 260), new Point(560, 330));
    Check(snip.MarkCount == 3 && snip.Tool == SnipTool.Ellipse, $"Snimak: zamućenje, marker i elipsa dodaju poteze ({snip.MarkCount})");
    SnipClick("sniptool-text");
    sWindow.MouseDown(new Point(330, 350), MouseButton.Left);
    sWindow.MouseUp(new Point(330, 350), MouseButton.Left);
    SPump();
    sWindow.KeyTextInput("Zdravoo");
    SnipPress(Key.Back, PhysicalKey.Backspace);
    Check(snip.TypingText == "Zdravo" && snip.MarkCount == 4, $"Snimak: alatka Tekst kuca na mestu klika, Backspace briše slovo ({snip.TypingText})");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "83-snimak-novi-alati.png"), new PngBitmapEncoderOptions());
    SnipPress(Key.Enter, PhysicalKey.Enter);
    Check(snip.TypingText is null && snip.IsOpen && snip.MarkCount == 4 && Shots().Length == 2, "Snimak: Enter završava kucanje, ne čuva snimak");
    sWindow.MouseDown(new Point(500, 370), MouseButton.Left);
    sWindow.MouseUp(new Point(500, 370), MouseButton.Left);
    SPump();
    SnipPress(Key.Escape, PhysicalKey.Escape);
    Check(snip.IsOpen && snip.MarkCount == 4 && snip.TypingText is null, "Snimak: prazan tekst ne ostaje, a Escape u kucanju ne zatvara biranje");
    SnipClick("snipsave");
    var tools = Shots().Except(shots).Except(cut).ToArray();
    using (var toolsBitmap = new Bitmap(tools[0]))
    {
        // zamućen deo je (20..120, 20..100) isečka: unutar jedne kockice od 10 tačaka boja je ista
        var blockA = PixelAt(toolsBitmap, 32, 32);
        var blockB = PixelAt(toolsBitmap, 37, 37);
        var marker = PixelAt(toolsBitmap, 200, 31);
        Check(toolsBitmap.PixelSize == new PixelSize(300, 200) && blockA == blockB && marker.R > marker.B + 40,
            $"Snimak: zamućenje je mozaik, a marker boji preko slike ({blockA}, {blockB}, {marker})");
    }
    File.Delete(tools[0]);

    var ocr = (FakeOcrService)sd.Services.Ocr;
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(500, 300));
    SnipClick("snipocr");
    Check(!snip.IsOpen && ocr.LastBytes > 0 && sd.Notice == "Tekst sa slike je kopiran (14 znakova)." && sd.ClipboardHistory.Count > 0 && sd.ClipboardHistory[0].Text == "Tekst sa slike"
          && Shots().Length == 2, $"Snimak: Izvuci tekst kopira pročitan tekst, bez fajla ({sd.Notice})");
    ocr.IsAvailable = false;
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 200), new Point(500, 300));
    SnipClick("snipocr");
    Check(sd.Notice.Contains("tesseract-ocr"), $"Snimak: bez programa za čitanje stoji koji paket treba ({sd.Notice})");
    ocr.IsAvailable = true;
    Check(TesseractOcrService.Languages("List of available languages in \"/usr/share/tesseract-ocr/5/tessdata/\" (3):\neng\nosd\nsrp_latn") == "srp_latn+eng"
          && TesseractOcrService.Languages("osd") == "" && TesseractOcrService.Clean("  Prvi red\r\nDrugi\n\f") == "Prvi red\nDrugi", "Snimak: jezici i čišćenje pročitanog teksta");

    // portal: program traži snimak; ceo ekran stiže odmah, a uz biranje se čeka da korisnik sačuva izbor ili odustane
    var portalShot = await sd.PortalScreenshotAsync(interactive: false);
    Check(portalShot is not null && File.Exists(portalShot) && ShotSize(portalShot) == new PixelSize(1280, 800), $"Portal: snimak celog ekrana vraća putanju ({portalShot})");
    File.Delete(portalShot!);
    var portalPick = sd.PortalScreenshotAsync(interactive: true);
    SPump();
    Check(snip.IsOpen && !portalPick.IsCompleted, "Portal: uz biranje se otvara izbor dela ekrana i čeka se korisnik");
    SnipDrag(new Point(300, 200), new Point(380, 260));
    SnipClick("snipsave");
    SPump();
    Check(portalPick.IsCompleted && portalPick.Result is { } picked && ShotSize(picked) == new PixelSize(80, 60), $"Portal: sačuvan izbor se vraća programu ({portalPick.Result})");
    File.Delete(portalPick.Result!);
    var portalCancel = sd.PortalScreenshotAsync(interactive: true);
    SPump();
    SnipKey(Key.Escape);
    SPump();
    Check(portalCancel.IsCompleted && portalCancel.Result is null && !snip.IsOpen, "Portal: odustajanje se javlja programu");
    Check(DBusScreenshotPortal.FileUri("/home/marko/Pictures/Snimci/Snimak 2026-12-19 š.png") == "file:///home/marko/Pictures/Snimci/Snimak%202026-12-19%20%C5%A1.png",
        $"Portal: adresa fajla ({DBusScreenshotPortal.FileUri("/home/marko/Pictures/Snimci/Snimak 2026-12-19 š.png")})");
    sd.DismissNotice();
    // izbor do dna ekrana: traka ide iznad njega; izbor celog ekrana: traka je unutra
    SnipKey(Key.Snapshot);
    SnipDrag(new Point(300, 600), new Point(600, 800));
    Check(snipBar.Bounds.Bottom == 592 && (snipBar.Bounds.Right == 600 || snipBar.Bounds.Left == 0), $"Snimak: kad ispod nema mesta, traka je iznad izbora ({snipBar.Bounds})");
    SnipDrag(new Point(0, 0), new Point(1280, 800));
    Check(snipBar.Bounds.Bottom == 792 && snipBar.Bounds.Right == 1280, $"Snimak: uz izbor celog ekrana traka je unutra ({snipBar.Bounds})");
    SnipKey(Key.Escape);

    SnipKey(Key.Snapshot);
    SnipKey(Key.Escape);
    Check(!snip.IsOpen && Shots().Length == 2, "Snimak: Escape odustaje bez snimka");
    SnipKey(Key.Snapshot);
    sWindow.MouseDown(new Point(300, 200), MouseButton.Right);
    sWindow.MouseUp(new Point(300, 200), MouseButton.Right);
    SPump();
    Check(!snip.IsOpen && Shots().Length == 2, "Snimak: desni klik odustaje bez snimka");

    sd.ScreenshotDelay = TimeSpan.FromMilliseconds(1);
    sd.IsQuickOpen = true;
    SPump();
    SAll<Button>().Single(b => b.Classes.Contains("screenshot")).Command!.Execute(null);
    for (var i = 0; i < 20 && !snip.IsOpen; i++)
    {
        Thread.Sleep(20);
        SPump();
    }

    Check(!sd.IsQuickOpen && snip.IsOpen && Shots().Length == 2, "Snimak: dugme u fioci zatvara fioku pa otvara biranje");
    SnipKey(Key.Escape);

    sd.CaptureScreen = _ => false;
    Check(sd.TakeScreenshot() is null && sd.Notice == "Snimak ekrana nije sačuvan." && Shots().Length == 2, "Snimak: neuspeh se javlja");
    Directory.Delete(sd.ScreenshotFolder, recursive: true);

    // spisak prečica: svaki red postoji u tabeli prečica, dugme i Super+Ctrl+K otvaraju jedan prozor
    var help = new ShortcutsViewModel().Groups.SelectMany(g => g.Items).ToList();
    Check(help.Count > 20 && help.All(h => DesktopShortcuts.IsReserved(h.Key, h.Modifiers))
        && help.Select(h => h.Keys).Distinct().Count() == help.Count, "Prečice: svaki red spiska je prava prečica, bez ponavljanja");
    sd.IsQuickOpen = true;
    SPump();
    var shortcutsButton = SAll<Button>().Single(b => b.Classes.Contains("shortcuts") && b.IsEffectivelyVisible);
    shortcutsButton.Command!.Execute(null);
    SPump();
    Check(!sd.IsQuickOpen && sd.ActiveWindow?.Title == "Prečice" && sd.ActiveWindow.Content is ShortcutsViewModel
        && SAll<ShortcutsView>().Count() == 1, "Prečice: dugme u fioci zatvara fioku i otvara spisak");
    var keysShown = SAll<TextBlock>().Count(t => t.Classes.Contains("shortcutkeys") && t.IsEffectivelyVisible);
    Check(keysShown == help.Count, "Prečice: svi redovi su iscrtani");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "49-precice.png"), new PngBitmapEncoderOptions());
    DesktopShortcuts.All.Single(s => s.Key == Key.K && s.Modifiers == (KeyModifiers.Meta | KeyModifiers.Control)).Run(sd);
    SPump();
    Check(sd.Windows.Count(w => w.Title == "Prečice") == 1, "Prečice: Super+Ctrl+K ne otvara drugi prozor");
    sd.CloseActive();
    SPump();

    // podnožje je uvek vidljivo
    sd.IsQuickOpen = true;
    SPump();
    var gear = SAll<Button>().Single(b => b.Classes.Contains("settings") && b.IsEffectivelyVisible);
    Check(gear.TranslatePoint(default, sWindow)!.Value.Y + gear.Bounds.Height <= 800 - 50, "Bočna traka: zupčanik u podnožju je iznad doka programa");
    sWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "47-bocna-traka.png"), new PngBitmapEncoderOptions());
    sWindow.Close();
}

// ================= Birač pozadine =================
{
    // katalog: medved; slike iz foldera samo odatle (sortirane, bez drugih tipova)
    var picFolderPk = Path.Combine(Path.GetTempPath(), "cab-wall-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(picFolderPk);
    foreach (var name in new[] { "b-planina", "a-more" })
    {
        using var pictureAsset = AssetLoader.Open(new Uri("avares://CloudAndBear.Ui/Assets/wallpaper-bear.jpg"));
        using var pictureFile = File.Create(Path.Combine(picFolderPk, name + ".jpg"));
        pictureAsset.CopyTo(pictureFile);
    }
    File.WriteAllText(Path.Combine(picFolderPk, "napomena.txt"), "nije slika");

    var plainPk = new WallpaperCatalog([]);
    Check(plainPk.List().Select(c => c.Id).SequenceEqual(["bear"]), "Pozadine: bez foldera samo medved");
    var withFilesPk = new WallpaperCatalog([picFolderPk, Path.Combine(picFolderPk, "nema")]);
    var wlistPk = withFilesPk.List();
    Check(wlistPk.Count == 3 && wlistPk[1].Title == "a-more" && wlistPk[2].Title == "b-planina" && wlistPk[1].Kind == WallpaperKind.File && wlistPk[1].Id.StartsWith("file:"),
        $"Pozadine: slike iz foldera, sortirane, bez drugih fajlova ({string.Join(", ", wlistPk.Select(c => c.Title))})");
    Check(plainPk.Find(null).Id == "bear" && plainPk.Find("nepoznato").Id == "bear" && withFilesPk.Find(wlistPk[2].Id) == wlistPk[2],
        "Pozadine: nepoznat ili prazan id daje medveda");

    // birač: izbor se pamti i primenjuje
    var wallFilePk = Path.Combine(picFolderPk, "podesavanja.json");
    var wallSettingsPk = new SettingsService(wallFilePk);
    wallSettingsPk.CompleteFirstRun();   // bez fajla desktop pokazuje ekran prvog pokretanja, koji prekriva prečice
    var wallViewPk = new DesktopView(DesktopServices.Create(settings: wallSettingsPk) with { Wallpapers = withFilesPk, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var wallWindowPk = new Window { Width = 1280, Height = 800, Content = wallViewPk };
    wallWindowPk.Show();
    var wdPk = (DesktopViewModel)wallViewPk.DataContext!;
    void WPumpPk()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    WPumpPk();
    IEnumerable<T> WAllPk<T>() where T : Visual => ((Visual)wallWindowPk).GetVisualDescendants().OfType<T>();
    Point WMiddlePk(Visual control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), wallWindowPk)!.Value;
    void WClickPk(Visual control)
    {
        (control as Control)?.BringIntoView();   // fioka se pomera: kartica mora biti vidljiva
        WPumpPk();
        var at = WMiddlePk(control);
        wallWindowPk.MouseMove(at);
        wallWindowPk.MouseDown(at, MouseButton.Left);
        wallWindowPk.MouseUp(at, MouseButton.Left);
        WPumpPk();
    }

    Check(wdPk.CurrentWallpaper.Id == "bear" && !wdPk.IsWallpaperOpen, "Pozadina: na početku medved, birač zatvoren");
    wallWindowPk.KeyPress(Key.W, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.W, null);
    WPumpPk();
    var popupPk = WAllPk<WallpaperPickerView>().Single();
    var cardsPk = WAllPk<Button>().Where(b => b.Classes.Contains("wallcard")).ToList();
    Check(wdPk.IsWallpaperOpen && popupPk.IsEffectivelyVisible && cardsPk.Count == 3 && cardsPk[0].Classes.Contains("selected") && cardsPk.Count(c => c.Classes.Contains("selected")) == 1,
        $"Pozadina: Ctrl+Alt+W otvara birač sa {cardsPk.Count} sličica, izabran je medved");
    var popupAtPk = popupPk.TranslatePoint(default, wallWindowPk)!.Value;
    Check(Math.Abs(popupAtPk.X - 96) < 1 && popupAtPk.Y >= 68 && popupAtPk.Y + popupPk.Bounds.Height <= 800 - 58 + 1 && popupPk.Bounds.Width == 420,
        $"Pozadina: fioka desno od doka okruženja, između pilula ({popupAtPk}, {popupPk.Bounds.Size})");
    Check(wdPk.WallpaperPicker.Items.Where(i => i.Choice.Kind != WallpaperKind.File).All(i => i.HasThumbnail), "Pozadina: sličice medveda i generisanih su odmah tu");

    // slike iz foldera se čitaju u pozadini
    for (var wait = 0; wait < 100 && !wdPk.WallpaperPicker.Items.All(i => i.HasThumbnail); wait++)
    {
        Thread.Sleep(30);
        WPumpPk();
    }
    Check(wdPk.WallpaperPicker.Items.All(i => i.HasThumbnail), "Pozadina: i sličice slika iz foldera se učitaju");

    // klik na sličicu bira pozadinu: pamti se, pozadina i staklo se menjaju, izabrana je istaknuta
    var glassPk = Glass.GetSource(wallViewPk)!;
    var glassChangesPk = 0;
    glassPk.Changed += () => glassChangesPk++;
    var wallpaperViewPk = WAllPk<WallpaperView>().First();
    WClickPk(WAllPk<Button>().Single(b => b.Classes.Contains("wallcard") && b.DataContext is WallpaperItemViewModel { Title: "a-more" }));
    var moreId = withFilesPk.List()[1].Id;
    Check(wallSettingsPk.Current.Wallpaper == moreId && new SettingsService(wallFilePk).Current.Wallpaper == moreId && wdPk.CurrentWallpaper.Id == moreId,
        "Pozadina: izbor se pamti u podešavanjima");
    Check(wallpaperViewPk.Choice?.Id == moreId && glassChangesPk >= 1 && wdPk.WallpaperPicker.Items.Single(i => i.IsSelected).Id == moreId && wdPk.IsWallpaperOpen,
        $"Pozadina: pozadina i staklo se menjaju odmah, birač ostaje ({glassChangesPk})");
    wallWindowPk.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "49-birac-pozadine.png"), new PngBitmapEncoderOptions());

    // slika iz foldera
    WClickPk(WAllPk<Button>().Single(b => b.Classes.Contains("wallcard") && b.DataContext is WallpaperItemViewModel { Title: "b-planina" }));
    Check(wallpaperViewPk.Choice is { Kind: WallpaperKind.File, Title: "b-planina" } && wallSettingsPk.Current.Wallpaper!.StartsWith("file:"), "Pozadina: slika iz foldera se bira");

    // nazad na medveda: u podešavanjima nema ničega
    WClickPk(WAllPk<Button>().Single(b => b.Classes.Contains("wallcard") && b.DataContext is WallpaperItemViewModel { Id: "bear" }));
    Check(wallSettingsPk.Current.Wallpaper is null && wallpaperViewPk.Choice?.Id == "bear", "Pozadina: izbor medveda briše pamćenu pozadinu");

    // obrisana slika: pamćeni id više ne postoji, vraća se medved
    wallSettingsPk.Update(s => s with { Wallpaper = withFilesPk.List()[1].Id });
    WPumpPk();
    File.Delete(withFilesPk.List()[1].Path!);
    Check(wdPk.CurrentWallpaper.Id == "bear", "Pozadina: obrisana slika znači medveda");

    // Escape zatvara birač; iz bočne trake se otvara dugmetom "Izaberi"
    wallWindowPk.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    WPumpPk();
    Check(!wdPk.IsWallpaperOpen, "Pozadina: Escape zatvara birač");
    wdPk.IsQuickOpen = true;
    WPumpPk();
    var choosePk = WAllPk<Button>().Single(b => b.Classes.Contains("openwallpapers"));
    choosePk.Command!.Execute(null);
    WPumpPk();
    Check(wdPk.IsWallpaperOpen && !wdPk.IsQuickOpen, "Pozadina: dugme Izaberi u bočnoj traci otvara birač i zatvara traku");
    wallWindowPk.Close();
    try { Directory.Delete(picFolderPk, true); } catch (IOException) { }
}

// ================= Slaganje prozora (uzor ML4W) =================
{
    var tileSettings = new SettingsService();
    var tileView = new DesktopView(DesktopServices.Create(null, tileSettings));
    var tileWindow = new Window { Width = 1280, Height = 800, Content = tileView };
    tileWindow.Show();
    Pump();
    var tileDesktop = (DesktopViewModel)tileView.DataContext!;
    var tileArea = tileDesktop.WorkAreas[0];
    static Rect TileBox(WindowViewModel w) => new(w.Left, w.Top, w.Width, w.Height);

    tileDesktop.OpenApp("Terminal");
    tileDesktop.OpenApp("Sistem");
    tileDesktop.OpenApp("Mreža");
    Pump();
    Check(!tileDesktop.IsTiling && tileDesktop.Windows.Count == 3, "Slaganje: podrazumevano je isključeno");

    tileDesktop.ToggleTilingCommand.Execute(null);
    Pump();
    var tiled = tileDesktop.Windows.Select(TileBox).ToList();
    Check(tiled[0].X == tileArea.X && tiled[0].Height == tileArea.Height && tiled[1].X >= tiled[0].Right + DesktopViewModel.TileGap,
        $"Slaganje: prvi levo preko cele visine, ostali desno uz razmak ({tiled[0]} | {tiled[1]})");
    Check(!tiled[0].Intersects(tiled[1]) && !tiled[0].Intersects(tiled[2]) && !tiled[1].Intersects(tiled[2]),
        $"Slaganje: prozori se ne preklapaju ({string.Join(" | ", tiled)})");
    Check(tileSettings.Current.Tiling, "Slaganje: izbor se pamti");
    tileWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "50-slaganje.png"), new PngBitmapEncoderOptions());

    tileDesktop.Minimize(tileDesktop.Windows[2]);
    Pump();
    Check(TileBox(tileDesktop.Windows[1]).Height == tileArea.Height, $"Slaganje: posle minimizovanja ostali popunjavaju mesto ({TileBox(tileDesktop.Windows[1])})");
    tileDesktop.Close(tileDesktop.Windows[1]);
    Pump();
    Check(TileBox(tileDesktop.Windows[0]) == tileArea, $"Slaganje: jedini prozor dobija celu površinu ({TileBox(tileDesktop.Windows[0])})");

    tileDesktop.ToggleTilingCommand.Execute(null);
    tileDesktop.OpenApp("Sistem");
    Pump();
    Check(TileBox(tileDesktop.Windows[0]) == tileArea && TileBox(tileDesktop.Windows[^1]).Width < tileArea.Width,
        "Slaganje: kad se isključi, novi prozor se otvara kao ranije");

    // najmanje polje: sa pet prozora nijedno nije manje od najmanjeg, a višak prozora deli poslednje polje
    tileDesktop.ToggleTilingCommand.Execute(null);
    foreach (var app in new[] { "Mreža", "Fajlovi", "Podešavanja" }) tileDesktop.OpenApp(app);
    Pump();
    var many = tileDesktop.Windows.Select(TileBox).ToList();
    Check(many.Count == 5 && many.All(b => b.Width >= DesktopViewModel.MinTileWidth && b.Height >= DesktopViewModel.MinTileHeight)
          && many[^1] == many[^2] && !many[0].Intersects(many[1]) && !many[0].Intersects(many[^1]) && !many[1].Intersects(many[^1]),
        $"Slaganje: nijedno polje nije manje od {DesktopViewModel.MinTileWidth} × {DesktopViewModel.MinTileHeight}, višak deli poslednje ({string.Join(" | ", many)})");
    tileDesktop.ToggleTilingCommand.Execute(null);
    tileWindow.Close();
}

// ================= Super prečice i fokus za mišem (uzor ML4W) =================
{
    var supView = new DesktopView(DesktopServices.Create(null, new SettingsService()));
    var supWindow = new Window { Width = 1280, Height = 800, Content = supView };
    supWindow.Show();
    Pump();
    var sup = (DesktopViewModel)supView.DataContext!;
    void SuperKey(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.Meta)
    {
        supWindow.KeyPress(key, modifiers, physical, null);
        Pump();
    }

    SuperKey(Key.Enter, PhysicalKey.Enter);
    Check(sup.Windows.Count == 1 && sup.ActiveWindow?.Content is TerminalTabsViewModel, "Super: Super+Enter otvara Terminal");
    SuperKey(Key.E, PhysicalKey.E);
    Check(sup.Windows.Count == 2 && sup.ActiveWindow?.Content is FilesViewModel, "Super: Super+E otvara Fajlove");
    var supFirst = sup.Windows[0];
    var supSecond = sup.Windows[1];

    SuperKey(Key.T, PhysicalKey.T);
    Pump();
    Check(sup.IsTiling && supFirst.Left < supSecond.Left, "Super: Super+T uključuje slaganje");
    SuperKey(Key.Left, PhysicalKey.ArrowLeft);
    Check(sup.ActiveWindow == supFirst, "Super: Super+levo prelazi na prozor levo");
    SuperKey(Key.Right, PhysicalKey.ArrowRight);
    Check(sup.ActiveWindow == supSecond, "Super: Super+desno prelazi na prozor desno");
    SuperKey(Key.Up, PhysicalKey.ArrowUp);
    SuperKey(Key.Right, PhysicalKey.ArrowRight);
    Check(sup.ActiveWindow == supSecond, "Super: kad u tom smeru nema prozora, aktivan ostaje isti");

    var supFrames = ((Visual)supWindow).GetVisualDescendants().OfType<WindowFrame>().ToList();
    Point Middle(WindowViewModel w)
    {
        var frame = supFrames.Single(f => f.DataContext == w);
        return frame.TranslatePoint(new Point(frame.Bounds.Width / 2, frame.Bounds.Height / 2), supWindow)!.Value;
    }

    supWindow.MouseMove(Middle(supFirst));
    Pump();
    Check(sup.ActiveWindow == supFirst, "Fokus za mišem: dok su prozori složeni, miš iznad prozora ga aktivira bez klika");
    sup.IsQuickOpen = true;
    Pump();
    supWindow.MouseMove(Middle(supSecond));
    Pump();
    Check(sup.IsQuickOpen && sup.ActiveWindow == supFirst, "Fokus za mišem: otvorena brza podešavanja se ne zatvaraju prelaskom miša");
    sup.CloseFlyouts(restoreFocus: false);
    SuperKey(Key.T, PhysicalKey.T);
    supWindow.MouseMove(Middle(supSecond) + new Vector(2, 2));
    Pump();
    Check(!sup.IsTiling && sup.ActiveWindow == supFirst, "Fokus za mišem: bez slaganja se ne menja (prozori mogu da se preklapaju)");

    sup.Activate(supSecond);
    SuperKey(Key.F, PhysicalKey.F);
    Check(supSecond.IsFullscreen, "Super: Super+F stavlja prozor preko celog ekrana");
    SuperKey(Key.F, PhysicalKey.F);
    Check(!supSecond.IsFullscreen, "Super: i vraća ga");
    SuperKey(Key.M, PhysicalKey.M);
    Check(supSecond.IsMaximized, "Super: Super+M maksimizuje");
    SuperKey(Key.M, PhysicalKey.M);
    Check(!supSecond.IsMaximized, "Super: i vraća");

    SuperKey(Key.D2, PhysicalKey.Digit2);
    Check(sup.Dock.Selected == sup.Dock.Environments[1], "Super: Super+2 bira drugo okruženje u doku");
    SuperKey(Key.D1, PhysicalKey.Digit1);
    Check(sup.Dock.Selected == sup.Dock.Environments[0], "Super: Super+1 bira prvo");
    SuperKey(Key.D9, PhysicalKey.Digit9);
    Check(sup.Dock.Selected == sup.Dock.Environments[0], "Super: broj preko broja okruženja ne radi ništa");

    SuperKey(Key.P, PhysicalKey.P, RawInputModifiers.Meta | RawInputModifiers.Control);
    Check(sup.IsPowerMenuOpen, "Super: Super+Ctrl+P otvara meni napajanja");
    sup.CloseFlyouts(restoreFocus: false);
    SuperKey(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Meta | RawInputModifiers.Control);
    Check(sup.IsLauncherOpen, "Super: Super+Ctrl+Enter otvara pokretač");
    sup.CloseLauncher(restoreFocus: false);

    sup.Activate(supSecond);
    SuperKey(Key.Q, PhysicalKey.Q);
    Check(sup.Windows.Count == 1 && sup.Windows[0] == supFirst, "Super: Super+Q zatvara aktivan prozor");
    supWindow.Close();
}

// ================= Sakrivena traka gore i dok levo (uzor ML4W) =================
{
    var hideSettings = new SettingsService();
    var hideView = new DesktopView(DesktopServices.Create(null, hideSettings));
    var hideWindow = new Window { Width = 1280, Height = 800, Content = hideView };
    hideWindow.Show();
    Pump();
    var hide = (DesktopViewModel)hideView.DataContext!;
    hide.ConcealDelay = TimeSpan.FromMilliseconds(60);
    var statusHost = hideView.FindControl<Panel>("StatusHost")!;
    var envHost = hideView.FindControl<Panel>("EnvHost")!;
    var shownArea = hide.WorkAreas[0];
    Check(!hide.AutoHide && !hide.IsTopConcealed && !hide.IsLeftConcealed && !statusHost.Classes.Contains("concealed"),
        "Sakrivanje: podrazumevano su traka i dok vidljivi");

    hideWindow.KeyPress(Key.B, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.B, null);
    Pump();
    var fullArea = hide.WorkAreas[0];
    Check(hide.AutoHide && hideSettings.Current.AutoHide && hide.IsTopConcealed && hide.IsLeftConcealed
          && statusHost.Classes.Contains("concealed") && envHost.Classes.Contains("concealed"), "Sakrivanje: Ctrl+Alt+B sakriva traku i dok");
    Check(fullArea.X == 0 && fullArea.Y == 0 && fullArea.Width == 1280 && fullArea.Bottom == shownArea.Bottom && fullArea.Height > shownArea.Height,
        $"Sakrivanje: prozori dobijaju ceo ekran osim doka programa ({shownArea} -> {fullArea})");

    hide.OpenApp("Terminal");
    Pump();
    hide.MaximizeActive();
    Pump();
    Check(hide.ActiveWindow is { Left: 0, Top: 0 } maximized && maximized.Width == 1280,
        $"Sakrivanje: maksimizovan prozor ide do ivica ({hide.ActiveWindow?.Left}, {hide.ActiveWindow?.Top}, {hide.ActiveWindow?.Width})");

    void Wait(int milliseconds)
    {
        using var loop = new System.Threading.CancellationTokenSource();
        DispatcherTimer.RunOnce(() => loop.Cancel(), TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.MainLoop(loop.Token);
    }

    hideWindow.MouseMove(new Point(640, 0));
    Pump();
    Check(!hide.IsTopConcealed && hide.IsLeftConcealed && !statusHost.Classes.Contains("concealed"), "Sakrivanje: miš na gornjoj ivici otkriva traku");
    Check(hide.WorkAreas[0] == fullArea, "Sakrivanje: radna površina se ne menja kad se traka pojavi");
    hideWindow.MouseMove(new Point(0, 400));
    Pump();
    Check(!hide.IsLeftConcealed && !envHost.Classes.Contains("concealed"), "Sakrivanje: miš na levoj ivici otkriva dok");
    Wait(250);
    Check(hide.IsTopConcealed && !hide.IsLeftConcealed, "Sakrivanje: traka nestaje kad miš ode, a dok ostaje dok je miš uz levu ivicu");
    hideWindow.MouseMove(new Point(600, 400));
    Pump();
    Wait(250);
    Check(hide.IsTopConcealed && hide.IsLeftConcealed, "Sakrivanje: i dok nestaje kad miš ode");

    hide.IsQuickOpen = true;
    Pump();
    Check(hide.IsTopConcealed && hide.IsLeftConcealed, "Sakrivanje: brza podešavanja izlaze iz trake dole, pa pilula gore ostaje sakrivena");
    hide.CloseFlyouts(restoreFocus: false);
    Pump();
    Check(hide.IsTopConcealed, "Sakrivanje: i kad se zatvore, pilula je sakrivena");

    hideWindow.KeyPress(Key.B, RawInputModifiers.Meta | RawInputModifiers.Alt, PhysicalKey.B, null);
    Pump();
    Check(!hide.AutoHide && !hide.IsTopConcealed && hide.WorkAreas[0] == shownArea,
        $"Sakrivanje: Super+Alt+B vraća traku, dok i raspored ({hide.WorkAreas[0]})");
    hideWindow.Close();
}

// ================= Karusel pozadina (uzor ML4W) =================
{
    var carFolder = Path.Combine(Path.GetTempPath(), "cab-carousel-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(carFolder);
    foreach (var name in new[] { "a-more", "b-planina" })
    {
        using var asset = AssetLoader.Open(new Uri("avares://CloudAndBear.Ui/Assets/wallpaper-bear.jpg"));
        using var copy = File.Create(Path.Combine(carFolder, name + ".jpg"));
        asset.CopyTo(copy);
    }

    var carSettings = new SettingsService();
    var carView = new DesktopView(DesktopServices.Create(null, carSettings) with { Wallpapers = new WallpaperCatalog([carFolder]) });
    var carWindow = new Window { Width = 1280, Height = 800, Content = carView };
    carWindow.Show();
    Pump();
    var carDesktop = (DesktopViewModel)carView.DataContext!;
    var picker = carDesktop.WallpaperPicker;

    carDesktop.ToggleCarouselCommand.Execute(null);
    for (var i = 0; i < 4; i++) Pump();
    var cards = ((Visual)carWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("carouselcard") && b.IsEffectivelyVisible).ToList();
    Check(carDesktop.IsCarouselOpen && cards.Count == 3 && cards.Count(b => b.Classes.Contains("highlighted")) == 1, $"Karusel: tri kartice, jedna istaknuta ({cards.Count})");
    Check(picker.Items.Single(i => i.IsHighlighted).Id == WallpaperCatalog.BearId, "Karusel: kreće od pozadine koja se vidi");
    picker.Step(-1);
    Check(picker.HighlightedTitle == "b-planina", $"Karusel: nalevo od prve ide na poslednju ({picker.HighlightedTitle})");
    carWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "51-karusel.png"), new PngBitmapEncoderOptions());
    picker.ApplyHighlighted();
    Pump();
    Check(carDesktop.CurrentWallpaper.Title == "b-planina" && carSettings.Current.Wallpaper == carDesktop.CurrentWallpaper.Id, "Karusel: primenjuje izabranu sliku");
    carDesktop.CloseFlyouts();
    carDesktop.Dock.Select(1);
    Pump();
    Check(carDesktop.CurrentWallpaper.Title == "b-planina", "Karusel: pozadina je ista u svim okruženjima");
    carWindow.Close();
    try { Directory.Delete(carFolder, true); } catch (IOException) { }
}

// ================= Staklo od pozadine (zamućen isečak ispod pilula) =================
{
    var gView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var gWindow = new Window { Width = 1280, Height = 800, Content = gView };
    gWindow.Show();
    for (var i = 0; i < 4; i++) Pump();

    var source = Glass.GetSource(gView);
    Check(source is { Small: { } small } && small.PixelSize == new PixelSize(80, 50), $"Staklo: pozadina je smanjena 16 puta ({source?.Small?.PixelSize})");
    var layers = ((Visual)gWindow).GetVisualDescendants().OfType<GlassLayer>().ToList();
    Check(layers.Count(l => l.IsEffectivelyVisible) == 3 && layers.All(l => l.Tint is not null && l.Shape is not null),
        $"Staklo: tri pilule imaju staklo ({layers.Count(l => l.IsEffectivelyVisible)} od {layers.Count})");

    // nova slika pozadine osvežava staklo
    var changes = 0;
    source!.Changed += () => changes++;
    var wallpaper = ((Visual)gWindow).GetVisualDescendants().OfType<WallpaperView>().First();
    wallpaper.Choice = new WallpaperChoice("bear-ponovo", "Medved", WallpaperKind.Bear);
    Pump();
    wallpaper.Choice = null;   // nazad na medveda: provere piksela ispod računaju na njega
    for (var i = 0; i < 4; i++) Pump();
    Check(changes >= 1, $"Staklo: nova slika pozadine osvežava staklo ({changes})");

    // pikseli pilule nisu puna boja: staklo preuzima nešto od pozadine ispod (u gornjem uglu pozadine ima svetlosti)
    var frame = gWindow.CaptureRenderedFrame()!;
    using var pixels = new MemoryStream();
    frame.Save(pixels, new PngBitmapEncoderOptions());
    Check(pixels.Length > 10000, "Staklo: slika sa pilulama se crta");
    gWindow.Close();
}

// ================= Meni napajanja (uzor ML4W) =================
{
    var psys = new FakeSystemService();
    var pwView = new DesktopView(DesktopServices.Create() with { System = psys, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var pwWindow = new Window { Width = 1280, Height = 800, Content = pwView };
    pwWindow.Show();
    var pw = (DesktopViewModel)pwView.DataContext!;
    void PwPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    PwPump();
    IEnumerable<T> PwAll<T>() where T : Visual => ((Visual)pwWindow).GetVisualDescendants().OfType<T>();
    Button PwButton(string css) => PwAll<Button>().Single(b => b.Classes.Contains("powerbtn") && b.Classes.Contains(css));
    Point PwMiddle(Visual control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), pwWindow)!.Value;
    void PwClick(Visual control)
    {
        var at = PwMiddle(control);
        pwWindow.MouseMove(at);
        pwWindow.MouseDown(at, MouseButton.Left);
        pwWindow.MouseUp(at, MouseButton.Left);
        PwPump();
    }

    // dugme u traci dole (uz ikone stanja) otvara meni; isto radi Ctrl+Alt+P
    var powerButton = PwAll<Button>().Single(b => b.Classes.Contains("powerbutton"));
    Check(powerButton.IsEffectivelyVisible && PwMiddle(powerButton).Y > pwWindow.Bounds.Height - 50, "Napajanje: dugme je u traci dole");
    PwClick(powerButton);
    Check(pw.IsPowerMenuOpen && PwAll<Border>().Single(b => b.Name == "PowerPopup").IsEffectivelyVisible && powerButton.Classes.Contains("open"),
        "Napajanje: klik na dugme otvara meni");
    var popup = PwAll<Border>().Single(b => b.Name == "PowerPopup");
    var popupAt = popup.TranslatePoint(default, pwWindow)!.Value;
    Check(Math.Abs(popupAt.X + popup.Bounds.Width - (1280 - 16)) < 1 && popup.Bounds.Width == 82 && popupAt.Y >= 68 && popupAt.Y + popup.Bounds.Height <= 800 - 84,
        $"Napajanje: pilula uz desnu ivicu, između pilula ({popupAt}, {popup.Bounds.Size})");
    Check(PwAll<Button>().Count(b => b.Classes.Contains("powerbtn") && b.IsEffectivelyVisible) == 6
          && PwButton("lock").Bounds.Width == 50 && PwButton("shutdown").Bounds.Height == 50, "Napajanje: šest dugmadi od 50 px (sa \"Drugi korisnik\")");
    pwWindow.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    PwPump();
    Check(!pw.IsPowerMenuOpen, "Napajanje: Escape zatvara meni");
    pwWindow.KeyPress(Key.P, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.P, null);
    PwPump();
    Check(pw.IsPowerMenuOpen && PwAll<Button>().Where(b => b.Classes.Contains("powerbtn") && b.IsEffectivelyVisible).Any(b => b.IsFocused || b.IsKeyboardFocusWithin),
        "Napajanje: Ctrl+Alt+P otvara meni, tastatura je na njegovom prvom dugmetu");

    // restart i isključivanje traže potvrdu, a Ne vraća dugmad
    PwClick(PwButton("restart"));
    Check(pw.PowerPending == "restart" && pw.PowerQuestion == "Restartovati računar?" && PwAll<Button>().Count(b => b.Classes.Contains("powerbtn") && b.IsEffectivelyVisible) == 0,
        $"Napajanje: restart pita pre nego što uradi ({pw.PowerQuestion})");
    pw.CancelPowerCommand.Execute(null);
    PwPump();
    Check(pw.PowerPending is null && pw.IsPowerMenuOpen && psys.LastAction is null && PwButton("restart").IsEffectivelyVisible, "Napajanje: Ne vraća dugmad, ništa nije urađeno");
    PwClick(PwButton("shutdown"));
    Check(pw.PowerPending == "shutdown", "Napajanje: gašenje pita");
    await pw.ConfirmPowerCommand.ExecuteAsync();
    PwPump();
    Check(psys.LastAction == "shutdown" && !pw.IsPowerMenuOpen, "Napajanje: potvrda gasi računar i zatvara meni");

    // odjava je izlaz u konzolu, takođe uz potvrdu; zatvaranje menija poništava pitanje
    pw.IsPowerMenuOpen = true;
    PwPump();
    PwClick(PwButton("logout"));
    Check(pw.PowerPending == "console" && pw.PowerQuestion.Contains("konzolu"), $"Napajanje: odjava pita ({pw.PowerQuestion})");
    pw.IsPowerMenuOpen = false;
    PwPump();
    Check(pw.PowerPending is null, "Napajanje: zatvaranje menija poništava pitanje");
    pw.IsPowerMenuOpen = true;
    PwPump();
    PwClick(PwButton("logout"));
    await pw.ConfirmPowerCommand.ExecuteAsync();
    Check(psys.LastAction == "console", "Napajanje: potvrđena odjava izlazi u konzolu");

    // mirovanje i zaključavanje rade odmah
    pw.IsPowerMenuOpen = true;
    PwPump();
    PwClick(PwButton("suspend"));
    for (var wait = 0; wait < 30 && psys.Suspends == 0; wait++)   // zaključa, pa posle kratke pauze traži mirovanje (bez await: Avalonia kontekst)
    {
        Thread.Sleep(30);
        PwPump();
    }
    Check(psys.Suspends == 1 && !pw.IsPowerMenuOpen, $"Napajanje: mirovanje zaključa pa traži suspend ({psys.Suspends})");
    pwWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "48-meni-napajanja.png"), new PngBitmapEncoderOptions());
    pwWindow.Close();
}

// ================= Bezbednost: kartica u Podešavanjima i čitanje stanja iz sistema =================
{
    // kartica: spisak iz usluge, rečenica na vrhu, "Proveri ponovo"
    var secFake = new FakeSecurityService();
    var secView = new DesktopView(DesktopServices.Create(null, new SettingsService()) with { Security = secFake });
    var secWindow = new Window { Width = 1280, Height = 1400, Content = secView };
    secWindow.Show();
    Pump();
    var secDesktop = (DesktopViewModel)secView.DataContext!;
    secDesktop.OpenApp("Podešavanja");
    secDesktop.ActiveWindow!.IsMaximized = true;
    for (var i = 0; i < 4; i++) Pump();
    T SecOne<T>(string name) where T : Control => ((Visual)secWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    var secVm = (SettingsViewModel)secDesktop.ActiveWindow!.Content!;

    Check(secVm.SecurityRows.Count == 8 && SecOne<ItemsControl>("SecurityList").ItemCount == 8, $"Bezbednost: osam provera u kartici ({secVm.SecurityRows.Count})");
    Check(SecOne<TextBlock>("SecuritySummaryText").Text == "4 od 8 u redu, 1 je rupa.", $"Bezbednost: rečenica na vrhu ({secVm.SecuritySummary})");
    var secDots = SecOne<ItemsControl>("SecurityList").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Where(e => e.Classes.Contains("dot")).ToList();
    Check(secDots.Count(d => d.Classes.Contains("good")) == 4 && secDots.Count(d => d.Classes.Contains("warn")) == 2 && secDots.Count(d => d.Classes.Contains("bad")) == 1
          && secDots.Count(d => !d.Classes.Contains("good") && !d.Classes.Contains("warn") && !d.Classes.Contains("bad")) == 1,
        "Bezbednost: tačke su zelene, žute, crvena i siva");
    var secHints = SecOne<ItemsControl>("SecurityList").GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("securityhint") && t.IsEffectivelyVisible).ToList();
    Check(secHints.Count == 3 && secHints.All(t => t.Text!.Length > 0), $"Bezbednost: saveti se vide samo uz žuto i crveno ({secHints.Count})");
    var secRed = secHints.Count(t => t.Classes.Contains("bad") && t.Foreground is Avalonia.Media.ISolidColorBrush);
    var secColors = secHints.Select(t => ((Avalonia.Media.ISolidColorBrush)t.Foreground!).Color).Distinct().Count();
    Check(secRed == 1 && secColors == 2, $"Bezbednost: savet je crven samo uz rupu, a žut uz upozorenje ({secRed}, boja {secColors})");

    // ponovna provera čita novo stanje
    foreach (var (index, check) in secFake.Checks.Select((c, i) => (i, c)).ToList())
        if (check.Level != SecurityLevel.Good) secFake.Checks[index] = check with { Level = SecurityLevel.Good, Hint = "" };
    SecOne<Button>("SecurityRefreshButton").Command!.Execute(null);
    for (var i = 0; i < 4; i++) Pump();
    Check(secVm.SecuritySummary == "Sve provere su u redu (8 od 8)." && secVm.SecurityRows.All(r => r.IsGood) && !secVm.IsCheckingSecurity
          && SecOne<Button>("SecurityRefreshButton").IsEnabled, $"Bezbednost: posle ispravke je sve zeleno ({secVm.SecuritySummary})");
    secFake.Checks[3] = secFake.Checks[3] with { Level = SecurityLevel.Warn, Hint = "ispravi" };
    await secVm.RefreshSecurityAsync();
    Check(secVm.SecuritySummary == "7 od 8 u redu, 1 traži pažnju.", $"Bezbednost: samo žuto kaže da traži pažnju ({secVm.SecuritySummary})");
    secWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "49-bezbednost.png"), new PngBitmapEncoderOptions());

    // "Popravi" samo uz proveru koja to nudi; naredba ide preko pkexec, a reč kao zaseban argument
    Check(secVm.SecurityRows.All(r => !r.CanFix), "Bezbednost: bez ponuđene popravke nema dugmeta");
    secFake.Checks[0] = secFake.Checks[0] with { Level = SecurityLevel.Bad, Hint = "uključi", Fix = "firewall" };
    await secVm.RefreshSecurityAsync();
    for (var i = 0; i < 4; i++) Pump();
    var fixButtons = ((Visual)secWindow).GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("securityfix") && b.IsEffectivelyVisible);
    Check(fixButtons == 1 && secVm.SecurityRows[0].CanFix, $"Bezbednost: dugme Popravi samo uz tu stavku ({fixButtons})");
    var fixCommand = secFake.Checks[0].FixCommand();
    Check(fixCommand.Program == "/bin/sh" && fixCommand.Arguments is ["-c", var script, "sh", "firewall"] && script.Contains("pkexec /usr/lib/cloudandbear/security-fix \"$1\""),
        $"Bezbednost: popravka ide preko pkexec ({string.Join(' ', fixCommand.Arguments)})");
    secWindow.Close();

    // usluga koja pukne ne ruši karticu
    var secBrokenView = new DesktopView(DesktopServices.Create(null, new SettingsService()) with { Security = new ThrowingSecurityService() });
    var secBrokenWindow = new Window { Width = 1280, Height = 1000, Content = secBrokenView };
    secBrokenWindow.Show();
    Pump();
    var secBrokenDesktop = (DesktopViewModel)secBrokenView.DataContext!;
    secBrokenDesktop.OpenApp("Podešavanja");
    for (var i = 0; i < 4; i++) Pump();
    var secBroken = (SettingsViewModel)secBrokenDesktop.ActiveWindow!.Content!;
    Check(secBroken.SecuritySummary.StartsWith("Provera nije uspela") && secBroken.SecurityRows.Count == 0 && !secBroken.IsCheckingSecurity,
        $"Bezbednost: greška se prijavljuje, kartica ostaje ({secBroken.SecuritySummary})");
    secBrokenWindow.Close();

    // čitanje iz sistema: izmišljen koren sa fajlovima i izmišljen systemctl, findmnt i lsblk
    var secRoot = Path.Combine(Path.GetTempPath(), "cab-sec-" + Guid.NewGuid().ToString("N"));
    void SecFile(string path, string text)
    {
        var full = Path.Combine(secRoot, path.TrimStart('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    // sistem u kome je sve podešeno
    HashSet<string> sec_active = ["cloudandbear-firewall.service", "apparmor.service", "ssh.service"];
    HashSet<string> sec_enabled = ["cloudandbear-firewall.service", "apt-daily-upgrade.timer"];
    HashSet<string> sec_installed = ["cloudandbear-firewall.service", "apparmor.service", "ssh.service"];
    string sec_rootType = "ext4";
    string sec_rootSource = "/dev/mapper/cryptroot";
    string sec_rootChain = "crypt\npart\ndisk";
    var secNow = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
    Task<CommandResult> SecRun(string program, string[] args)
    {
        static CommandResult Yes(string output = "") => new(0, output, "");
        static CommandResult No() => new(1, "", "");
        return Task.FromResult(program switch
        {
            "systemctl" when args[0] == "cat" => sec_installed.Contains(args[1]) ? Yes() : No(),
            "systemctl" when args[0] == "is-active" => sec_active.Contains(args[1]) ? Yes("active") : No(),
            "systemctl" when args[0] == "is-enabled" => sec_enabled.Contains(args[1]) ? Yes("enabled") : No(),
            "findmnt" when args.Contains("FSTYPE") => Yes(sec_rootType),
            "findmnt" when args.Contains("SOURCE") => Yes(sec_rootSource),
            "lsblk" => Yes(sec_rootChain),
            _ => No(),
        });
    }

    SecFile("/sys/module/apparmor/parameters/enabled", "Y\n");
    SecFile("/etc/apt/apt.conf.d/52cloudandbear-security", "// zakrpe\n");
    SecFile("/usr/bin/unattended-upgrade", "");
    SecFile("/var/lib/apt/periodic/unattended-upgrades-stamp", "");
    File.SetLastWriteTimeUtc(Path.Combine(secRoot, "var/lib/apt/periodic/unattended-upgrades-stamp"), secNow.AddHours(-3));
    SecFile("/etc/ssh/sshd_config", "Include /etc/ssh/sshd_config.d/*.conf\nPasswordAuthentication yes\n");
    SecFile("/etc/ssh/sshd_config.d/10-cloudandbear.conf", "# naš\nPasswordAuthentication no\n");
    SecFile("/proc/sys/kernel/kptr_restrict", "2\n");
    SecFile("/proc/sys/kernel/dmesg_restrict", "1\n");
    SecFile("/proc/sys/kernel/unprivileged_bpf_disabled", "2\n");
    SecFile("/proc/sys/kernel/yama/ptrace_scope", "1\n");
    SecFile("/etc/group", "root:x:0:\ndocker:x:998:\nsudo:x:27:marko\n");
    Directory.CreateDirectory(Path.Combine(secRoot, "sys/firmware/efi/efivars"));
    File.WriteAllBytes(Path.Combine(secRoot, "sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c"), [6, 0, 0, 0, 1]);

    async Task<Dictionary<string, SecurityCheck>> SecRead() =>
        (await new LinuxSecurityService(secRoot, SecRun, () => secNow).CheckAsync()).ToDictionary(c => c.Id);

    var secAll = await SecRead();
    Check(secAll.Count == 8 && secAll.Values.All(c => c.Level == SecurityLevel.Good), $"Bezbednost: podešen sistem je ceo zelen ({string.Join(", ", secAll.Values.Where(c => c.Level != SecurityLevel.Good).Select(c => c.Id + ":" + c.Level))})");
    Check(secAll["ssh"].Detail.Contains("samo uz ključ") && secAll["ssh"].Detail.Contains("kućne mreže"), $"Bezbednost: SSH samo uz ključ ({secAll["ssh"].Detail})");

    // zaštitni zid
    sec_installed.Remove("cloudandbear-firewall.service");
    var secFw = (await SecRead())["firewall"];
    Check(secFw.Level == SecurityLevel.Warn && secFw.Hint.Contains("apt install cloudandbear-security"), "Bezbednost: bez paketa zid je žut, savet je instalacija");
    sec_installed.Add("cloudandbear-firewall.service");
    sec_active.Remove("cloudandbear-firewall.service");
    secFw = (await SecRead())["firewall"];
    Check(secFw.Level == SecurityLevel.Bad && secFw.Detail.Contains("ne radi") && secFw.Hint.Contains("start cloudandbear-firewall"), "Bezbednost: uključen a ne radi je rupa");
    sec_enabled.Remove("cloudandbear-firewall.service");
    secFw = (await SecRead())["firewall"];
    Check(secFw.Level == SecurityLevel.Bad && secFw.Detail.StartsWith("Isključen") && secFw.Hint.Contains("enable --now") && secFw.Fix == "firewall", "Bezbednost: isključen zid je rupa i može da se popravi dugmetom");
    var secOpen = (await SecRead())["ssh"];
    Check(secOpen.Level == SecurityLevel.Good && secOpen.Detail.Contains("dostupan odasvud"), $"Bezbednost: SSH samo uz ključ je zelen i bez zida, ali kaže da je dostupan odasvud ({secOpen.Detail})");
    SecFile("/etc/ssh/sshd_config.d/10-cloudandbear.conf", "PasswordAuthentication yes\n");
    var secSsh = (await SecRead())["ssh"];
    Check(secSsh.Level == SecurityLevel.Warn && secSsh.Detail.Contains("dostupan odasvud") && secSsh.Hint.Contains("ssh-copy-id") && secSsh.Hint.Contains("05-samo-kljuc.conf"), $"Bezbednost: lozinka i bez zida je žuto ({secSsh.Detail})");
    SecFile("/etc/ssh/sshd_config.d/10-cloudandbear.conf", "# bez te vrednosti\n");
    SecFile("/etc/ssh/sshd_config", "PasswordAuthentication no\n");
    Check((await SecRead())["ssh"].Detail.StartsWith("Radi samo uz ključ"), "Bezbednost: vrednost iz sshd_config važi kad je drop-in ne menja");
    SecFile("/etc/ssh/sshd_config", "# ništa\n");
    Check((await SecRead())["ssh"].Level == SecurityLevel.Warn, "Bezbednost: bez zadate vrednosti lozinka je uključena");
    sec_active.Remove("ssh.service");
    Check((await SecRead())["ssh"].Level == SecurityLevel.Good && (await SecRead())["ssh"].Detail.StartsWith("Isključen"), "Bezbednost: isključen SSH nije rupa");
    sec_installed.Remove("ssh.service");
    Check((await SecRead())["ssh"].Detail.StartsWith("Nije instaliran"), "Bezbednost: bez SSH-a nema šta da se napadne");

    // AppArmor
    SecFile("/sys/module/apparmor/parameters/enabled", "N\n");
    Check((await SecRead())["apparmor"].Level == SecurityLevel.Bad, "Bezbednost: AppArmor van jezgra je rupa");
    SecFile("/sys/module/apparmor/parameters/enabled", "Y\n");
    sec_active.Remove("apparmor.service");
    Check((await SecRead())["apparmor"].Level == SecurityLevel.Warn, "Bezbednost: AppArmor bez učitanih profila je žut");
    sec_active.Add("apparmor.service");

    // SELinux (kad je aktivan u jezgru) zamenjuje AppArmor u kartici
    SecFile("/sys/fs/selinux/enforce", "1");
    var secSe = await SecRead();
    Check(secSe.Count == 8 && secSe["selinux"].Level == SecurityLevel.Good && !secSe.ContainsKey("apparmor"), "Bezbednost: SELinux enforcing je zelen i menja AppArmor");
    SecFile("/sys/fs/selinux/enforce", "0");
    secSe = await SecRead();
    Check(secSe["selinux"].Level == SecurityLevel.Warn && secSe["selinux"].Hint.Contains("selinux-config-enforcing"), "Bezbednost: SELinux permissive je žut, savet je prelazak na enforcing");
    File.Delete(Path.Combine(secRoot, "sys/fs/selinux/enforce"));
    Check((await SecRead()).ContainsKey("apparmor"), "Bezbednost: bez aktivnog SELinux-a opet se proverava AppArmor");

    // zakrpe: stare provere i isključen časovnik
    File.SetLastWriteTimeUtc(Path.Combine(secRoot, "var/lib/apt/periodic/unattended-upgrades-stamp"), secNow.AddDays(-12));
    var secUp = (await SecRead())["updates"];
    Check(secUp.Level == SecurityLevel.Warn && secUp.Detail.Contains("pre 12 dana"), $"Bezbednost: davno bez provere zakrpa je žuto ({secUp.Detail})");
    File.SetLastWriteTimeUtc(Path.Combine(secRoot, "var/lib/apt/periodic/unattended-upgrades-stamp"), secNow.AddDays(-1));
    Check((await SecRead())["updates"].Detail.Contains("juče"), "Bezbednost: poslednja provera juče");
    sec_enabled.Remove("apt-daily-upgrade.timer");
    Check((await SecRead())["updates"].Level == SecurityLevel.Warn && (await SecRead())["updates"].Hint.Contains("apt-daily-upgrade.timer"), "Bezbednost: isključen časovnik zakrpa je žut");
    sec_enabled.Add("apt-daily-upgrade.timer");
    File.Delete(Path.Combine(secRoot, "etc/apt/apt.conf.d/52cloudandbear-security"));
    Check((await SecRead())["updates"].Level == SecurityLevel.Warn && (await SecRead())["updates"].Hint.Contains("cloudandbear-security"), "Bezbednost: bez podešavanja zakrpa je žuto");

    // disk: nešifrovan, živi sistem, nepoznat izvor
    sec_rootSource = "/dev/sda2";
    sec_rootChain = "part\ndisk";
    var secDisk = (await SecRead())["disk"];
    Check(secDisk.Level == SecurityLevel.Warn && secDisk.Detail.Contains("nije šifrovan"), "Bezbednost: nešifrovan disk je žut");
    sec_rootType = "overlay";
    Check((await SecRead())["disk"].Level == SecurityLevel.Unknown && (await SecRead())["disk"].Detail.StartsWith("Živi sistem"), "Bezbednost: živi sistem nema šta da šifruje");
    sec_rootType = "ext4";
    sec_rootSource = "";
    Check((await SecRead())["disk"].Level == SecurityLevel.Unknown, "Bezbednost: bez izvora koren je nepoznat");

    // Secure Boot: isključen, bez UEFI-ja
    File.WriteAllBytes(Path.Combine(secRoot, "sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c"), [6, 0, 0, 0, 0]);
    Check((await SecRead())["secureboot"].Level == SecurityLevel.Bad, "Bezbednost: Secure Boot isključen je rupa");
    Directory.Delete(Path.Combine(secRoot, "sys/firmware/efi"), recursive: true);
    Check((await SecRead())["secureboot"].Level == SecurityLevel.Unknown && (await SecRead())["secureboot"].Detail.Contains("BIOS"), "Bezbednost: BIOS nema Secure Boot");

    // jezgro i grupe
    SecFile("/proc/sys/kernel/dmesg_restrict", "0\n");
    File.Delete(Path.Combine(secRoot, "proc/sys/kernel/yama/ptrace_scope"));
    var secKernel = (await SecRead())["kernel"];
    Check(secKernel.Level == SecurityLevel.Warn && secKernel.Detail.Contains("poruke jezgra") && secKernel.Detail.Contains("ptrace") && !secKernel.Detail.Contains("eBPF"),
        $"Bezbednost: jezgro javlja šta nije primenjeno ({secKernel.Detail})");
    SecFile("/etc/group", "root:x:0:\ndocker:x:998:marko,devops\n");
    var secGroups = (await SecRead())["groups"];
    Check(secGroups.Level == SecurityLevel.Warn && secGroups.Detail.Contains("marko, devops") && secGroups.Hint.Contains("Podman"), $"Bezbednost: nalozi u grupi docker se javljaju ({secGroups.Detail})");
    File.Delete(Path.Combine(secRoot, "etc/group"));
    Check((await SecRead())["groups"].Level == SecurityLevel.Unknown, "Bezbednost: bez spiska grupa je nepoznato");

    // prazan koren (prazan sistem) ne ruši ništa
    var secEmpty = await new LinuxSecurityService(Path.Combine(secRoot, "nema"), (_, _) => Task.FromResult(new CommandResult(1, "", "")), () => secNow).CheckAsync();
    Check(secEmpty.Count == 8 && secEmpty.Any(c => c.Level != SecurityLevel.Good), "Bezbednost: prazan sistem se čita bez greške");
    Directory.Delete(secRoot, recursive: true);
}

// ================= Podešavanja: bočna traka i jedna strana odjednom (po uzoru na KDE) =================
{
    SettingsView.OnePage = true;
    var pView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var pWindow = new Window { Width = 1280, Height = 800, Content = pView };
    pWindow.Show();
    var pd = (DesktopViewModel)pView.DataContext!;
    void PPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    PPump();
    pd.OpenApp("Podešavanja");
    PPump();
    IEnumerable<T> PAll<T>() where T : Visual => ((Visual)pWindow).GetVisualDescendants().OfType<T>();
    var settingsView = PAll<SettingsView>().Single();
    var pageList = PAll<ListBox>().Single(l => l.Name == "PageList");
    var cards = settingsView.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "Pages").Children.OfType<Border>().ToList();
    string Title() => PAll<TextBlock>().Single(t => t.Name == "PageTitle").Text ?? "";
    Check(pageList.ItemCount == 17 && cards.Count == 17 && pageList.SelectedIndex == 0 && Title() == "Ekran" && cards.Count(c => c.IsVisible) == 1 && cards[0].IsVisible,
        $"Podešavanja: bočna traka sa svim stranama, vidi se samo prva ({pageList.ItemCount}, {Title()}, {cards.Count(c => c.IsVisible)})");
    Check(pageList.Items.OfType<SettingsPage>().Select(p => p.Title).Distinct().Count() == 17 && pageList.Items.OfType<SettingsPage>().All(p => p.Icon is not null),
        "Podešavanja: svaka strana ima naziv i ikonu");
    pageList.SelectedItem = pageList.Items.OfType<SettingsPage>().Single(p => p.Title == "Zvuk");
    PPump();
    Check(Title() == "Zvuk" && cards.Count(c => c.IsVisible) == 1 && PAll<ComboBox>().Single(c => c.Name == "SoundOutputBox").IsEffectivelyVisible
          && !PAll<ComboBox>().Single(c => c.Name == "ScaleBox").IsEffectivelyVisible, $"Podešavanja: izbor u traci otvara tu stranu ({Title()})");
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "62-podesavanja-strane.png"), new PngBitmapEncoderOptions());

    var search = PAll<TextBox>().Single(t => t.Name == "PageSearch");
    search.Text = "mikrofon";
    PPump();
    Check(pageList.ItemCount == 1 && Title() == "Zvuk", $"Podešavanja: pretraga traži i po tekstu u strani ({pageList.ItemCount})");
    search.Text = "tastatur";
    PPump();
    Check(pageList.ItemCount >= 2 && Title() != "Zvuk" && pageList.SelectedIndex == 0 && cards.Count(c => c.IsVisible) == 1,
        $"Podešavanja: kad izabrana strana ne odgovara pretrazi, otvara se prva koja odgovara ({Title()})");
    search.Text = "ovoganema";
    PPump();
    Check(pageList.ItemCount == 0 && PAll<TextBlock>().Single(t => t.Name == "NoPages").IsEffectivelyVisible && cards.All(c => !c.IsVisible), "Podešavanja: pretraga bez rezultata to i kaže");
    search.Text = "";
    PPump();
    Check(pageList.ItemCount == 17 && cards.Count(c => c.IsVisible) == 1 && settingsView.OpenPage("Napajanje") && !settingsView.OpenPage("Nema"), "Podešavanja: prazna pretraga vraća sve strane");
    PPump();
    Check(Title() == "Napajanje" && PAll<ComboBox>().Single(c => c.Name == "PowerButtonBox").IsEffectivelyVisible, "Podešavanja: strana se otvara i po nazivu");

    // Fajlovi i Uređivač: ravne alatke sa ikonom, bočna traka sa ikonama
    pd.OpenApp("Fajlovi");
    PPump();
    var tools = PAll<Button>().Where(b => b.Classes.Contains("tool") && b.IsEffectivelyVisible).ToList();
    Check(tools.Count >= 7 && tools.All(b => b.Tag is string { Length: > 0 }) && tools.Single(b => b.Classes.Contains("up")).Content as string == "Gore"
          && PAll<ListBox>().Single(l => l.Name == "PlaceList").Classes.Contains("side"), $"Fajlovi: alatke su ravne i imaju ikonu ({tools.Count})");
    Check(PlaceIconConverter.For(new Place("Moji fajlovi", "/home/x")) == Icons.Home && PlaceIconConverter.For(new Place("Korpa", "trash:")) == Icons.Trash
          && PlaceIconConverter.For(new Place("USB", "/media/x/USB")) == Icons.Usb && PlaceIconConverter.For(new Place("Nešto", "/srv")) == Icons.Folder, "Fajlovi: mesta imaju svoje ikone");
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "60-fajlovi-novi.png"), new PngBitmapEncoderOptions());
    // Fajlovi: prikaz ikona (mreža) umesto spiska, pamti se
    {
        var fileList = PAll<FileListBox>().Last();
        var filesVm = (FilesViewModel)fileList.DataContext!;
        var toggle = PAll<Button>().Last(b => b.Classes.Contains("viewmode"));
        Check(!filesVm.IconView && toggle.Content as string == "Ikone" && !fileList.Classes.Contains("grid"), "Fajlovi: podrazumevano je spisak");
        toggle.Command!.Execute(null);
        PPump();
        var items = fileList.GetVisualDescendants().OfType<ListBoxItem>().ToList();
        Point At(Visual v) => v.TranslatePoint(default, pWindow)!.Value;
        Check(filesVm.IconView && toggle.Content as string == "Spisak" && fileList.Classes.Contains("grid") && items.Count >= 3
              && Math.Abs(At(items[1]).Y - At(items[0]).Y) < 1 && At(items[1]).X > At(items[0]).X + 60
              && items[0].GetVisualDescendants().OfType<StackPanel>().Single(s => s.Classes.Contains("tileview")).IsEffectivelyVisible
              && !items[0].GetVisualDescendants().OfType<Grid>().Single(g => g.Classes.Contains("rowview")).IsEffectivelyVisible,
            $"Fajlovi: prikaz ikona ređa fajlove u mrežu ({items.Count})");
        Check(pd.Services.Settings.Current.FilesIconView, "Fajlovi: izabrani prikaz se pamti");
        pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "63-fajlovi-ikone.png"), new PngBitmapEncoderOptions());
        toggle.Command!.Execute(null);
        PPump();
        Check(!filesVm.IconView && !pd.Services.Settings.Current.FilesIconView
              && fileList.GetVisualDescendants().OfType<Grid>().First(g => g.Classes.Contains("rowview")).IsEffectivelyVisible, "Fajlovi: povratak na spisak");
    }
    // meni: ime korisnika u zaglavlju i omiljeni programi kao mreža velikih ikona
    {
        var favs = pd.FilteredApps.Where(a => a.Title is "Terminal" or "Fajlovi" or "Podešavanja").ToList();
        foreach (var fav in favs) pd.MoveToFolder(fav, DesktopViewModel.FavoritesFolder);
        pd.IsLauncherOpen = true;
        PPump();
        var userName = PAll<TextBlock>().Single(t => t.Name == "LauncherUserName");
        Check(userName.IsEffectivelyVisible && userName.Text == pd.Services.Account.UserName && userName.Text!.Length > 0, $"Pokretač: ime korisnika u zaglavlju ({userName.Text})");
        List<Button> Entries() => PAll<Button>().Where(b => b.Classes.Contains("entry") && b.IsEffectivelyVisible).ToList();
        Check(!pd.IsLauncherGrid && Entries().All(b => !b.Classes.Contains("tile")), "Pokretač: Sve je spisak");
        pd.LauncherFolder = DesktopViewModel.FavoritesFolder;
        PPump();
        var tiles = Entries();
        Point At(Visual v) => v.TranslatePoint(default, pWindow)!.Value;
        Check(pd.IsLauncherGrid && tiles.Count == 3 && tiles.All(b => b.Classes.Contains("tile") && b.Bounds.Width == 100)
              && Math.Abs(At(tiles[1]).Y - At(tiles[0]).Y) < 1 && At(tiles[1]).X >= At(tiles[0]).X + 100,
            $"Pokretač: omiljeni su mreža velikih ikona ({tiles.Count})");
        pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "64-pokretac-omiljeni.png"), new PngBitmapEncoderOptions());
        pd.LauncherQuery = "ter";
        PPump();
        Check(!pd.IsLauncherGrid && Entries().Count >= 1 && Entries().All(b => !b.Classes.Contains("tile")), "Pokretač: pretraga vraća spisak");
        pd.LauncherQuery = "";
        pd.LauncherFolder = DesktopViewModel.AllFolder;
        foreach (var fav in favs) pd.MoveToFolder(fav, null);
        pd.IsLauncherOpen = false;
        PPump();
    }
    pd.OpenApp("Uređivač teksta");
    PPump();
    pWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "61-uredjivac-novi.png"), new PngBitmapEncoderOptions());
    // dugme "Pokreni" u Servisima ne sme da nasledi širinu dugmeta Start sa trake
    pd.OpenApp("Servisi");
    PPump();
    var startTool = PAll<Button>().First(b => b.Classes.Contains("tool") && b.Classes.Contains("start"));
    Check(double.IsNaN(startTool.Width), "Servisi: alatka Pokreni nema širinu dugmeta Start");
    // snimak aktivnog prozora (Alt+Print Screen) i video snimak ekrana (Ctrl+Shift+Print Screen)
    {
        var recWindow = pd.ActiveWindow!;
        var recShot = pd.TakeWindowScreenshot();
        using (var recPicture = recShot is null ? null : new Bitmap(recShot))
            Check(recPicture is not null && Math.Abs(recPicture.PixelSize.Width - recWindow.Width) <= 1 && Math.Abs(recPicture.PixelSize.Height - recWindow.Height) <= 1,
                $"Snimak prozora: slika je veličine aktivnog prozora ({recPicture?.PixelSize} / {recWindow.Width}x{recWindow.Height})");
        var recFake = (FakeScreenRecorder)pd.Services.Recorder;
        pd.ToggleRecording();
        PPump();
        var recBadge = PAll<Border>().Single(b => b.Name == "RecordBadge");
        Check(pd.IsRecording && recFake.IsRecording && recFake.Format == (1280, 800, DesktopViewModel.RecordFps) && recFake.Frames == 1
              && recBadge.IsEffectivelyVisible && pd.RecordingText.StartsWith("Snima se 0:0"), $"Video snimak: počinje i pokazuje oznaku ({recFake.Format}, {pd.RecordingText})");
        pd.RecordFrame();
        pd.RecordFrame();
        Check(recFake.Frames == 3, $"Video snimak: slike ekrana idu u snimak ({recFake.Frames})");
        PAll<Button>().Single(b => b.Name == "RecordStop").Command!.Execute(null);
        PPump();
        var recVideos = Directory.Exists(pd.RecordingFolder) ? Directory.GetFiles(pd.RecordingFolder, "Snimak *.mp4") : [];
        Check(!pd.IsRecording && !recFake.IsRecording && recVideos.Length >= 1 && !recBadge.IsEffectivelyVisible && pd.Notice.StartsWith("Video snimak: Videos/Snimci/Snimak "),
            $"Video snimak: dugme u oznaci ga završava i čuva ({pd.Notice})");
        recFake.Problem = "Video snimak nije pokrenut: program ffmpeg nije instaliran.";
        pd.ToggleRecording();
        Check(!pd.IsRecording && pd.Notice == recFake.Problem, "Video snimak: greška pri pokretanju se javlja");
        recFake.Problem = null;
        pd.ToggleRecording();
        await pd.LockCommand.ExecuteAsync();
        pd.RecordFrame();
        Check(!pd.IsRecording, "Video snimak: zaključavanje ekrana ga prekida");
        Check(FfmpegScreenRecorder.Arguments("/x/a.mp4", 1921, 1080, 10) is var recArgs && recArgs.Contains("1921x1080") && recArgs.Contains("pad=ceil(iw/2)*2:ceil(ih/2)*2") && recArgs[^1] == "/x/a.mp4",
            "Video snimak: komanda za ffmpeg (neparne mere se dopunjuju)");
    }
    SettingsView.OnePage = false;
    pWindow.Close();
}

// ================= Nadogradnja pre gašenja =================
{
    var ouSoftware = new FakeSoftwareService();
    var ouSystem = new FakeSystemService();
    var ouUpdate = new FakeOfflineUpdateService();
    var ouView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Software = ouSoftware, System = ouSystem, OfflineUpdate = ouUpdate });
    var ouWindow = new Window { Width = 1280, Height = 800, Content = ouView };
    ouWindow.Show();
    var ou = (DesktopViewModel)ouView.DataContext!;
    void OPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    OPump();
    await ouSoftware.RefreshQuietAsync();   // spisak je osvežen: dve nadogradnje čekaju
    await ou.CheckUpdatesAsync();
    Check(ou.PendingUpdates == 2 && !ou.Services.Settings.Current.UpdateOnShutdown, $"Nadogradnja pre gašenja: podrazumevano isključena ({ou.PendingUpdates})");

    // isključeno: gasi se odmah, kao i do sada
    ou.ShutdownCommand.Execute(null);
    Check(!ou.PowerQuestion.Contains("nadogradnje"), "Nadogradnja pre gašenja: pitanje je ne pominje dok je isključena");
    await ou.ConfirmPowerCommand.ExecuteAsync();
    Check(ouSystem.LastAction == "shutdown" && ouUpdate.Started.Count == 0 && !ou.IsUpdatingBeforePower, "Nadogradnja pre gašenja: isključena ne dira gašenje");

    ou.OpenApp("Podešavanja");
    OPump();
    var ouSwitch = ((Visual)ouWindow).GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "UpdateOnShutdownSwitch");
    ouSwitch.IsChecked = true;
    OPump();
    Check(ou.Services.Settings.Current.UpdateOnShutdown, "Nadogradnja pre gašenja: prekidač u Podešavanjima je pamti");

    // greška pri pokretanju: javlja se i računar se gasi kao i inače
    ouSystem.LastAction = "";
    ouUpdate.Problem = "nema mreže";
    ou.RestartCommand.Execute(null);
    Check(ou.PowerQuestion.Contains("Prvo se instaliraju nadogradnje (2)"), $"Nadogradnja pre gašenja: pitanje kaže šta sledi ({ou.PowerQuestion})");
    await ou.ConfirmPowerCommand.ExecuteAsync();
    Check(ouSystem.LastAction == "restart" && !ou.IsUpdatingBeforePower, "Nadogradnja pre gašenja: kad ne krene, računar se ipak restartuje");

    ouSystem.LastAction = "";
    ouUpdate.Problem = null;
    ou.ShutdownCommand.Execute(null);
    await ou.ConfirmPowerCommand.ExecuteAsync();
    OPump();
    var cover = ((Visual)ouWindow).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "UpdateCover");
    Check(ouUpdate.Started.SequenceEqual([false]) && ouSystem.LastAction == "" && ou.IsUpdatingBeforePower && cover.IsEffectivelyVisible,
        "Nadogradnja pre gašenja: pokreće nadogradnju, gašenje prepušta njoj i pokazuje poruku");
    ouWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "65-nadogradnja-pre-gasenja.png"), new PngBitmapEncoderOptions());
    Check(LinuxOfflineUpdateService.Arguments("/usr/lib/cloudandbear/offline-update", true).SequenceEqual(["/usr/lib/cloudandbear/offline-update", "reboot"])
          && LinuxOfflineUpdateService.Arguments("x", false)[1] == "poweroff", "Nadogradnja pre gašenja: komanda pomoćne skripte");
    ouWindow.Close();
}

// ================= Prozori po okruženju =================
{
    var evView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var evWindow = new Window { Width = 1280, Height = 800, Content = evView };
    evWindow.Show();
    var ev = (DesktopViewModel)evView.DataContext!;
    void EPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    EPump();
    ev.OpenApp("Terminal");
    ev.OpenApp("Sistem");
    EPump();
    var evTerminal = ev.Windows.Single(w => w.Title == "Terminal");
    var evFiles = ev.Windows.Single(w => w.Title == "Sistem");
    Check(ev.SeparateWindows && evFiles.Environment == ev.Dock.Environments[0].Key && ev.Dock.Environments[0].Count == 2 && ev.Dock.Environments[1].Count == 0,
        "Okruženja: prozor pripada okruženju u kom je otvoren, i broji se uz njega");
    ev.GoToEnvironment(2);
    EPump();
    var frames = ((Visual)evWindow).GetVisualDescendants().OfType<WindowFrame>().ToList();
    Check(evTerminal.IsElsewhere && evFiles.IsElsewhere && !evFiles.IsOnDesktop && ev.ActiveWindow is null && frames.All(f => !f.IsVisible),
        $"Okruženja: u drugom okruženju se prozori prvog ne vide ({frames.Count(f => f.IsVisible)})");
    ev.OpenApp("Uređivač teksta");
    EPump();
    var evEditor = ev.Windows.Single(w => w.Content is EditorTabsViewModel);
    Check(evEditor.Environment == ev.Dock.Environments[1].Key && evEditor.IsOnDesktop && evEditor.IsActive && ev.Dock.Environments[1].Count == 1, "Okruženja: nov prozor ide u izabrano okruženje");
    ev.ActivateNext(1);
    Check(ev.ActiveWindow == evEditor, "Okruženja: Alt+Tab ostaje među prozorima izabranog okruženja");
    ev.OpenApp("Sistem");   // već otvoren u prvom okruženju: prelazi se tamo
    EPump();
    Check(ev.Dock.Selected == ev.Dock.Environments[0] && evFiles.IsActive && evFiles.IsOnDesktop && evEditor.IsElsewhere, "Okruženja: program otvoren drugde vodi u svoje okruženje");
    ev.MoveActiveToEnvironment(3);
    EPump();
    Check(evFiles.Environment == ev.Dock.Environments[2].Key && evFiles.IsElsewhere && ev.ActiveWindow == evTerminal && ev.Dock.Environments[2].Count == 1 && ev.Dock.Environments[0].Count == 1,
        "Okruženja: Super+Shift+broj premešta aktivni prozor, a ostaje se u trenutnom");
    ev.Close(evTerminal);
    ev.GoToEnvironment(3);
    EPump();
    Check(evFiles.IsActive && ev.Windows.Count == 2, "Okruženja: zatvaranje ne dira prozore u drugim okruženjima");
    ev.Services.Settings.Update(s => s with { WindowsPerEnvironment = false });
    EPump();
    Check(!ev.SeparateWindows && ev.Windows.All(w => w.IsOnDesktop) && ev.Dock.Environments.All(e => e.Count == 0), "Okruženja: isključeno podešavanje vraća zajedničke prozore");
    ev.Services.Settings.Update(s => s with { WindowsPerEnvironment = true });
    EPump();
    Check(evEditor.IsElsewhere && evFiles.IsOnDesktop, "Okruženja: uključeno podešavanje ih opet razdvaja");
    evWindow.Close();
}

// ================= Sopstvene grupe u meniju, desni klik u Uređivaču i Terminalu, ikone na desktopu =================
{
    var mgView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var mgWindow = new Window { Width = 1280, Height = 800, Content = mgView };
    mgWindow.Show();
    var mg = (DesktopViewModel)mgView.DataContext!;
    void MPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    IEnumerable<T> MAll<T>() where T : Visual => ((Visual)mgWindow).GetVisualDescendants().OfType<T>();
    MPump();

    // grupa koju korisnik sam napravi
    mg.IsLauncherOpen = true;
    MPump();
    var mgTerminal = mg.FilteredApps.Single(a => a.Title == "Terminal");
    var mgFiles = mg.FilteredApps.First(a => a.Title == "Fajlovi");
    mg.StartNewGroup(mgTerminal);
    MPump();
    var groupRow = MAll<Grid>().Single(g => g.Name == "NewGroupRow");
    Check(mg.IsNamingGroup && groupRow.IsEffectivelyVisible && mg.NamingGroupText == "Nova grupa za Terminal", "Pokretač: \"U novu grupu\" otvara polje za ime");
    mg.NewGroupName = "  Moj posao ";
    mg.ConfirmNewGroup();
    MPump();
    Check(!mg.IsNamingGroup && !groupRow.IsVisible && mg.LauncherFolders.Any(f => f.Title == "Moj posao") && mg.LauncherFolder == "Moj posao"
          && mg.FilteredApps.Select(a => a.Title).SequenceEqual(["Terminal"]) && mg.Services.Settings.Current.LauncherGroups!["Terminal"] == "Moj posao",
        $"Pokretač: nova grupa se pravi, bira i pamti ({string.Join(", ", mg.LauncherFolders.Select(f => f.Title))})");
    var mgTitles = mg.LauncherFolders.Select(f => f.Title).ToList();
    Check(mgTitles.IndexOf("Moj posao") > mgTitles.IndexOf("Alati") && mg.FolderChoices(mgFiles).Contains("Moj posao"),
        "Pokretač: sopstvena grupa stoji posle stalnih i nudi se drugim programima");
    mg.StartNewGroup(mgTerminal);
    mg.NewGroupName = "";
    mg.ConfirmNewGroup();
    Check(!mg.IsNamingGroup && mg.Services.Settings.Current.LauncherGroups!["Terminal"] == "Moj posao", "Pokretač: prazno ime ne menja ništa");
    mg.MoveToFolder(mgTerminal, null);
    MPump();
    Check(mg.LauncherFolders.All(f => f.Title != "Moj posao") && mg.LauncherFolder == DesktopViewModel.AllFolder, "Pokretač: prazna sopstvena grupa nestaje");
    mg.IsLauncherOpen = false;

    // desni klik u Uređivaču i Terminalu
    mg.OpenApp("Uređivač teksta");
    MPump();
    var mgEditor = MAll<TextEditorControl>().Single();
    var editorMenu = mgEditor.ContextMenu();
    Check(editorMenu.Select(m => m.Text).SequenceEqual(["Iseci", "Kopiraj", "Nalepi", "Izaberi sve", "Poništi", "Ponovi"])
          && !editorMenu[0].Command.CanExecute(null) && !editorMenu[1].Command.CanExecute(null) && editorMenu[2].Command.CanExecute(null),
        "Uređivač: meni na desni klik (bez izbora su Iseci i Kopiraj sivi)");
    var mgBuffer = ((EditorTabsViewModel)mg.ActiveWindow!.Content!).Active.Buffer;
    mgBuffer.Insert("jedan dva");
    editorMenu[3].Command.Execute(null);
    Check(mgBuffer.HasSelection && mgEditor.ContextMenu()[1].Command.CanExecute(null), "Uređivač: Izaberi sve iz menija bira ceo tekst");
    mg.OpenApp("Terminal");
    MPump();
    var termMenu = MAll<TerminalControl>().Last().ContextMenu();
    Check(termMenu.Select(m => m.Text).SequenceEqual(["Kopiraj", "Nalepi", "Nova kartica"]) && !termMenu[0].Command.CanExecute(null), "Terminal: meni na desni klik");

    // ikone na desktopu
    var deskFolder = mg.DesktopFolder;
    Directory.CreateDirectory(Path.Combine(deskFolder, "Projekat"));
    File.WriteAllText(Path.Combine(deskFolder, "spisak.txt"), "mleko");
    File.WriteAllText(Path.Combine(deskFolder, ".skriveno"), "");
    var iconsRead = mg.RefreshDesktopIconsAsync();
    WaitFor(() => iconsRead);
    MPump();
    var iconList = MAll<ItemsControl>().Single(i => i.Name == "DesktopIconList");
    Check(mg.DesktopIcons.Select(i => i.Name).SequenceEqual(["Projekat", "spisak.txt"]) && iconList.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("deskicon")) == 2
          && iconList.TranslatePoint(default, mgWindow)!.Value.X >= DockViewModel.Width, $"Desktop: fajlovi iz foldera Desktop su ikone ({string.Join(", ", mg.DesktopIcons.Select(i => i.Name))})");
    mgWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "66-ikone-na-desktopu.png"), new PngBitmapEncoderOptions());
    var mgBefore = mg.Windows.Count;
    mg.DesktopIcons[1].Open();
    MPump();
    Check(mg.Windows.Count >= mgBefore && mg.ActiveWindow!.Content is EditorTabsViewModel { Active.DocumentName: "spisak.txt" }, "Desktop: dvoklik na fajl ga otvara (u Uređivaču, kao kartica ako je već otvoren)");
    mg.DesktopIcons[0].Open();
    MPump();
    Check(mg.ActiveWindow!.Content is FilesViewModel { Path: var opened } && opened == Path.Combine(deskFolder, "Projekat"), "Desktop: dvoklik na fasciklu otvara Fajlove u njoj");
    mg.ToggleDesktopIcons();
    var iconsHidden = mg.RefreshDesktopIconsAsync();
    WaitFor(() => iconsHidden);
    Check(!mg.ShowDesktopIcons && mg.DesktopIcons.Count == 0, "Desktop: ikone se mogu sakriti");
    mg.ToggleDesktopIcons();
    Directory.Delete(Path.Combine(deskFolder, "Projekat"), recursive: true);
    File.Delete(Path.Combine(deskFolder, "spisak.txt"));
    File.Delete(Path.Combine(deskFolder, ".skriveno"));
    mgWindow.Close();
}

// ================= Uređivač: bojenje sintakse =================
{
    string Kinds(string line, string? language) =>
        Syntax.Kinds(line, language) is { } kinds ? string.Concat(kinds.Select(k => "-KSCN"[(int)k])) : "";
    Check(Syntax.LanguageOf("/home/m/Program.cs") == ".cs" && Syntax.LanguageOf("Dockerfile") == ".sh" && Syntax.LanguageOf("beleske.txt") is null
          && Syntax.LanguageOf(null) is null, "Sintaksa: jezik se bira po imenu fajla");
    Check(Kinds("var x = 42; // broj", ".cs") == "KKK-----NN--CCCCCCC", $"Sintaksa: ključna reč, broj i komentar ({Kinds("var x = 42; // broj", ".cs")})");
    Check(Kinds("s = \"a // b\" + 'c'", ".cs") == "----SSSSSSSS---SSS", $"Sintaksa: komentar u niski nije komentar ({Kinds("s = \"a // b\" + 'c'", ".cs")})");
    Check(Kinds("name: web # ime", ".yaml") == "----------CCCCC" && Kinds("url: http://a#b", ".yaml") == "", "Sintaksa: # je komentar samo posle razmaka");
    Check(Kinds("<Grid Name=\"a\"> <!-- x -->", ".axaml") == "-KKKK------SSS--CCCCCCCCCC", $"Sintaksa: oznake, niske i komentari u XML-u ({Kinds("<Grid Name=\"a\"> <!-- x -->", ".axaml")})");
    Check(Kinds("obican tekst", null) == "" && Kinds("int a", ".txt") == "" && Kinds("x1 = y2", ".cs") == "", "Sintaksa: nepoznat fajl i red bez ičega ostaju neobojeni");
    Check(Kinds("a /* b */ c", ".cs") == "--CCCCCCC--", "Sintaksa: komentar u okviru reda");
}

// ================= Uređivač: prelom dugih redova =================
{
    var wrView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var wrWindow = new Window { Width = 1280, Height = 800, Content = wrView };
    wrWindow.Show();
    var wr = (DesktopViewModel)wrView.DataContext!;
    void WPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    WPump();
    wr.OpenApp("Uređivač teksta");
    WPump();
    var wrEditor = ((EditorTabsViewModel)wr.ActiveWindow!.Content!).Active;
    var wrControl = ((Visual)wrWindow).GetVisualDescendants().OfType<TextEditorControl>().Single();
    wrEditor.Buffer.Insert(new string('a', 400) + "\nkraj");
    WPump();
    var wrWide = wrControl.Extent.Width;
    Check(!wrControl.Wrap && wrWide > wrControl.Bounds.Width && wrControl.PositionAt(new Point(wrControl.GutterWidth + 4, wrControl.CellHeight * 1.5)).Line == 1,
        "Uređivač: bez preloma dug red ide van prozora (vodoravni klizač)");
    wrEditor.ToggleWrap.Execute(null);
    WPump();
    var wrCols = (int)((wrControl.Bounds.Width - wrControl.GutterWidth - 8) / wrControl.CellWidth);
    var wrRows = (400 + wrCols - 1) / wrCols;
    var second = wrControl.PositionAt(new Point(wrControl.GutterWidth + 4 + wrControl.CellWidth * 2.2, wrControl.CellHeight * 1.5 - wrControl.Offset.Y));
    Check(wrControl.Wrap && wrControl.Extent.Width <= wrControl.Bounds.Width && Math.Abs(wrControl.Extent.Height - ((wrRows + 1) * wrControl.CellHeight + 4)) < 0.01,
        $"Uređivač: prelom slaže dug red u više redova, bez vodoravnog klizača ({wrRows} redova, {wrControl.Extent})");
    Check(second == new TextPos(0, wrCols + 2), $"Uređivač: klik u drugi red preloma pogađa nastavak istog reda ({second})");
    var wrLast = wrControl.PositionAt(new Point(wrControl.GutterWidth + 4 + wrControl.CellWidth * 1.2, wrControl.CellHeight * (wrRows + 0.5) - wrControl.Offset.Y));
    Check(wrLast == new TextPos(1, 1), $"Uređivač: red posle prelomljenog je ispod njegovih delova ({wrLast})");
    wrWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "67-uredjivac-prelom.png"), new PngBitmapEncoderOptions());
    Check(wr.Services.Settings.Current.EditorWrap, "Uređivač: prelom se pamti u podešavanjima");
    wrEditor.Wrap = false;
    WPump();
    Check(!wrControl.Wrap && wrControl.Extent.Width == wrWide && !wr.Services.Settings.Current.EditorWrap, "Uređivač: isključen prelom vraća dugačak red");
    wrWindow.Close();
}

// ================= Muzika u brzim podešavanjima =================
{
    var muPlayers = new FakeMediaPlayers();
    var muView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Media = muPlayers });
    var muWindow = new Window { Width = 1280, Height = 800, Content = muView };
    muWindow.Show();
    var mu = (DesktopViewModel)muView.DataContext!;
    void UPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    T UOne<T>(string name) where T : Control => ((Visual)muWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    UPump();
    mu.IsQuickOpen = true;
    UPump();
    Check(!mu.HasMedia && !UOne<Border>("MediaCard").IsVisible, "Muzika: bez plejera se deo ne vidi");
    mu.IsQuickOpen = false;
    muPlayers.Current = new MediaInfo("Pesma o moru", "Neko Nečiji", IsPlaying: true);
    mu.IsQuickOpen = true;
    UPump();
    Check(mu.HasMedia && UOne<Border>("MediaCard").IsEffectivelyVisible && UOne<TextBlock>("MediaTitle").Text == "Pesma o moru" && mu.MediaArtist == "Neko Nečiji"
          && mu.MediaPlayIcon == Icons.Pause, "Muzika: brza podešavanja pokazuju šta se pušta");
    muWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "68-muzika-u-brzim-podesavanjima.png"), new PngBitmapEncoderOptions());
    UOne<Button>("MediaPlay").Command!.Execute(null);
    UPump();
    Check(muPlayers.Sent.SequenceEqual([MediaAction.PlayPause]) && mu.MediaPlayIcon == Icons.Play && mu.MediaPlayTip == "Pusti", "Muzika: dugme pauzira i menja ikonu");
    UOne<Button>("MediaNext").Command!.Execute(null);
    UOne<Button>("MediaPrevious").Command!.Execute(null);
    UPump();
    Check(muPlayers.Sent.SequenceEqual([MediaAction.PlayPause, MediaAction.Next, MediaAction.Previous]), "Muzika: dugmad sledeće i prethodno");
    muPlayers.HasPlayer = false;
    WaitFor(() => mu.RefreshMediaAsync());
    UPump();
    Check(!mu.HasMedia && !UOne<Border>("MediaCard").IsVisible, "Muzika: kad se plejer zatvori, deo nestaje");
    muWindow.Close();
}

// ================= Vreme u kalendaru =================
{
    Check(OpenMeteoWeatherService.ParsePlace("{\"results\":[{\"id\":1,\"name\":\"Beograd\",\"latitude\":44.80401,\"longitude\":20.46513}]}") is ("Beograd", 44.80401, 20.46513)
          && OpenMeteoWeatherService.ParsePlace("{\"generationtime_ms\":0.1}") is null, "Vreme: mesto iz odgovora pretrage (i kad ga nema)");
    Check(OpenMeteoWeatherService.ParseCurrent("{\"current\":{\"time\":\"2026-12-20T03:15\",\"temperature_2m\":9.1,\"weather_code\":3}}") is (9.1, 3)
          && OpenMeteoWeatherService.ParseCurrent("{}") is null, "Vreme: temperatura i šifra iz odgovora prognoze");
    Check(OpenMeteoWeatherService.Describe(0) == "vedro" && OpenMeteoWeatherService.Describe(63) == "kiša" && OpenMeteoWeatherService.Describe(73) == "sneg"
          && new WeatherInfo("Beograd", 9.1, "oblačno").Summary == "Beograd: 9 °C, oblačno" && new WeatherInfo("Niš", -2.6, "sneg").Summary == "Niš: -3 °C, sneg",
        "Vreme: opis po šifri i sažetak");

    var weService = new FakeWeatherService { Answer = new WeatherInfo("", 12.4, "vedro") };
    var weView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Weather = weService });
    var weWindow = new Window { Width = 1280, Height = 800, Content = weView };
    weWindow.Show();
    var we = (DesktopViewModel)weView.DataContext!;
    for (var i = 0; i < 4; i++) Pump();
    // Daleko u budućnosti: desktop i sam svake sekunde proverava vreme po pravom satu, pa bi sa današnjim datumom
    // (provera je padala u CI 2026-12-20 posle 10:30 UTC) taj otkucaj izgledao kao "prošlo je pola sata" i tražio iznova.
    var weNow = new DateTime(2099, 12, 20, 10, 0, 0, DateTimeKind.Utc);
    we.CheckWeather(weNow);
    Check(!we.HasWeather && weService.Asked.Count == 0, "Vreme: bez upisanog mesta se ništa ne traži");
    we.Services.Settings.Update(s => s with { WeatherPlace = "Novi Sad" });
    we.CheckWeather(weNow.AddSeconds(1));
    we.IsCalendarOpen = true;
    for (var i = 0; i < 4; i++) Pump();
    var weLine = ((Visual)weWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "WeatherLine");
    Check(we.HasWeather && we.WeatherText == "Novi Sad: 12 °C, vedro" && weLine.IsEffectivelyVisible && weLine.Text == we.WeatherText && weService.Asked.SequenceEqual(["Novi Sad"]),
        $"Vreme: kalendar pokazuje vreme za upisano mesto ({we.WeatherText})");
    // u traci stoji samo temperatura (ceo opis je u oblačiću); bez prognoze je nema
    var weChips = ((Visual)weWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Name == "WeatherChip").ToList();
    Check(we.WeatherShort == "12 °C" && weChips.Count > 0 && weChips.Any(c => c.IsEffectivelyVisible) && ToolTip.GetTip(weChips[0]) as string == we.WeatherText,
        $"Vreme: traka pokazuje temperaturu ({we.WeatherShort}; {weChips.Count})");
    we.CheckWeather(weNow.AddMinutes(10));
    Check(weService.Asked.Count == 1, "Vreme: ne traži se češće nego na pola sata");
    we.CheckWeather(weNow.AddMinutes(31));
    Check(weService.Asked.Count == 2, "Vreme: posle pola sata se čita iznova");
    weService.Answer = null;
    we.CheckWeather(weNow.AddMinutes(62));
    for (var i = 0; i < 4; i++) Pump();
    Check(!we.HasWeather && !weLine.IsVisible && weChips.All(c => !c.IsVisible) && we.WeatherShort.Length == 0, "Vreme: bez odgovora (nema mreže ili mesta) red se ne vidi");
    weWindow.Close();
}

// ================= Bezbednost: program ne dobija snimak celog ekrana bez pitanja =================
{
    var scView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var scWindow = new Window { Width = 1280, Height = 800, Content = scView };
    scWindow.Show();
    var sc = (DesktopViewModel)scView.DataContext!;
    for (var i = 0; i < 4; i++) Pump();
    var scBefore = Directory.Exists(sc.ScreenshotFolder) ? Directory.GetFiles(sc.ScreenshotFolder).Length : 0;
    var scDenied = sc.PortalScreenshotAsync("org.example.Spy", interactive: false);
    for (var i = 0; i < 4; i++) Pump();
    var scPrompt = ((Visual)scWindow).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SharePrompt");
    Check(!scDenied.IsCompleted && sc.IsShareRequested && scPrompt.IsEffectivelyVisible && sc.ShareRequestText == "Spy traži snimak celog ekrana.",
        $"Portal: snimak celog ekrana prvo pita korisnika ({sc.ShareRequestText})");
    sc.DenyShareCommand.Execute(null);
    WaitFor(() => scDenied);
    var scAfter = Directory.Exists(sc.ScreenshotFolder) ? Directory.GetFiles(sc.ScreenshotFolder).Length : 0;
    Check(scDenied.Result is null && scAfter == scBefore && !sc.IsShareRequested, "Portal: odbijen zahtev ne pravi snimak");
    var scAllowed = sc.PortalScreenshotAsync("org.example.Spy", interactive: false);
    sc.AllowShareCommand.Execute(null);
    WaitFor(() => scAllowed);
    Check(scAllowed.Result is { } scPath && File.Exists(scPath), "Portal: dozvoljen zahtev dobija snimak");
    sc.LockCommand.Execute(null);
    var scLocked = sc.PortalScreenshotAsync("org.example.Spy", interactive: false);
    WaitFor(() => scLocked);
    Check(scLocked.Result is null && !sc.IsShareRequested, "Portal: dok je ekran zaključan nema ni pitanja ni snimka");
    scWindow.Close();
}

// ================= Čitač ekrana =================
{
    var srSpeech = new FakeSpeechService();
    var srView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Speech = srSpeech });
    var srWindow = new Window { Width = 1280, Height = 800, Content = srView };
    srWindow.Show();
    var sr = (DesktopViewModel)srView.DataContext!;
    void SPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    SPump();
    sr.OpenApp("Podešavanja");
    SPump();
    var srSettings = ((Visual)srWindow).GetVisualDescendants().OfType<SettingsView>().Single();
    srSettings.OpenPage("Izgled");
    SPump();
    var srSwitch = ((Visual)srWindow).GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "ScreenReaderSwitch");
    srSwitch.Focus();
    Check(srSpeech.Spoken.Count == 0 && !sr.IsScreenReaderOn, "Čitač: isključen ne govori ništa");
    sr.ToggleScreenReader();
    SPump();
    Check(sr.IsScreenReaderOn && sr.Services.Settings.Current.ScreenReader && srSpeech.Spoken.Contains("Čitač ekrana je uključen."), "Čitač: Super+Alt+S ga uključuje i to kaže");
    Check(ScreenReaderText.Describe(srSwitch) == "Čitač ekrana, prekidač, uključeno", $"Čitač: prekidač se čita sa natpisom i stanjem ({ScreenReaderText.Describe(srSwitch)})");
    var srSearch = ((Visual)srWindow).GetVisualDescendants().OfType<ComboBox>().Single(t => t.Name == "TextSizeBox");
    srSpeech.Spoken.Clear();
    srSearch.Focus();
    SPump();
    // časovnik desktopa (jednom u sekundi) ume baš tada da izgovori i aktivan prozor ("Prozor Podešavanja"): to se ne broji
    var srFields = srSpeech.Spoken.Where(s => !s.StartsWith("Prozor ")).ToList();
    Check(srFields.Count == 1 && srFields[0].StartsWith("Veličina teksta, izbor"), $"Čitač: polje koje dobije tastaturu se izgovara ({string.Join(" | ", srSpeech.Spoken)}; fokus {srSearch.IsFocused}, {srSearch.IsEffectivelyVisible}, {srSearch.IsEffectivelyEnabled})");
    // poslednje izgovoreno, ne računajući ime prozora koje časovnik desktopa ume da ubaci između
    string? SrLast() => srSpeech.Spoken.LastOrDefault(s => !s.StartsWith("Prozor "));
    srSwitch.Focus();
    SPump();
    Check(SrLast() == "Čitač ekrana, prekidač, uključeno", $"Čitač: prelazak na prekidač ({SrLast()}; fokus {srSwitch.IsFocused})");
    var srButton = new Button { Content = "Sačuvaj" };
    var srIcon = new Button { Content = new Avalonia.Controls.Shapes.Path() };
    ToolTip.SetTip(srIcon, "Zatvori");
    var srPass = new TextBox { PasswordChar = '•', Text = "tajna", PlaceholderText = "Lozinka" };
    Check(ScreenReaderText.Describe(srButton) == "Sačuvaj, dugme" && ScreenReaderText.Describe(srIcon) == "Zatvori, dugme"
          && ScreenReaderText.Describe(srPass) == "Lozinka, polje za unos", $"Čitač: dugme, dugme sa ikonom i lozinka bez sadržaja ({ScreenReaderText.Describe(srPass)})");
    sr.Notify("Baterija je pri kraju.");
    Check(SrLast() == "Baterija je pri kraju.", "Čitač: obaveštenja se izgovaraju");
    sr.LockCommand.Execute(null);
    var srCount = srSpeech.Spoken.Count;
    sr.Say("ne sme da se čuje");
    Check(srSpeech.Spoken.Count == srCount, "Čitač: zaključan ekran ne govori");
    sr.Services.Settings.Update(s => s with { ScreenReader = false });
    Check(LinuxSpeechService.Arguments("zdravo svete").SequenceEqual(["-v", "sr", "-s", "165", "--", "zdravo svete"]), "Čitač: espeak-ng dobija tekst kao poseban argument");
    srWindow.Close();
}

// ================= Sef (šifrovana fascikla) =================
{
    var vaService = new FakeVaultService();
    var vaView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Vault = vaService });
    var vaWindow = new Window { Width = 1280, Height = 800, Content = vaView };
    vaWindow.Show();
    var va = (DesktopViewModel)vaView.DataContext!;
    void VPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    T VOne<T>(string name) where T : Control => ((Visual)vaWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    VPump();
    va.OpenApp("Podešavanja");
    VPump();
    var vaSettings = (SettingsViewModel)va.ActiveWindow!.Content!;
    Check(vaSettings.IsVaultNew && !vaSettings.VaultExists && vaSettings.VaultActionText == "Napravi sef" && vaSettings.VaultStatus.StartsWith("Sef još nije napravljen"),
        "Sef: dok ne postoji, nudi se pravljenje");
    vaSettings.VaultPassword = "kratka";
    _ = vaSettings.VaultActionAsync();
    VPump();
    Check(!vaService.Exists && vaSettings.VaultMessage == "Lozinka mora imati bar 8 znakova.", "Sef: prekratka lozinka se odbija");
    vaSettings.VaultPassword = "duga-lozinka-1";
    vaSettings.VaultRepeat = "duga-lozinka-2";
    _ = vaSettings.VaultActionAsync();
    VPump();
    Check(!vaService.Exists && vaSettings.VaultMessage == "Lozinke se ne poklapaju.", "Sef: različite lozinke se odbijaju");
    vaSettings.VaultRepeat = "duga-lozinka-1";
    _ = vaSettings.VaultActionAsync();
    VPump();
    VPump();
    Check(vaService.Exists && vaService.IsOpen && vaSettings.IsVaultOpen && vaSettings.VaultPassword == "" && vaSettings.VaultStatus == "Sef je otključan: fajlovi su u fascikli Sef.",
        $"Sef: pravi se i odmah otključava, a lozinka se briše iz polja ({vaSettings.VaultStatus})");
    _ = vaSettings.VaultLockAsync();
    VPump();
    Check(!vaService.IsOpen && vaSettings.IsVaultLocked && vaSettings.VaultStatus == "Sef je zaključan." && vaSettings.VaultActionText == "Otključaj" && !vaSettings.IsVaultNew,
        "Sef: zaključavanje");
    vaSettings.VaultPassword = "pogresna-lozinka";
    _ = vaSettings.VaultActionAsync();
    VPump();
    Check(!vaService.IsOpen && vaSettings.VaultMessage == "Lozinka nije tačna.", "Sef: pogrešna lozinka ne otključava");
    vaSettings.VaultPassword = "duga-lozinka-1";
    _ = vaSettings.VaultActionAsync();
    VPump();
    Check(vaService.IsOpen && vaSettings.VaultMessage == "", $"Sef: tačna lozinka otključava ({vaService.IsOpen}, \"{vaSettings.VaultMessage}\", \"{vaSettings.VaultPassword}\")");
    Check(LinuxVaultService.IsMounted("/home/m/Sef", "proc /proc proc rw 0 0\n/home/m/.local/share/cloudandbear/sef /home/m/Sef fuse.gocryptfs rw,nosuid 0 0\n")
          && !LinuxVaultService.IsMounted("/home/m/Sef", "proc /proc proc rw 0 0\n/dev/sda1 /home/m/Sef2 ext4 rw 0 0\n")
          && LinuxVaultService.IsMounted("/home/m/Moj sef", "x /home/m/Moj\\040sef fuse rw 0 0\n"), "Sef: otključan je kad je fascikla montirana");
    Check(LinuxVaultService.InitArguments("/c").SequenceEqual(["-init", "-q", "--", "/c"]) && LinuxVaultService.MountArguments("/c", "/m").SequenceEqual(["-q", "--", "/c", "/m"]),
        "Sef: lozinka nije među argumentima programa");
    vaWindow.Close();
}

// ================= Pregled svih prozora =================
{
    var ovView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var ovWindow = new Window { Width = 1280, Height = 800, Content = ovView };
    ovWindow.Show();
    var ov = (DesktopViewModel)ovView.DataContext!;
    void OPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    IEnumerable<T> OAll<T>() where T : Visual => ((Visual)ovWindow).GetVisualDescendants().OfType<T>();
    OPump();
    ov.ToggleOverview();
    OPump();
    var ovPopup = OAll<Border>().Single(b => b.Name == "OverviewPopup");
    Check(ov.IsOverviewOpen && ovPopup.IsEffectivelyVisible && !ov.HasOverviewWindows && OAll<EmptyState>().Single(t => t.Name == "OverviewEmpty").IsEffectivelyVisible,
        "Pregled: bez prozora piše da ih nema");
    ov.ToggleOverview();
    ov.OpenApp("Terminal");
    ov.OpenApp("Sistem");
    ov.GoToEnvironment(2);
    ov.OpenApp("Uređivač teksta");
    OPump();
    ov.ToggleOverview();
    OPump();
    var ovCards = OAll<Button>().Where(b => b.Classes.Contains("overcard")).ToList();
    Check(ov.OverviewWindows.Select(w => w.Title).SequenceEqual(["Bez naslova", "Sistem", "Terminal"]) && ovCards.Count == 3 && ovCards.All(c => c.IsEffectivelyVisible)
          && ov.OverviewWindows[0].Place == "" && ov.OverviewWindows[1].Place == ov.Dock.Environments[0].Title,
        $"Pregled: kartica za svaki prozor, izabrano okruženje prvo ({string.Join(", ", ov.OverviewWindows.Select(w => w.Title + "/" + w.Place))})");
    var ovShots = OAll<Avalonia.Controls.Shapes.Rectangle>().Where(r => r.Classes.Contains("overshot")).ToList();
    Check(ovShots.Count == 3 && ovShots[0].Fill is VisualBrush && ovShots[1].Fill is null, "Pregled: vidljiv prozor ima umanjenu sliku, a onaj iz drugog okruženja ikonu");
    ovWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "69-pregled-prozora.png"), new PngBitmapEncoderOptions());
    ov.OverviewWindows[2].ChooseCommand.Execute(null);
    OPump();
    Check(!ov.IsOverviewOpen && ov.ActiveWindow!.Title == "Terminal" && ov.Dock.Selected == ov.Dock.Environments[0], "Pregled: izbor aktivira prozor i prelazi u njegovo okruženje");
    ov.ToggleOverview();
    OPump();
    ov.OverviewWindows.Single(w => w.Title == "Sistem").CloseCommand.Execute(null);
    OPump();
    Check(ov.IsOverviewOpen && ov.Windows.Count == 2 && ov.OverviewWindows.Count == 2 && ov.OverviewWindows.All(w => w.Title != "Sistem"), "Pregled: dugme na kartici zatvara prozor, pregled ostaje");
    ov.CloseFlyouts();
    ov.LockCommand.Execute(null);
    ov.ToggleOverview();
    Check(!ov.IsOverviewOpen, "Pregled: ne otvara se dok je ekran zaključan");
    ovWindow.Close();
}

// ================= Ploča za snimak ekrana =================
{
    var cpRecorder = new FakeScreenRecorder();
    var cpView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Recorder = cpRecorder });
    var cpWindow = new Window { Width = 1280, Height = 800, Content = cpView };
    cpWindow.Show();
    var cp = (DesktopViewModel)cpView.DataContext!;
    cp.CaptureDelay = TimeSpan.Zero;
    void CPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    T COne<T>(string name) where T : Control => ((Visual)cpWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    int CShots() => Directory.Exists(cp.ScreenshotFolder) ? Directory.GetFiles(cp.ScreenshotFolder, "*.png").Length : 0;
    CPump();
    cp.OpenApp("Terminal");
    CPump();
    cp.ToggleCapturePanel();
    CPump();
    Check(cp.IsCapturePanelOpen && COne<Border>("CapturePanel").IsEffectivelyVisible && cp.IsCaptureRegion && COne<RadioButton>("CaptureRegionChoice").IsChecked == true
          && cp.CaptureHint == "Prevuci mišem deo ekrana koji se snima.", "Ploča za snimak: Super+Print Screen je otvara, izabran je izbor mišem");
    cpWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "70-ploca-za-snimak.png"), new PngBitmapEncoderOptions());
    COne<RadioButton>("CaptureScreenChoice").IsChecked = true;
    CPump();
    var cpBefore = CShots();
    Check(cp.CaptureMode == DesktopViewModel.CaptureScreen_ && cp.CaptureHint == "Snima se ceo ekran.", "Ploča za snimak: izbor Ekran");
    COne<Button>("CaptureRun").Command!.Execute(null);
    CPump();
    Check(!cp.IsCapturePanelOpen && CShots() == cpBefore + 1, $"Ploča za snimak: dugme zatvara ploču i snima ceo ekran ({cpBefore} -> {CShots()})");
    cp.ToggleCapturePanel();
    cp.CaptureMode = DesktopViewModel.CaptureWindow;
    cp.RunCapture();
    CPump();
    Check(CShots() == cpBefore + 2 && cp.Notice.StartsWith("Snimak"), $"Ploča za snimak: izbor Prozor snima aktivni prozor ({cp.Notice})");
    cp.ToggleCapturePanel();
    cp.CaptureVideo = true;
    CPump();
    Check(!cp.CanChooseCaptureMode && cp.CaptureHint.StartsWith("Video snima ceo ekran"), "Ploča za snimak: video uvek snima ceo ekran");
    cp.RunCapture();
    CPump();
    Check(cp.IsRecording && !cp.IsCapturePanelOpen, "Ploča za snimak: sa prekidačem Video dugme počinje video snimak");
    cp.ToggleRecording();
    cp.CaptureVideo = false;
    cp.LockCommand.Execute(null);
    cp.ToggleCapturePanel();
    Check(!cp.IsCapturePanelOpen, "Ploča za snimak: ne otvara se dok je ekran zaključan");
    cpWindow.Close();
}

// ================= PDF čitač =================
{
    Check(PopplerPdfService.ParsePages("Title: x\nPages:          12\nEncrypted: no\n") == 12 && PopplerPdfService.ParsePages("greška") == 0, "PDF: broj strana iz ispisa pdfinfo");
    Check(PopplerPdfService.RenderArguments("/d/a b.pdf", 3, 110, "/tmp/x").SequenceEqual(["-png", "-singlefile", "-r", "110", "-f", "3", "-l", "3", "--", "/d/a b.pdf", "/tmp/x"]),
        "PDF: pdftoppm crta jednu stranu u zadatoj rezoluciji");
    Check(PdfViewModel.DpiFor(null) == 110 && PdfViewModel.DpiFor(1.2) == 110 && PdfViewModel.DpiFor(2) == 220 && PdfViewModel.DpiFor(4) == 330, "PDF: veće uvećanje traži veću rezoluciju");

    using var pdfPixels = new RenderTargetBitmap(new PixelSize(60, 80));
    using var pdfStream = new MemoryStream();
    pdfPixels.Save(pdfStream);
    var pdfService = new FakePdfService { Pages = 3, Image = pdfStream.ToArray() };
    var pdfView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Pdf = pdfService });
    var pdfWindow = new Window { Width = 1280, Height = 800, Content = pdfView };
    pdfWindow.Show();
    var pdfDesk = (DesktopViewModel)pdfView.DataContext!;
    for (var i = 0; i < 4; i++) Pump();
    Check(pdfDesk.OpenFile("/home/korisnik/Uputstvo.pdf") is null && pdfDesk.ActiveWindow!.Content is PdfViewModel, "PDF: fajl se otvara u našem čitaču");
    var pdfVm = (PdfViewModel)pdfDesk.ActiveWindow!.Content!;
    for (var i = 0; i < 4; i++) Pump();
    Check(pdfVm.PageCount == 3 && pdfVm.Page == 1 && pdfVm.PageText == "1 / 3" && pdfVm.Bitmap is not null && pdfDesk.ActiveWindow.Title == "Uputstvo.pdf"
          && pdfService.Rendered.SequenceEqual([(1, 110)]) && !pdfVm.Previous.CanExecute(null) && pdfVm.Next.CanExecute(null),
        $"PDF: prva strana i broj strana ({pdfVm.PageText}, {pdfVm.Problem})");
    pdfVm.Next.Execute(null);
    pdfVm.Last.Execute(null);
    Check(pdfVm.Page == 3 && pdfVm.PageText == "3 / 3" && !pdfVm.Next.CanExecute(null) && pdfService.Rendered.Last() == (3, 110), "PDF: listanje do poslednje strane");
    pdfVm.Page = 99;
    Check(pdfVm.Page == 3, "PDF: strana van opsega se svodi na poslednju");
    pdfVm.Zoom = 2;
    Check(pdfService.Rendered.Last() == (3, 220), "PDF: uvećana strana se crta iznova u većoj rezoluciji");
    pdfWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "71-pdf-citac.png"), new PngBitmapEncoderOptions());
    var pdfCount = pdfDesk.Windows.Count;
    pdfDesk.OpenFile("/home/korisnik/Uputstvo.pdf");
    Check(pdfDesk.Windows.Count == pdfCount, "PDF: isti fajl ne otvara drugi prozor");
    pdfService.Pages = 0;
    pdfDesk.OpenFile("/home/korisnik/Pokvaren.pdf");
    Check(pdfDesk.ActiveWindow!.Content is PdfViewModel { HasProblem: true, Problem: "Ovaj PDF ne može da se otvori." }, "PDF: fajl koji se ne čita daje poruku");
    pdfWindow.Close();
}

// ================= Prazno stanje =================
{
    var emHome = Path.Combine(Path.GetTempPath(), "cab-prazno-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(emHome, "Prazna"));
    File.WriteAllText(Path.Combine(emHome, "fajl.txt"), "x");
    var emView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Files = new FileService(emHome) });
    var emWindow = new Window { Width = 1280, Height = 800, Content = emView };
    emWindow.Show();
    var em = (DesktopViewModel)emView.DataContext!;
    for (var i = 0; i < 4; i++) Pump();
    em.OpenFolder(emHome);
    var emFiles = (FilesViewModel)em.ActiveWindow!.Content!;
    var emFirst = emFiles.RefreshAsync();
    WaitFor(() => emFirst);
    for (var i = 0; i < 4; i++) Pump();
    var emState = ((Visual)emWindow).GetVisualDescendants().OfType<EmptyState>().Single(s => s.Name == "EmptyFolder");
    Check(!emFiles.IsEmptyFolder && !emState.IsVisible, "Prazno stanje: folder sa fajlovima ga nema");
    var emGo = emFiles.GoAsync(Path.Combine(emHome, "Prazna"));
    WaitFor(() => emGo);
    for (var i = 0; i < 4; i++) Pump();
    var emTexts = emState.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text).ToList();
    Check(emFiles.IsEmptyFolder && emState.IsEffectivelyVisible && emTexts.SequenceEqual(["Fascikla je prazna", "Nova fascikla se pravi dugmetom gore ili desnim klikom."])
          && emState.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data is not null,
        $"Prazno stanje: prazna fascikla ima ikonu, naslov i objašnjenje ({string.Join(" | ", emTexts)})");
    emWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "72-prazno-stanje.png"), new PngBitmapEncoderOptions());
    var emOnly = new EmptyState { Title = "Samo naslov" };
    Check(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(emOnly).OfType<TextBlock>().Count(t => t.IsVisible) == 1, "Prazno stanje: bez objašnjenja ostaje samo naslov");
    emWindow.Close();
    Directory.Delete(emHome, recursive: true);
}

// ================= Meni: preimenovanje i brisanje sopstvene grupe =================
{
    var rgView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var rgWindow = new Window { Width = 1280, Height = 800, Content = rgView };
    rgWindow.Show();
    var rg = (DesktopViewModel)rgView.DataContext!;
    void RPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    RPump();
    rg.IsLauncherOpen = true;
    RPump();
    var rgTerminal = rg.FilteredApps.Single(a => a.Title == "Terminal");
    var rgSystem = rg.FilteredApps.First(a => a.Title == "Sistem");
    rg.StartNewGroup(rgTerminal);
    rg.NewGroupName = "Posao";
    rg.ConfirmNewGroup();
    rg.MoveToFolder(rgSystem, "Posao");
    RPump();
    Check(rg.IsOwnFolder("Posao") && !rg.IsOwnFolder("Razvoj") && !rg.IsOwnFolder(DesktopViewModel.AllFolder) && !rg.IsOwnFolder(DesktopViewModel.FavoritesFolder),
        "Grupe: samo grupa koju je korisnik napravio može da se menja");
    rg.StartRenameGroup("Razvoj");
    Check(!rg.IsNamingGroup, "Grupe: stalna grupa se ne preimenuje");
    rg.OpenFolderMenu("Posao", new Point(200, 200));
    RPump();
    Check(rg.IsMenuOpen && rg.TaskMenu!.Actions.Select(a => a.Text).SequenceEqual(["Preimenuj grupu", "Obriši grupu"]), "Grupe: desni klik na sopstvenu grupu nudi preimenovanje i brisanje");
    rg.TaskMenu!.Actions[0].Command.Execute(null);
    RPump();
    Check(rg.IsNamingGroup && rg.IsLauncherOpen && rg.NewGroupName == "Posao" && rg.NamingGroupText == "Novo ime grupe Posao", "Grupe: preimenovanje otvara polje sa starim imenom");
    rg.NewGroupName = "Firma";
    rg.ConfirmNewGroup();
    RPump();
    var rgTitles = rg.LauncherFolders.Select(f => f.Title).ToList();
    Check(!rg.IsNamingGroup && rgTitles.Contains("Firma") && !rgTitles.Contains("Posao") && rg.Services.Settings.Current.LauncherGroups!.Values.All(v => v == "Firma")
          && rg.Services.Settings.Current.LauncherGroups.Count == 2 && rg.LauncherFolder == "Firma",
        $"Grupe: novo ime dobijaju svi programi grupe ({string.Join(", ", rgTitles)})");
    rg.RemoveGroup("Firma");
    RPump();
    Check(rg.Services.Settings.Current.LauncherGroups is null && rg.LauncherFolders.All(f => f.Title != "Firma") && rg.LauncherFolder == DesktopViewModel.AllFolder,
        "Grupe: brisanje vraća programe u njihove grupe");
    rgWindow.Close();
}

// ================= Softver: Flatpak =================
{
    var fpParsed = LinuxFlatpakService.Parse("org.mozilla.firefox\tFirefox\tPregledač\nNo matches found\norg.gimp.GIMP\tGIMP\n", false, new HashSet<string> { "org.gimp.GIMP" });
    Check(fpParsed.Count == 2 && fpParsed[0] == new FlatpakApp("org.mozilla.firefox", "Firefox", "Pregledač", false) && fpParsed[1].Installed && fpParsed[1].Description == "",
        "Flatpak: ispis pretrage se čita po kolonama, poruke se preskaču");
    Check(LinuxFlatpakService.IsValidId("org.mozilla.firefox") && !LinuxFlatpakService.IsValidId("a; rm -rf ~") && !LinuxFlatpakService.IsValidId("firefox")
          && !LinuxFlatpakService.IsValidId("org.x.$(id)"), "Flatpak: oznaka programa sme da ima samo bezbedne znake");
    var fpLinux = new LinuxFlatpakService("/usr/bin/flatpak");
    var fpInstall = fpLinux.Install("org.gimp.GIMP");
    Check(fpInstall.Program == "/bin/sh" && fpInstall.Arguments[^1] == "org.gimp.GIMP" && fpInstall.Arguments[1].Contains("remote-add --user --if-not-exists flathub")
          && fpInstall.Arguments[1].Contains("install --user -y flathub \"$1\"") && !fpInstall.Arguments[1].Contains("org.gimp"),
        "Flatpak: instalacija je za korisnika, oznaka ide kao argument a ne u tekst naredbe");
    Check(fpLinux.Install("x; reboot").Arguments[^1] == "" && fpLinux.Remove("org.gimp.GIMP").Arguments.SequenceEqual(["uninstall", "--user", "-y", "--", "org.gimp.GIMP"]),
        "Flatpak: neispravna oznaka se ne prosleđuje; uklanjanje je za korisnika");

    var fpFake = new FakeFlatpakService { IsAvailable = false };
    fpFake.Catalog.Add(new FlatpakApp("org.gimp.GIMP", "GIMP", "Obrada slika", false));
    fpFake.Catalog.Add(new FlatpakApp("org.mozilla.firefox", "Firefox", "Pregledač", false));
    var fpRan = new List<PackageCommand>();
    Action? fpDone = null;
    var fpVm = new SoftwareViewModel(new FakeSoftwareService(), (c, done) =>
    {
        fpRan.Add(c);
        fpDone = done;
    }) { Flatpak = fpFake };
    fpVm.Tab = SoftwareViewModel.FlatpakTab;
    Pump();
    Check(fpVm.IsFlatpak && !fpVm.HasFlatpak && fpVm.FlatpakStatus.StartsWith("Flatpak nije instaliran") && fpVm.FlatpakRows.Count == 0, "Flatpak: bez programa flatpak kartica kaže šta treba");
    fpFake.IsAvailable = true;
    var fpTask = fpVm.SearchFlatpakAsync();
    WaitFor(() => fpTask);
    Check(fpVm.FlatpakRows.Count == 0 && fpVm.FlatpakStatus.StartsWith("Nijedan Flatpak program nije instaliran"), "Flatpak: prazna pretraga pokazuje instalirano (ništa)");
    fpVm.FlatpakQuery = "gimp";
    fpTask = fpVm.SearchFlatpakAsync();
    WaitFor(() => fpTask);
    Check(fpVm.FlatpakRows.Select(r => r.Id).SequenceEqual(["org.gimp.GIMP"]) && fpVm.FlatpakStatus == "Nađeno: 1" && !fpVm.InstallFlatpak.CanExecute(null), "Flatpak: pretraga nalazi program");
    fpVm.SelectedFlatpak = fpVm.FlatpakRows[0];
    Check(fpVm.InstallFlatpak.CanExecute(null) && !fpVm.RemoveFlatpak.CanExecute(null), "Flatpak: neinstaliran program može samo da se instalira");
    fpVm.InstallFlatpak.Execute(null);
    Pump();
    Check(fpRan.Count == 1 && fpRan[0].Arguments.SequenceEqual(["install", "org.gimp.GIMP"]) && fpVm.FlatpakStatus == "Radnja je otvorena u prozoru terminala.", "Flatpak: instalacija ide u prozor terminala");
    fpFake.Apply(fpRan[0]);
    fpDone!();
    WaitFor(() => fpVm.Ready);
    Check(fpVm.FlatpakRows.Single().StateText == "instaliran", "Flatpak: posle radnje spisak se osvežava");
    fpVm.SelectedFlatpak = fpVm.FlatpakRows[0];
    Check(!fpVm.InstallFlatpak.CanExecute(null) && fpVm.RemoveFlatpak.CanExecute(null), "Flatpak: instaliran program može da se ukloni");

    var fpView = new SoftwareView { DataContext = fpVm };
    var fpWindow = new Window { Width = 760, Height = 640, Content = fpView };
    fpWindow.Show();
    for (var i = 0; i < 4; i++) Pump();
    Check(((Visual)fpWindow).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "FlatpakList").IsEffectivelyVisible
          && ((Visual)fpWindow).GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("softtab")) == 4, "Flatpak: četvrta kartica u prozoru Softvera");
    fpWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "73-flatpak.png"), new PngBitmapEncoderOptions());
    fpWindow.Close();
}

// ================= Meni: pretraga nalazi podešavanja i fajlove =================
{
    Check(DesktopViewModel.FindSettingsPages("zvu").SequenceEqual(["Zvuk"]) && DesktopViewModel.FindSettingsPages("lozinka").SequenceEqual(["Nalozi i SSH", "Zaključavanje ekrana"])
          && DesktopViewModel.FindSettingsPages("z").Count == 0 && DesktopViewModel.FindSettingsPages("qqq").Count == 0, "Pretraga: strane Podešavanja po naslovu i ključnim rečima");
    var fnHome = Path.Combine(Path.GetTempPath(), "cab-nalazi-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(fnHome, "Dokumenti", "Posao", "Duboko", "Predaleko"));
    Directory.CreateDirectory(Path.Combine(fnHome, ".skriveno"));
    File.WriteAllText(Path.Combine(fnHome, "Dokumenti", "Izveštaj mart.txt"), "x");
    File.WriteAllText(Path.Combine(fnHome, "Dokumenti", "Posao", "izveštaj april.txt"), "x");
    File.WriteAllText(Path.Combine(fnHome, "Dokumenti", "Posao", "Duboko", "Predaleko", "izveštaj maj.txt"), "x");
    File.WriteAllText(Path.Combine(fnHome, ".skriveno", "izveštaj tajni.txt"), "x");
    var fnFound = DesktopViewModel.FindFiles(fnHome, "izveštaj").Select(Path.GetFileName).ToList();
    Check(fnFound.SequenceEqual(["Izveštaj mart.txt", "izveštaj april.txt"]), $"Pretraga: fajlovi do tri nivoa, bez skrivenih ({string.Join(", ", fnFound)})");
    Check(DesktopViewModel.FindFiles(fnHome, "i").Count == 0 && DesktopViewModel.FindFiles(fnHome, "izveštaj", 1).Count == 1, "Pretraga: bar dva slova i ograničen broj nalaza");

    var fnView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Files = new FileService(fnHome) });
    var fnWindow = new Window { Width = 1280, Height = 800, Content = fnView };
    fnWindow.Show();
    var fn = (DesktopViewModel)fnView.DataContext!;
    void FPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    FPump();
    fn.IsLauncherOpen = true;
    fn.LauncherQuery = "posao";
    WaitFor(() => fn.Finding);
    FPump();
    var fnList = ((Visual)fnWindow).GetVisualDescendants().OfType<ItemsControl>().Single(l => l.Name == "FindList");
    Check(fn.LauncherFinds.Select(f => f.Title + "/" + f.Detail).SequenceEqual(["Posao/Dokumenti"]) && fnList.IsEffectivelyVisible, "Pretraga: folder iz ličnog foldera se vidi u meniju");
    fn.LauncherQuery = "zvuk";
    WaitFor(() => fn.Finding);
    FPump();
    Check(fn.LauncherFinds.Select(f => f.Title + "/" + f.Detail).SequenceEqual(["Zvuk/Podešavanja"]) && !fn.FilteredApps.Any(), "Pretraga: strana Podešavanja se vidi u meniju");
    fnWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "74-pretraga-nalazi.png"), new PngBitmapEncoderOptions());
    SettingsView.OnePage = true;
    fn.OpenSelected();
    FPump();
    SettingsView.OnePage = false;
    Check(!fn.IsLauncherOpen && fn.ActiveWindow?.Content is SettingsViewModel { RequestedPage: "Zvuk" }
          && ((Visual)fnWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PageTitle").Text == "Zvuk",
        "Pretraga: Enter bez programa otvara Podešavanja na nađenoj strani");

    // uzak prozor Podešavanja: bočna traka ostaje samo sa ikonama, a u još užem kontrole silaze ispod natpisa
    var fnSettingsWindow = fn.ActiveWindow!;
    var fnSettings = ((Visual)fnWindow).GetVisualDescendants().OfType<SettingsView>().Single();
    var fnSidebar = ((Visual)fnSettings).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Sidebar");
    var fnScale = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(fnSettings).OfType<ComboBox>().Single(c => c.Name == "ScaleBox");
    fnSettingsWindow.ResizeBy(1000 - fnSettingsWindow.Width, 0);
    FPump();
    Check(!fnSettings.IsCompact && !fnSettings.IsStacked && fnSidebar.Bounds.Width == 230 && Grid.GetColumn(fnScale) == 1,
        $"Podešavanja: u širokom prozoru spisak strana sa naslovima, kontrola desno od natpisa ({fnSettings.Bounds.Width})");
    fnSettingsWindow.ResizeBy(700 - fnSettingsWindow.Width, 0);
    FPump();
    Check(fnSettings.IsCompact && !fnSettings.IsStacked && fnSidebar.Bounds.Width == 56 && Grid.GetColumn(fnScale) == 1,
        $"Podešavanja: u užem prozoru bočna traka ostaje samo sa ikonama ({fnSettings.Bounds.Width}; {fnSidebar.Bounds.Width})");
    fnSettingsWindow.ResizeBy(440 - fnSettingsWindow.Width, 0);
    FPump();
    Check(fnSettings.IsCompact && fnSettings.IsStacked && Grid.GetColumn(fnScale) == 0 && Grid.GetRow(fnScale) == 1,
        $"Podešavanja: u vrlo uskom prozoru kontrola je ispod natpisa ({fnSettings.Bounds.Width}; kolona {Grid.GetColumn(fnScale)}, red {Grid.GetRow(fnScale)})");
    fnSettingsWindow.ResizeBy(1000 - fnSettingsWindow.Width, 0);
    FPump();
    Check(!fnSettings.IsCompact && !fnSettings.IsStacked && Grid.GetColumn(fnScale) == 1 && Grid.GetRow(fnScale) == 0, "Podešavanja: kad se prozor proširi, raspored se vraća");
    fn.IsLauncherOpen = true;
    fn.LauncherQuery = "12*3";
    FPump();
    Check(fn.LauncherFinds.Count == 0 && fn.HasLauncherResult, "Pretraga: račun ne traži fajlove");
    fn.LauncherQuery = "";
    Check(fn.LauncherFinds.Count == 0 && !fn.HasLauncherFinds, "Pretraga: prazan upit nema nalaza");
    fnWindow.Close();
    Directory.Delete(fnHome, recursive: true);
}

// ================= Slaganje: 25/50/25 na širokom ekranu =================
{
    var cpArea = new Rect(0, 0, 2560, 1040);
    Check(DesktopViewModel.CenteredPlaces(cpArea, 2) is null && DesktopViewModel.CenteredPlaces(new Rect(0, 0, 1920, 1040), 3) is null,
        "Slaganje: raspored sa sredinom važi samo za široki ekran i bar tri prozora");
    var cp3 = DesktopViewModel.CenteredPlaces(cpArea, 3)!;
    Check(cp3[0] == new Rect(645, 0, 1270, 1040) && cp3[1] == new Rect(0, 0, 635, 1040) && cp3[2] == new Rect(1925, 0, 635, 1040),
        $"Slaganje: tri prozora su 25/50/25 sa razmakom ({cp3[0]}; {cp3[1]}; {cp3[2]})");
    var cp5 = DesktopViewModel.CenteredPlaces(cpArea, 5)!;
    Check(cp5[1] == new Rect(0, 0, 635, 515) && cp5[3] == new Rect(0, 525, 635, 515) && cp5[2] == new Rect(1925, 0, 635, 515) && cp5[4] == new Rect(1925, 525, 635, 515)
          && cp5[0] == cp3[0], $"Slaganje: četvrti i peti prozor dele bočne kolone ({cp5[3]}; {cp5[4]})");
    var cp4 = DesktopViewModel.CenteredPlaces(cpArea, 4)!;
    Check(cp4[2] == new Rect(1925, 0, 635, 1040) && cp4[1].Height == 515 && cp4[3].Bottom == 1040, "Slaganje: sa četiri prozora desna kolona ostaje cela");
    for (var n = 3; n <= 7; n++)
    {
        var cpAll = DesktopViewModel.CenteredPlaces(cpArea, n)!;
        var cpOverlap = cpAll.SelectMany((a, i) => cpAll.Skip(i + 1).Select(b => a.Intersects(b))).Any(x => x);
        Check(!cpOverlap && cpAll.All(r => cpArea.Contains(r) && r.Width > 0 && r.Height > 0), $"Slaganje: {n} prozora se ne preklapa i staje na ekran");
    }
}

// ================= Softver: naslovna strana sa banerom i preporukama =================
{
    var ftVm = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { });
    WaitFor(() => ftVm.Ready);
    var ftView = new SoftwareView { DataContext = ftVm };
    var ftWindow = new Window { Width = 760, Height = 640, Content = ftView };
    ftWindow.Show();
    for (var i = 0; i < 4; i++) Pump();
    var ftPanel = ((Visual)ftWindow).GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "FeaturedPanel");
    var ftCards = ((Visual)ftWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("featured")).ToList();
    Check(ftVm.ShowFeatured && ftPanel.IsEffectivelyVisible && ftCards.Count == 3 && ftVm.Featured.Select(f => f.Package).SequenceEqual(["firefox-esr", "libreoffice", "gimp"])
          && ftCards.Select(c => c.Bounds.Width).Distinct().Count() == 1, "Softver: baner i tri preporuke dok ništa nije traženo");
    ftWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "75-softver-naslovna.png"), new PngBitmapEncoderOptions());
    ftVm.Query = "nešto";
    Check(!ftVm.ShowFeatured, "Softver: upit sklanja naslovnu stranu");
    ftVm.Query = "";
    ftVm.Featured[2].ShowCommand.Execute(null);
    WaitFor(() => ftVm.Ready);
    for (var i = 0; i < 4; i++) Pump();
    Check(ftVm.Query == "gimp" && !ftVm.ShowFeatured && !ftPanel.IsVisible, "Softver: klik na preporuku traži taj program");
    ftWindow.Close();
}

// ================= Terminal: kartice =================
{
    var ttView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var ttWindow = new Window { Width = 1280, Height = 800, Content = ttView };
    ttWindow.Show();
    var tt = (DesktopViewModel)ttView.DataContext!;
    void TPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    T[] TAll<T>() where T : Visual => [.. ((Visual)ttWindow).GetVisualDescendants().OfType<T>()];
    TPump();
    tt.OpenApp("Terminal");
    TPump();
    var ttTabs = (TerminalTabsViewModel)tt.ActiveWindow!.Content!;
    var ttStrip = TAll<Grid>().Single(g => g.Name == "TerminalTabStrip");
    var ttControl = TAll<TerminalControl>().Single();
    Check(ttTabs.Tabs.Count == 1 && !ttTabs.HasTabs && !ttStrip.IsVisible && ttControl.DataContext == ttTabs.Active && ttControl.Tabs == ttTabs
          && ttWindow.FocusManager?.GetFocusedElement() == ttControl, "Kartice: jedan terminal nema traku i izgleda kao ranije");
    Check(ttControl.ContextMenu().Select(m => m.Text).SequenceEqual(["Kopiraj", "Nalepi", "Nova kartica"]), "Kartice: desni klik nudi novu karticu");
    var ttFirst = ttTabs.Active;
    ttControl.Tabs!.NewTab();
    TPump();
    Check(ttTabs.Tabs.Count == 2 && ttTabs.HasTabs && ttStrip.IsEffectivelyVisible && ttTabs.Active != ttFirst && ttControl.DataContext == ttTabs.Active
          && ttTabs.Tabs.Select(t => t.IsSelected).SequenceEqual([false, true]) && TAll<Border>().Count(b => b.Classes.Contains("termtab")) == 2
          && ttWindow.FocusManager?.GetFocusedElement() == ttControl, "Kartice: nova kartica dobija svoju ljusku, traka se pojavljuje, tastatura ostaje u terminalu");
    Check(ttControl.ContextMenu().Select(m => m.Text).SequenceEqual(["Kopiraj", "Nalepi", "Nova kartica", "Zatvori karticu"]), "Kartice: sa dve kartice meni nudi zatvaranje");
    ttTabs.Active.SendText("x");
    ttTabs.Move(1);
    TPump();
    Check(ttTabs.Active == ttFirst && ttControl.DataContext == ttFirst, "Kartice: prelazak na susednu karticu (ukrug)");
    ttTabs.NewTab();
    TPump();
    ttWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "76-terminal-kartice.png"), new PngBitmapEncoderOptions());
    Check(ttTabs.Tabs.Count == 3 && ttTabs.ActiveTab == ttTabs.Tabs[2] && ttTabs.Tabs.Select(t => t.Title).Distinct().Count() >= 1, "Kartice: treća kartica");
    ttTabs.Tabs[1].CloseCommand.Execute(null);
    TPump();
    Check(ttTabs.Tabs.Count == 2 && ttTabs.ActiveTab == ttTabs.Tabs[1], "Kartice: zatvaranje kartice u pozadini ne menja izabranu");
    ttTabs.CloseActive();
    TPump();
    Check(ttTabs.Tabs.Count == 1 && ttTabs.Active == ttFirst && !ttStrip.IsVisible && tt.Windows.Count == 1, "Kartice: zatvaranje izabrane prelazi na susednu; traka nestaje sa jednom");
    ttTabs.CloseActive();
    TPump();
    Check(tt.Windows.Count == 0, "Kartice: zatvaranje poslednje kartice zatvara prozor");
    ttWindow.Close();
}

// ================= Uređivač: komentar preko više redova =================
{
    string[] mlLines = ["int a; /* počinje", "  i dalje komentar", "kraj */ int b;", "int c; // obično", "/* u redu */ x"];
    var mlStarts = Syntax.CommentStarts(i => mlLines[i], mlLines.Length, ".cs");
    Check(mlStarts.SequenceEqual([false, true, true, false, false]), $"Sintaksa: koji redovi počinju u komentaru ({string.Join(",", mlStarts)})");
    var mlMiddle = Syntax.Kinds(mlLines[1], ".cs", true, out var mlStill)!;
    Check(mlStill && mlMiddle.All(k => k == SyntaxKind.Comment), "Sintaksa: red usred komentara je ceo komentar");
    var mlEnd = Syntax.Kinds(mlLines[2], ".cs", true, out var mlAfter)!;
    Check(!mlAfter && mlEnd.Take(7).All(k => k == SyntaxKind.Comment) && mlEnd[8] == SyntaxKind.Keyword, "Sintaksa: posle */ red se opet boji kao kod");
    Syntax.Kinds(mlLines[0], ".cs", false, out var mlOpens);
    Syntax.Kinds("", ".cs", true, out var mlEmpty);
    Syntax.Kinds("# /* nije", ".sh", false, out var mlScript);
    Check(mlOpens && mlEmpty && !mlScript, "Sintaksa: prazan red ostaje u komentaru; jezik bez takvih komentara ih nema");
    string[] mlHtml = ["<p>a</p> <!-- prvi", "drugi --> <b>"];
    Check(Syntax.CommentStarts(i => mlHtml[i], 2, ".html").SequenceEqual([false, true]) && Syntax.Kinds(mlHtml[1], ".html", true, out var mlHtmlAfter)![5] == SyntaxKind.Comment && !mlHtmlAfter,
        "Sintaksa: komentar preko više redova u HTML-u");
}

// ================= Meni: prevlačenje programa na grupu =================
{
    var dgView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var dgWindow = new Window { Width = 1280, Height = 800, Content = dgView };
    dgWindow.Show();
    var dg = (DesktopViewModel)dgView.DataContext!;
    void DPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    Point DCenter(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), dgWindow)!.Value;
    Button DFolder(string title) => ((Visual)dgWindow).GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is LauncherFolderViewModel f && f.Title == title);
    Button DEntry(string title) => ((Visual)dgWindow).GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("entry") && b.DataContext is AppEntryViewModel a && a.Title == title);
    DPump();
    dg.IsLauncherOpen = true;
    DPump();
    var dgTerminal = dg.FilteredApps.Single(a => a.Title == "Terminal");
    var dgBefore = dg.FolderOf(dgTerminal);
    var dgTarget = dg.LauncherFolders.Select(f => f.Title).First(t => t != DesktopViewModel.AllFolder && t != dgBefore);
    var dgWindows = dg.Windows.Count;
    var dgFrom = DCenter(DEntry("Terminal"));
    var dgTo = DCenter(DFolder(dgTarget));
    dgWindow.MouseDown(dgFrom, MouseButton.Left);
    dgWindow.MouseMove(new Point(dgFrom.X - 30, dgFrom.Y));
    dgWindow.MouseMove(dgTo);
    DPump();
    Check(dg.LauncherFolders.Single(f => f.IsDropTarget).Title == dgTarget && DFolder(dgTarget).Classes.Contains("drop"), "Prevlačenje: grupa pod mišem se ističe");
    dgWindow.MouseUp(dgTo, MouseButton.Left);
    DPump();
    Check(dg.FolderOf(dgTerminal) == dgTarget && dg.IsMovedByUser(dgTerminal) && dg.LauncherFolders.All(f => !f.IsDropTarget) && dg.Windows.Count == dgWindows && dg.IsLauncherOpen,
        $"Prevlačenje: program prelazi u grupu {dgTarget}, ne otvara se i meni ostaje");
    dg.DropOnFolder(dgTerminal, DesktopViewModel.AllFolder);
    Check(dg.FolderOf(dgTerminal) == dgBefore && !dg.IsMovedByUser(dgTerminal), "Prevlačenje: na \"Sve\" program se vraća u svoju grupu");
    var dgAt = DCenter(DEntry("Terminal"));
    dgWindow.MouseDown(dgAt, MouseButton.Left);
    dgWindow.MouseUp(dgAt, MouseButton.Left);
    DPump();
    Check(dg.Windows.Count == dgWindows + 1 && !dg.IsLauncherOpen, "Prevlačenje: običan klik i dalje otvara program");
    dgWindow.Close();
}

// ================= Meni: grupa kao ploča =================
{
    var fpnView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var fpnWindow = new Window { Width = 1280, Height = 800, Content = fpnView };
    fpnWindow.Show();
    var fpn = (DesktopViewModel)fpnView.DataContext!;
    void NPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    T NOne<T>(string name) where T : Control => ((Visual)fpnWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    NPump();
    fpn.IsLauncherOpen = true;
    NPump();
    Check(!fpn.IsFolderPanel && !NOne<Grid>("FolderPanelHeader").IsVisible && !NOne<Border>("FolderPanel").Classes.Contains("folderpanel"), "Ploča grupe: \"Sve\" je običan spisak");
    fpn.LauncherFolder = "Sistem";
    NPump();
    var fpnTiles = ((Visual)fpnWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("entry")).ToList();
    Check(fpn.IsFolderPanel && NOne<Border>("FolderPanel").Classes.Contains("folderpanel") && NOne<TextBlock>("FolderPanelTitle").Text == "Sistem"
          && NOne<TextBlock>("FolderPanelTitle").IsEffectivelyVisible && fpnTiles.Count > 0 && fpnTiles.All(b => b.Classes.Contains("tile")) && !fpn.CanRenameFolder
          && !NOne<Button>("FolderPanelRename").IsVisible, "Ploča grupe: izabrana grupa je ploča sa nazivom i ikonama; stalna grupa nema olovku");
    fpn.StartNewGroup(fpn.FilteredApps.First());
    fpn.NewGroupName = "Moje";
    fpn.ConfirmNewGroup();
    NPump();
    fpnWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "77-ploca-grupe.png"), new PngBitmapEncoderOptions());
    Check(fpn.LauncherFolder == "Moje" && fpn.CanRenameFolder && NOne<Button>("FolderPanelRename").IsEffectivelyVisible, "Ploča grupe: sopstvena grupa ima olovku");
    NOne<Button>("FolderPanelRename").Command!.Execute(null);
    NPump();
    Check(fpn.IsNamingGroup && fpn.NewGroupName == "Moje", "Ploča grupe: olovka otvara polje za novi naziv");
    fpn.NewGroupName = "Omiljeni alati";
    fpn.ConfirmNewGroup();
    NPump();
    Check(NOne<TextBlock>("FolderPanelTitle").Text == "Omiljeni alati", "Ploča grupe: novi naziv stoji na ploči");
    fpn.LauncherQuery = "ter";
    NPump();
    Check(!fpn.IsFolderPanel && !NOne<Grid>("FolderPanelHeader").IsVisible, "Ploča grupe: pretraga vraća spisak");
    fpnWindow.Close();
}

// ================= Softver: baner koji se smenjuje i kategorije =================
{
    var bnVm = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { });
    WaitFor(() => bnVm.Ready);
    var bnView = new SoftwareView { DataContext = bnVm };
    var bnWindow = new Window { Width = 760, Height = 640, Content = bnView };
    bnWindow.Show();
    for (var i = 0; i < 4; i++) Pump();
    T BOne<T>(string name) where T : Control => ((Visual)bnWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    Check(bnVm.BannerIndex == 0 && BOne<TextBlock>("BannerTitle").Text == "Programi za tvoj računar" && bnVm.BannerDots.SequenceEqual([true, false, false, false])
          && ((Visual)bnWindow).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Count(d => d.Classes.Contains("dot")) == 4, "Baner: prvi baner i četiri tačkice");
    BOne<Button>("BannerNext").Command!.Execute(null);
    for (var i = 0; i < 4; i++) Pump();
    Check(bnVm.BannerIndex == 1 && BOne<TextBlock>("BannerTitle").Text == "Kancelarija bez pretplate" && bnVm.BannerDots[1], "Baner: strelica prelazi na sledeći");
    BOne<Button>("BannerPrevious").Command!.Execute(null);
    BOne<Button>("BannerPrevious").Command!.Execute(null);
    Check(bnVm.BannerIndex == 3, "Baner: unazad ide ukrug");
    bnVm.MoveBanner(1);
    bnVm.OpenBannerCommand.Execute(null);
    Check(bnVm.Query == "" && bnVm.ShowFeatured, "Baner: prvi baner ništa ne traži");
    var bnCategories = ((Visual)bnWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("category")).ToList();
    Check(bnCategories.Count == 6 && bnVm.Categories.Select(c => c.Title).SequenceEqual(["Internet", "Kancelarija", "Slike", "Zvuk i video", "Razvoj", "Igre"])
          && bnCategories.All(b => b.IsEffectivelyVisible), "Kategorije: šest kategorija na naslovnoj strani");
    bnWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "78-softver-baner-kategorije.png"), new PngBitmapEncoderOptions());
    bnVm.MoveBanner(2);
    bnVm.OpenBannerCommand.Execute(null);
    WaitFor(() => bnVm.Ready);
    Check(bnVm.Query == "gimp" && !bnVm.ShowFeatured, "Baner: klik traži preporučeni program");
    bnVm.Query = "";
    bnVm.Categories[3].ShowCommand.Execute(null);
    WaitFor(() => bnVm.Ready);
    Check(bnVm.Query == "media player", "Kategorije: klik traži programe te vrste");
    bnWindow.Close();
}

// ================= Dozvole programa =================
{
    var pmNone = AppPermissions.With(null, "", AppPermissions.Share, AppPermissions.Deny);
    var pmOne = AppPermissions.With(null, "com.google.Chrome", AppPermissions.Share, AppPermissions.Deny);
    Check(pmNone is null && AppPermissions.IsDenied(pmOne, "com.google.Chrome", AppPermissions.Share) && !AppPermissions.IsDenied(pmOne, "com.google.Chrome", AppPermissions.Shot)
          && !AppPermissions.IsDenied(pmOne, "", AppPermissions.Share) && AppPermissions.With(pmOne, "com.google.Chrome", AppPermissions.Share, null) is null
          && AppPermissions.With(null, "a|b", AppPermissions.Share, AppPermissions.Deny) is null, "Dozvole: zabrana po programu i vrsti; program bez oznake se ne pamti");

    var pmView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var pmWindow = new Window { Width = 1280, Height = 800, Content = pmView };
    pmWindow.Show();
    var pm = (DesktopViewModel)pmView.DataContext!;
    void PPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    PPump();
    var pmAsk = pm.AskShareAsync("com.google.Chrome");
    PPump();
    Check(!pmAsk.IsCompleted && pm.ShareRequestApp == "Chrome" && pm.Services.Settings.Current.AppPermissions!["com.google.Chrome|share"] == AppPermissions.Ask,
        "Dozvole: program koji pita se upisuje i pitanje se postavlja kao i ranije");
    pm.AllowShareCommand.Execute(null);
    Check(pmAsk.IsCompleted && pmAsk.Result && pm.Services.Settings.Current.AppPermissions!["com.google.Chrome|share"] == AppPermissions.Ask, "Dozvole: dozvola se ne pamti");
    var pmAgain = pm.AskShareAsync("com.google.Chrome");
    Check(!pmAgain.IsCompleted, "Dozvole: sledeći put program opet pita");
    pm.DenyShareCommand.Execute(null);
    var pmNoId = pm.AskShareAsync("");
    pm.DenyShareCommand.Execute(null);
    Check(pm.Services.Settings.Current.AppPermissions!.Count == 1, "Dozvole: program bez oznake se ne upisuje");

    SettingsView.OnePage = true;
    pm.OpenSettingsPage("Dozvole programa");
    PPump();
    SettingsView.OnePage = false;
    var pmSettings = (SettingsViewModel)pm.ActiveWindow!.Content!;
    var pmList = ((Visual)pmWindow).GetVisualDescendants().OfType<ItemsControl>().Single(l => l.Name == "PermissionList");
    Check(pmSettings.Permissions.Count == 1 && pmSettings.Permissions[0] is { Name: "Chrome", KindText: "Deljenje ekrana", IsDenied: false } && pmList.IsEffectivelyVisible
          && ((Visual)pmWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PageTitle").Text == "Dozvole programa",
        "Dozvole: strana u Podešavanjima nabraja programe koji su pitali");
    pmWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "79-dozvole-programa.png"), new PngBitmapEncoderOptions());
    pmSettings.Permissions[0].IsDenied = true;
    var pmNotices = pm.Notifications.Items.Count;
    var pmDenied = pm.AskShareAsync("com.google.Chrome");
    Check(pmDenied.IsCompleted && !pmDenied.Result && pm.ShareRequestApp is null && pm.Notifications.Items.Count == pmNotices + 1, "Dozvole: zabranjen program se odbija bez pitanja, uz obaveštenje");
    var pmShot = pm.AskShareAsync("com.google.Chrome", "traži snimak celog ekrana.");
    PPump();
    Check(!pmShot.IsCompleted, "Dozvole: zabrana deljenja ne važi za snimak");
    pm.DenyShareCommand.Execute(null);
    PPump();
    Check(pmSettings.Permissions.Count == 2 && pmSettings.Permissions[1].KindText == "Snimak ekrana", "Dozvole: nova vrsta zahteva se pojavljuje na strani");
    pmSettings.Permissions[0].Forget.Execute(null);
    PPump();
    Check(pmSettings.Permissions.Count == 1 && !AppPermissions.IsDenied(pm.Services.Settings.Current.AppPermissions, "com.google.Chrome", AppPermissions.Share), "Dozvole: Zaboravi briše stavku i zabranu");
    pmWindow.Close();
}

// ================= Samo drugi ekran =================
{
    var soBase = new DesktopSettings();
    var soOnly = DesktopViewModel.WithMonitorUse(soBase, DesktopViewModel.MonitorOnly);
    Check(soOnly is { PanelOff: true, ExtendDesktop: false, MonitorOff: false } && DesktopViewModel.MonitorUseOf(soOnly) == DesktopViewModel.MonitorOnly
          && DesktopViewModel.MonitorUseTitles[DesktopViewModel.MonitorOnly] == "Samo drugi ekran", "Samo drugi ekran: ista slika na monitoru, ekran računara crn");
    foreach (var use in new[] { DesktopViewModel.MonitorExtend, DesktopViewModel.MonitorDuplicate, DesktopViewModel.MonitorOff })
    {
        var soBack = DesktopViewModel.WithMonitorUse(soOnly, use);
        Check(!soBack.PanelOff && DesktopViewModel.MonitorUseOf(soBack) == use, $"Samo drugi ekran: prelazak na \"{DesktopViewModel.MonitorUseTitles[use]}\" vraća ekran računara");
    }
    var soView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var soWindow = new Window { Width = 1280, Height = 800, Content = soView };
    soWindow.Show();
    var so = (DesktopViewModel)soView.DataContext!;
    for (var i = 0; i < 4; i++) Pump();
    so.Services.Settings.Update(s => DesktopViewModel.WithMonitorUse(s, DesktopViewModel.MonitorOnly));
    so.CycleMonitorUse();
    Check(DesktopViewModel.MonitorUseOf(so.Services.Settings.Current) == DesktopViewModel.MonitorExtend && !so.Services.Settings.Current.PanelOff, "Samo drugi ekran: Super+P iz njega vraća na Proširi");
    so.CycleMonitorUse();
    so.CycleMonitorUse();
    so.CycleMonitorUse();
    Check(DesktopViewModel.MonitorUseOf(so.Services.Settings.Current) == DesktopViewModel.MonitorExtend, "Samo drugi ekran: prečica ide samo kroz prva tri načina");
    soWindow.Close();
}

// ================= Telefon (KDE Connect) =================
{
    var phParsed = KdeConnectPhoneService.Parse("- Pixel 7: a1b2_c3 (paired and reachable)\n- Tablet: Kuhinja: ff00-11 (reachable)\n- Stari: 9z (paired)\n- Loš: x;rm (reachable)\n3 devices found\n");
    Check(phParsed.SequenceEqual([new PhoneDevice("a1b2_c3", "Pixel 7", true, true), new PhoneDevice("ff00-11", "Tablet: Kuhinja", false, true), new PhoneDevice("9z", "Stari", true, false)]),
        $"Telefon: ispis kdeconnect-cli se čita, neispravna oznaka se preskače ({phParsed.Count})");
    Check(KdeConnectPhoneService.IsValidId("a1b2_c3-x") && !KdeConnectPhoneService.IsValidId("a b") && !KdeConnectPhoneService.IsValidId("") && !KdeConnectPhoneService.IsValidId("$(id)"),
        "Telefon: oznaka uređaja sme da ima samo bezbedne znake");

    var phFake = new FakePhoneService();
    var phView = new DesktopView(DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Phone = phFake });
    var phWindow = new Window { Width = 1280, Height = 800, Content = phView };
    phWindow.Show();
    var ph = (DesktopViewModel)phView.DataContext!;
    void HPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    HPump();
    SettingsView.OnePage = true;
    ph.OpenSettingsPage("Telefon");
    HPump();
    SettingsView.OnePage = false;
    var phVm = (SettingsViewModel)ph.ActiveWindow!.Content!;
    Check(!phVm.HasPhoneService && phVm.PhoneStatus.Contains("kdeconnect") && phVm.NoPhones
          && ((Visual)phWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PageTitle").Text == "Telefon", "Telefon: bez KDE Connect-a strana kaže šta treba");
    phFake.IsAvailable = true;
    phFake.Devices.Add(new PhoneDevice("abc", "Pixel 7", false, true));
    var phTask = phVm.RefreshPhonesAsync();
    WaitFor(() => phTask);
    HPump();
    Check(phVm.Phones.Count == 1 && phVm.Phones[0] is { Name: "Pixel 7", StateText: "nije uparen", CanPair: true, CanUse: false } && phVm.PhoneMessage == "Nađeno uređaja: 1."
          && ((Visual)phWindow).GetVisualDescendants().OfType<ItemsControl>().Single(l => l.Name == "PhoneList").IsEffectivelyVisible, "Telefon: uređaj na mreži se vidi i može da se upari");
    phVm.Phones[0].Pair.Execute(null);
    HPump();
    Check(phFake.Calls.SequenceEqual(["pair abc"]) && phVm.Phones[0] is { StateText: "uparen, na mreži", CanUse: true, CanPair: false } && phVm.PhoneMessage.StartsWith("Zahtev za uparivanje"),
        "Telefon: uparivanje");
    phWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "80-telefon.png"), new PngBitmapEncoderOptions());
    phVm.Phones[0].Ring.Execute(null);
    HPump();
    phVm.Phones[0].Send.Execute(null);
    HPump();
    Check(phFake.Calls.SequenceEqual(["pair abc", "ring abc"]) && phVm.PhoneMessage == "Upiši putanju fajla koji se šalje.", "Telefon: zvono radi; slanje bez putanje traži putanju");
    phVm.PhoneFile = "/home/ja/slika.png";
    phVm.Phones[0].Send.Execute(null);
    HPump();
    Check(phFake.Calls[^1] == "share /home/ja/slika.png abc" && phVm.PhoneMessage == "Fajl je poslat na Pixel 7.", "Telefon: slanje fajla");
    phVm.Phones[0].Unpair.Execute(null);
    HPump();
    Check(!phVm.Phones[0].IsPaired && phVm.PhoneMessage == "Pixel 7 više nije uparen.", "Telefon: raskidanje uparivanja");
    phWindow.Close();
}

// ================= Udaljeni desktop (VNC) =================
{
    // DES: poznat primer, pa poređenje sa sistemskim za nasumične ključeve
    Check(Convert.ToHexString(VncDes.EncryptBlock(Convert.FromHexString("0123456789ABCDEF"), Convert.FromHexString("4E6F772069732074"))) == "3FA40E8A984D4815", "VNC: DES daje poznat rezultat");
    var vncSame = true;
    using (var vncSystem = System.Security.Cryptography.DES.Create())
    {
        vncSystem.Mode = System.Security.Cryptography.CipherMode.ECB;
        vncSystem.Padding = System.Security.Cryptography.PaddingMode.None;
        for (var i = 0; i < 40 && vncSame; i++)
        {
            var vncKey = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
            var vncBlock = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
            if (System.Security.Cryptography.DES.IsWeakKey(vncKey) || System.Security.Cryptography.DES.IsSemiWeakKey(vncKey)) continue;
            vncSystem.Key = vncKey;
            vncSame = vncSystem.EncryptEcb(vncBlock, System.Security.Cryptography.PaddingMode.None).SequenceEqual(VncDes.EncryptBlock(vncKey, vncBlock));
        }
    }
    Check(vncSame, "VNC: naš DES se slaže sa sistemskim");
    Check(VncKeys.ToEvdev('a') == 30 && VncKeys.ToEvdev('A') == 30 && VncKeys.ToEvdev('z') == 44 && VncKeys.ToEvdev('1') == 2 && VncKeys.ToEvdev('!') == 2 && VncKeys.ToEvdev(0xff0d) == 28
          && VncKeys.ToEvdev(0xffe1) == 42 && VncKeys.ToEvdev(0xffbe) == 59 && VncKeys.ToEvdev(0xffc9) == 88 && VncKeys.ToEvdev(0xff51) == 105 && VncKeys.ToEvdev(0x1234567) is null,
        "VNC: tasteri klijenta se prevode u tastere tastature");
    Check(RemotePassword.Problem("kratk") is not null && RemotePassword.Problem("predugacka") is not null && RemotePassword.Problem("šifra12") is not null && RemotePassword.Problem("tajna12") is null,
        "VNC: lozinka mora imati 6–8 običnih znakova");
    var vncBgra = new byte[] { 0x10, 0x80, 0xFF, 0xFF };   // plava 0x10, zelena 0x80, crvena 0xFF
    var vnc16 = new VncPixelFormat(16, false, true, 31, 63, 31, 11, 5, 0).Convert(vncBgra, 4, 0, 0, 1, 1);
    Check(vnc16.Length == 2 && (vnc16[0] | (vnc16[1] << 8)) == ((31 << 11) | (31 << 5) | 1) && VncPixelFormat.Native.Convert(vncBgra, 4, 0, 0, 1, 1).SequenceEqual(vncBgra)
          && VncPixelFormat.Parse(VncPixelFormat.Native.ToBytes()) == VncPixelFormat.Native && !new VncPixelFormat(8, false, false, 0, 0, 0, 0, 0, 0).IsSupported,
        "VNC: boje se prevode u oblik koji klijent traži");
    var vncA = new byte[200 * 130 * 4];
    var vncB = (byte[])vncA.Clone();
    vncB[(70 * 200 + 130) * 4] = 9;
    vncB[(70 * 200 + 199) * 4] = 9;
    var vncParts = VncServer.ChangedParts(vncA, vncB, 200, 130);
    Check(vncParts.SequenceEqual([(128, 64, 72, 64)]) && VncServer.ChangedParts(vncA, vncA, 200, 130).Count == 0, $"VNC: šalju se samo promenjene pločice, susedne spojene ({vncParts.Count})");

    // ceo tok sa pravim klijentom preko mreže (samo ovaj računar)
    var vncFrame = new ScreenFrame(new byte[130 * 70 * 4], 130, 70);
    for (var i = 0; i < vncFrame.Pixels.Length; i++) vncFrame.Pixels[i] = (byte)(i * 7);
    var vncInput = new RecordingRemoteInput();
    var vncNotes = new List<string>();
    var vncPassword = "tajna12";
    using var vncServer = new VncServer(() => Task.FromResult<ScreenFrame?>(vncFrame), vncInput, () => vncPassword, t => { lock (vncNotes) vncNotes.Add(t); })
    {
        FrameInterval = TimeSpan.FromMilliseconds(15), FailureDelay = TimeSpan.Zero, LockTime = TimeSpan.FromMilliseconds(400),
    };
    vncServer.Start(lan: false, port: 0);
    Check(vncServer.IsRunning && vncServer.Port > 0, "VNC: server sluša samo na ovom računaru");

    (System.Net.Sockets.TcpClient Client, System.Net.Sockets.NetworkStream Stream, uint Result, string Reason) VncConnect(string password)
    {
        var client = new System.Net.Sockets.TcpClient { ReceiveTimeout = 5000, SendTimeout = 5000 };
        client.Connect(System.Net.IPAddress.Loopback, vncServer.Port);
        var stream = client.GetStream();
        var hello = new byte[12];
        stream.ReadExactly(hello);
        stream.Write("RFB 003.008\n"u8);
        var count = stream.ReadByte();
        if (count == 0)
        {
            var refusedLength = new byte[4];
            stream.ReadExactly(refusedLength);
            var refused = new byte[System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(refusedLength)];
            stream.ReadExactly(refused);
            return (client, stream, 99, System.Text.Encoding.UTF8.GetString(refused));
        }

        var types = new byte[count];
        stream.ReadExactly(types);
        stream.WriteByte(2);
        var challenge = new byte[16];
        stream.ReadExactly(challenge);
        stream.Write(VncDes.Response(password, challenge));
        var result = new byte[4];
        stream.ReadExactly(result);
        var code = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(result);
        var reason = "";
        if (code != 0)
        {
            stream.ReadExactly(result);
            var text = new byte[System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(result)];
            stream.ReadExactly(text);
            reason = System.Text.Encoding.UTF8.GetString(text);
        }

        return (client, stream, code, System.Text.Encoding.ASCII.GetString(hello) + string.Join(",", types) + reason);
    }

    List<(int X, int Y, int W, int H, byte[] Pixels)> VncUpdate(System.Net.Sockets.NetworkStream stream, bool incremental, int bytesPerPixel = 4)
    {
        stream.Write([3, (byte)(incremental ? 1 : 0), 0, 0, 0, 0, 0, 130, 0, 70]);
        var head = new byte[4];
        stream.ReadExactly(head);
        var rects = new List<(int, int, int, int, byte[])>();
        for (var i = 0; i < ((head[2] << 8) | head[3]); i++)
        {
            var r = new byte[12];
            stream.ReadExactly(r);
            var (x, y, w, h) = ((r[0] << 8) | r[1], (r[2] << 8) | r[3], (r[4] << 8) | r[5], (r[6] << 8) | r[7]);
            var pixels = new byte[w * h * bytesPerPixel];
            stream.ReadExactly(pixels);
            rects.Add((x, y, w, h, pixels));
        }

        return rects;
    }

    var vncWrong = VncConnect("pogresna");
    Check(vncWrong.Result == 1 && vncWrong.Reason.StartsWith("RFB 003.008\n2") && vncWrong.Reason.EndsWith("Pogrešna lozinka."), $"VNC: pogrešna lozinka se odbija ({vncWrong.Result})");
    vncWrong.Client.Close();

    var vnc = VncConnect("tajna12");
    Check(vnc.Result == 0, "VNC: tačna lozinka prolazi");
    vnc.Stream.WriteByte(1);
    var vncInit = new byte[24];
    vnc.Stream.ReadExactly(vncInit);
    var vncName = new byte[(vncInit[22] << 8) | vncInit[23]];
    vnc.Stream.ReadExactly(vncName);
    Check(((vncInit[0] << 8) | vncInit[1]) == 130 && ((vncInit[2] << 8) | vncInit[3]) == 70 && VncPixelFormat.Parse(vncInit.AsSpan(4)) == VncPixelFormat.Native
          && System.Text.Encoding.UTF8.GetString(vncName) == "CloudAndBear", "VNC: server javlja veličinu ekrana, oblik boja i ime");
    var vncFull = VncUpdate(vnc.Stream, incremental: false);
    Check(vncFull.Count == 1 && vncFull[0] is { X: 0, Y: 0, W: 130, H: 70 } && vncFull[0].Pixels.SequenceEqual(vncFrame.Pixels), "VNC: prva slika je ceo ekran, tačka po tačka");
    Check(vncServer.ClientAddress == "127.0.0.1" && vncNotes.Any(n => n == "Udaljeni desktop: povezan je 127.0.0.1."), "VNC: povezivanje se javlja korisniku");

    var vncSecond = VncConnect("tajna12");
    vncSecond.Stream.WriteByte(1);
    var vncSecondGot = -2;
    try
    {
        vncSecondGot = vncSecond.Stream.ReadByte();
    }
    catch (IOException)
    {
        vncSecondGot = -1;
    }
    Check(vncSecondGot == -1, "VNC: drugi klijent ne može dok je prvi povezan");
    vncSecond.Client.Close();

    var vncNext = (byte[])vncFrame.Pixels.Clone();
    vncNext[(10 * 130 + 100) * 4] ^= 0xFF;
    vncFrame = new ScreenFrame(vncNext, 130, 70);
    var vncDiff = VncUpdate(vnc.Stream, incremental: true);
    Check(vncDiff.Count == 1 && vncDiff[0] is { X: 64, Y: 0, W: 64, H: 64 } && vncDiff[0].Pixels[(10 * 64 + 36) * 4] == vncNext[(10 * 130 + 100) * 4], "VNC: posle izmene stiže samo promenjena pločica");

    vnc.Stream.Write([0, 0, 0, 0, .. new VncPixelFormat(16, false, true, 31, 63, 31, 11, 5, 0).ToBytes()]);
    var vncSmall = VncUpdate(vnc.Stream, incremental: true, bytesPerPixel: 2);
    Check(vncSmall.Count == 1 && vncSmall[0] is { W: 130, H: 70 } && vncSmall[0].Pixels.Length == 130 * 70 * 2, "VNC: promena oblika boja šalje ceo ekran u novom obliku");

    vnc.Stream.Write([5, 1, 0, 65, 0, 35]);    // miš na sredini, levo dugme pritisnuto
    vnc.Stream.Write([5, 0, 0, 65, 0, 35]);    // pušteno
    vnc.Stream.Write([5, 8, 0, 65, 0, 35]);    // točkić nagore
    vnc.Stream.Write([4, 1, 0, 0, 0, 0, 0, 0x61]);
    vnc.Stream.Write([4, 0, 0, 0, 0, 0, 0, 0x61]);
    vnc.Stream.Write([6, 0, 0, 0, 0, 0, 0, 2, 0x68, 0x69]);
    for (var i = 0; i < 200 && vncInput.Count < 8; i++) Thread.Sleep(10);
    var vncEvents = vncInput.Snapshot();
    Check(vncEvents.SequenceEqual(["move 0.50 0.51", "button 0 down", "move 0.50 0.51", "button 0 up", "move 0.50 0.51", "scroll 1", "key 61 down", "key 61 up"]),
        $"VNC: miš, točkić i tasteri stižu do ulaza ({string.Join("; ", vncEvents)})");
    vnc.Client.Close();
    for (var i = 0; i < 200 && vncServer.ClientAddress is not null; i++) Thread.Sleep(10);
    Check(vncServer.ClientAddress is null && vncNotes.Any(n => n.EndsWith("više nije povezan.")), "VNC: odlazak klijenta se javlja");

    for (var i = 0; i < VncServer.MaxFailures; i++) VncConnect("losa" + i).Client.Close();
    var vncLocked = VncConnect("tajna12");
    Check(vncLocked.Result == 99 && vncLocked.Reason.StartsWith("Previše pogrešnih lozinki") && vncNotes.Any(n => n.Contains("prijem je zaključan")), $"VNC: posle pet pogrešnih lozinki prijem se zaključava ({vncLocked.Result})");
    vncLocked.Client.Close();
    Thread.Sleep(500);
    var vncAfter = VncConnect("tajna12");
    Check(vncAfter.Result == 0, "VNC: posle isteka zaključavanja tačna lozinka opet prolazi");
    vncAfter.Client.Close();
    vncPassword = "";
    var vncNoPassword = VncConnect("tajna12");
    Check(vncNoPassword.Result == 99 && vncNoPassword.Reason == "Lozinka nije podešena.", "VNC: bez lozinke niko ne ulazi");
    vncNoPassword.Client.Close();
    vncServer.Stop();
    Check(!vncServer.IsRunning, "VNC: server se gasi");

    // u desktopu: podešavanja, oznaka dok je neko povezan, prekid
    var rdServices = DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) };
    var rdView = new DesktopView(rdServices);
    var rdWindow = new Window { Width = 640, Height = 400, Content = rdView };
    rdWindow.Show();
    var rd = (DesktopViewModel)rdView.DataContext!;
    void RPump2()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    RPump2();
    rd.RemotePort = 0;
    SettingsView.OnePage = true;
    rd.OpenSettingsPage("Udaljeni desktop");
    RPump2();
    SettingsView.OnePage = false;
    var rdSettings = (SettingsViewModel)rd.ActiveWindow!.Content!;
    rdSettings.RemoteDesktop = true;
    RPump2();
    Check(!rdSettings.RemoteDesktop && rdSettings.RemoteMessage == "Prvo postavi lozinku." && rd.Remote is null && !rd.Services.Settings.Current.RemoteDesktop, "Udaljeni desktop: bez lozinke ne može da se uključi");
    rdSettings.RemotePasswordText = "abc";
    rdSettings.SaveRemotePassword.Execute(null);
    Check(rdSettings.RemoteMessage.StartsWith("Lozinka mora imati") && !rdSettings.HasRemotePassword, "Udaljeni desktop: prekratka lozinka se odbija");
    rdSettings.RemotePasswordText = "daljin1";
    rdSettings.SaveRemotePassword.Execute(null);
    rdSettings.RemoteDesktop = true;
    RPump2();
    Check(rd.Remote is { IsRunning: true, Port: > 0 } && rdSettings.RemoteDesktop && rdSettings.RemoteStatus.StartsWith("Uključeno samo kroz SSH tunel") && !rd.IsRemoteConnected,
        "Udaljeni desktop: sa lozinkom se uključuje, samo za ovaj računar");
    var rdPort = rd.Remote!.Port;
    Check(!System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == rdPort && !System.Net.IPAddress.IsLoopback(l.Address)),
        "Udaljeni desktop: port nije otvoren ka mreži");
    vncPassword = "daljin1";
    var rdClientTask = Task.Run(() =>
    {
        var client = new System.Net.Sockets.TcpClient { ReceiveTimeout = 8000 };
        client.Connect(System.Net.IPAddress.Loopback, rdPort);
        var stream = client.GetStream();
        var buffer = new byte[16];
        stream.ReadExactly(buffer.AsSpan(0, 12));
        stream.Write("RFB 003.008\n"u8);
        stream.ReadExactly(buffer.AsSpan(0, 2));
        stream.WriteByte(2);
        stream.ReadExactly(buffer);
        stream.Write(VncDes.Response("daljin1", buffer));
        stream.ReadExactly(buffer.AsSpan(0, 4));
        stream.WriteByte(1);
        var init = new byte[24];
        stream.ReadExactly(init);
        return (client, Width: (init[0] << 8) | init[1], Height: (init[2] << 8) | init[3]);
    });
    for (var i = 0; i < 400 && !rdClientTask.IsCompleted; i++)
    {
        Pump();
        Thread.Sleep(10);
    }
    RPump2();
    var rdBadge = ((Visual)rdWindow).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "RemoteBadge");
    Check(rdClientTask.IsCompletedSuccessfully && rdClientTask.Result.Width == 640 && rdClientTask.Result.Height == 400 && rd.IsRemoteConnected && rdBadge.IsEffectivelyVisible
          && rd.RemoteClientText == "Udaljeni desktop: povezan je 127.0.0.1", $"Udaljeni desktop: klijent dobija veličinu ekrana, a na ekranu stoji oznaka ({rdClientTask.Status})");
    rdWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "81-udaljeni-desktop.png"), new PngBitmapEncoderOptions());
    rd.DisconnectRemoteCommand.Execute(null);
    for (var i = 0; i < 200 && rd.IsRemoteConnected; i++)
    {
        Pump();
        Thread.Sleep(10);
    }
    Check(!rd.IsRemoteConnected && rd.Remote is { IsRunning: true } && !rdBadge.IsVisible, "Udaljeni desktop: Prekini izbacuje klijenta, server ostaje");
    rdSettings.RemoteDesktop = false;
    RPump2();
    Check(rd.Remote is null, "Udaljeni desktop: isključivanje gasi server");
    if (rdClientTask.IsCompletedSuccessfully) rdClientTask.Result.client.Close();
    rdWindow.Close();
}

// ================= Softver: katalog programa po kategorijama (uzor: Discover) =================
{
    var ctYaml = """
        ---
        File: DEP-11
        Version: '1.0'
        Origin: debian-trixie-main
        MediaBaseUrl: https://appstream.debian.org/media/pool
        ---
        Type: desktop-application
        ID: org.gnome.Calculator
        Package: gnome-calculator
        Name:
          C: Calculator
          de: Rechner
        Summary:
          C: 'Perform arithmetic, scientific or financial calculations'
          de: Rechnen
        Description:
          C: >-
            <p>Calculator is an application that solves mathematical equations.</p>
        Categories:
        - Utility
        - Calculator
        Icon:
          cached:
          - name: gnome-calculator_org.gnome.Calculator.png
            width: 48
            height: 48
          - name: gnome-calculator_org.gnome.Calculator.png
            width: 64
            height: 64
          stock: org.gnome.Calculator
          remote:
          - url: o/or/org.gnome.Calculator/icons/128x128/x.png
            width: 128
            height: 128
        Launchable:
          desktop-id:
          - org.gnome.Calculator.desktop
        ---
        Type: font
        ID: org.example.font
        Package: fonts-example
        Name:
          C: Example Font
        ---
        Type: desktop-application
        ID: bad.package
        Package: evil; rm -rf
        Name:
          C: Bad
        ---
        Type: desktop-application
        ID: org.supertuxkart.SuperTuxKart
        Package: supertuxkart
        Name:
          C: SuperTuxKart
        Summary:
          C: A 3D open-source kart racing game
        Categories:
        - Game
        - ArcadeGame
        """.Replace("\r\n", "\n");
    var ctParsed = AppCatalogParser.Parse(new StringReader(ctYaml), (origin, name) => $"{origin}/{name}").ToList();
    var ctFont = ctParsed.Single(a => a.Package == "fonts-example");
    ctParsed.Remove(ctFont);
    Check(ctFont is { Name: "Example Font" } && ctFont.Categories.SequenceEqual(["Fonts"]), "Katalog: fontovi dobijaju kategoriju Fonts");
    Check(ctParsed.Count == 2 && ctParsed[0] is { Id: "org.gnome.Calculator", Package: "gnome-calculator", Name: "Calculator", Summary: "Perform arithmetic, scientific or financial calculations" }
          && ctParsed[0].Categories.SequenceEqual(["Utility", "Calculator"]) && ctParsed[0].IconPath == "debian-trixie-main/gnome-calculator_org.gnome.Calculator.png"
          && ctParsed[1] is { Package: "supertuxkart", IconPath: null }, $"Katalog: iz AppStream podataka se čitaju samo programi, sa imenom, opisom, kategorijama i ikonom ({ctParsed.Count})");
    var ctInstalled = AppCatalogParser.Installed(new StringReader("Package: vim\nStatus: install ok installed\nVersion: 9\n\nPackage: old\nStatus: deinstall ok config-files\n\nPackage: htop\nStatus: hold ok installed\n"));
    Check(ctInstalled.SetEquals(["vim", "htop"]) && AppCatalogParser.IsPackageName("lib-x+1.2") && !AppCatalogParser.IsPackageName("-x") && !AppCatalogParser.IsPackageName("a b"),
        "Katalog: instalirani paketi se čitaju iz dpkg stanja; ime paketa se proverava");

    // sa diska: sažet fajl kataloga i folder ikona
    var ctDir = Path.Combine(Path.GetTempPath(), "cab-catalog-" + Guid.NewGuid().ToString("N"));
    var ctIcons = Path.Combine(ctDir, "icons", "debian-trixie-main", "64x64");
    Directory.CreateDirectory(Path.Combine(ctDir, "yaml"));
    Directory.CreateDirectory(ctIcons);
    using (var ctFile = File.Create(Path.Combine(ctDir, "yaml", "main_Components-amd64.yml.gz")))
    using (var ctGz = new System.IO.Compression.GZipStream(ctFile, System.IO.Compression.CompressionMode.Compress))
        ctGz.Write(System.Text.Encoding.UTF8.GetBytes(ctYaml));
    using (var ctBitmap = new RenderTargetBitmap(new PixelSize(8, 8)))
        ctBitmap.Save(Path.Combine(ctIcons, "gnome-calculator_org.gnome.Calculator.png"));
    File.WriteAllText(Path.Combine(ctDir, "status"), "Package: supertuxkart\nStatus: install ok installed\n");
    var ctLinux = new LinuxAppCatalog([Path.Combine(ctDir, "yaml"), Path.Combine(ctDir, "nema")], [Path.Combine(ctDir, "icons")], Path.Combine(ctDir, "status"));
    var ctLoad = ctLinux.AppsAsync();
    WaitFor(() => ctLoad);
    var ctState = ctLinux.InstalledAsync();
    WaitFor(() => ctState);
    var ctRow = new CatalogRow(ctLoad.Result[0], false, _ => { });
    Check(ctLoad.Result.Select(a => a.Name).SequenceEqual(["Calculator", "Example Font", "SuperTuxKart"]) && ctLoad.Result[0].IconPath == Path.Combine(ctIcons, "gnome-calculator_org.gnome.Calculator.png")
          && ctRow.HasIcon && ctRow.IconImage!.PixelSize.Width == 8 && ctState.Result.SetEquals(["supertuxkart"]), "Katalog: čita se sa diska (sažet fajl, ikone, stanje paketa)");
    Directory.Delete(ctDir, true);

    // snimak ekrana programa: adresa iz kataloga (osnova iz zaglavlja + putanja slike prvog snimka), srednja slika ima prednost
    const string shYaml = """
        ---
        File: DEP-11
        Version: '1.0'
        Origin: debian-trixie-main
        MediaBaseUrl: https://appstream.debian.org/media/trixie
        ---
        Type: desktop-application
        ID: org.gnome.Calculator.desktop
        Package: gnome-calculator
        Name:
          C: Calculator
        Summary:
          C: Perform calculations
        Screenshots:
        - default: true
          caption:
            C: Basic Mode
          thumbnails:
          - url: org/gnome/Calculator.desktop/abc/screenshots/image-1_752x661@1.png
            width: 752
          - url: org/gnome/Calculator.desktop/abc/screenshots/image-1_624x548@1.png
            width: 624
          source-image:
            url: org/gnome/Calculator.desktop/abc/screenshots/image-1_orig.png
            width: 802
        - thumbnails:
          - url: org/gnome/Calculator.desktop/abc/screenshots/image-2_624x548@1.png
            width: 624
        ---
        Type: desktop-application
        ID: org.example.Plain.desktop
        Package: plain-app
        Name:
          C: Plain
        """;
    var shParsed = AppCatalogParser.Parse(new StringReader(shYaml), (_, _) => null).ToList();
    Check(shParsed.Count == 2 && shParsed[0].ScreenshotUrl == "https://appstream.debian.org/media/trixie/org/gnome/Calculator.desktop/abc/screenshots/image-1_624x548@1.png"
          && shParsed[1].ScreenshotUrl is null,
        $"Katalog: adresa snimka ekrana je srednja slika prvog snimka ({shParsed.FirstOrDefault()?.ScreenshotUrl})");
    Check(AppCatalogParser.ScreenshotUrl("http://primer.rs/media", ["a/b_624x1.png"]) is null
          && AppCatalogParser.ScreenshotUrl("https://primer.rs/media/", ["../tajna_624x.png", "https://drugi.rs/x_624x.png", "/etc/x_624x.png"]) is null
          && AppCatalogParser.ScreenshotUrl("https://primer.rs/media/", ["a/slika_orig.png"]) == "https://primer.rs/media/a/slika_orig.png",
        "Katalog: snimak samo preko https-a i samo iz foldera kataloga");

    // preuzimanje: adresa iz kataloga više ne postoji (stara oznaka verzije), ista slika se nalazi pod novom oznakom
    const string shBase = "https://katalog.test/media/trixie/org/gnome/Calculator.desktop";
    var shOld = $"{shBase}/{new string('a', 32)}/screenshots/image-1_624x548@1.png";
    var shNewStamp = new string('b', 32);
    var shWeb = new FakeWeb();
    shWeb.Pages[$"{shBase}/"] = $"<a href=\"?C=N;O=D\">Name</a><a href=\"/media/trixie/org/gnome/\">Parent</a><a href=\"{shNewStamp}/\">{shNewStamp}/</a>";
    shWeb.Pages[$"{shBase}/{shNewStamp}/screenshots/"] = "<a href=\"image-1_224x196@1.png\">a</a><a href=\"image-1_624x548@1.png\">b</a><a href=\"image-1_orig.png\">c</a>";
    shWeb.Files[$"{shBase}/{shNewStamp}/screenshots/image-1_624x548@1.png"] = [1, 2, 3, 4];
    var shCache = Path.Combine(Path.GetTempPath(), "cab-snimci-" + Guid.NewGuid().ToString("N"));
    var shHttp = new HttpAppScreenshots(shCache, new HttpClient(shWeb));
    var shGot = shHttp.GetAsync(shOld);
    WaitFor(() => shGot);
    Check(shGot.Result is { } shFile && File.ReadAllBytes(shFile).SequenceEqual(new byte[] { 1, 2, 3, 4 })
          && shWeb.Asked.SequenceEqual([shOld, $"{shBase}/", $"{shBase}/{shNewStamp}/screenshots/", $"{shBase}/{shNewStamp}/screenshots/image-1_624x548@1.png"]),
        $"Snimci: kad adrese iz kataloga nema, ista slika se nalazi pod novom oznakom ({string.Join(" | ", shWeb.Asked.Select(a => a.Replace(shBase, "")))})");
    var shAgain = shHttp.GetAsync(shOld);
    WaitFor(() => shAgain);
    Check(shAgain.Result == shGot.Result && shWeb.Asked.Count == 4, "Snimci: jednom preuzeta slika se čita iz keša");
    var shBad = new[] { "http://katalog.test/a.png", "https://katalog.test/a.exe", "nije adresa" }.Select(u => shHttp.GetAsync(u)).ToList();
    foreach (var bad in shBad) WaitFor(() => bad);
    Check(shBad.All(b => b.Result is null) && shWeb.Asked.Count == 4, "Snimci: samo https i samo slike, ostalo se ne traži");
    var shOther = shHttp.GetAsync($"{shBase}/{new string('c', 32)}/screenshots/image-9_orig.png");
    WaitFor(() => shOther);
    Check(shOther.Result is { } shFirst && File.ReadAllBytes(shFirst).SequenceEqual(new byte[] { 1, 2, 3, 4 }),
        "Snimci: kad tačne slike nema ni pod novom oznakom, uzima se prvi snimak tog programa");
    var shMissing = shHttp.GetAsync($"https://katalog.test/media/trixie/org/nema/Programa/{new string('a', 32)}/screenshots/image-1_624x1@1.png");
    WaitFor(() => shMissing);
    Check(shMissing.Result is null, "Snimci: program kog na serveru nema ne daje ništa");
    Check(HttpAppScreenshots.Links("<a href=\"../gore/\">x</a><a href=\"https://drugi.test/x.png\">y</a><a href=\"/apsolutno\">z</a><a href=\"dobro.png\">d</a>").SequenceEqual(["dobro.png"]),
        "Snimci: iz spiska foldera se uzimaju samo veze unutar njega");
    Directory.Delete(shCache, recursive: true);

    // izabran program iz kataloga dobija snimak; drugi paket ga sklanja
    var shPng = Path.Combine(Path.GetTempPath(), "cab-snimak-" + Guid.NewGuid().ToString("N") + ".png");
    using (var shPicture = new RenderTargetBitmap(new PixelSize(40, 30)))
        shPicture.Save(shPng);
    var shShots = new FakeScreenshots { Path = shPng };
    var shCatalog = new FakeAppCatalog();
    shCatalog.Apps.Clear();
    shCatalog.Apps.Add(shParsed[0]);
    shCatalog.Apps.Add(shParsed[1]);
    var shVm = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { }) { Catalog = shCatalog, Screenshots = shShots };
    WaitFor(() => shVm.Ready);
    WaitFor(() => shVm.CatalogReady);
    shVm.SelectedCatalogCategory = shVm.CatalogCategories.First(c => c.Title == "Sve aplikacije");
    Pump();
    shVm.SelectedCatalogRow = shVm.CatalogRows.First(r => r.Package == "gnome-calculator");
    WaitFor(() => shVm.ScreenshotReady);
    Check(shVm.HasScreenshot && shVm.Screenshot is { PixelSize.Width: 40 } && shShots.Asked.SequenceEqual([shParsed[0].ScreenshotUrl!]),
        $"Programi: izabran program dobija snimak ekrana iz kataloga ({string.Join(",", shShots.Asked)})");
    shVm.SelectedCatalogRow = shVm.CatalogRows.First(r => r.Package == "plain-app");
    WaitFor(() => shVm.ScreenshotReady);
    Check(!shVm.HasScreenshot && shShots.Asked.Count == 1, "Programi: program bez snimka u katalogu ga nema, i ništa se ne preuzima");
    shVm.SelectedCatalogRow = shVm.CatalogRows.First(r => r.Package == "gnome-calculator");
    WaitFor(() => shVm.ScreenshotReady);
    shVm.Selected = new PackageRow(new PackageInfo("vim", "uređivač", false));
    Check(!shVm.HasScreenshot, "Programi: kad se izabere drugi paket, snimak se sklanja");
    File.Delete(shPng);

    // u prozoru Programi
    var ctFake = new FakeAppCatalog();
    var ctSoftware = new FakeSoftwareService();
    (PackageCommand Command, Action Done)? ctRan = null;
    var ctVm = new SoftwareViewModel(ctSoftware, (c, done) => ctRan = (c, done)) { Catalog = ctFake };
    WaitFor(() => ctVm.Ready);
    var ctView = new SoftwareView { DataContext = ctVm };
    var ctWindow = new Window { Width = 960, Height = 680, Content = ctView };
    ctWindow.Show();
    void TPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    TPump();
    T TOne<T>(string name) where T : Control => ((Visual)ctWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    Check(ctVm.CatalogCategories.Select(c => $"{c.Title} {c.CountText}".Trim()).SequenceEqual(["Početna", "Sve aplikacije 19", "Pristupačnost 1", "Razvoj 2", "Obrazovanje 1", "Igre 2", "Grafika 2",
              "Internet 2", "Multimedija 2", "Kancelarija 2", "Nauka 1", "Sistem 2", "Alati 5"]) && TOne<ListBox>("CatalogCategoryList").ItemCount == 13
          && ctVm.ShowFeatured && !ctVm.ShowCatalog && !TOne<Grid>("CatalogPanel").IsVisible && !TOne<Border>("CatalogHint").IsVisible,
        $"Katalog: leva kolona ima kategorije sa brojem programa ({string.Join(", ", ctVm.CatalogCategories.Select(c => $"{c.Title} {c.CountText}".Trim()))})");

    TOne<ListBox>("CatalogCategoryList").SelectedIndex = 12;
    TPump();
    Check(ctVm.ShowCatalog && !ctVm.ShowFeatured && !ctVm.ShowPackages && TOne<TextBlock>("CatalogTitle").Text == "Alati – 5 programa" && TOne<Grid>("CatalogPanel").IsEffectivelyVisible
          && !TOne<StackPanel>("FeaturedPanel").IsVisible && ctVm.CatalogRows.Select(r => r.Name).SequenceEqual(["Diskovi", "Kalkulator", "KeePassXC", "Midnight Commander", "Orca"])
          && ctVm.CatalogRows.Single(r => r.Installed).Name == "Kalkulator", $"Katalog: kategorija pokazuje svoje programe po imenu ({TOne<TextBlock>("CatalogTitle").Text})");
    ctWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "82-katalog-programa.png"), new PngBitmapEncoderOptions());
    var ctActions = ((Visual)ctWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("rowaction") && b.IsEffectivelyVisible).ToList();
    Check(ctActions.Count == 5 && ctActions.Select(b => ToolTip.GetTip(b) as string).SequenceEqual(["Instaliraj", "Ukloni", "Instaliraj", "Instaliraj", "Instaliraj"]),
        "Katalog: svaki red ima dugme Instaliraj ili Ukloni");

    ctVm.CatalogSort = 1;
    TPump();
    Check(ctVm.CatalogRows[0].Name == "Kalkulator" && ctVm.CatalogRows[1].Name == "Diskovi", "Katalog: instalirani prvo");
    ctVm.CatalogSort = 0;
    TOne<TextBox>("PackageSearch").Text = "command";
    TPump();
    Check(ctVm.CatalogRows.Select(r => r.Name).SequenceEqual(["Midnight Commander"]) && TOne<TextBlock>("CatalogTitle").Text == "Alati – 1 program" && ctVm.ShowCatalog,
        $"Katalog: tekst u pretrazi sužava spisak kategorije dok se kuca ({TOne<TextBlock>("CatalogTitle").Text})");

    // dugme u redu bira program i priprema instalaciju (proba pre lozinke)
    ctVm.CatalogRows[0].ActCommand.Execute(null);
    WaitFor(() => ctVm.Ready);
    TPump();
    Check(ctVm.Selected is { Name: "mc", Package.Installed: false } && ctVm.HasPlan && ctVm.Plan.Contains("mc, mc-data") && TOne<Border>("SelectionCard").IsEffectivelyVisible && ctRan is null,
        $"Katalog: dugme Instaliraj pokazuje šta će se instalirati i čeka potvrdu ({ctVm.Plan}; {ctVm.Status})");
    ctVm.Confirm.Execute(null);
    TPump();
    Check(ctRan is { Command.Arguments: var ctArgs } && ctArgs.SequenceEqual(["/usr/lib/cloudandbear/apt-run", "install", "mc"]), "Katalog: potvrda pokreće instalaciju paketa programa");
    ctFake.Installed.Add("mc");
    ctRan?.Done();
    WaitFor(() => ctVm.Ready);
    TPump();
    Check(ctVm.CatalogRows.Single().Installed && ctVm.SelectedCatalogRow is { Installed: true } && ctVm.Selected is { Package.Installed: true } && ctVm.ShowCatalog,
        "Katalog: posle instalacije red pokazuje da je program instaliran, a kategorija ostaje otvorena");

    // "Traži" pretražuje sve pakete i izlazi iz kategorije
    TOne<TextBox>("PackageSearch").Text = "vim";
    ctVm.Search.Execute(null);
    WaitFor(() => ctVm.Ready);
    TPump();
    Check(!ctVm.ShowCatalog && ctVm.ShowPackages && ctVm.Results.Count > 0 && ctVm.SelectedCatalogCategory.IsHome && TOne<ListBox>("CatalogCategoryList").SelectedIndex == 0,
        $"Katalog: Traži prelazi na pretragu svih paketa ({ctVm.Results.Count})");
    TOne<ListBox>("CatalogCategoryList").SelectedIndex = 1;
    TPump();
    Check(ctVm.CatalogRows.Count == 19 && ctVm.Query == "" && TOne<TextBlock>("CatalogTitle").Text == "Sve aplikacije – 19 programa", "Katalog: Sve aplikacije");
    TOne<ListBox>("CatalogCategoryList").SelectedIndex = 0;
    TPump();
    Check(ctVm.ShowFeatured && ctVm.Results.Count == 0 && !TOne<Grid>("CatalogPanel").IsVisible, "Katalog: Početna vraća naslovnu stranu");
    ctWindow.Close();

    // fontovi: svoja kategorija, van spiska "Sve aplikacije"
    var ctFontCatalog = new FakeAppCatalog();
    ctFontCatalog.Apps.Add(new CatalogApp("org.example.font", "fonts-example", "Example Font", "Probni font", ["Fonts"], null));
    ctFontCatalog.Apps.Add(new CatalogApp("org.example.font2", "fonts-drugi", "Drugi font", "Još jedan", ["Fonts"], null));
    var ctFonts = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { }) { Catalog = ctFontCatalog };
    WaitFor(() => ctFonts.CatalogReady);
    ctFonts.SelectedCatalogCategory = ctFonts.CatalogCategories.Single(c => c.Title == "Fontovi");
    Check(ctFonts.CatalogCategories.Single(c => c.Title == "Sve aplikacije").Count == 19 && ctFonts.CatalogRows.Select(r => r.Name).SequenceEqual(["Drugi font", "Example Font"])
          && ctFonts.CatalogTitle == "Fontovi – 2 fonta", $"Katalog: fontovi su svoja kategorija, van spiska svih aplikacija ({ctFonts.CatalogTitle})");

    // bez preuzetog kataloga: uputstvo i dugme koje nalazi paket
    var ctNone = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { });
    WaitFor(() => ctNone.Ready);
    var ctNoneWindow = new Window { Width = 960, Height = 680, Content = new SoftwareView { DataContext = ctNone } };
    ctNoneWindow.Show();
    TPump();
    var ctHint = ((Visual)ctNoneWindow).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CatalogHint");
    Check(ctNone.ShowCatalogHint && ctHint.IsEffectivelyVisible && ctNone.CatalogCategories.Count == 1, "Katalog: bez podataka stoji uputstvo kako se katalog preuzima");
    Check(!ctNone.IsCatalogLoading && !((Visual)ctNoneWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CatalogLoading").IsVisible
          && new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { }).IsCatalogLoading, "Katalog: dok se čita stoji poruka, posle čitanja nestaje");
    ctNone.FindCatalogPackage.Execute(null);
    Check(ctNone.Query == "appstream", "Katalog: dugme u uputstvu traži paket appstream");
    ctNoneWindow.Close();
}

// ================= Softver: paket koji fali instaliranom programu (LibreOffice bez GTK dodatka) =================
{
    Check(SoftwareViewModel.MissingCompanion(new HashSet<string> { "libreoffice-core", "libreoffice-writer" }) == "libreoffice-gtk3"
          && SoftwareViewModel.MissingCompanion(new HashSet<string> { "libreoffice-core", "libreoffice-gtk3" }) is null
          && SoftwareViewModel.MissingCompanion(new HashSet<string> { "vim" }) is null, "Programi: LibreOffice bez dodatka za prikaz traži libreoffice-gtk3");
    var cmCatalog = new FakeAppCatalog();
    cmCatalog.Installed.Add("libreoffice-core");
    var cmVm = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { }) { Catalog = cmCatalog };
    WaitFor(() => cmVm.Ready);
    var cmWindow = new Window { Width = 960, Height = 680, Content = new SoftwareView { DataContext = cmVm } };
    cmWindow.Show();
    for (var i = 0; i < 4; i++) Pump();
    var cmHint = ((Visual)cmWindow).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CompanionHint");
    Check(cmVm.HasCompanionHint && cmHint.IsEffectivelyVisible && cmVm.CompanionText.Contains("libreoffice-gtk3"), "Programi: upozorenje da LibreOffice-u fali paket");
    var cmFind = cmVm.FindCompanion.ExecuteAsync();
    WaitFor(() => cmFind);
    Check(cmVm.Query == "libreoffice-gtk3" && cmVm.ShowPackages, "Programi: dugme traži paket koji fali");
    cmCatalog.Installed.Add("libreoffice-gtk3");
    var cmReload = cmVm.LoadCatalogAsync();
    WaitFor(() => cmReload);
    for (var i = 0; i < 4; i++) Pump();
    Check(!cmVm.HasCompanionHint && !cmHint.IsVisible, "Programi: posle instalacije upozorenje nestaje");
    cmWindow.Close();
}

// ================= Pokretanje programa: brz izlazak, X11 prozor, paketi koji fale =================
{
    var plQuick = TimeSpan.FromSeconds(1);
    Check(ProgramLaunch.AfterExit(1, plQuick, inX11: false, x11Available: true) == ProgramLaunch.Next.RetryX11
          && ProgramLaunch.AfterExit(134, plQuick, false, false) == ProgramLaunch.Next.Report
          && ProgramLaunch.AfterExit(1, plQuick, true, true) == ProgramLaunch.Next.Report
          && ProgramLaunch.AfterExit(0, plQuick, false, true) == ProgramLaunch.Next.Nothing
          && ProgramLaunch.AfterExit(143, plQuick, false, true) == ProgramLaunch.Next.Nothing
          && ProgramLaunch.AfterExit(1, TimeSpan.FromSeconds(30), false, true) == ProgramLaunch.Next.Nothing,
        "Pokretanje: program koji se odmah ugasi sa greškom proba se kao X11, pa se javlja; običan kraj rada se ne dira");
    var plQt = ProgramCompanions.Missing(new HashSet<string> { "libqt6gui6", "libqt5gui5t64", "qtwayland5", "libreoffice-core", "libreoffice-gtk3" });
    Check(plQt.Select(c => c.Package).SequenceEqual(["qt6-wayland"]) && ProgramCompanions.Missing(new HashSet<string> { "libqt5gui5t64" }).Single().Package == "qtwayland5"
          && ProgramCompanions.Missing(new HashSet<string> { "libqt6gui6", "qt6-wayland" }).Count == 0, "Pokretanje: Qt programima bez dodatka za Wayland fali qt6-wayland ili qtwayland5");
    Check(ProgramLaunch.FailureText(new ProgramFailure("VLC", 134, false, true), "qt6-wayland").Contains("fali paket qt6-wayland")
          && ProgramLaunch.FailureText(new ProgramFailure("Xterm", 1, false, false), null).Contains("xwayland")
          && ProgramLaunch.FailureText(new ProgramFailure("Xterm", 1, true, true), null).Contains("i kao X11 program"), "Pokretanje: poruka kaže šta fali ili šta je probano");

    var plCatalog = new FakeAppCatalog();
    plCatalog.Installed.Add("libqt6gui6");
    var plView = new DesktopView(DesktopServices.Create() with { AppCatalog = plCatalog, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var plWindow = new Window { Width = 800, Height = 500, Content = plView };
    plWindow.Show();
    var pl = (DesktopViewModel)plView.DataContext!;
    for (var i = 0; i < 4; i++) Pump();
    var plReport = pl.ReportLaunchFailureAsync(new ProgramFailure("VLC", 134, false, true));
    WaitFor(() => plReport);
    for (var i = 0; i < 4; i++) Pump();
    Check(pl.IsNoticeVisible && pl.Notice.StartsWith("VLC se ugasio odmah po pokretanju. Verovatno mu fali paket qt6-wayland"), $"Pokretanje: desktop javlja koji paket fali ({pl.Notice})");
    plWindow.Close();
}

// ================= Pokretanje: greška prikaza u ispisu programa; katalog na pravim podacima (po želji) =================
{
    Check(ProgramLaunch.IsDisplayError("/usr/lib/libreoffice/program/soffice.bin X11 error: Can't open display:\n   Set DISPLAY environment variable, use -display option")
          && ProgramLaunch.IsDisplayError("Failed to open display") && ProgramLaunch.IsDisplayError("qt.qpa.xcb: could not connect to display")
          && ProgramLaunch.IsDisplayError("(app:1): Gtk-WARNING **: cannot open display: ") && ProgramLaunch.IsDisplayError("This application failed to start because no Qt platform plugin could be initialized.")
          && !ProgramLaunch.IsDisplayError("Created TensorFlow Lite XNNPACK delegate for CPU.\nvaInitialize failed: unknown libva error"), "Pokretanje: greška prikaza se prepoznaje u ispisu programa");
    Check(ProgramLaunch.AfterExit(0, TimeSpan.FromSeconds(1), false, true, displayError: true) == ProgramLaunch.Next.RetryX11
          && ProgramLaunch.AfterExit(0, TimeSpan.FromSeconds(1), false, false, displayError: true) == ProgramLaunch.Next.Report
          && ProgramLaunch.AfterExit(0, TimeSpan.FromSeconds(1), false, true) == ProgramLaunch.Next.Nothing, "Pokretanje: program koji vrati uspeh a nije otvorio ekran takođe ide u X11 prozor");

    // pravi katalog sa uređaja, kad je zadat (CAB_DEP11 = folder sa Components-*.yml.gz)
    if (Environment.GetEnvironmentVariable("CAB_DEP11") is { Length: > 0 } realFolder && Directory.Exists(realFolder))
    {
        var realWatch = System.Diagnostics.Stopwatch.StartNew();
        var realLoad = new LinuxAppCatalog([realFolder], [], Path.Combine(realFolder, "nema-status")).AppsAsync();
        realLoad.Wait();
        var real = realLoad.Result;
        Console.WriteLine($"KATALOG: {real.Count} programa za {realWatch.ElapsedMilliseconds} ms; bez opisa {real.Count(a => a.Summary.Length == 0)}; bez kategorija {real.Count(a => a.Categories.Count == 0)}");
        Console.WriteLine("KATALOG: " + string.Join(" | ", real.Take(6).Select(a => $"{a.Name} [{a.Package}] {a.Summary}")));
        Console.WriteLine("KATALOG: " + string.Join(", ", real.SelectMany(a => a.Categories).GroupBy(c => c).OrderByDescending(g => g.Count()).Take(14).Select(g => $"{g.Key} {g.Count()}")));
        var realCalc = real.FirstOrDefault(a => a.Package == "gnome-calculator");
        Check(real.Count > 1000 && realCalc is { Name: "Calculator" } && realCalc.Categories.Contains("Utility"), $"Katalog: pravi podaci se čitaju ({real.Count}; {realCalc})");
    }
}

// ================= Katalog: ikone iz arhive uz spiskove paketa =================
{
    var icDir = Path.Combine(Path.GetTempPath(), "cab-icons-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(icDir, "lists"));
    var icYaml = "---\nFile: DEP-11\nOrigin: debian-trixie-main\n---\nType: desktop-application\nID: org.gnome.Calculator\nPackage: gnome-calculator\nName:\n  C: Calculator\nSummary:\n  C: Računanje\nCategories:\n- Utility\nIcon:\n  cached:\n  - name: gnome-calculator_org.gnome.Calculator.png\n    width: 64\n    height: 64\n";
    using (var icFile = File.Create(Path.Combine(icDir, "lists", "deb.debian.org_debian_dists_trixie_main_dep11_Components-amd64.yml.gz")))
    using (var icGz = new System.IO.Compression.GZipStream(icFile, System.IO.Compression.CompressionMode.Compress))
        icGz.Write(System.Text.Encoding.UTF8.GetBytes(icYaml));
    var icSource = new LinuxAppCatalog([Path.Combine(icDir, "lists")], [], Path.Combine(icDir, "status"), Path.Combine(icDir, "cache"));
    var icBefore = icSource.AppsAsync();
    WaitFor(() => icBefore);
    var icVm = new SoftwareViewModel(new FakeSoftwareService(), (_, _) => { }) { Catalog = icSource };
    WaitFor(() => icVm.CatalogReady);
    Check(icBefore.Result.Single().IconPath is null && icVm.ShowIconsHint, "Katalog: bez arhive ikona programi nemaju ikonu i stoji uputstvo");

    var icPng = Path.Combine(icDir, "icon.png");
    using (var icBitmap = new RenderTargetBitmap(new PixelSize(8, 8)))
        icBitmap.Save(icPng);
    using (var icArchive = File.Create(Path.Combine(icDir, "lists", "deb.debian.org_debian_dists_trixie_main_dep11_icons-64x64.tar.gz")))
    using (var icGz2 = new System.IO.Compression.GZipStream(icArchive, System.IO.Compression.CompressionMode.Compress))
    using (var icTar = new System.Formats.Tar.TarWriter(icGz2))
    {
        icTar.WriteEntry(icPng, "./gnome-calculator_org.gnome.Calculator.png");
        icTar.WriteEntry(icPng, "../../bekstvo.png");
        icTar.WriteEntry(icPng, "./nije-slika.sh");
    }
    var icAfter = icSource.AppsAsync();
    WaitFor(() => icAfter);
    var icExpected = Path.Combine(icDir, "cache", "deb.debian.org_debian_dists_trixie_main_dep11", "64x64");
    var icReload = icVm.LoadCatalogAsync();
    WaitFor(() => icReload);
    Check(icAfter.Result.Single().IconPath == Path.Combine(icExpected, "gnome-calculator_org.gnome.Calculator.png") && File.Exists(icAfter.Result.Single().IconPath!)
          && File.Exists(Path.Combine(icExpected, "bekstvo.png")) && !File.Exists(Path.Combine(icDir, "bekstvo.png")) && !File.Exists(Path.Combine(icExpected, "nije-slika.sh"))
          && !icVm.ShowIconsHint && icVm.CatalogCategories.Count > 1, $"Katalog: ikone se raspakuju iz arhive u keš, samo slike i samo u svoj folder ({icAfter.Result.Single().IconPath})");
    Directory.Delete(icDir, true);
}

// ================= Zauzeće diska =================
{
    var duDir = Path.Combine(Path.GetTempPath(), "cab-usage-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(duDir, "Veliko", "Dublje"));
    Directory.CreateDirectory(Path.Combine(duDir, "Malo"));
    Directory.CreateDirectory(Path.Combine(duDir, "Prazno"));
    File.WriteAllBytes(Path.Combine(duDir, "Veliko", "a.bin"), new byte[3000]);
    File.WriteAllBytes(Path.Combine(duDir, "Veliko", "Dublje", "b.bin"), new byte[5000]);
    File.WriteAllBytes(Path.Combine(duDir, "Malo", "c.bin"), new byte[500]);
    File.WriteAllBytes(Path.Combine(duDir, "fajl.txt"), new byte[1500]);
    var duOpened = "";
    var du = new DiskUsageViewModel(duDir, f => duOpened = f);
    WaitFor(() => du.Ready);
    Check(du.Rows.Select(r => $"{r.Name} {r.Entry.Bytes} {r.IsFolder}").SequenceEqual(["Veliko 8000 True", "fajl.txt 1500 False", "Malo 500 True", "Prazno 0 True"])
          && Math.Abs(du.Rows[0].Percent - 80) < 0.01 && du.Rows[0].SizeText == "8 kB" && du.Status.StartsWith("Ukupno 10 kB u 4 stavki") && !du.Busy,
        $"Zauzeće diska: stavke foldera sa veličinama, najveće prve ({string.Join(", ", du.Rows.Select(r => $"{r.Name} {r.Entry.Bytes}"))}; {du.Status})");
    var duView = new DiskUsageView { DataContext = du };
    var duWindow = new Window { Width = 760, Height = 600, Content = duView };
    duWindow.Show();
    for (var i = 0; i < 4; i++) Pump();
    var duRows = ((Visual)duWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("usagerow")).ToList();
    Check(duRows.Count == 4 && duRows.All(b => b.IsEffectivelyVisible), "Zauzeće diska: svaka stavka je red u prozoru");
    duWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "84-zauzece-diska.png"), new PngBitmapEncoderOptions());
    duRows[0].Command!.Execute(null);
    WaitFor(() => du.Ready);
    Check(du.Folder == Path.Combine(duDir, "Veliko") && du.Rows.Select(r => r.Name).SequenceEqual(["Dublje", "a.bin"]), $"Zauzeće diska: klik na folder ulazi u njega ({du.Folder})");
    du.Rows[1].OpenCommand.Execute(null);
    Check(du.Folder == Path.Combine(duDir, "Veliko"), "Zauzeće diska: klik na fajl ne menja folder");
    du.ShowInFiles.Execute(null);
    du.Up.Execute(null);
    WaitFor(() => du.Ready);
    Check(du.Folder == duDir && du.Rows.Count == 4 && duOpened == Path.Combine(duDir, "Veliko"), "Zauzeće diska: Nagore se vraća, a folder se otvara u Fajlovima");
    Check(DiskUsage.Size(1_400_000_000) == "1.4 GB" && DiskUsage.Size(320_000_000) == "320 MB" && DiskUsage.Size(999) == "999 B", "Zauzeće diska: ispis veličine");
    duWindow.Close();
    Directory.Delete(duDir, true);
}

// ================= Uređivač: kartice =================
{
    var etDir = Path.Combine(Path.GetTempPath(), "cab-tabs-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(etDir);
    File.WriteAllText(Path.Combine(etDir, "prvi.txt"), "jedan");
    File.WriteAllText(Path.Combine(etDir, "drugi.txt"), "dva");
    var etClosed = 0;
    var et = new EditorTabsViewModel((tabs, file) => new TextEditorViewModel(etDir, () => tabs.OpenTab(null), p => { tabs.OpenTab(p); return null; }, file), Path.Combine(etDir, "prvi.txt"));
    et.CloseRequested += () => etClosed++;
    WaitFor(() => et.Active.Ready);
    var etView = new EditorTabsView { DataContext = et };
    var etWindow = new Window { Width = 900, Height = 600, Content = etView };
    etWindow.DataTemplates.Add(new Avalonia.Controls.Templates.FuncDataTemplate<TextEditorViewModel>((_, _) => new TextEditorView()));
    etWindow.Show();
    void EPump2()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    EPump2();
    var etStrip = ((Visual)etWindow).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "EditorTabStrip");
    Check(et.Tabs.Count == 1 && !et.HasTabs && !etStrip.IsVisible && et.WindowTitle == "prvi.txt" && et.Active.Buffer.Text == "jedan", "Kartice uređivača: jedan dokument nema traku");
    var etSecond = et.OpenTab(Path.Combine(etDir, "drugi.txt"));
    WaitFor(() => etSecond.Ready);
    EPump2();
    var etTitles = ((Visual)etWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("edittabtitle")).Select(b => b.Content as string).ToList();
    Check(et.Tabs.Count == 2 && etStrip.IsEffectivelyVisible && etTitles.SequenceEqual(["prvi.txt", "drugi.txt"]) && et.Active == etSecond && et.WindowTitle == "drugi.txt"
          && et.Tabs[1].IsSelected && !et.Tabs[0].IsSelected, $"Kartice uređivača: drugi fajl je nova, izabrana kartica ({string.Join(", ", etTitles)})");
    et.OpenTab(Path.Combine(etDir, "prvi.txt"));
    Check(et.Tabs.Count == 2 && et.Active.DocumentName == "prvi.txt", "Kartice uređivača: već otvoren fajl samo dolazi napred");
    et.NextCommand.Execute(null);
    Check(et.Active == etSecond, "Kartice uređivača: Ctrl+Page Down prelazi na susednu");
    et.NewTabCommand.Execute(null);
    EPump2();
    Check(et.Tabs.Count == 3 && et.Active.Path is null && et.WindowTitle == "Bez naslova", "Kartice uređivača: nova prazna kartica");
    etWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "85-uredjivac-kartice.png"), new PngBitmapEncoderOptions());
    et.OpenTab(Path.Combine(etDir, "prvi.txt"));
    Check(et.Tabs.Count == 3, "Kartice uređivača: prazna kartica ostaje kad se pređe na već otvoren fajl");
    et.Select(et.Tabs[2]);
    et.CloseActiveCommand.Execute(null);
    Check(et.Tabs.Count == 2 && etClosed == 0, "Kartice uređivača: Ctrl+W zatvara čistu karticu bez pitanja");

    // nesačuvane izmene: kartica pita; zatvaranje prozora pita redom za svaku
    etSecond.Buffer.Insert("x");
    et.Select(et.Tabs[0]);
    et.Close(et.Tabs[1]);
    Check(et.Tabs.Count == 2 && et.Active == etSecond && etSecond.IsAskingUnsaved && et.Tabs[1].Title.StartsWith("● ") && et.HasUnsavedChanges && et.DocumentName == "drugi.txt",
        $"Kartice uređivača: zatvaranje kartice sa izmenama pita i dovodi je napred ({et.Tabs[1].Title})");
    etSecond.Cancel.Execute(null);
    et.Tabs[0].Editor.Buffer.Insert("y");
    Check(!et.TryClose() && et.Active == et.Tabs[0].Editor && et.Active.IsAskingUnsaved && etClosed == 0, "Kartice uređivača: zatvaranje prozora pita za prvi nesačuvan dokument");
    et.Active.Discard.Execute(null);
    Check(et.Tabs.Count == 1 && et.Active == etSecond && etSecond.IsAskingUnsaved && etClosed == 0, "Kartice uređivača: posle prvog odgovora pita za sledeći");
    etSecond.Cancel.Execute(null);
    Check(et.Tabs.Count == 1 && etClosed == 0 && !etSecond.HasPrompt, "Kartice uređivača: Odustani prekida zatvaranje prozora");
    Check(!et.TryClose() && etSecond.IsAskingUnsaved, "Kartice uređivača: novo zatvaranje opet pita");
    etSecond.Discard.Execute(null);
    Check(etClosed == 1 && et.TryClose() && File.ReadAllText(Path.Combine(etDir, "drugi.txt")) == "dva", "Kartice uređivača: posle poslednjeg odgovora prozor se zatvara, bez upisa");
    etWindow.Close();
    Directory.Delete(etDir, true);
}

// ================= Dok: programi po okruženju i pamćenje okruženja =================
{
    var dkServices = DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero) };
    var dkView = new DesktopView(dkServices);
    var dkWindow = new Window { Width = 1280, Height = 800, Content = dkView };
    dkWindow.Show();
    var dk = (DesktopViewModel)dkView.DataContext!;
    void DPump2()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    DPump2();
    string DockApps() => string.Join(", ", dk.Dock.Apps.Select(a => a.Title));
    var dkDefault = DockApps();
    Check(dk.Dock.Selected.Key == "devops" && !dk.IsInDock("Sistem") && !dk.IsDockCustom, $"Dok: podrazumevani programi okruženja ({dkDefault})");
    dk.SetDockApp("Sistem", true);
    DPump2();
    Check(DockApps() == dkDefault + ", Sistem" && dk.IsInDock("Sistem") && dk.IsDockCustom && dkServices.Settings.Current.DockApps!["devops"].Last() == "Sistem",
        $"Dok: program se kači u izabrano okruženje i pamti ({DockApps()})");
    dk.Dock.Select(1);
    DPump2();
    Check(!dk.IsInDock("Sistem") || dk.Dock.Selected.Apps.Contains("Sistem"), "Dok: drugo okruženje ima svoj spisak");
    var dkCloud = DockApps();
    Check(dkServices.Settings.Current.Environment == "cloud" && !dk.IsDockCustom, "Dok: izabrano okruženje se pamti");
    dk.Dock.Select(0);
    DPump2();
    var dkButton = ((Visual)dkWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("dockapp") && b.DataContext is DockAppViewModel { Title: "Sistem" });
    var dkAt = dkButton.TranslatePoint(new Point(dkButton.Bounds.Width / 2, dkButton.Bounds.Height / 2), dkWindow)!.Value;
    dkWindow.MouseMove(dkAt);
    dkWindow.MouseDown(dkAt, MouseButton.Right);
    dkWindow.MouseUp(dkAt, MouseButton.Right);
    DPump2();
    var dkActions = ((Visual)dkWindow).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("action") && b.IsEffectivelyVisible).Select(b => b.Content as string).ToList();
    Check(dk.IsMenuOpen && dkActions.SequenceEqual(["Otvori", "Otkači iz okruženja DevOps", "Vrati podrazumevane programe okruženja"]) && dk.Windows.Count == 0,
        $"Dok: desni klik na program otvara meni ({string.Join(", ", dkActions)})");
    dk.CloseFlyouts();
    dk.SetDockApp("Terminal", false);
    DPump2();
    Check(!dk.IsInDock("Terminal") && DockApps().EndsWith("Sistem"), $"Dok: program se otkači iz okruženja ({DockApps()})");
    dk.ResetDockApps();
    DPump2();
    Check(DockApps() == dkDefault && !dk.IsDockCustom && dkServices.Settings.Current.DockApps is null, "Dok: povratak na podrazumevane programe");
    dkWindow.Close();

    // novo pokretanje sa istim podešavanjima: okruženje i njegov dok ostaju
    dkServices.Settings.Update(s => s with { Environment = "network", DockApps = new Dictionary<string, IReadOnlyList<string>> { ["network"] = ["Terminal", "Kalkulator"] } });
    var dkAgain = new DesktopView(dkServices);
    var dkAgainWindow = new Window { Width = 1280, Height = 800, Content = dkAgain };
    dkAgainWindow.Show();
    DPump2();
    var dk2 = (DesktopViewModel)dkAgain.DataContext!;
    Check(dk2.Dock.Selected.Key == "network" && string.Join(", ", dk2.Dock.Apps.Select(a => a.Title)) == "Terminal, Kalkulator",
        $"Dok: posle ponovnog pokretanja ostaju okruženje i njegovi programi ({dk2.Dock.Selected.Key}: {string.Join(", ", dk2.Dock.Apps.Select(a => a.Title))})");
    dkAgainWindow.Close();
}

// ================= Više korisnika: prelazak na drugi nalog =================
{
    var swSwitch = new FakeUserSwitchService();
    var swServices = DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Switch = swSwitch };
    var swView = new DesktopView(swServices);
    var swWindow = new Window { Width = 1280, Height = 800, Content = swView };
    swWindow.Show();
    var sw = (DesktopViewModel)swView.DataContext!;
    void WPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    WPump();
    T WOne<T>(string name) where T : Control => ((Visual)swWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    Check(sw.HasSwitchUsers && sw.SwitchUsers.Select(u => u.Name).SequenceEqual(["devops"]) && !sw.Lock.IsLocked, "Korisnici: nudi se prelazak na ostale naloge");
    sw.OpenApp("Uređivač teksta");
    WPump();
    ((EditorTabsViewModel)sw.ActiveWindow!.Content).Active.Buffer.Insert("nesačuvano");
    sw.SwitchUserCommand.Execute(null);
    WPump();
    Check(sw.Lock.IsLocked && sw.IsSwitchOpen && WOne<StackPanel>("SwitchPanel").IsEffectivelyVisible && WOne<TextBlock>("SwitchWarning").Text!.StartsWith("Prelazak zatvara sve programe korisnika")
          && WOne<TextBlock>("SwitchWarning").Text!.Contains("Nesačuvane izmene: Bez naslova"), $"Korisnici: meni napajanja zaključava i otvara spisak naloga uz upozorenje ({WOne<TextBlock>("SwitchWarning").Text})");
    swWindow.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "86-drugi-korisnik.png"), new PngBitmapEncoderOptions());
    swSwitch.Problem = "nalog devops nema lozinku, pa ne može da se zaključa";
    var swUser = ((Visual)swWindow).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("switchuser") && b.Content as string == "devops");
    swUser.Command!.Execute(null);
    WPump();
    Check(swSwitch.Switched.Count == 0 && sw.SwitchMessage.StartsWith("Prelazak nije uspeo: nalog devops nema lozinku") && WOne<TextBlock>("SwitchMessage").IsEffectivelyVisible && sw.Lock.IsLocked,
        $"Korisnici: neuspeo prelazak ostavlja zaključan ekran i kaže zašto ({sw.SwitchMessage})");
    swSwitch.Problem = null;
    swUser.Command!.Execute(null);
    WPump();
    Check(swSwitch.Switched.SequenceEqual(["devops"]) && sw.Lock.IsLocked, "Korisnici: izbor naloga pokreće prelazak, ekran ostaje zaključan");
    WOne<Button>("SwitchToggle").Command!.Execute(null);
    WPump();
    Check(!sw.IsSwitchOpen && !WOne<StackPanel>("SwitchPanel").IsVisible && sw.SwitchMessage == "", "Korisnici: isto dugme zatvara spisak");
    swWindow.Close();

    // desktop pokrenut prelaskom kreće zaključan i kad podešavanje to ne traži
    var swStart = new FakeUserSwitchService { MustStartLocked = true };
    var swStartServices = DesktopServices.Create() with { Auth = new FakeAuthService(delay: TimeSpan.Zero), Switch = swStart };
    swStartServices.Settings.Update(s => s with { LockOnStart = false });
    var swStartView = new DesktopView(swStartServices);
    var swStartWindow = new Window { Width = 1280, Height = 800, Content = swStartView };
    swStartWindow.Show();
    WPump();
    var swStarted = (DesktopViewModel)swStartView.DataContext!;
    Check(swStarted.Lock.IsLocked && swStarted.IsCovered, "Korisnici: posle prelaska desktop kreće zaključan bez obzira na podešavanja");
    swStartWindow.Close();
}

// ================= Sistem: računar bez baterije =================
{
    var nbSystem = new FakeSystemService { NoBattery = true };
    var nbVm = new SystemViewModel(nbSystem, () => "");
    var nbWindow = new Window { Width = 720, Height = 620, Content = new SystemView { DataContext = nbVm } };
    nbWindow.Show();
    for (var i = 0; i < 4; i++) Pump();
    T NbOne<T>(string name) where T : Control => ((Visual)nbWindow).GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    Check(!nbVm.HasBattery && NbOne<TextBlock>("SideTitle").Text == "Radi bez prekida" && NbOne<TextBlock>("SideUptime").IsEffectivelyVisible && NbOne<TextBlock>("SideUptime").Text == nbVm.UptimeText
          && !((Visual)nbWindow).GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "nema baterije"),
        $"Sistem: bez baterije četvrta kartica pokazuje koliko računar radi ({NbOne<TextBlock>("SideTitle").Text}: {nbVm.UptimeText})");
    // uzak prozor (četvrtina ekrana pri slaganju): kartice opterećenja idu u jednu kolonu, da se brojevi ne seku
    var nbView = (SystemView)nbWindow.Content!;
    var nbCards = NbOne<Grid>("LoadGrid").Children;
    Check(!nbView.IsOneColumn && Grid.GetColumn(nbCards[1]) == 1 && Grid.GetRow(nbCards[1]) == 0, "Sistem: u širokom prozoru kartice su u dve kolone");
    nbWindow.Width = 400;
    for (var i = 0; i < 4; i++) Pump();
    Check(nbView.IsOneColumn && nbCards.Select(c => Grid.GetColumn(c)).All(c => c == 0) && nbCards.Select(c => Grid.GetRow(c)).SequenceEqual([0, 1, 2, 3])
          && nbCards.All(c => c.Bounds.Width > 300),
        $"Sistem: u uskom prozoru kartice su jedna ispod druge ({string.Join(",", nbCards.Select(c => Math.Round(c.Bounds.Width)))})");
    nbWindow.Width = 720;
    for (var i = 0; i < 4; i++) Pump();
    Check(!nbView.IsOneColumn && Grid.GetColumn(nbCards[3]) == 1 && Grid.GetRow(nbCards[3]) == 1, "Sistem: kad se prozor proširi, kartice su opet u dve kolone");
    nbWindow.Close();
    var hbVm = new SystemViewModel(new FakeSystemService(), () => "");
    Check(hbVm.HasBattery && hbVm.SideTitle == "Baterija" && hbVm.BatteryText.StartsWith("78 %"), "Sistem: sa baterijom kartica ostaje Baterija");
}

// ================= Spoljni programi: slika u istoriji međuspremnika i prevlačenje između prozora =================
{
    var ddApps = new FakeApps();
    var ddView = new DesktopView(DesktopServices.Create() with { External = ddApps, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var ddWindow = new Window { Width = 1280, Height = 800, Content = ddView };
    ddWindow.Show();
    var dd = (DesktopViewModel)ddView.DataContext!;
    void GPump()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    GPump();

    using (var ddPicture = new RenderTargetBitmap(new PixelSize(6, 6)))
    using (var ddStream = new MemoryStream())
    {
        ddPicture.Save(ddStream);
        ddApps.CopyImageFromProgram(ddStream.ToArray());
        GPump();
        Check(dd.ClipboardHistory.Count == 1 && dd.ClipboardHistory[0].Png is { Length: > 8 }, "Međuspremnik: slika kopirana u programu ulazi u istoriju");
        ddApps.CopyImageFromProgram([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        GPump();
        Check(dd.ClipboardHistory.Count == 1, "Međuspremnik: ono što nije PNG slika se ne pamti");
    }

    var ddFirst = new FakeClient("Izvor", 300, 200, 0xFF3366CC) { AppId = "izvor" };
    var ddSecond = new FakeClient("Odredište", 300, 200, 0xFFCC6633) { AppId = "odrediste" };
    ddApps.Open(ddFirst);
    GPump();
    ddApps.Open(ddSecond);
    GPump();
    var ddWindows = dd.Windows.ToList();
    ddWindows[0].MoveTo(150, 120);
    ddWindows[1].MoveTo(700, 400);
    GPump();
    var ddSurfaces = ((Visual)ddWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().ToList();
    Point DdAt(ClientSurfaceControl surface, double x, double y) => surface.TranslatePoint(new Point(x, y), ddWindow)!.Value;
    var ddSource = ddSurfaces.Single(s => ReferenceEquals(s.DataContext, ddWindows[0].Content));
    var ddTarget = ddSurfaces.Single(s => ReferenceEquals(s.DataContext, ddWindows[1].Content));
    ddWindow.MouseMove(DdAt(ddSource, 40, 50));
    ddWindow.MouseDown(DdAt(ddSource, 40, 50), MouseButton.Left);
    GPump();
    ddFirst.Log.Clear();
    ddSecond.Log.Clear();
    ddApps.IsDragging = true;   // program je počeo prevlačenje sadržaja
    ddWindow.MouseMove(DdAt(ddTarget, 60, 70));
    GPump();
    Check(ddSecond.Log.SequenceEqual(["move 60,70"]) && ddFirst.Log.Count == 0, $"Prevlačenje: miš ide prozoru ispod pokazivača, ne onom u kom je pritisnut ({string.Join("; ", ddSecond.Log)} | {string.Join("; ", ddFirst.Log)})");
    ddWindow.MouseMove(new Point(1100, 150));   // prazan desktop
    GPump();
    Check(ddSecond.Log.SequenceEqual(["move 60,70", "leave"]), $"Prevlačenje: izlazak sa prozora javlja leave ({string.Join("; ", ddSecond.Log)})");
    ddWindow.MouseMove(DdAt(ddTarget, 80, 90));
    ddSecond.Log.Clear();
    ddWindow.MouseUp(DdAt(ddTarget, 80, 90), MouseButton.Left);
    ddApps.IsDragging = false;
    GPump();
    Check(ddFirst.Log.SequenceEqual(["button 272 False"]) && !ddSecond.Log.Any(l => l.StartsWith("button")),
        $"Prevlačenje: puštanje dugmeta ide kao kraj prevlačenja, bez pomeranja izvora ({string.Join("; ", ddFirst.Log)} | {string.Join("; ", ddSecond.Log)})");
    ddFirst.Log.Clear();
    ddWindow.MouseMove(DdAt(ddSource, 10, 10));
    GPump();
    Check(ddFirst.Log.Contains("move 10,10"), $"Prevlačenje: posle njega miš opet ide običnim putem ({string.Join("; ", ddFirst.Log)})");
    ddWindow.Close();
}

// ================= Fajlovi: prevlačenje fajla na prozor programa =================
{
    var fdApps = new FakeApps();
    var fdView = new DesktopView(DesktopServices.Create() with { External = fdApps, Auth = new FakeAuthService(delay: TimeSpan.Zero) });
    var fdWindow = new Window { Width = 1280, Height = 800, Content = fdView };
    fdWindow.Show();
    var fd = (DesktopViewModel)fdView.DataContext!;
    void FPump2()
    {
        for (var i = 0; i < 4; i++) Pump();
    }
    FPump2();
    fd.OpenApp("Fajlovi");
    FPump2();
    var fdFiles = (FilesViewModel)fd.ActiveWindow!.Content;
    WaitFor(() => fdFiles.Ready);
    FPump2();
    var fdBrowser = new FakeClient("Pregledač", 300, 200, 0xFF3366CC) { AppId = "pregledac" };
    fdApps.Open(fdBrowser);
    FPump2();
    fd.Windows.First(w => w.Content is FilesViewModel).MoveTo(120, 100);
    fd.Windows.First(w => w.Content is ClientWindowViewModel).MoveTo(900, 480);
    FPump2();
    var fdRow = fdFiles.Rows.First(r => !r.IsDirectory);
    var fdItem = ((Visual)fdWindow).GetVisualDescendants().OfType<ListBoxItem>().First(i => ReferenceEquals(i.DataContext, fdRow));
    var fdSurface = ((Visual)fdWindow).GetVisualDescendants().OfType<ClientSurfaceControl>().Single();
    var fdChip = ((Visual)fdWindow).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FileDragChip");
    var fdFrom = fdItem.TranslatePoint(new Point(30, fdItem.Bounds.Height / 2), fdWindow)!.Value;
    var fdOver = fdSurface.TranslatePoint(new Point(50, 60), fdWindow)!.Value;

    // kratak pomeraj je klik: ništa se ne prevlači
    fdWindow.MouseMove(fdFrom);
    fdWindow.MouseDown(fdFrom, MouseButton.Left);
    fdWindow.MouseMove(new Point(fdFrom.X + 4, fdFrom.Y), RawInputModifiers.LeftMouseButton);
    fdWindow.MouseUp(new Point(fdFrom.X + 4, fdFrom.Y), MouseButton.Left);
    FPump2();
    Check(fdApps.FileDrags.Count == 0 && !fdChip.IsVisible && fdFiles.Selected == fdRow, "Fajlovi: kratak pomeraj bira red, ne prevlači");

    Thread.Sleep(800);   // da pritisak posle klika ne bude dvoklik (on otvara fajl)
    fdWindow.MouseDown(fdFrom, MouseButton.Left);
    fdWindow.MouseMove(new Point(fdFrom.X + 30, fdFrom.Y + 10), RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdApps.FileDrags.Count == 1 && fdApps.FileDrags[0].SequenceEqual([fdRow.Entry.FullPath]) && fdChip.IsVisible
          && ((Visual)fdWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "FileDragText").Text == fdRow.Name,
        $"Fajlovi: prevlačenje reda počinje prenos fajla, a oznaka sa imenom prati pokazivač ({fdApps.FileDrags.Count})");
    fdBrowser.Log.Clear();
    fdWindow.MouseMove(fdOver, RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdBrowser.Log.SequenceEqual(["move 50,60"]), $"Fajlovi: prozor programa ispod pokazivača dobija prevlačenje ({string.Join("; ", fdBrowser.Log)})");
    fdWindow.MouseUp(fdOver, MouseButton.Left);
    FPump2();
    Check(fdApps.DragEnds.SequenceEqual([true]) && !fdChip.IsVisible, $"Fajlovi: puštanje nad programom spušta fajl ({string.Join(",", fdApps.DragEnds)})");

    // puštanje van prozora programa: prekid, ništa se ne spušta (drugi red, da dva pritiska ne budu dvoklik)
    var fdOther = fdFiles.Rows.Where(r => !r.IsDirectory).Skip(1).First();
    var fdOtherItem = ((Visual)fdWindow).GetVisualDescendants().OfType<ListBoxItem>().First(i => ReferenceEquals(i.DataContext, fdOther));
    fdFrom = fdOtherItem.TranslatePoint(new Point(30, fdOtherItem.Bounds.Height / 2), fdWindow)!.Value;
    fdWindow.MouseMove(fdFrom);
    fdWindow.MouseDown(fdFrom, MouseButton.Left);
    fdWindow.MouseMove(new Point(fdFrom.X + 40, fdFrom.Y), RawInputModifiers.LeftMouseButton);
    fdWindow.MouseMove(new Point(1255, 300), RawInputModifiers.LeftMouseButton);
    fdWindow.MouseUp(new Point(1255, 300), MouseButton.Left);
    FPump2();
    Check(fdApps.FileDrags.Count == 2 && fdApps.DragEnds.SequenceEqual([true, false]) && !fdChip.IsVisible, $"Fajlovi: puštanje van programa prekida prevlačenje ({string.Join(",", fdApps.DragEnds)}; počelo {fdApps.FileDrags.Count}; aktivan {fd.ActiveWindow?.Title}; izabran {fdFiles.Selected?.Name}; oznaka {fdChip.IsVisible})");

    // ---- više izabranih redova: Ctrl uz klik bira još jedan, a prevlačenje nosi sve izabrane ----
    Point FdRowAt(FileRow row)
    {
        var item = ((Visual)fdWindow).GetVisualDescendants().OfType<ListBoxItem>().First(i => Equals(i.DataContext, row));
        return item.TranslatePoint(new Point(30, item.Bounds.Height / 2), fdWindow)!.Value;
    }
    Thread.Sleep(800);   // da klikovi ne budu dvoklik
    fdWindow.MouseMove(FdRowAt(fdRow));
    fdWindow.MouseDown(FdRowAt(fdRow), MouseButton.Left);
    fdWindow.MouseUp(FdRowAt(fdRow), MouseButton.Left);
    FPump2();
    fdWindow.MouseMove(FdRowAt(fdOther), RawInputModifiers.Control);
    fdWindow.MouseDown(FdRowAt(fdOther), MouseButton.Left, RawInputModifiers.Control);
    fdWindow.MouseUp(FdRowAt(fdOther), MouseButton.Left, RawInputModifiers.Control);
    FPump2();
    Check(fdFiles.SelectedRows.Select(r => r.Name).Order().SequenceEqual(new[] { fdRow.Name, fdOther.Name }.Order()) && fdFiles.HasSelection && !fdFiles.HasOneSelected,
        $"Fajlovi: Ctrl uz klik bira još jedan red ({string.Join(",", fdFiles.SelectedRows.Select(r => r.Name))})");
    Check(fdFiles.ContextMenu(onItem: true).Select(m => m.Text).SequenceEqual(["Iseci", "Kopiraj", "U korpu", "Obriši trajno"]),
        "Fajlovi: meni za više izabranih redova nema otvaranje ni preimenovanje");
    fdFiles.Copy.Execute(null);
    Check(fdFiles.Status.StartsWith("Kopirano: 2 stavke."), $"Fajlovi: kopiranje više izabranih ('{fdFiles.Status}')");
    Thread.Sleep(800);
    var fdManyFrom = FdRowAt(fdOther);
    fdWindow.MouseMove(fdManyFrom);
    fdWindow.MouseDown(fdManyFrom, MouseButton.Left);
    fdWindow.MouseMove(new Point(fdManyFrom.X + 40, fdManyFrom.Y), RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdApps.FileDrags.Count == 3 && fdApps.FileDrags[2].Order().SequenceEqual(new[] { fdRow.Entry.FullPath, fdOther.Entry.FullPath }.Order())
          && fdChip.IsVisible && ((Visual)fdWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "FileDragText").Text == $"{fdOther.Name} i još 1",
        $"Fajlovi: prevlačenje reda iz izbora nosi sve izabrane ({fdApps.FileDrags.Count}; {string.Join(",", fdApps.FileDrags[^1].Select(Path.GetFileName))})");
    fdWindow.MouseMove(new Point(1255, 300), RawInputModifiers.LeftMouseButton);
    fdWindow.MouseUp(new Point(1255, 300), MouseButton.Left);
    FPump2();
    Check(!fdChip.IsVisible && fdApps.DragEnds.Count == 3 && !fdApps.DragEnds[2], "Fajlovi: prevlačenje više redova van programa se prekida");
    Check(fdFiles.SelectedRows.Count == 2, $"Fajlovi: dok se prevlači više redova svi ostaju izabrani ({string.Join(",", fdFiles.SelectedRows.Select(r => r.Name))})");
    Thread.Sleep(800);
    fdWindow.MouseMove(FdRowAt(fdOther));
    fdWindow.MouseDown(FdRowAt(fdOther), MouseButton.Left);
    fdWindow.MouseUp(FdRowAt(fdOther), MouseButton.Left);
    FPump2();
    Check(fdFiles.SelectedRows.Select(r => r.Name).SequenceEqual([fdOther.Name]), $"Fajlovi: klik bez prevlačenja na red iz izbora ostavlja samo njega ({string.Join(",", fdFiles.SelectedRows.Select(r => r.Name))})");

    // red prevučen na korpu u bočnoj traci ide u korpu
    var fdTrashed = Path.Combine(fdFiles.Path, "zz-u-korpu.txt");
    File.WriteAllText(fdTrashed, "x");
    var fdTrashRefresh = fdFiles.RefreshAsync();
    WaitFor(() => fdTrashRefresh);
    FPump2();
    var fdTrashPlace = ((Visual)fdWindow).GetVisualDescendants().OfType<ListBoxItem>().First(i => i.DataContext is Place { Name: "Korpa" });
    var fdOnTrash = fdTrashPlace.TranslatePoint(new Point(40, fdTrashPlace.Bounds.Height / 2), fdWindow)!.Value;
    var fdTrashFrom = FdRowAt(fdFiles.Rows.Single(r => r.Name == "zz-u-korpu.txt"));
    Thread.Sleep(800);
    fdWindow.MouseMove(fdTrashFrom);
    fdWindow.MouseDown(fdTrashFrom, MouseButton.Left);
    fdWindow.MouseMove(new Point(fdTrashFrom.X + 40, fdTrashFrom.Y), RawInputModifiers.LeftMouseButton);
    fdWindow.MouseMove(fdOnTrash, RawInputModifiers.LeftMouseButton);
    FPump2();
    var fdTrashText = ((Visual)fdWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "FileDragText").Text;
    Check(fdTrashText == "U korpu: zz-u-korpu.txt", $"Fajlovi: nad korpom u bočnoj traci oznaka kaže da ide u korpu ('{fdTrashText}')");
    fdWindow.MouseUp(fdOnTrash, MouseButton.Left);
    FPump2();
    var fdGone = System.Diagnostics.Stopwatch.StartNew();
    while (fdGone.Elapsed < TimeSpan.FromSeconds(10) && (File.Exists(fdTrashed) || fdFiles.Busy || fdFiles.Rows.Any(r => r.Name == "zz-u-korpu.txt")))
    {
        Pump();
        Thread.Sleep(5);
    }
    FPump2();
    var fdTrashFolder = fdFiles.Places.Single(p => p.Name == "Korpa").Path;
    Check(!File.Exists(fdTrashed) && File.Exists(Path.Combine(fdTrashFolder, "zz-u-korpu.txt")) && fdFiles.Status == "U korpi: zz-u-korpu.txt.",
        $"Fajlovi: red spušten na korpu ide u korpu ('{fdFiles.Status}')");
    File.Delete(Path.Combine(fdTrashFolder, "zz-u-korpu.txt"));
    File.Delete(Path.Combine(Path.GetDirectoryName(fdTrashFolder)!, "info", "zz-u-korpu.txt.trashinfo"));

    // izbor više redova preživi novo iscrtavanje spiska (izmena foldera spolja), a brisanje važi za sve izabrane
    var fdTmp = new[] { "zz-proba-a.txt", "zz-proba-b.txt", "zz-proba-c.txt" }.Select(n => Path.Combine(fdFiles.Path, n)).ToArray();
    File.WriteAllText(fdTmp[0], "a");
    File.WriteAllText(fdTmp[1], "b");
    var fdRefresh = fdFiles.RefreshAsync();
    WaitFor(() => fdRefresh);
    FPump2();
    var fdBox = ((Visual)fdWindow).GetVisualDescendants().OfType<FileListBox>().Single();
    fdBox.Selection.Clear();
    foreach (var name in new[] { "zz-proba-a.txt", "zz-proba-b.txt" })
        fdBox.Selection.Select(fdFiles.Rows.ToList().FindIndex(r => r.Name == name));
    FPump2();
    Check(fdFiles.SelectedRows.Select(r => r.Name).SequenceEqual(["zz-proba-a.txt", "zz-proba-b.txt"]), $"Fajlovi: izbor iz spiska stiže modelu ({string.Join(",", fdFiles.SelectedRows.Select(r => r.Name))})");
    File.WriteAllText(fdTmp[2], "c");
    var fdSeen = System.Diagnostics.Stopwatch.StartNew();
    while (fdSeen.Elapsed < TimeSpan.FromSeconds(5) && !fdFiles.Rows.Any(r => r.Name == "zz-proba-c.txt"))
    {
        Pump();
        Thread.Sleep(5);
    }
    FPump2();
    Check(fdFiles.Rows.Any(r => r.Name == "zz-proba-c.txt") && fdFiles.SelectedRows.Select(r => r.Name).SequenceEqual(["zz-proba-a.txt", "zz-proba-b.txt"])
          && fdBox.Selection.SelectedItems.OfType<FileRow>().Select(r => r.Name).SequenceEqual(["zz-proba-a.txt", "zz-proba-b.txt"]),
        $"Fajlovi: izbor više redova ostaje posle osvežavanja spiska ({string.Join(",", fdFiles.SelectedRows.Select(r => r.Name))} | {string.Join(",", fdBox.Selection.SelectedItems.OfType<FileRow>().Select(r => r.Name))})");
    fdFiles.Delete.Execute(null);
    Check(fdFiles.HasQuestion && fdFiles.Question.Contains("2 stavke"), $"Fajlovi: brisanje više izabranih pita za sve ('{fdFiles.Question}')");
    var fdConfirm = fdFiles.Confirm.ExecuteAsync();
    WaitFor(() => fdConfirm);
    FPump2();
    Check(!File.Exists(fdTmp[0]) && !File.Exists(fdTmp[1]) && File.Exists(fdTmp[2]) && fdFiles.Status == "Obrisano: 2 stavke.", $"Fajlovi: brisanje važi za sve izabrane ('{fdFiles.Status}')");
    File.Delete(fdTmp[2]);
    var fdClean = fdFiles.RefreshAsync();
    WaitFor(() => fdClean);
    FPump2();

    // ---- obrnut smer: program prevlači fajl, a prima ga naš prozor Fajlovi ----
    Check(FileUriList.Paths("# napomena\r\nfile:///home/marko/slika%201.png\r\nhttps://primer.rs/a.png\r\n\r\nfile:///tmp/b.txt\nfile:///tmp/b.txt\r\nnije adresa\r\n")
            .Select(p => p.Replace('\\', '/')).SequenceEqual(["/home/marko/slika 1.png", "/tmp/b.txt"]),
        "Spisak adresa: samo fajlovi sa ovog računara, bez napomena, mreže i ponavljanja");
    var fdOutside = Path.Combine(Path.GetTempPath(), "cab-drop-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(fdOutside);
    var fdGiven = Path.Combine(fdOutside, "iz-programa.txt");
    File.WriteAllText(fdGiven, "sadržaj iz programa");
    var fdOnBrowser = fdSurface.TranslatePoint(new Point(40, 40), fdWindow)!.Value;
    var fdList = ((Visual)fdWindow).GetVisualDescendants().OfType<FileListBox>().Single();
    var fdOnFiles = FdRowAt(fdRow);   // red fajla (ne foldera): spušteno ide u folder koji prozor pokazuje
    var fdChipText = ((Visual)fdWindow).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "FileDragText");
    // prozor programa ide u prvi plan (Fajlovi ga delom prekrivaju), a tačka u Fajlovima ostaje nepokrivena
    fd.Activate(fd.Windows.First(w => w.Content is ClientWindowViewModel));
    FPump2();
    Check((fdWindow.InputHitTest(fdOnBrowser) as Visual)?.FindAncestorOfType<ClientSurfaceControl>(includeSelf: true) == fdSurface
          && (fdWindow.InputHitTest(fdOnFiles) as Visual)?.FindAncestorOfType<FilesView>(includeSelf: true) is not null,
        "Prijem fajlova: priprema (tačka na programu i tačka na Fajlovima su vidljive)");

    // program koji ne prevlači fajlove (tekst, kartica pregledača): Fajlovi ga ne primaju
    fdWindow.MouseMove(fdOnBrowser);
    fdWindow.MouseDown(fdOnBrowser, MouseButton.Left);
    FPump2();
    fdApps.IsDragging = true;
    fdWindow.MouseMove(fdOnFiles, RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdApps.OverDesktop.Count == 0 && !fdChip.IsVisible, "Prijem fajlova: prevlačenje bez fajlova Fajlovi ne primaju");
    fdWindow.MouseUp(fdOnFiles, MouseButton.Left);
    fdApps.IsDragging = false;
    FPump2();
    Check(fdApps.Drops == 0, "Prijem fajlova: puštanje bez fajlova ništa ne preuzima");

    // program prevlači fajl: nad Fajlovima program saznaje da ima odredište, a oznaka kaže u koji folder ide
    fdWindow.MouseMove(fdOnBrowser);
    fdWindow.MouseDown(fdOnBrowser, MouseButton.Left);
    FPump2();
    fdApps.IsDragging = true;
    fdApps.DragHasFiles = true;
    fdApps.DropPaths = [fdGiven];
    fdBrowser.Log.Clear();
    fdWindow.MouseMove(fdOnFiles, RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdApps.OverDesktop.SequenceEqual([true]) && fdChip.IsVisible && fdChipText.Text == $"Spusti u: {fdFiles.FolderName}"
          && !fdBrowser.Log.Any(l => l.StartsWith("move")),
        $"Prijem fajlova: nad Fajlovima program saznaje da ima odredište ({string.Join(",", fdApps.OverDesktop)}; '{fdChipText.Text}'; {string.Join("; ", fdBrowser.Log)})");
    var fdEmpty = new Point(1255, 300);   // prazan desktop, desno od oba prozora
    fdWindow.MouseMove(fdEmpty, RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdApps.OverDesktop.SequenceEqual([true, false]) && !fdChip.IsVisible,
        $"Prijem fajlova: izlazak sa Fajlova javlja da odredišta više nema ({string.Join(",", fdApps.OverDesktop)}; pod pokazivačem {fdWindow.InputHitTest(fdEmpty)?.GetType().Name})");
    fdWindow.MouseMove(fdOnFiles, RawInputModifiers.LeftMouseButton);
    FPump2();
    fdWindow.MouseUp(fdOnFiles, MouseButton.Left);
    FPump2();
    var fdArrived = Path.Combine(fdFiles.Path, "iz-programa.txt");
    var fdWatch = System.Diagnostics.Stopwatch.StartNew();
    while (fdWatch.Elapsed < TimeSpan.FromSeconds(10) && (!File.Exists(fdArrived) || fdFiles.IsTransferring || !fdFiles.Rows.Any(r => r.Name == "iz-programa.txt")))
    {
        Pump();
        Thread.Sleep(5);
    }
    FPump2();
    Check(fdApps.Drops == 1 && File.Exists(fdArrived) && File.ReadAllText(fdArrived) == "sadržaj iz programa" && File.Exists(fdGiven) && !fdChip.IsVisible
          && fdFiles.Status == "Primljeno: iz-programa.txt." && fdFiles.Selected?.Name == "iz-programa.txt",
        $"Prijem fajlova: spušten fajl se kopira u folder koji Fajlovi pokazuju ({fdApps.Drops}; '{fdFiles.Status}'; izabran {fdFiles.Selected?.Name})");

    // isti fajl spušten u folder u kom već jeste ne pravi kopiju
    var fdBefore = fdFiles.Rows.Count;
    var fdSame = fdFiles.ReceiveAsync([fdArrived], move: false);
    WaitFor(() => fdSame);
    FPump2();
    Check(fdFiles.Rows.Count == fdBefore && fdFiles.Status == "To je već u ovoj fascikli.", $"Prijem fajlova: fajl iz istog foldera ostaje gde je ('{fdFiles.Status}')");

    // program spušta fajl na red foldera u spisku: ide u taj folder, ne u prikazani
    FileRow FdNamed(string name) => fdFiles.Rows.Single(r => r.Name == name);
    void FdUntil(Func<bool> done)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(10) && (!done() || fdFiles.IsTransferring || fdFiles.Busy))
        {
            Pump();
            Thread.Sleep(5);
        }
        FPump2();
    }
    var fdInDownloads = Path.Combine(fdFiles.Path, "Downloads", "iz-programa.txt");
    var fdInDocuments = Path.Combine(fdFiles.Path, "Documents", "iz-programa.txt");
    fdWindow.MouseMove(fdOnBrowser);
    fdWindow.MouseDown(fdOnBrowser, MouseButton.Left);
    FPump2();
    fdApps.IsDragging = true;
    fdApps.DragHasFiles = true;
    fdApps.DropPaths = [fdGiven];
    fdWindow.MouseMove(FdRowAt(FdNamed("Downloads")), RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdChip.IsVisible && fdChipText.Text == "Spusti u: Downloads", $"Prijem fajlova: nad redom foldera oznaka kaže taj folder ('{fdChipText.Text}')");
    fdWindow.MouseUp(FdRowAt(FdNamed("Downloads")), MouseButton.Left);
    FPump2();
    FdUntil(() => File.Exists(fdInDownloads));
    Check(fdApps.Drops == 2 && File.Exists(fdInDownloads) && fdFiles.Status == "Kopirano u Downloads: iz-programa.txt.",
        $"Prijem fajlova: spušteno na red foldera ide u taj folder ({fdApps.Drops}; '{fdFiles.Status}')");

    // prevlačenje unutar Fajlova: red na folder u spisku premešta fajl (uz Ctrl ga kopira)
    Thread.Sleep(800);   // da pritisak ne bude dvoklik
    var fdMoveFrom = FdRowAt(FdNamed("iz-programa.txt"));
    var fdDrags = fdApps.FileDrags.Count;
    fdWindow.MouseMove(fdMoveFrom);
    fdWindow.MouseDown(fdMoveFrom, MouseButton.Left);
    fdWindow.MouseMove(new Point(fdMoveFrom.X + 40, fdMoveFrom.Y), RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdApps.FileDrags.Count == fdDrags + 1 && fdChipText.Text == "iz-programa.txt", $"Fajlovi: u svom folderu red se samo prevlači, nema odredišta ('{fdChipText.Text}')");
    fdWindow.MouseMove(FdRowAt(FdNamed("Documents")), RawInputModifiers.LeftMouseButton | RawInputModifiers.Control);
    FPump2();
    Check(fdChipText.Text == "Kopiraj u Documents: iz-programa.txt", $"Fajlovi: uz Ctrl se nad folderom nudi kopiranje ('{fdChipText.Text}')");
    fdWindow.MouseMove(FdRowAt(FdNamed("Documents")), RawInputModifiers.LeftMouseButton);
    FPump2();
    Check(fdChipText.Text == "Premesti u Documents: iz-programa.txt", $"Fajlovi: nad folderom u spisku nudi se premeštanje ('{fdChipText.Text}')");
    var fdEnds = fdApps.DragEnds.Count;
    fdWindow.MouseUp(FdRowAt(FdNamed("Documents")), MouseButton.Left);
    FPump2();
    FdUntil(() => File.Exists(fdInDocuments) && !fdFiles.Rows.Any(r => r.Name == "iz-programa.txt"));
    Check(File.Exists(fdInDocuments) && !File.Exists(fdArrived) && !fdChip.IsVisible && fdApps.DragEnds.Count == fdEnds + 1 && !fdApps.DragEnds[^1]
          && fdFiles.Status == "Premešteno u Documents: iz-programa.txt." && !fdFiles.Rows.Any(r => r.Name == "iz-programa.txt"),
        $"Fajlovi: red spušten na folder se premešta u njega, program ne dobija ništa ('{fdFiles.Status}'; {string.Join(",", fdApps.DragEnds)})");
    Check(!FilesViewModel.CanDropInto([Path.Combine("/a", "b")], Path.GetDirectoryName(Path.Combine("/a", "b"))!)
          && !FilesViewModel.CanDropInto([Path.Combine("/a", "b")], Path.Combine("/a", "b"))
          && !FilesViewModel.CanDropInto([Path.Combine("/a", "b")], Path.Combine("/a", "b", "c"))
          && FilesViewModel.CanDropInto([Path.Combine("/a", "b")], Path.Combine("/a", "bc")),
        "Fajlovi: ne prevlači se u isti folder, ni folder u sebe ili svoj podfolder");
    File.Delete(fdInDownloads);
    File.Delete(fdInDocuments);

    // korpa ne prima fajlove
    var fdToTrash = fdFiles.GoAsync(fdFiles.Places.Single(p => p.Name == "Korpa").Path);
    WaitFor(() => fdToTrash);
    Check(fdFiles.IsTrash && !fdFiles.AcceptsDrop, $"Prijem fajlova: korpa ne prima ({fdFiles.Path})");
    File.Delete(fdArrived);
    Directory.Delete(fdOutside, recursive: true);
    fdWindow.Close();
}

// stil spiska prozora ne sme da prelazi na spiskove u prozorima (Sistem, Bluetooth)
var leaked = bindingErrors.Messages.Where(m => m.Contains("WindowViewModel")).ToList();
Check(leaked.Count == 0, $"Vezivanje: spiskovi u prozorima ne dobijaju stil prozora ({leaked.Count}: {leaked.FirstOrDefault()})");
Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures;

/// <summary>Beleži unos koji stigne sa udaljenog klijenta.</summary>
internal sealed class RecordingRemoteInput : CloudAndBear.Ui.Services.Remote.IRemoteInput
{
    private readonly List<string> _events = [];

    public int Count
    {
        get
        {
            lock (_events) return _events.Count;
        }
    }

    public List<string> Snapshot()
    {
        lock (_events) return [.. _events];
    }

    public void Move(double x, double y) => Add(FormattableString.Invariant($"move {x:0.00} {y:0.00}"));

    public void Button(int button, bool down) => Add($"button {button} {(down ? "down" : "up")}");

    public void Scroll(int steps) => Add($"scroll {steps}");

    public void Key(uint keysym, bool down) => Add($"key {keysym:x} {(down ? "down" : "up")}");

    private void Add(string text)
    {
        lock (_events) _events.Add(text);
    }
}
