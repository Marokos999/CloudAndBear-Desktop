using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;
using CloudAndBear.Device;
using CloudAndBear.Ui.Input;

var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
}

const int A = 30, B = 48, C = 46, Q = 16, Y_US = 21, Z_US = 44, One = 2, LBracket = 26, Tab = 15, Left = 105,
    LShift = 42, RShift = 54, LCtrl = 29, LAlt = 56, RAlt = 100, Caps = 58, Enter = 28, F1 = 59;

KeyResult K(KeyTranslator t, int code, int value = 1) => t.OnKey(code, value)!.Value;

(KeyTranslator T, KeyboardLayoutService L, Func<int> Toggles) Make(string? file = null)
{
    var layouts = new KeyboardLayoutService(file);
    var toggles = 0;
    var t = new KeyTranslator(layouts, () => { toggles++; layouts.Next(); });
    return (t, layouts, () => toggles);
}

// ---- US ----
{
    var (t, _, _) = Make();
    var r = K(t, A);
    Check(r.Key == Key.A && r.Physical == PhysicalKey.A && r.Text == "a" && r.KeySymbol == "a" && r.Modifiers == RawInputModifiers.None && r.Down, "US: a");
    var up = K(t, A, 0);
    Check(!up.Down && up.Text is null && up.KeySymbol is null, "US: otpuštanje nema teksta");
    Check(K(t, A, 2).Text == "a", "US: ponavljanje daje isti tekst");

    K(t, LShift);
    Check(K(t, A).Text == "A" && K(t, One).Text == "!" && K(t, A).Modifiers == RawInputModifiers.Shift, "US: Shift daje velika slova i znakove");
    K(t, LShift, 0);
    Check(K(t, A).Text == "a", "US: posle Shift-a opet mala slova");

    K(t, Caps);
    K(t, Caps, 0);
    Check(K(t, A).Text == "A" && K(t, One).Text == "1", "US: Caps Lock menja samo slova");
    K(t, LShift);
    Check(K(t, A).Text == "a", "US: Caps Lock + Shift = mala slova");
    K(t, LShift, 0);
    K(t, Caps);
    K(t, Caps, 0);
    Check(K(t, A).Text == "a", "US: drugi Caps Lock isključuje");

    K(t, LCtrl);
    var ctrlC = K(t, C);
    Check(ctrlC.Key == Key.C && ctrlC.Modifiers == RawInputModifiers.Control && ctrlC.Text is null && ctrlC.KeySymbol is null, "US: Ctrl+C nema teksta ni znaka");
    K(t, LCtrl, 0);

    K(t, LAlt);
    var altB = K(t, B);
    Check(altB.Key == Key.B && altB.Modifiers == RawInputModifiers.Alt && altB.Text is null && altB.KeySymbol == "b", "US: Alt+B daje znak za prečice, ali ne i tekst (terminal šalje ESC b)");
    K(t, LAlt, 0);

    K(t, RAlt);
    var rAltB = K(t, B);
    Check(rAltB.Modifiers == RawInputModifiers.Alt && rAltB.Text is null && rAltB.KeySymbol == "b", "US: desni Alt je običan Alt");
    K(t, RAlt, 0);

    Check(t.OnKey(999, 1) is null, "nepoznat kod tastera se ignoriše");
    Check(K(t, Enter).Key == Key.Enter && K(t, Enter).Text is null && K(t, F1).Key == Key.F1, "US: Enter i F1 su tasteri bez teksta");

    K(t, LShift);
    t.ReleaseAll();
    Check(K(t, A).Text == "a" && K(t, A).Modifiers == RawInputModifiers.None, "ReleaseAll: Shift ne ostaje zaglavljen");
}

