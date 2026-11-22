using System.Text;
using CloudAndBear.Ui.Terminal;

if (args.Length > 0 && args[0] == "--pty") return PtyProbe.Run(args);
if (args.Length > 0 && args[0] == "--render") return RenderProbe.Run(args);
if (args.Length > 0 && args[0] == "--logo") return RenderProbe.Logo(args);
if (args.Length > 0 && args[0] == "--shapes") return RenderProbe.Shapes(args);

var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
}

TerminalEmulator Term(int cols = 80, int rows = 24) => new(cols, rows);

string Line(TerminalEmulator t, int y) => t.Screen.GetLineText(t.Screen.ScrollbackCount + y);

// ---- osnovno ----
{
    var t = Term();
    t.Feed("Hello\r\nWorld");
    Check(Line(t, 0) == "Hello" && Line(t, 1) == "World" && t.Screen.CursorX == 5 && t.Screen.CursorY == 1, "ispis i novi red");
}
{
    var t = Term();
    t.Feed("Čćšđž ČĆŠĐŽ");
    Check(Line(t, 0) == "Čćšđž ČĆŠĐŽ" && t.Screen.CursorX == 11, "UTF-8: srpska slova");
}
{
    var t = Term();
    t.Feed(new string('x', 100));
    Check(Line(t, 0).Length == 80 && Line(t, 1).Length == 20 && t.Screen.CursorY == 1 && t.Screen.CursorX == 20, "automatski prelom reda");
}
{
    var t = Term();
    t.Feed(new string('a', 80) + "\r\nX");
    Check(Line(t, 0).Length == 80 && Line(t, 1) == "X" && Line(t, 2) == "", "tačno pun red ne pravi prazan red");
}
{
    var t = Term();
    t.Feed("abc\rXY");
    Check(Line(t, 0) == "XYc", "CR prepisuje");
    t.Feed("\bZ");
    Check(Line(t, 0) == "XZc", "Backspace");
}
{
    var t = Term();
    t.Feed("a\tb\t\tc");
    Check(Line(t, 0)[8] == 'b' && Line(t, 0)[24] == 'c', "tabulatori na 8 kolona");
}

// ---- kursor ----
{
    var t = Term();
    t.Feed("\x1b[3;5Hx");
    Check(Line(t, 2) == "    x", "CUP: red 3, kolona 5");
    t.Feed("\x1b[2A\x1b[3Dy");
    Check(Line(t, 0).Contains('y') && t.Screen.CursorY == 0, "CUU i CUB");
    t.Feed("\x1b[H\x1b[10Cz");
    Check(Line(t, 0)[10] == 'z', "CUF");
    t.Feed("\x1b[5d\x1b[7Gq");
    Check(Line(t, 4)[6] == 'q', "VPA i CHA");
}
{
    var t = Term();
    t.Feed("\x1b[5;7H\x1b[6n");
    var got = new List<string>();
    var t2 = Term();
    t2.Response += b => got.Add(Encoding.ASCII.GetString(b));
    t2.Feed("\x1b[5;7H\x1b[6n\x1b[c\x1b[>c\x1b[5n");
    Check(got.Count == 4 && got[0] == "\x1b[5;7R" && got[1].StartsWith("\x1b[?") && got[2].StartsWith("\x1b[>") && got[3] == "\x1b[0n", "odgovori: pozicija kursora, DA, status");
}

// ---- brisanje ----
{
    var t = Term(10, 5);
    t.Feed("AAAAAAAAAA\r\nBBBBBBBBBB\r\nCCCCCCCCCC");
    t.Feed("\x1b[2;4H\x1b[K");
    Check(Line(t, 1) == "BBB", "EL 0 briše do kraja reda");
    t.Feed("\x1b[1J");
    Check(Line(t, 0) == "" && Line(t, 2) == "CCCCCCCCCC", "ED 1 briše do kursora");
    t.Feed("\x1b[2J");
    Check(t.Screen.ScreenText() == "", "ED 2 briše sve");
}
{
    var t = Term(10, 3);
    t.Feed("abcdefghij\x1b[1;3H\x1b[2@");
    Check(Line(t, 0) == "ab  cdefgh", "ICH ubacuje prazna mesta");
    t.Feed("\x1b[3P");
    Check(Line(t, 0) == "abdefgh", "DCH briše znakove");
    t.Feed("\x1b[2X");
    Check(Line(t, 0) == "ab  fgh", "ECH briše bez pomeranja");
}

