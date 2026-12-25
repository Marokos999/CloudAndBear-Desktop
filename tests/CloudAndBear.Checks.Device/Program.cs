using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;
using CloudAndBear.Device;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;

var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
}

// PowerInput zatvara svoje fajlove na pozadinskoj niti malo posle Dispose, pa brisanje foldera ume da stigne pre toga
void DeleteWhenFree(string dir)
{
    for (var attempt = 0; ; attempt++)
    {
        try
        {
            Directory.Delete(dir, true);
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 20)
        {
            Thread.Sleep(100);
        }
    }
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
    Check(t.Modifiers == RawInputModifiers.Shift, "Modifikatori: pritisnut Shift se vidi i bez novog tastera (čita ga miš za klik uz Shift)");
    K(t, LShift, 0);
    Check(K(t, A).Text == "a", "US: posle Shift-a opet mala slova");
    t.OnKey(29, 1);
    Check(t.Modifiers == RawInputModifiers.Control, "Modifikatori: pritisnut Ctrl (klik uz Ctrl bira još jednu stavku)");
    t.OnKey(29, 0);
    Check(t.Modifiers == RawInputModifiers.None, "Modifikatori: posle otpuštanja nema nijednog");
    t.OnKey(29, 1);
    t.ReleaseAll();
    Check(t.Modifiers == RawInputModifiers.None, "Modifikatori: isključena tastatura ih skida");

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
    Check(changed == 1 && File.ReadAllLines(file) is ["SR", "US;SR;SR-US"], $"pamćenje: izbor i uključeni rasporedi se upisuju i javlja se promena ('{File.ReadAllText(file).ReplaceLineEndings("|")}')");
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

// ---- numerički deo i ostali tasteri ----
{
    var (t, layouts, _) = Make();
    var seven = K(t, 71);
    Check(seven.Key == Key.NumPad7 && seven.Text == "7" && seven.Physical == PhysicalKey.NumPad7, "numerički deo: sa Num Lock-om piše cifru");
    Check(K(t, 55).Text == "*" && K(t, 74).Text == "-" && K(t, 78).Text == "+" && K(t, 98).Text == "/" && K(t, 83).Text == "."
          && K(t, 96) is { Key: Key.Enter, Physical: PhysicalKey.NumPadEnter }, "numerički deo: znaci, tačka i Enter");
    K(t, 69); K(t, 69, 0);
    var home = K(t, 71);
    Check(!t.NumLock && home.Key == Key.Home && home.Text is null && home.Physical == PhysicalKey.NumPad7, "numerički deo: bez Num Lock-a pomera (Home)");
    Check(K(t, 72).Key == Key.Up && K(t, 75).Key == Key.Left && K(t, 81).Key == Key.PageDown && K(t, 83).Key == Key.Delete && K(t, 76).Key == Key.Clear
          && K(t, 78).Text == "+", "numerički deo: strelice i Delete, znaci i dalje pišu");
    K(t, 69); K(t, 69, 0);
    K(t, 42);
    Check(t.NumLock && K(t, 79) is { Key: Key.End, Text: null }, "numerički deo: uz Shift pomera i sa Num Lock-om");
    K(t, 42, 0);
    layouts.Select(KeyboardLayout.Serbian);
    Check(K(t, 83).Text == ",", "numerički deo: na srpskom rasporedu piše zarez");

    Check(K(t, 127).Key == Key.Apps && K(t, 99).Key == Key.Snapshot && K(t, 183).Key == Key.F13 && K(t, 194).Key == Key.F24
          && K(t, 164).Key == Key.MediaPlayPause && K(t, 70).Key == Key.Scroll, "tasteri: meni, PrintScreen, F13-F24, muzika, Scroll Lock");
    var lost = Enumerable.Range(1, 255).Where(code => code is not (113 or 114 or 115 or 224 or 225))
        .Where(code => t.OnKey(code, 1) is { } r && (r.Physical == PhysicalKey.None || EvdevKeys.CodeOf(r.Physical) != code)).ToList();
    Check(lost.Count == 0, $"tasteri: programi dobijaju svaki taster istim kodom ({string.Join(",", lost)})");
    Check(new[] { 82, 69, 127, 163 }.All(code => InputCapabilities.IsKeyboard((code < 64 ? $"{1UL << code:x}" : $"{1UL << (code - 64 * (code / 64)):x}" + string.Concat(Enumerable.Repeat(" 0", code / 64))) + "\n")),
        "uređaji: zaseban numerički deo, tasteri za muziku i 'meni' se čitaju");
}

// ---- podešavanja miša i dodirne table ----
{
    var mouse = PointerConfig.For(new DesktopSettings(), false);
    var pad = PointerConfig.For(new DesktopSettings(), true);
    Check(mouse is { LeftHanded: false, Speed: 0, Flat: false, NaturalScroll: false, Tap: false, Click: null, ScrollFactor: 1, SendEvents: 0 },
        "podešavanja: miš bez podešavanja");
    Check(pad is { Tap: true, TapDrag: true, Click: TouchpadClick.Fingers, DisableWhileTyping: true, NaturalScroll: true, SendEvents: 0, ScrollFactor: 1 },
        "podešavanja: dodirna tabla podrazumevano (dodir, dva prsta za desni klik, miruje dok se kuca)");
    var changed = new DesktopSettings(Mouse: new MouseSettings(LeftHanded: true, Speed: -50, Acceleration: false, NaturalScroll: true, ScrollSpeed: 200),
        Touchpad: new TouchpadSettings(TapToClick: false, Click: TouchpadClick.Corner, OffWithMouse: true, Speed: 40));
    Check(PointerConfig.For(changed, false) is { LeftHanded: true, Speed: -0.5, Flat: true, NaturalScroll: true, ScrollFactor: 2 }
          && PointerConfig.For(changed, true) is { LeftHanded: true, Speed: 0.4, Flat: false, Tap: false, Click: TouchpadClick.Corner, SendEvents: 2 },
        "podešavanja: promenjena stižu uređajima");
    Check(PointerConfig.For(new DesktopSettings(Touchpad: new TouchpadSettings(Enabled: false, OffWithMouse: true)), true).SendEvents == 1,
        "podešavanja: isključena dodirna tabla");

    Check(MouseButtons.Remap(0x113, ExtraRightClick.Back) == 0x111 && MouseButtons.Remap(158, ExtraRightClick.Back) == 0x111
          && MouseButtons.Remap(0x114, ExtraRightClick.Back) == 0x114 && MouseButtons.Remap(0x114, ExtraRightClick.Forward) == 0x111
          && MouseButtons.Remap(0x112, ExtraRightClick.Middle) == 0x111 && MouseButtons.Remap(0x113, ExtraRightClick.None) == 0x113
          && MouseButtons.Remap(0x110, ExtraRightClick.Back) == 0x110, "podešavanja: drugo dugme radi kao desni klik samo kad je izabrano");

    var file = Path.Combine(Path.GetTempPath(), "cab-input-" + Guid.NewGuid().ToString("N") + ".json");
    File.WriteAllText(file, "{\"AnimatedWallpaper\":false}");
    var old = new SettingsService(file);
    Check(old.Current.Mouse is null && old.Current.TouchpadOrDefault().TapToClick && old.Current.KeysOrDefault() is { RepeatDelay: 500, RepeatRate: 30, NumLock: true },
        "podešavanja: stari fajl dobija podrazumevana");
    old.Update(s => s with { Mouse = new MouseSettings(Speed: 500, ExtraRightClick: ExtraRightClick.Back), Keys = new InputKeyboardSettings(10, 500, false) });
    var again = new SettingsService(file).Current;
    Check(again.Mouse is { Speed: 100, ExtraRightClick: ExtraRightClick.Back } && again.Keys is { RepeatDelay: 150, RepeatRate: 60, NumLock: false },
        "podešavanja: pamte se i drže u granicama");
    File.Delete(file);

    var locks = new KeyboardLocks();
    var told = 0;
    locks.Changed += () => told++;
    locks.Set(true, false);
    locks.Set(true, false);
    locks.Set(true, true);
    Check(told == 2 && locks is { NumLock: true, CapsLock: true }, "Num Lock i Caps Lock: javlja se samo promena");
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
    // monitor iznad ili ispod ekrana računara
    var above = ScreenArrangement.Stacked(panel, new PixelSize(2560, 1440), monitorAbove: true);
    var below = ScreenArrangement.Stacked(panel, new PixelSize(1280, 720), monitorAbove: false);
    Check(above.Total == new PixelSize(2560, panel.Height + 1440) && above.Monitor == new PixelRect(0, 0, 2560, 1440) && above.Panel == new PixelRect(0, 1440, panel.Width, panel.Height),
        "proširenje: monitor iznad, ekran računara ispod njega");
    Check(below.Total == new PixelSize(Math.Max(panel.Width, 1280), panel.Height + 720) && below.Panel == new PixelRect(0, 0, panel.Width, panel.Height)
          && below.Monitor == new PixelRect(0, panel.Height, 1280, 720), "proširenje: monitor ispod ekrana računara");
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

    // stoni računar: oba monitora na istoj kartici; ekran računara je na jednom priključku, drugi je spoljni monitor
    var mainDrm = drm;
    drm = Directory.CreateTempSubdirectory("cab-drm-pc-").FullName;
    Port("card0-DVI-D-1", true);
    Port("card0-HDMI-A-1", false);
    var sameCard = new MonitorTracker(drm, "card0", "DVI-D-1");
    Check(sameCard.Choose(null) is null, "monitor: priključak ekrana računara nije spoljni monitor");
    Port("card0-HDMI-A-1", true);
    var second = sameCard.Choose(null);
    Check(second == new MonitorTracker.Port("card0", "HDMI-A-1") && second.Device == "/dev/dri/card0", $"monitor: drugi priključak iste kartice ({second})");
    Check(new MonitorTracker(drm, "card0").Choose(null) is null, "monitor: kad se ne zna priključak ekrana računara, glavna kartica se ne dira");
    Directory.Delete(drm, true);
    drm = mainDrm;
    Check(new MonitorTracker(Path.Combine(drm, "nema"), "card0").Choose(null) is null, "monitor: bez /sys/class/drm nema monitora");
    // deljenje ekrana: opis formata i bafera za PipeWire (na uređaju ga je pw-cli pročitao kao Format, BGRx, 640x360, 0/1)
    var castFormat = SpaPod.VideoFormat(640, 360);
    Check(castFormat.Length == 136 && BitConverter.ToUInt32(castFormat, 0) == 128 && BitConverter.ToUInt32(castFormat, 4) == 15
          && BitConverter.ToUInt32(castFormat, 8) == 0x40003 && BitConverter.ToUInt32(castFormat, 12) == 3
          && BitConverter.ToUInt32(castFormat, 16 + 3 * 24 + 16) == 640 && BitConverter.ToUInt32(castFormat, 16 + 3 * 24 + 20) == 360,
        $"deljenje: format slike za PipeWire ({castFormat.Length} bajtova)");
    var castBuffers = SpaPod.Buffers(640, 360);
    Check(castBuffers.Length % 8 == 0 && BitConverter.ToUInt32(castBuffers, 0) == castBuffers.Length - 8 && BitConverter.ToUInt32(castBuffers, 8) == 0x40004
          && BitConverter.ToUInt32(castBuffers, 12) == 5, $"deljenje: opis bafera za PipeWire ({castBuffers.Length} bajtova)");
    Directory.Delete(drm, true);
}

// ================= Korisnička sesija =================
{
    var environment = new Dictionary<string, string> { ["WAYLAND_DISPLAY"] = "wayland-cab", ["XDG_CURRENT_DESKTOP"] = "CloudAndBear", ["QT_QPA_PLATFORM"] = "" };
    var commands = SessionSetup.Commands(name => environment.GetValueOrDefault(name)).Select(c => string.Join(" ", c)).ToList();
    Check(commands.Count == 4 && commands[3] == "try-restart --no-block xdg-desktop-portal-gtk.service xdg-desktop-portal.service" && commands[0] == "daemon-reload" && commands[1] == "import-environment WAYLAND_DISPLAY XDG_CURRENT_DESKTOP"
          && commands[2].StartsWith("start --no-block pipewire.socket ") && commands[2].Contains("wireplumber.service"),
        $"sesija: novo učitavanje, okruženje pa zvuk ({string.Join(" | ", commands)})");
    Check(SessionSetup.Commands(_ => null).Select(c => c[0]).SequenceEqual(["daemon-reload", "start", "try-restart"]), "sesija: bez promenljivih ništa se ne uvozi");
}

// ================= Poklopac i tasteri za napajanje =================
{
    Check(PowerInput.KeyOf(116) == PowerKey.Power && PowerInput.KeyOf(142) == PowerKey.Sleep && PowerInput.KeyOf(205) == PowerKey.Sleep
          && PowerInput.KeyOf(30) is null, "napajanje: kodovi tastera (116 napajanje, 142 i 205 mirovanje)");
    Check(InputCapabilities.Has("10000000000000 0", 116) && !InputCapabilities.Has("10000000000000 0", 117)
          && InputCapabilities.Has("1", 0) && !InputCapabilities.Has("0", 0) && !InputCapabilities.Has("", 5),
        "napajanje: bitovi iz sysfs-a (taster 116, prekidač poklopca)");

    var power = new PowerInput(inhibit: false);
    var lids = new List<bool>();
    var keys = new List<PowerKey>();
    power.LidChanged += lids.Add;
    power.KeyPressed += keys.Add;
    Check(!power.HasLid && !power.IsLidClosed, "napajanje: bez uređaja nema poklopca");
    power.Handle(5, 0, 1);
    power.Handle(5, 0, 1);   // isto stanje se ne javlja ponovo
    Check(lids.SequenceEqual([true]) && power.IsLidClosed, "napajanje: poklopac zatvoren (EV_SW SW_LID)");
    power.Handle(5, 0, 0);
    Check(lids.SequenceEqual([true, false]) && !power.IsLidClosed, "napajanje: poklopac otvoren");
    power.Handle(5, 1, 1);   // drugi prekidač (SW_TABLET_MODE) nije poklopac
    Check(lids.Count == 2, "napajanje: drugi prekidači se ignorišu");
    power.Handle(1, 116, 1);
    power.Handle(1, 116, 0);   // puštanje tastera se ne računa
    Check(keys.SequenceEqual([PowerKey.Power]), "napajanje: pritisak tastera za napajanje");
    power.Handle(1, 116, 1);   // isti taster javlja i drugi uređaj, odmah posle
    Check(keys.Count == 1, "napajanje: dvostruka prijava istog pritiska se računa jednom");
    Thread.Sleep(450);
    power.Handle(1, 142, 1);
    Check(keys.SequenceEqual([PowerKey.Power, PowerKey.Sleep]), "napajanje: taster za mirovanje");

    // uređaji iz foldera: poklopac i taster napajanja se nalaze po sysfs-u, a tastatura bez njih se preskače
    var root = Path.Combine(Path.GetTempPath(), "cab-power-" + Guid.NewGuid().ToString("N"));
    var input = Directory.CreateDirectory(Path.Combine(root, "dev")).FullName;
    var sys = Path.Combine(root, "sys");
    void Device(string name, string sw, string key, params (int Type, int Code, int Value)[] events)
    {
        var capabilities = Directory.CreateDirectory(Path.Combine(sys, name, "device", "capabilities")).FullName;
        File.WriteAllText(Path.Combine(capabilities, "sw"), sw);
        File.WriteAllText(Path.Combine(capabilities, "key"), key);
        var bytes = new List<byte>();
        foreach (var (type, code, value) in events)
        {
            bytes.AddRange(new byte[16]);
            bytes.AddRange(BitConverter.GetBytes((ushort)type));
            bytes.AddRange(BitConverter.GetBytes((ushort)code));
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        File.WriteAllBytes(Path.Combine(input, name), bytes.ToArray());
    }

    Device("event2", "0", "0 fffffffffffffffe", (1, 116, 1));      // tastatura bez tastera napajanja: preskače se
    Device("event3", "1", "0", (5, 0, 1));                        // poklopac
    Device("event4", "0", "10000000000000 0");                    // taster napajanja
    Device("event5", "0", "0");                                   // ni jedno ni drugo
    var found = new PowerInput(inhibit: false, inputDir: input, sysDir: sys);
    var seen = new List<bool>();
    var done = new ManualResetEventSlim();
    found.LidChanged += closed =>
    {
        seen.Add(closed);
        done.Set();
    };
    found.Start();
    Check(done.Wait(5000) && seen.SequenceEqual([true]), $"napajanje: poklopac se nalazi među uređajima ({string.Join(",", seen)})");
    found.Dispose();
    DeleteWhenFree(root);
}

// ================= Ekran: načini rada =================
{
    Kms.Mode Raw(int width, int height, uint refresh, uint type = 0, uint clock = 0, ushort htotal = 0, ushort vtotal = 0) =>
        new() { Width = (ushort)width, Height = (ushort)height, Refresh = refresh, Type = type, Clock = clock, HTotal = htotal, VTotal = vtotal };

    var fast = DisplayModes.Of(Raw(1920, 1080, 144, Kms.PreferredMode));
    Check(fast == new DisplayMode(1920, 1080, 144, true) && fast.Key == "1920x1080@144" && fast.Title == "1920 × 1080, 144 Hz",
        $"ekran: način iz jezgra ({fast.Key}, {fast.Title})");
    Check(DisplayModes.Of(Raw(1280, 720, 0, 0, 74250, 1650, 750)).Hz == 60, "ekran: osvežavanje se računa iz takta kad ga jezgro ne daje");
    Check(DisplayModes.Of(Raw(640, 480, 0)).Hz == 60, "ekran: bez ičega osvežavanje je 60");

    DisplayMode Parsed(string text) => DisplayMode.TryParse(text, out var mode) ? mode : default;
    Check(Parsed("2560x1440@60") == new DisplayMode(2560, 1440, 60) && Parsed("1920x1080@143") != default, "ekran: čitanje ključa načina");
    Check(Parsed("") == default && Parsed("1920x1080") == default && Parsed("x@1") == default && Parsed("1920x1080@0") == default
          && Parsed("99999x1080@60") == default && Parsed("1920x1080@abc") == default && Parsed("-1x5@5") == default && !DisplayMode.TryParse(null, out _),
        "ekran: loši ključevi se odbijaju");

    List<DisplayMode> Modes() =>
    [
        new(1920, 1080, 144, true), new(1920, 1080, 60), new(1280, 720, 60), new(1920, 1080, 120), new(1280, 720, 30),
    ];
    Check(DisplayModes.Choose(Modes(), null) == 0, "ekran: bez izbora je preporučeni");
    Check(DisplayModes.Choose(Modes(), "1920x1080@60") == 1 && DisplayModes.Choose(Modes(), "1280x720@30") == 4, "ekran: tačan izbor");
    Check(DisplayModes.Choose(Modes(), "1920x1080@75") == 0, "ekran: ista rezolucija bira najveće osvežavanje");
    Check(DisplayModes.Choose(Modes(), "1280x720@75") == 2, "ekran: manja rezolucija bira svoje najveće osvežavanje");
    Check(DisplayModes.Choose(Modes(), "800x600@60") == 0 && DisplayModes.Choose(Modes(), "loše") == 0, "ekran: nepoznat izbor je preporučeni");
    List<DisplayMode> plain = [new(1024, 768, 60), new(800, 600, 60)];
    Check(DisplayModes.Choose(plain, null) == 0 && DisplayModes.Choose(plain, "800x600@60") == 1, "ekran: bez preporučenog je prvi");
    Check(DisplayModes.Choose([], "1920x1080@60") == -1, "ekran: bez načina nema izbora");

    Check(DisplayModes.SameOrder(Modes(), Modes().Select(m => new PixelSize(m.Width, m.Height)).ToList()), "ekran: isti spisak se poklapa");
    Check(!DisplayModes.SameOrder(Modes(), [new PixelSize(1920, 1080), new PixelSize(1920, 1080)])
          && !DisplayModes.SameOrder(Modes(), Modes().Select(m => new PixelSize(m.Width, m.Height)).Reverse().ToList()),
        "ekran: drugačiji spisak se ne poklapa");

    Check(DisplayModes.IsInternal("eDP-1") && DisplayModes.IsInternal("LVDS-1") && DisplayModes.IsInternal("DSI-1")
          && !DisplayModes.IsInternal("HDMI-A-1") && !DisplayModes.IsInternal("DP-2"), "ekran: unutrašnji ekran se prepoznaje po priključku");

    var service = new DisplayService(Path.Combine(Path.GetTempPath(), "cab-nema-drm-" + Guid.NewGuid().ToString("N")));
    service.PanelCurrent = "1920x1080@144";
    service.Scale = 1.5;
    Check(service.Outputs().Count == 0 && service.Scale == 1.5 && service.PanelCurrent == "1920x1080@144", "ekran: bez kartica nema ekrana");
}

// ================= Dvoklik =================
{
    var tapSettings = new SettingsService();
    var taps = new TapSettings(tapSettings);
    Check(taps.GetDoubleTapTime(PointerType.Mouse) == TimeSpan.FromMilliseconds(500), "dvoklik: podrazumevano 500 ms");
    tapSettings.Update(s => s with { Mouse = new MouseSettings(DoubleClickMs: 350) });
    Check(taps.GetDoubleTapTime(PointerType.Mouse) == TimeSpan.FromMilliseconds(350) && taps.GetDoubleTapTime(PointerType.Touch) == TimeSpan.FromMilliseconds(350),
        "dvoklik: promena važi odmah, za miš i dodir");
}

// kompozitor ne nudi programima čitanje ekrana ni tuđeg međuspremnika
Check(!CloudAndBear.Wayland.Compositor.GlobalNames.Any(g => g.Contains("screencopy") || g.Contains("image_copy") || g.Contains("export_dmabuf") || g.Contains("data_control")
                                                             || g.Contains("virtual_keyboard")),
    $"kompozitor: nijedan protokol za čitanje ekrana ili ubacivanje tastera ({string.Join(", ", CloudAndBear.Wayland.Compositor.GlobalNames)})");

Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures;