// ---- srpski rasporedi ----
{
    var (t, layouts, _) = Make();
    layouts.Next();   // SR
    Check(layouts.Current == KeyboardLayout.Serbian, "raspored: US -> SR");
    var z = K(t, Y_US);
    var y = K(t, Z_US);
    Check(z.Text == "z" && z.Key == Key.Z && y.Text == "y" && y.Key == Key.Y, "SR: z i y su zamenili mesta (QWERTZ), Key prati slovo");
    Check(K(t, LBracket).Text == "š" && K(t, 27).Text == "đ" && K(t, 39).Text == "č" && K(t, 40).Text == "ć" && K(t, 43).Text == "ž", "SR: š đ č ć ž");
    K(t, LShift);
    Check(K(t, LBracket).Text == "Š" && K(t, One).Text == "!" && K(t, 3).Text == "\"", "SR: Shift daje Š, !, \"");
    K(t, LShift, 0);
    K(t, RAlt);
    var altGrQ = K(t, Q);
    Check(altGrQ.Text == "\\" && altGrQ.Modifiers == RawInputModifiers.None, $"SR: AltGr+Q = \\ bez Alt modifikatora ('{altGrQ.Text}')");
    Check(K(t, 47).Text == "@" && K(t, 18).Text == "€", "SR: AltGr+V = @, AltGr+E = €");
    Check(K(t, A).Text is null, "SR: AltGr na tasteru bez trećeg nivoa ne daje ništa");
    K(t, RAlt, 0);
    Check(K(t, A).Text == "a", "SR: posle AltGr-a opet obična slova");

    layouts.Next();   // SR-US
    Check(layouts.Current == KeyboardLayout.SerbianUs, "raspored: SR -> SR-US");
    Check(K(t, LBracket).Text == "š" && K(t, Y_US).Text == "y" && K(t, 12).Text == "-", "SR-US: š na [, y i z kao na US");
    K(t, RAlt);
    Check(K(t, LBracket).Text == "[" && K(t, 27).Text == "]", "SR-US: AltGr vraća [ ]");
    K(t, LShift);
    Check(K(t, LBracket).Text == "{", "SR-US: AltGr+Shift vraća {");
    K(t, LShift, 0);
    K(t, RAlt, 0);

    layouts.Next();
    Check(layouts.Current == KeyboardLayout.Us && K(t, Y_US).Text == "y" || K(t, Y_US).Text == "y", "raspored: SR-US -> US (krug)");
    Check(layouts.Current == KeyboardLayout.Us, "raspored: posle tri promene opet US");
}

// ---- promena rasporeda sa Alt+Shift ----
{
    var (t, layouts, toggles) = Make();
    K(t, LAlt);
    K(t, LShift);
    Check(toggles() == 0, "Alt+Shift: ništa dok su pritisnuti");
    K(t, LShift, 0);
    Check(toggles() == 1 && layouts.Current == KeyboardLayout.Serbian, "Alt+Shift: raspored se menja kad se Shift pusti");
    K(t, LAlt, 0);
    Check(toggles() == 1, "Alt+Shift: puštanje Alt-a posle ne menja ponovo");

    K(t, LShift);
    K(t, LAlt);
    K(t, LAlt, 0);
    Check(toggles() == 2, "Shift pa Alt: takođe menja");
    K(t, LShift, 0);
    Check(toggles() == 2, "Shift pa Alt: jedna promena");

    K(t, LAlt);
    K(t, LShift);
    K(t, Left);
    K(t, Left, 0);
    K(t, LShift, 0);
    K(t, LAlt, 0);
    Check(toggles() == 2, "Alt+Shift+strelica (pomeranje prozora) ne menja raspored");

    K(t, LAlt);
    K(t, LShift);
    K(t, Tab);
    K(t, Tab, 0);
    K(t, LShift, 0);
    K(t, LAlt, 0);
    Check(toggles() == 2, "Alt+Shift+Tab (prethodni prozor) ne menja raspored");

    K(t, LAlt);
    K(t, LAlt, 0);
    Check(toggles() == 2, "sam Alt ne menja raspored");

    K(t, LAlt);
    K(t, RShift);
    K(t, RShift, 0);
    K(t, LAlt, 0);
    Check(toggles() == 3, "Alt + desni Shift takođe menja");
}