// ---- boje i atributi ----
{
    var t = Term();
    t.Feed("\x1b[1;31mR\x1b[0mN\x1b[38;2;10;20;30mT\x1b[48;5;200mY\x1b[49;39mD\x1b[38:2::1:2:3mC\x1b[92mB\x1b[4;7mU");
    var s = t.Screen;
    Check(s.At(0, 0).Fg == 1 && (s.At(0, 0).Attr & CellAttr.Bold) != 0, "SGR: crveno podebljano");
    Check(s.At(1, 0).Fg == TermColor.Default && s.At(1, 0).Attr == CellAttr.None, "SGR 0 poništava");
    Check(s.At(2, 0).Fg == TermColor.Rgb(10, 20, 30), "SGR 38;2 prava boja");
    Check(s.At(3, 0).Bg == 200 && s.At(3, 0).Fg == TermColor.Rgb(10, 20, 30), "SGR 48;5 paleta");
    Check(s.At(4, 0).Fg == TermColor.Default && s.At(4, 0).Bg == TermColor.Default, "SGR 39 i 49");
    Check(s.At(5, 0).Fg == TermColor.Rgb(1, 2, 3), "SGR 38:2::r:g:b (dve tačke)");
    Check(s.At(6, 0).Fg == 10, "SGR 92 svetlo zelena");
    Check((s.At(7, 0).Attr & (CellAttr.Underline | CellAttr.Inverse)) == (CellAttr.Underline | CellAttr.Inverse), "SGR 4 i 7");
}

// ---- skrolovanje ----
{
    var t = Term(20, 5);
    for (var i = 0; i < 12; i++) t.Feed($"line {i}\r\n");
    Check(t.Screen.ScrollbackCount == 8 && t.Screen.GetLineText(0) == "line 0" && Line(t, 0) == "line 8" && Line(t, 3) == "line 11", $"istorija: {t.Screen.ScrollbackCount} redova");
}
{
    var t = Term(10, 8);
    t.Feed(string.Join("\r\n", Enumerable.Range(0, 8).Select(i => $"r{i}")));
    t.Feed("\x1b[3;6r");   // oblast: redovi 3-6
    t.Feed("\x1b[6;1H\n");
    Check(Line(t, 0) == "r0" && Line(t, 1) == "r1" && Line(t, 2) == "r3" && Line(t, 4) == "r5" && Line(t, 5) == "" && Line(t, 6) == "r6", "skrolovanje samo unutar oblasti");
    Check(t.Screen.ScrollbackCount == 0, "oblast ne puni istoriju");
    t.Feed("\x1b[3;1H\x1bM");
    Check(Line(t, 2) == "" && Line(t, 3) == "r3", "RI na vrhu oblasti skroluje nadole");
    t.Feed("\x1b[4;1H\x1b[L");
    Check(Line(t, 3) == "" && Line(t, 4) == "r3", "IL ubacuje red u oblasti");
    t.Feed("\x1b[M");
    Check(Line(t, 3) == "r3", "DL briše red u oblasti");
}

// ---- alternativni ekran ----
{
    var t = Term(20, 5);
    t.Feed("glavni\r\nekran");
    t.Feed("\x1b[?1049h\x1b[HALT");
    Check(t.Screen.IsAltScreen && Line(t, 0) == "ALT" && !t.Screen.ScreenText().Contains("glavni"), "alt ekran: prazan, sa svojim sadržajem");
    t.Feed("\x1b[?1049l");
    Check(!t.Screen.IsAltScreen && Line(t, 0) == "glavni" && Line(t, 1) == "ekran" && t.Screen.CursorX == 5 && t.Screen.CursorY == 1, "povratak vraća ekran i kursor");
    for (var i = 0; i < 10; i++) t.Feed("\x1b[?1049h" + "x\r\n\r\n\r\n\r\n\r\n\r\n\x1b[?1049l");
    Check(t.Screen.ScrollbackCount == 0, "alt ekran ne puni istoriju");
}

