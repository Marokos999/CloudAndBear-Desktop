using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using CloudAndBear.Ui.Terminal;

/// <summary>Proba na Linuxu: prava ljuska na pseudo-terminalu kroz PtyTerminalService i emulator.</summary>
public static class PtyProbe
{
    private static readonly object Gate = new();
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
        if (!ok) _failures++;
    }

    public static int Run(string[] args)
    {
        var captureDir = args.Length > 1 ? args[1] : null;
        Console.WriteLine($"OS: {Environment.OSVersion}, korisnik {Environment.UserName}, SHELL={Environment.GetEnvironmentVariable("SHELL")}");
        foreach (var tool in new[] { "bash", "less", "vi", "vim", "nano", "top", "htop", "setsid", "tput", "stty", "ls", "tmux", "man" })
            Console.Write($"{tool}={(File.Exists("/usr/bin/" + tool) || File.Exists("/bin/" + tool) ? "da" : "ne")} ");
        Console.WriteLine();

        var emu = new TerminalEmulator(100, 30);
        var raw = new MemoryStream();
        var exitCode = int.MinValue;
        using var exited = new ManualResetEventSlim();

        var session = new PtyTerminalService().Create(100, 30);
        session.Output += bytes =>
        {
            lock (Gate)
            {
                raw.Write(bytes);
                emu.Feed(bytes);
            }
        };
        emu.Response += bytes => session.Write(bytes);
        session.Exited += code =>
        {
            exitCode = code;
            exited.Set();
        };
        session.Start();

        string Text() { lock (Gate) return emu.Screen.ScreenText(); }
        string Everything() { lock (Gate) return string.Join("\n", Enumerable.Range(0, emu.Screen.TotalLines).Select(emu.Screen.GetLineText)); }

        bool WaitFor(Func<bool> condition, int ms = 8000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                if (condition()) return true;
                Thread.Sleep(40);
            }

            return condition();
        }

        void Send(string text) => session.Write(Encoding.UTF8.GetBytes(text));

        // ljuska je spremna kad ispiše prompt (poslednja linija se završava sa $ ili #)
        var ready = WaitFor(() => Regex.IsMatch(Everything().TrimEnd(), @"[\$#]\s*$"), 15000);
        Check(ready, "ljuska je ispisala prompt");
        if (!ready)
        {
            Console.WriteLine("--- ekran ---\n" + Text());
            return 1;
        }

        Console.WriteLine("--- prvi ekran ---\n" + Text());

        Send("echo hello-$((6*7))\r");
        Check(WaitFor(() => Everything().Contains("hello-42")), "echo i aritmetika rade");

        Send("stty size\r");
        Check(WaitFor(() => Everything().Contains("30 100")), "pseudo-terminal ima veličinu 30x100");

        lock (Gate) emu.Resize(120, 40);
        session.Resize(120, 40);
        Thread.Sleep(200);
        Send("stty size\r");
        Check(WaitFor(() => Everything().Contains("40 120")), "promena veličine stiže do programa (40x120)");

        Send("echo \"T=$TERM C=$COLORTERM L=$(tput colors)\"\r");
        Check(WaitFor(() => Everything().Contains("T=xterm-256color C=truecolor L=256")), "TERM, COLORTERM i tput colors");

        Send("printf '\\033[31mcrveno\\033[0m \\033[1;34mplavo\\033[0m\\n'\r");
        Check(WaitFor(() => Everything().Contains("crveno plavo")), "printf sa bojama stiže");
        lock (Gate)
        {
            var found = false;
            for (var l = 0; l < emu.Screen.TotalLines && !found; l++)
            {
                var line = emu.Screen.GetLine(l);
                var text = emu.Screen.GetLineText(l);
                var i = text.IndexOf("crveno plavo", StringComparison.Ordinal);
                if (i >= 0 && !text.Contains("printf"))
                {
                    found = line[i].Fg == 1 && (line[i + 7].Attr & CellAttr.Bold) != 0 && line[i + 7].Fg == 4;
                }
            }

            Check(found, "boje u ćelijama: crvena i podebljana plava");
        }

        Send("echo Čćšđž-ČĆŠĐŽ\r");
        Check(WaitFor(() => Everything().Contains("Čćšđž-ČĆŠĐŽ")), "UTF-8 kroz pseudo-terminal");

        Send("tty; ps -o tty= -p $$\r");
        Check(WaitFor(() => Regex.IsMatch(Everything(), @"/dev/pts/\d+") ), "ljuska ima kontrolni terminal (tty)");

        Send("sleep 60 &\rjobs\r");
        Check(WaitFor(() => Everything().Contains("[1]") && Everything().Contains("sleep 60")), "kontrola poslova radi (jobs)");
        Send("kill %1; wait\r");

        Send("sleep 30\r");
        Thread.Sleep(400);
        Send("\x03");
        Send("echo posle-prekida\r");
        Check(WaitFor(() => Everything().Contains("posle-prekida")), "Ctrl+C prekida program (SIGINT preko terminala)");

        Send("ls --color=always /\r");
        Check(WaitFor(() => Everything().Contains("etc")), "ls --color");
        lock (Gate)
        {
            var colored = 0;
            for (var l = 0; l < emu.Screen.TotalLines; l++)
                foreach (var cell in emu.Screen.GetLine(l))
                    if (cell.Fg == 4 || cell.Fg == 12 || (cell.Fg >= 0 && cell.Fg < 16 && (cell.Attr & CellAttr.Bold) != 0)) colored++;
            Check(colored > 5, $"ls boji direktorijume ({colored} obojenih ćelija)");
        }

        Send("read -rs -d R -p $'\\e[6n' pos; printf 'POS=%q\\n' \"$pos\"\r");
        Check(WaitFor(() => Regex.IsMatch(Everything(), @"POS=\$'\\E\[\d+;\d+'")), "upit pozicije kursora (ESC[6n) dobija odgovor od emulatora");

        // alternativni ekran: less
        Send("clear; echo glavni-ekran-ostaje\r");
        Check(WaitFor(() => Everything().Contains("glavni-ekran-ostaje")), "clear i novi ispis");
        if (File.Exists("/usr/bin/less"))
        {
            Send("less /etc/os-release\r");
            Check(WaitFor(() => { lock (Gate) return emu.Screen.IsAltScreen; }), "less otvara alternativni ekran");
            Check(WaitFor(() => Text().Contains("NAME=") || Text().Contains("PRETTY_NAME")), "less prikazuje datoteku");
            Console.WriteLine("--- less ---\n" + Text());
            Send("q");
            Check(WaitFor(() => { lock (Gate) return !emu.Screen.IsAltScreen; }) && Text().Contains("glavni-ekran-ostaje"), "izlaz iz less vraća glavni ekran sa sadržajem");
        }

        foreach (var editor in new[] { "vim", "vi", "nano" })
        {
            if (!File.Exists("/usr/bin/" + editor)) continue;
            Send($"{editor} /etc/os-release\r");
            var alt = WaitFor(() => { lock (Gate) return emu.Screen.IsAltScreen; }, 5000);
            Thread.Sleep(600);
            Console.WriteLine($"--- {editor} (alt ekran: {alt}) ---\n{Text()}");
            Check(alt, $"{editor} otvara alternativni ekran");
            Send(editor == "nano" ? "\x18" : "\x1b:q!\r");
            Check(WaitFor(() => { lock (Gate) return !emu.Screen.IsAltScreen; }, 5000), $"{editor}: izlaz vraća glavni ekran");
            break;
        }

        if (File.Exists("/usr/bin/top"))
        {
            Send("top\r");
            Check(WaitFor(() => { lock (Gate) return emu.Screen.IsAltScreen || Text().Contains("load average"); }, 6000), "top se prikazuje");
            Thread.Sleep(800);
            Console.WriteLine("--- top ---\n" + Text());
            Send("q");
            Check(WaitFor(() => { lock (Gate) return !emu.Screen.IsAltScreen; }, 5000), "top: izlaz");
        }

        // miš: pravi programi dobijaju klikove i točkić preko emulatora, kodiranja i pseudo-terminala
        void SendMouse(MouseAction action, MouseButtonKind button, int col, int row)
        {
            byte[]? bytes;
            lock (Gate) bytes = MouseEncoder.Encode(emu.MouseMode, emu.MouseSgr, emu.MouseUrxvt, action, button, Avalonia.Input.KeyModifiers.None, col, row);
            if (bytes is not null) session.Write(bytes);
        }

        string FirstLine() => Text().Split('\n')[0].Trim();

        if (File.Exists("/usr/bin/less"))
        {
            Send("seq 1 200 > /tmp/cab-seq.txt; clear\r");
            Thread.Sleep(300);
            Send("less --mouse /tmp/cab-seq.txt\r");
            Check(WaitFor(() => { lock (Gate) return emu.Screen.IsAltScreen && emu.MouseMode != 0; }, 6000), "less --mouse uključuje praćenje miša (režim 1000 ili jači)");
            Check(WaitFor(() => FirstLine() == "1"), "less --mouse: prvi red je 1");
            SendMouse(MouseAction.Wheel, MouseButtonKind.WheelDown, 5, 5);
            Check(WaitFor(() => FirstLine() == "2"), $"less --mouse: točkić dole pomera tekst (prvi red '{FirstLine()}'; less pomera 1 red po podeoku)");
            SendMouse(MouseAction.Wheel, MouseButtonKind.WheelUp, 5, 5);
            Check(WaitFor(() => FirstLine() == "1"), $"less --mouse: točkić gore vraća tekst (prvi red '{FirstLine()}')");
            Send("q");
            Check(WaitFor(() => { lock (Gate) return !emu.Screen.IsAltScreen && emu.MouseMode == 0; }, 5000), "less: izlaz vraća glavni ekran i gasi praćenje miša");
        }

        if (File.Exists("/usr/bin/vim"))
        {
            Send("vim -u NONE -N -c 'set mouse=a' /etc/os-release\r");
            Check(WaitFor(() => { lock (Gate) return emu.Screen.IsAltScreen && emu.MouseMode != 0; }, 6000), $"vim sa mouse=a uključuje praćenje miša (režim {emu.MouseMode}, SGR {emu.MouseSgr})");
            Thread.Sleep(500);
            SendMouse(MouseAction.Press, MouseButtonKind.Left, 10, 2);
            SendMouse(MouseAction.Release, MouseButtonKind.Left, 10, 2);
            Check(WaitFor(() => { lock (Gate) return emu.Screen.CursorX == 10 && emu.Screen.CursorY == 2; }, 4000), $"vim: klik mišem postavlja kursor na ćeliju (10,2); kursor je ({emu.Screen.CursorX},{emu.Screen.CursorY})");
            SendMouse(MouseAction.Press, MouseButtonKind.Left, 3, 0);
            SendMouse(MouseAction.Release, MouseButtonKind.Left, 3, 0);
            Check(WaitFor(() => { lock (Gate) return emu.Screen.CursorX == 3 && emu.Screen.CursorY == 0; }, 4000), $"vim: drugi klik, (3,0); kursor je ({emu.Screen.CursorX},{emu.Screen.CursorY})");
            Console.WriteLine("--- vim (posle klikova) ---\n" + Text());
            Send("\x1b:q!\r");
            Check(WaitFor(() => { lock (Gate) return !emu.Screen.IsAltScreen && emu.MouseMode == 0; }, 5000), "vim: izlaz vraća glavni ekran i gasi praćenje miša");
        }

        if (File.Exists("/usr/bin/nano"))
        {
            Send("nano -m /etc/os-release\r");
            Check(WaitFor(() => { lock (Gate) return emu.Screen.IsAltScreen && emu.MouseMode != 0; }, 6000), $"nano -m uključuje praćenje miša (režim {emu.MouseMode})");
            Thread.Sleep(500);
            SendMouse(MouseAction.Press, MouseButtonKind.Left, 7, 3);
            SendMouse(MouseAction.Release, MouseButtonKind.Left, 7, 3);
            Check(WaitFor(() => { lock (Gate) return emu.Screen.CursorX == 7 && emu.Screen.CursorY == 3; }, 4000), $"nano: klik mišem postavlja kursor (7,3); kursor je ({emu.Screen.CursorX},{emu.Screen.CursorY})");
            Send("\x18");
            Check(WaitFor(() => { lock (Gate) return !emu.Screen.IsAltScreen; }, 5000), "nano: izlaz vraća glavni ekran");
        }

        if (captureDir is not null)
        {
            Directory.CreateDirectory(captureDir);
            lock (Gate) File.WriteAllBytes(Path.Combine(captureDir, "pty-session.bin"), raw.ToArray());
            Console.WriteLine($"snimak sesije: {raw.Length} bajtova -> {captureDir}");
        }

        Send("exit\r");
        Check(exited.Wait(8000), "exit zatvara sesiju");
        Check(exitCode == 0, $"kod izlaza {exitCode}");
        session.Dispose();

        // zatvaranje prozora ubija ljusku i njene programe
        var s2 = new PtyTerminalService().Create(80, 24);
        s2.Output += _ => { };
        s2.Start();
        Thread.Sleep(1200);
        s2.Write("sleep 301\r"u8);
        Thread.Sleep(800);
        var before = Pgrep("sleep 301");
        var sw2 = Stopwatch.StartNew();
        s2.Dispose();
        Thread.Sleep(600);
        Check(before > 0 && sw2.ElapsedMilliseconds < 3000 && Pgrep("sleep 301") == 0, $"Dispose ubija ljusku i program ({before} -> {Pgrep("sleep 301")}, {sw2.ElapsedMilliseconds} ms)");

        Console.WriteLine(_failures == 0 ? "SVE U REDU (pty)" : $"GRESAKA (pty): {_failures}");
        return _failures;
    }

    private static int Pgrep(string pattern)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("pgrep", ["-f", pattern]) { RedirectStandardOutput = true, UseShellExecute = false })!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            // pgrep -f nalazi i sam sebe? ne (isključuje svoj proces); sh -c ljuske sa istim tekstom se računaju
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        }
        catch
        {
            return -1;
        }
    }
}