// ---- pamćenje rasporeda ----
{
    var dir = Path.Combine(Path.GetTempPath(), "cab-layout-test-" + Environment.ProcessId);
    var file = Path.Combine(dir, "stanje", "layout");   // folder ne postoji: servis ga pravi
    if (Directory.Exists(dir)) Directory.Delete(dir, true);

    var a = new KeyboardLayoutService(file);
    var changed = 0;
    a.Changed += () => changed++;
    Check(a.Current == KeyboardLayout.Us, "pamćenje: bez fajla je US");
    a.Next();
    Check(changed == 1 && File.ReadAllText(file) == "SR", $"pamćenje: izbor se upisuje i javlja se promena ('{File.ReadAllText(file)}')");
    var b = new KeyboardLayoutService(file);
    Check(b.Current == KeyboardLayout.Serbian, "pamćenje: novi servis čita sačuvani raspored");
    File.WriteAllText(file, "nepoznato");
    Check(new KeyboardLayoutService(file).Current == KeyboardLayout.Us, "pamćenje: nepoznato ime daje US");
    Check(new KeyboardLayoutService(Path.Combine(dir, "nema", "layout")).Current == KeyboardLayout.Us, "pamćenje: fajl koji ne postoji daje US");

    var noFile = new KeyboardLayoutService();
    noFile.Next();
    Check(noFile.Current == KeyboardLayout.Serbian, "bez fajla raspored važi do izlaska (pregled na PC-u)");
    Directory.Delete(dir, true);
}

// ---- tasteri za svetlinu ----
{
    var (t, _, _) = Make();
    var darker = K(t, 224);
    Check(darker.Key == DeviceKeys.BrightnessDown && darker.Text is null && K(t, 225).Key == DeviceKeys.BrightnessUp, "svetlina: tamnije (224) i svetlije (225)");
    // "Video Bus" na laptopu: samo tasteri za svetlinu (bitovi 224 i 225)
    Check(InputCapabilities.IsKeyboard("300000000 0 0 0"), "svetlina: uređaj samo sa tasterima za svetlinu se čita");
}

// ---- tasteri za zvuk i prepoznavanje uređaja ----
{
    var (t, _, _) = Make();
    var mute = K(t, 113);
    Check(mute.Key == Key.VolumeMute && mute.Physical == PhysicalKey.AudioVolumeMute && mute.Text is null, "zvuk: taster utišaj (113)");
    Check(K(t, 114).Key == Key.VolumeDown && K(t, 115).Key == Key.VolumeUp, "zvuk: tiše (114) i glasnije (115)");

    // capabilities/key: heksadecimalne reči po 64 bita, najniža poslednja
    string KeyBits(params int[] keys)
    {
        var words = new ulong[keys.Max() / 64 + 1];
        foreach (var key in keys) words[key / 64] |= 1UL << (key % 64);
        return string.Join(" ", words.Reverse().Select(w => w.ToString("x"))) + "\n";
    }

    Check(InputCapabilities.IsKeyboard(KeyBits(1, 30, 48)), "uređaji: tastatura sa slovima");
    Check(InputCapabilities.IsKeyboard(KeyBits(113, 114, 115, 164)), "uređaji: 'Consumer Control' samo sa tasterima za zvuk");
    Check(InputCapabilities.IsKeyboard(KeyBits(115)), "uređaji: dovoljan je jedan taster za zvuk");
    Check(!InputCapabilities.IsKeyboard(KeyBits(272, 273)), "uređaji: miš nije tastatura");
    Check(!InputCapabilities.IsKeyboard(KeyBits(116)), "uređaji: dugme za napajanje nije tastatura");
    Check(!InputCapabilities.IsKeyboard("") && !InputCapabilities.IsKeyboard("0\n") && !InputCapabilities.IsKeyboard("nije broj"), "uređaji: prazno ili neispravno");
}

// ---- sva dugmad miša ----
{
    Check(MouseButtons.Of(0x110, true) is (RawPointerEventType.LeftButtonDown, RawInputModifiers.LeftMouseButton)
          && MouseButtons.Of(0x111, true) is (RawPointerEventType.RightButtonDown, RawInputModifiers.RightMouseButton)
          && MouseButtons.Of(0x111, false) is (RawPointerEventType.RightButtonUp, _)
          && MouseButtons.Of(0x112, true) is (RawPointerEventType.MiddleButtonDown, _), "miš: levo, desno i srednje");
    Check(MouseButtons.Of(0x113, true) is (RawPointerEventType.XButton1Down, RawInputModifiers.XButton1MouseButton)
          && MouseButtons.Of(0x116, false) is (RawPointerEventType.XButton1Up, _), "miš: nazad (BTN_SIDE i BTN_BACK)");
    Check(MouseButtons.Of(0x114, true) is (RawPointerEventType.XButton2Down, RawInputModifiers.XButton2MouseButton)
          && MouseButtons.Of(0x115, false) is (RawPointerEventType.XButton2Up, _), "miš: napred (BTN_EXTRA i BTN_FORWARD)");
    var flags = MouseButtons.All.Select(c => MouseButtons.Of(c, true)!.Value.Flag).ToList();
    Check(MouseButtons.Of(0x117, true) is null && flags.Distinct().Count() == 5, "miš: pet dugmadi, nepoznato se preskače");

    var (t, _, _) = Make();
    var back = K(t, 158);
    var forward = K(t, 159);
    Check(back.Key == Key.BrowserBack && forward.Key == Key.BrowserForward && back.Text is null
          && EvdevKeys.CodeOf(back.Physical) == 158 && EvdevKeys.CodeOf(forward.Physical) == 159, "miš: 'nazad' i 'napred' kao tasteri idu programima");
    Check(InputCapabilities.IsKeyboard("c0000000 0 0"), "miš: uređaj samo sa tim tasterima se čita");
}