// ---- režimi, naslov, grafika, široki znaci ----
{
    var t = Term();
    t.Feed("\x1b[?25l");
    var hidden = !t.Screen.CursorVisible;
    t.Feed("\x1b[?25h\x1b[?1h\x1b[?2004h\x1b[?1000h\x1b[?1006h");
    Check(hidden && t.Screen.CursorVisible && t.Screen.AppCursorKeys && t.Screen.BracketedPaste && t.MouseMode == 1000 && t.MouseSgr, "DEC režimi (kursor, tasteri, nalepi, miš)");
}
{
    var t = Term();
    string? title = null;
    t.TitleChanged += s => title = s;
    t.Feed("\x1b]0;marko@cloudandbear: ~\x07");
    Check(title == "marko@cloudandbear: ~" && t.Title == title, "OSC 0 naslov (BEL)");
    t.Feed("\x1b]2;drugi\x1b\\x");
    Check(t.Title == "drugi" && Line(t, 0) == "x", "OSC 2 naslov (ST) i nastavak ispisa");
    t.Feed("\x1b]8;;http://primer\x07link\x1b]8;;\x07");
    Check(Line(t, 0) == "xlink", "OSC koji se ne koristi se preskače");
}
{
    var t = Term();
    t.Feed("\x1b(0lqqk\r\nx  x\r\nmqqj\x1b(B ok");
    Check(Line(t, 0) == "┌──┐" && Line(t, 1) == "│  │" && Line(t, 2) == "└──┘ ok", "DEC grafika za okvire");
}
{
    var t = Term(10, 3);
    t.Feed("日本a語");
    var s = t.Screen;
    Check((s.At(0, 0).Attr & CellAttr.Wide) != 0 && (s.At(1, 0).Attr & CellAttr.Continuation) != 0 && s.At(4, 0).Rune == 'a' && t.Screen.CursorX == 7, "široki znaci zauzimaju dve ćelije");
    Check(Line(t, 0) == "日本a語", "široki znaci u tekstu");
    t.Feed("\x1b[1;2Hx");
    Check(Line(t, 0).StartsWith(" x") || Line(t, 0).StartsWith("x"), "pisanje preko polovine širokog znaka");
}

// ---- prekinuti ulaz i otpornost ----
{
    var t = Term();
    t.Feed("\x1b[3");
    t.Feed("1mA\x1b[0m");
    Check(t.Screen.At(0, 0).Fg == 1 && Line(t, 0) == "A", "sekvenca podeljena na dva dela");
    var bytes = Encoding.UTF8.GetBytes("Č");
    t.Feed(bytes.AsSpan(0, 1));
    t.Feed(bytes.AsSpan(1));
    Check(Line(t, 0) == "AČ", "UTF-8 znak podeljen na dva dela");
    t.Feed([0xFF, 0xC3, 0x28, (byte)'z']);
    Check(Line(t, 0).EndsWith("z") && Line(t, 0).Contains('�'), "neispravan UTF-8 daje U+FFFD");
}
{
    var t = Term(40, 10);
    var rnd = new Random(42);
    var data = new byte[300_000];
    rnd.NextBytes(data);
    t.Feed(data);
    var s = t.Screen;
    Check(s.CursorX >= 0 && s.CursorX < s.Cols && s.CursorY >= 0 && s.CursorY < s.Rows, "300 KB nasumičnih bajtova: kursor u granicama");
    var sb = new StringBuilder();
    for (var i = 0; i < 30000; i++) sb.Append("\x1b[").Append(rnd.Next(0, 300)).Append(';').Append(rnd.Next(0, 300)).Append((char)('@' + rnd.Next(0, 63)));
    t.Feed(sb.ToString());
    Check(s.CursorX >= 0 && s.CursorX < s.Cols && s.CursorY >= 0 && s.CursorY < s.Rows && s.ScrollbackCount <= TerminalScreen.MaxScrollback + 200, "30000 nasumičnih CSI naredbi: bez greške, istorija ograničena");
}