// ---- poruka kad ekran ne može da se otvori ----
{
    var missing = DisplayError.Describe(new DirectoryNotFoundException("Could not find a part of the path '/dev/dri'."), null);
    Check(missing.StartsWith("CloudAndBear Desktop ne može da otvori ekran: nema grafičke kartice"), "ekran: bez /dev/dri kaže da nema kartice");
    Check(missing.Contains("video i render") && missing.Contains("--card=") && !missing.Contains("   at "), "ekran: poruka kaže šta da se proveri, bez traga steka");
    var denied = DisplayError.Describe(new UnauthorizedAccessException("Access to the path '/dev/dri/card0' is denied."), "/dev/dri/card0");
    Check(denied.Contains("(/dev/dri/card0)") && denied.Contains("nema dozvole"), "ekran: nema dozvole za zadatu karticu");
    var other = DisplayError.Describe(new InvalidOperationException("Unable to find connected DRM connector"), null);
    Check(other.Contains("Unable to find connected DRM connector"), "ekran: ostale greške prenose svoju poruku");
    Check(DisplayError.ExitCode == 1, "ekran: izlazni kod 1 (servis ga broji kao pad)");
    var modeset = DisplayError.Describe(new Win32Exception(-13, "drmModeSetCrtc failed"), "/dev/dri/card0");
    Check(modeset.Contains("drmModeSetCrtc failed (errno 13)"), "ekran: uz grešku grafičke kartice ide errno");
}

// ---- čekanje da grafička kartica bude slobodna (umesto kartice: MemoryStream, zatvoren = CanRead false) ----
{
    var log = new List<string>();
    var clock = TimeSpan.Zero;
    var cards = new List<MemoryStream>();
    MemoryStream Card() { cards.Add(new MemoryStream()); return cards[^1]; }
    MemoryStream Open(Func<MemoryStream> open, Func<bool> ready) =>
        CardWait.Open(open, _ => ready(), log.Add, () => clock, pause => clock += pause);
    void Reset() { clock = TimeSpan.Zero; log.Clear(); cards.Clear(); }

    var card = Open(Card, () => true);
    Check(card.CanRead && cards.Count == 1 && clock == TimeSpan.Zero && log.Count == 0, "kartica: slobodna se uzima odmah, bez poruka");

    Reset();
    card = Open(Card, () => cards.Count == 4);
    Check(card == cards[3] && card.CanRead && cards.Take(3).All(c => !c.CanRead) && clock == 3 * CardWait.Pause,
        "kartica: zauzeta se zatvara i otvara ponovo dok ne bude naša");
    Check(log.Count == 2 && log[0].Contains("drži ga drugi program") && log[1].Contains("750 ms"),
        $"kartica: čekanje se javlja jednom, pa uspeh ({string.Join(" | ", log)})");

    Reset();
    card = Open(Card, () => false);
    Check(card.CanRead && card == cards[^1] && cards.Count == 21 && clock == CardWait.Budget && log.Count == 1,
        $"kartica: posle roka se vraća i zauzeta, da pravljenje ekrana javi grešku ({cards.Count} pokušaja)");

    Reset();
    var calls = 0;
    card = Open(() => ++calls < 3 ? throw new Win32Exception(13, "Couldn't open /dev/dri/card0") : Card(), () => true);
    Check(calls == 3 && card.CanRead && log.Count == 2 && log[0].Contains("errno 13"), "kartica: greška otvaranja se ponavlja i javlja sa errno");

    Reset();
    var thrown = false;
    try { Open(() => throw new Win32Exception(13, "Couldn't open /dev/dri/card0"), () => true); }
    catch (Win32Exception) { thrown = true; }
    Check(thrown && clock == CardWait.Budget, "kartica: trajna greška otvaranja se posle roka prosleđuje dalje");

    Reset(); calls = 0;
    var missingFolder = false;
    try { Open(() => { calls++; throw new DirectoryNotFoundException("/dev/dri"); }, () => true); }
    catch (DirectoryNotFoundException) { missingFolder = true; }
    Check(missingFolder && calls == 1 && clock == TimeSpan.Zero, "kartica: bez grafičke kartice se ne čeka");
}

// ---- spoljni monitor: izbor rezolucije i smeštanje slike ----
{
    var full = new PixelSize(1920, 1080);
    Check(FrameCopy.ChooseMode([(new PixelSize(3840, 2160), true), (full, false)], full) == 1, "monitor: rezolucija kao na laptopu ima prednost");
    Check(FrameCopy.ChooseMode([(new PixelSize(800, 600), false), (new PixelSize(2560, 1440), true)], full) == 1, "monitor: inače ona koju preporučuje");
    Check(FrameCopy.ChooseMode([(new PixelSize(800, 600), false), (new PixelSize(640, 480), false)], full) == 0, "monitor: bez preporuke prva");
    Check(FrameCopy.ChooseMode([(full, false), (new PixelSize(2560, 1440), true)], null) == 1, "monitor: za proširenje svoja preporučena rezolucija");

    // slika kao iz glReadPixels: redovi odozdo nagore, sva 4 bajta tačke = 10*red (odozgo) + kolona + 1
    byte[] Picture(int width, int height) => Enumerable.Range(0, height).SelectMany(fromBottom =>
        Enumerable.Range(0, width).SelectMany(x => Enumerable.Repeat((byte)(10 * (height - 1 - fromBottom) + x + 1), 4))).ToArray();

    // ekran kao niz redova (prvi bajt svake tačke); višak u redu mora ostati netaknut
    string Placed(int sourceWidth, int sourceHeight, int width, int height, int padding = 0)
    {
        var pitch = width * 4 + padding;
        var screen = Marshal.AllocHGlobal(pitch * height);
        try
        {
            Marshal.Copy(new byte[pitch * height], 0, screen, pitch * height);
            FrameCopy.Place(Picture(sourceWidth, sourceHeight), new PixelSize(sourceWidth, sourceHeight), screen, new PixelSize(width, height), pitch);
            var bytes = new byte[pitch * height];
            Marshal.Copy(screen, bytes, 0, bytes.Length);
            var untouched = Enumerable.Range(0, height).All(y => bytes.Skip(y * pitch + width * 4).Take(padding).All(b => b == 0));
            return (untouched ? "" : "višak! ") + string.Join(" / ", Enumerable.Range(0, height)
                .Select(y => string.Join(",", Enumerable.Range(0, width).Select(x => bytes[y * pitch + x * 4]))));
        }
        finally
        {
            Marshal.FreeHGlobal(screen);
        }
    }

    var same = Placed(3, 2, 3, 2, padding: 8);
    Check(same == "1,2,3 / 11,12,13", $"monitor: slika se okreće uspravno, razmak na kraju reda ostaje ({same})");
    var centered = Placed(2, 2, 4, 4);
    Check(centered == "0,0,0,0 / 0,1,2,0 / 0,11,12,0 / 0,0,0,0", $"monitor: manja slika ide u sredinu ({centered})");
    var cropped = Placed(4, 4, 2, 2);
    Check(cropped == "12,13 / 22,23", $"monitor: veća slika se seče po ivicama ({cropped})");
}