// ---- promena veličine ----
{
    var t = Term(20, 6);
    for (var i = 0; i < 6; i++) t.Feed($"red {i}" + (i < 5 ? "\r\n" : ""));
    t.Resize(30, 3);
    Check(t.Screen.Rows == 3 && t.Screen.Cols == 30 && Line(t, 2) == "red 5" && t.Screen.CursorY == 2 && t.Screen.ScrollbackCount == 3, "smanjenje: gornji redovi idu u istoriju, kursor ostaje vidljiv");
    t.Resize(20, 8);
    Check(t.Screen.Rows == 8 && t.Screen.CursorY < 8 && Line(t, 2) == "red 5", "povećanje čuva sadržaj");
}

// ---- tasteri ----
{
    string K(Avalonia.Input.Key k, Avalonia.Input.KeyModifiers m = Avalonia.Input.KeyModifiers.None, string? sym = null, bool app = false) =>
        KeyEncoder.Encode(k, m, sym, app) is { } b ? Encoding.ASCII.GetString(b).Replace("\x1b", "^[") : "null";
    var Mod = Avalonia.Input.KeyModifiers.None;
    Check(K(Avalonia.Input.Key.Up) == "^[[A" && K(Avalonia.Input.Key.Up, Mod, null, true) == "^[OA", "strelice: obično i aplikacijski režim");
    Check(K(Avalonia.Input.Key.Right, Avalonia.Input.KeyModifiers.Control) == "^[[1;5C" && K(Avalonia.Input.Key.Left, Avalonia.Input.KeyModifiers.Alt) == "^[[1;3D", "strelice sa Ctrl i Alt");
    Check(K(Avalonia.Input.Key.C, Avalonia.Input.KeyModifiers.Control) == "\u0003" && K(Avalonia.Input.Key.D, Avalonia.Input.KeyModifiers.Control) == "\u0004" && K(Avalonia.Input.Key.L, Avalonia.Input.KeyModifiers.Control) == "\u000c", "Ctrl+C, Ctrl+D, Ctrl+L");
    Check(K(Avalonia.Input.Key.B, Avalonia.Input.KeyModifiers.Alt, "b") == "^[b", "Alt+B = ESC b");
    Check(K(Avalonia.Input.Key.Enter) == "\r" && K(Avalonia.Input.Key.Back) == "\x7f" && K(Avalonia.Input.Key.Tab) == "\t" && K(Avalonia.Input.Key.Tab, Avalonia.Input.KeyModifiers.Shift) == "^[[Z", "Enter, Backspace, Tab, Shift+Tab");
    Check(K(Avalonia.Input.Key.F1) == "^[OP" && K(Avalonia.Input.Key.F5) == "^[[15~" && K(Avalonia.Input.Key.F12) == "^[[24~" && K(Avalonia.Input.Key.Delete) == "^[[3~" && K(Avalonia.Input.Key.PageUp) == "^[[5~", "F tasteri i Delete, PageUp");
    Check(K(Avalonia.Input.Key.A) == "null" && K(Avalonia.Input.Key.D1, Avalonia.Input.KeyModifiers.Shift) == "null", "slova i znakovi stižu kao tekst (null)");
}