// ---- proširena radna površina: raspored dva ekrana i miš na njima ----
{
    var panel = new PixelSize(1920, 1080);
    var right = ScreenArrangement.SideBySide(panel, new PixelSize(2560, 1440), monitorOnLeft: false);
    Check(right.Total == new PixelSize(4480, 1440) && right.Panel == new PixelRect(0, 0, 1920, 1080)
          && right.Monitor == new PixelRect(1920, 0, 2560, 1440), $"proširenje: monitor desno ({right.Total}, {right.Monitor})");
    var left = ScreenArrangement.SideBySide(panel, new PixelSize(1280, 720), monitorOnLeft: true);
    Check(left.Total == new PixelSize(3200, 1080) && left.Monitor == new PixelRect(0, 0, 1280, 720)
          && left.Panel == new PixelRect(1280, 0, 1920, 1080), $"proširenje: monitor levo ({left.Total}, {left.Panel})");
    var scaled = right.ToLayout(2);
    Check(scaled.Primary == new Rect(0, 0, 960, 540) && scaled.Secondary == new Rect(960, 0, 1280, 720), $"proširenje: mere pogleda po razmeri ({scaled})");

    Rect[] screens = [new(0, 0, 1920, 1080), new(1920, 0, 1280, 720)];
    Check(ScreenArrangement.Clamp(new Point(500, 900), screens) == new Point(500, 900)
          && ScreenArrangement.Clamp(new Point(2500, 100), screens) == new Point(2500, 100), "proširenje: miš na bilo kom ekranu ostaje gde je");
    Check(ScreenArrangement.Clamp(new Point(2500, 900), screens) == new Point(2500, 719), "proširenje: ispod nižeg ekrana miš staje na njegovoj ivici");
    Check(ScreenArrangement.Clamp(new Point(1930, 1000), screens) == new Point(1919, 1000), "proširenje: u praznini bliži je viši ekran");
    Check(ScreenArrangement.Clamp(new Point(9000, -50), screens) == new Point(3199, 0), "proširenje: van svega miš staje na uglu");
}

// ---- spoljni monitor: koji priključak se prikazuje ----
{
    var drm = Directory.CreateTempSubdirectory("cab-drm-").FullName;
    void Port(string name, bool connected)
    {
        Directory.CreateDirectory(Path.Combine(drm, name));
        File.WriteAllText(Path.Combine(drm, name, "status"), connected ? "connected\n" : "disconnected\n");
    }

    Port("card0-eDP-1", true);
    Port("card0-DP-1", true);
    Port("card1-HDMI-A-1", false);
    Directory.CreateDirectory(Path.Combine(drm, "card1"));
    var tracker = new MonitorTracker(drm, "card0");
    Check(tracker.Choose(null) is null, "monitor: priključci glavne kartice i isključeni se preskaču");

    Port("card1-HDMI-A-1", true);
    var hdmi = tracker.Choose(null);
    Check(hdmi == new MonitorTracker.Port("card1", "HDMI-A-1") && hdmi.Device == "/dev/dri/card1", $"monitor: priključen na drugoj kartici ({hdmi})");

    Port("card1-DP-3", true);
    Check(tracker.Choose(hdmi) == hdmi, "monitor: trenutni ostaje dok je priključen");

    tracker.Failed(hdmi!);
    var next = tracker.Choose(null);
    Check(next?.Connector == "DP-3", "monitor: posle greške se uzima drugi");
    tracker.Failed(next!);
    Check(tracker.Choose(null) is null, "monitor: neispravni se ne pokušavaju ponovo");

    Port("card1-HDMI-A-1", false);
    var gone = tracker.Choose(null);
    Port("card1-HDMI-A-1", true);
    Check(gone is null && tracker.Choose(null) == hdmi, "monitor: ponovo priključen se pokušava opet");

    Check(new MonitorTracker(Path.Combine(drm, "nema"), "card0").Choose(null) is null, "monitor: bez /sys/class/drm nema monitora");
    Directory.Delete(drm, true);
}

// ================= Korisnička sesija =================
{
    var environment = new Dictionary<string, string> { ["WAYLAND_DISPLAY"] = "wayland-cab", ["XDG_CURRENT_DESKTOP"] = "CloudAndBear", ["QT_QPA_PLATFORM"] = "" };
    var commands = SessionSetup.Commands(name => environment.GetValueOrDefault(name)).Select(c => string.Join(" ", c)).ToList();
    Check(commands.Count == 3 && commands[0] == "daemon-reload" && commands[1] == "import-environment WAYLAND_DISPLAY XDG_CURRENT_DESKTOP"
          && commands[2].StartsWith("start --no-block pipewire.socket ") && commands[2].Contains("wireplumber.service"),
        $"sesija: novo učitavanje, okruženje pa zvuk ({string.Join(" | ", commands)})");
    Check(SessionSetup.Commands(_ => null).Select(c => c[0]).SequenceEqual(["daemon-reload", "start"]), "sesija: bez promenljivih ništa se ne uvozi");
}

Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures;