// ---- miš: režimi u emulatoru i kodiranje ----
{
    var t = Term();
    Check(t.MouseMode == 0 && !t.MouseSgr && !t.MouseUrxvt && !t.FocusReporting, "miš: na početku ništa nije uključeno");
    t.Feed("\x1b[?1000h\x1b[?1002h");
    Check(t.MouseMode == 1002, "miš: 1000 i 1002 zajedno važe kao 1002 (najjači)");
    t.Feed("\x1b[?1002l");
    Check(t.MouseMode == 1000, "miš: isključen 1002, ostaje 1000 (ranije bi pao na 0)");
    t.Feed("\x1b[?1003h");
    Check(t.MouseMode == 1003, "miš: 1003 je najjači");
    t.Feed("\x1b[?1003l\x1b[?1000l");
    Check(t.MouseMode == 0, "miš: sve isključeno daje 0");
    t.Feed("\x1b[?1000;1006h");
    Check(t.MouseMode == 1000 && t.MouseSgr, "miš: više režima u jednoj naredbi (?1000;1006h)");
    t.Feed("\x1b[?1015h\x1b[?1004h");
    Check(t.MouseUrxvt && t.FocusReporting, "miš: 1015 (urxvt) i 1004 (fokus)");
    t.Feed("\u001bc");   // ESC c (\x1bc bi C# pročitao kao jedan znak U+01BC)
    Check(t.MouseMode == 0 && !t.MouseSgr && !t.MouseUrxvt && !t.FocusReporting, "miš: potpuno resetovanje (ESC c) isključuje sve");

    string S(byte[]? bytes) => bytes is null ? "null" : string.Concat(bytes.Select(b => b is >= 0x20 and < 0x7f ? ((char)b).ToString() : $"\\x{b:x2}"));
    var none = Avalonia.Input.KeyModifiers.None;
    string E(int mode, bool sgr, bool urxvt, MouseAction a, MouseButtonKind b, Avalonia.Input.KeyModifiers m, int c, int r) => S(MouseEncoder.Encode(mode, sgr, urxvt, a, b, m, c, r));

    Check(E(1000, true, false, MouseAction.Press, MouseButtonKind.Left, none, 4, 2) == "\\x1b[<0;5;3M", "kodiranje SGR: levi pritisak");
    Check(E(1000, true, false, MouseAction.Release, MouseButtonKind.Left, none, 4, 2) == "\\x1b[<0;5;3m", "kodiranje SGR: otpuštanje je malo m");
    Check(E(1000, true, false, MouseAction.Press, MouseButtonKind.Right, none, 0, 0) == "\\x1b[<2;1;1M" && E(1000, true, false, MouseAction.Release, MouseButtonKind.Middle, none, 9, 9) == "\\x1b[<1;10;10m", "kodiranje SGR: desni i srednji taster");
    var mods = Avalonia.Input.KeyModifiers.Shift | Avalonia.Input.KeyModifiers.Alt | Avalonia.Input.KeyModifiers.Control;
    Check(E(1000, true, false, MouseAction.Press, MouseButtonKind.Left, mods, 0, 0) == "\\x1b[<28;1;1M", "kodiranje SGR: Shift 4, Alt 8, Ctrl 16");
    Check(E(1000, true, false, MouseAction.Wheel, MouseButtonKind.WheelUp, none, 0, 0) == "\\x1b[<64;1;1M" && E(1000, true, false, MouseAction.Wheel, MouseButtonKind.WheelDown, none, 0, 0) == "\\x1b[<65;1;1M", "kodiranje SGR: točkić 64 i 65");
    Check(E(1002, true, false, MouseAction.Move, MouseButtonKind.Left, none, 3, 1) == "\\x1b[<32;4;2M", "kodiranje SGR: prevlačenje levim tasterom = 32");
    Check(E(1003, true, false, MouseAction.Move, MouseButtonKind.None, none, 3, 1) == "\\x1b[<35;4;2M", "kodiranje SGR: pomeranje bez tastera = 35");
    Check(E(1000, true, false, MouseAction.Move, MouseButtonKind.Left, none, 3, 1) == "null" && E(1002, true, false, MouseAction.Move, MouseButtonKind.None, none, 3, 1) == "null", "režim 1000 ne traži pomeranje, 1002 ne traži pomeranje bez tastera");
    Check(E(0, true, false, MouseAction.Press, MouseButtonKind.Left, none, 0, 0) == "null", "bez režima se ništa ne šalje");
    Check(E(1000, false, false, MouseAction.Press, MouseButtonKind.Left, none, 4, 2) == "\\x1b[M %#" && E(1000, false, false, MouseAction.Release, MouseButtonKind.Left, none, 4, 2) == "\\x1b[M#%#", "kodiranje X10: pritisak 0, otpuštanje 3, sve +32");
    Check(E(1000, false, false, MouseAction.Press, MouseButtonKind.Left, none, 222, 0) != "null" && E(1000, false, false, MouseAction.Press, MouseButtonKind.Left, none, 223, 0) == "null", "kodiranje X10: najveća kolona 223 (ne staje dalje)");
    Check(E(1000, false, true, MouseAction.Press, MouseButtonKind.Left, none, 300, 2) == "\\x1b[32;301;3M" && E(1000, false, true, MouseAction.Release, MouseButtonKind.Left, none, 300, 2) == "\\x1b[35;301;3M", "kodiranje urxvt: velike koordinate prolaze");
    Check(E(1000, true, true, MouseAction.Press, MouseButtonKind.Left, none, 1, 1) == "\\x1b[<0;2;2M", "SGR ima prednost nad urxvt");
}

Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures;
