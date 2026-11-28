using System.Text;
using CloudAndBear.Ui.Editing;
using CloudAndBear.Ui.Services;

/// <summary>Uređivač teksta bez ekrana (tekst i fajlovi) i pomoćne radnje za prikaz slika.</summary>
public static class EditorChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        Buffer(check);
        Random(check);
        await Files(check);
        Images(check);
    }

    private static void Buffer(Action<bool, string> check)
    {
        var b = new TextBuffer();
        string At() => $"{b.Caret.Line}:{b.Caret.Column}";

        check(b.Text == "" && b.LineCount == 1 && !b.IsModified, "tekst: prazan");
        foreach (var c in "apiVersion: v1") b.Insert(c.ToString());
        check(b.Text == "apiVersion: v1" && b.IsModified && At() == "0:14", "tekst: kucanje");
        b.Undo();
        check(b.Text == "apiVersion:", $"tekst: poništava se po reč ({b.Text})");
        b.Undo();
        check(b.Text == "" && !b.IsModified && b.CanRedo, "tekst: sve poništeno, nije izmenjen");
        b.Redo();
        b.Redo();
        check(b.Text == "apiVersion: v1" && At() == "0:14" && !b.CanRedo, "tekst: ponovljeno");

        b.MarkSaved(b.State);
        b.Insert("x");
        b.Insert("y");
        check(b.IsModified, "tekst: izmenjen posle upisa");
        b.Undo();
        check(!b.IsModified && b.Text == "apiVersion: v1", "tekst: poništavanje do upisanog stanja");

        b.Reset("spec:\n  replicas: 2\n  name: web", "    ");
        check(b.IndentUnit == "  " && b.LineCount == 3 && !b.CanUndo, "tekst: uvlačenje prema fajlu");
        b.SetCaret(new TextPos(1, 13));
        b.NewLine();
        check(b.Line(2) == "  " && At() == "2:2", "tekst: Enter zadržava uvlačenje");
        b.Backspace();
        check(b.Line(2) == "" && At() == "2:0", "tekst: Backspace briše ceo korak uvlačenja");
        b.Backspace();
        check(b.LineCount == 3 && At() == "1:13", "tekst: Backspace spaja redove");
        b.Delete();
        check(b.LineCount == 2 && b.Line(1) == "  replicas: 2  name: web", "tekst: Delete spaja sledeći red");
        b.Undo();
        b.SetCaret(new TextPos(0, 5));
        b.Delete(word: true);
        check(b.Line(0) == "spec:  replicas: 2" && At() == "0:5", "tekst: Ctrl+Delete na kraju reda spaja sledeći");

        // izbor, zamena izbora, uvlačenje više redova
        b.Reset("a\nbb\nccc", "    ");
        b.SetCaret(new TextPos(0, 0));
        b.MoveVertical(1, select: true);
        b.MoveRight(select: true);
        check(b.SelectedText == "a\nb", $"tekst: izbor strelicama ({b.SelectedText.Replace("\n", "|")})");
        b.Insert("X");
        check(b.Text == "Xb\nccc" && !b.HasSelection, "tekst: kucanje zamenjuje izbor");
        b.Undo();
        check(b.Text == "a\nbb\nccc" && b.SelectedText == "a\nb", "tekst: poništavanje vraća i izbor");

        b.SelectAll();
        b.Tab();
        check(b.Text == "    a\n    bb\n    ccc" && b.SelectedText == b.Text, "tekst: Tab uvlači sve izabrane redove");
        b.Tab(back: true);
        check(b.Text == "a\nbb\nccc", "tekst: Shift+Tab vraća");
        b.Undo();
        check(b.Text == "    a\n    bb\n    ccc", "tekst: uvlačenje je jedan korak poništavanja");
        b.Reset("abc", "  ");
        b.SetCaret(new TextPos(0, 1));
        b.Tab();
        check(b.Text == "a bc", "tekst: Tab do sledećeg koraka");
        var steps = b.CanUndo;
        b.SetCaret(new TextPos(0, 0));
        b.Tab(back: true);
        check(steps && b.Text == "a bc", "tekst: Shift+Tab bez uvlačenja ne radi ništa");
        b.Reset("\tif x:\n\t\ty()", "    ");
        check(b.IndentUnit == "\t", "tekst: tabulator kao uvlačenje");

        // kretanje
        b.Reset("    first, second_word  third\nx\nlonger line here", "    ");
        b.SetCaret(new TextPos(0, 9));
        b.MoveHome();
        check(At() == "0:4", "kursor: Home na početak teksta");
        b.MoveHome();
        check(At() == "0:0", "kursor: Home drugi put na početak reda");
        b.MoveRight(word: true);
        check(At() == "0:9", $"kursor: Ctrl+desno na kraj reči ({At()})");
        b.MoveRight(word: true);
        b.MoveRight(word: true);
        check(At() == "0:22", $"kursor: Ctrl+desno preko znaka i reči sa _ ({At()})");
        b.MoveLeft(word: true);
        check(At() == "0:11", $"kursor: Ctrl+levo ({At()})");
        b.SetCaret(new TextPos(0, 15));
        b.MoveVertical(1);
        check(At() == "1:1", "kursor: dole na kraći red");
        b.MoveVertical(1);
        check(At() == "2:15", $"kursor: kolona se pamti preko kraćeg reda ({At()})");
        b.MoveVertical(5);
        check(At() == "2:16", "kursor: dole na poslednjem redu ide na kraj");
        b.MoveVertical(-9);
        check(At() == "0:0", "kursor: gore sa prvog reda ide na početak");

        b.Reset("a😀b\n\tx", "    ");
        b.SetCaret(new TextPos(0, 1));
        b.MoveRight();
        check(At() == "0:3", "kursor: emodži je jedan korak");
        b.Backspace();
        check(b.Line(0) == "ab", "tekst: Backspace briše ceo emodži");
        b.SetCaret(new TextPos(1, 1));
        check(TextBuffer.VisualColumn(b.Line(1), 1) == 4, "kolone: tabulator zauzima do četvrte");
        b.MoveVertical(-1);
        check(At() == "0:2", $"kursor: gore po koloni na ekranu ({At()})");
        check(TextBuffer.VisualColumn("a漢b", 2) == 3 && TextBuffer.ColumnAt("a漢b", 1.4) == 1 && TextBuffer.ColumnAt("a漢b", 2.2) == 2
              && TextBuffer.ColumnAt("abc", 99) == 3 && TextBuffer.ColumnAt("abc", -3) == 0, "kolone: široki znaci i mesto pod mišem");

        b.Reset("one two.three", "    ");
        b.SelectWord(new TextPos(0, 5));
        check(b.SelectedText == "two", "izbor: reč");
        b.SelectWord(new TextPos(0, 13));
        check(b.SelectedText == "three", "izbor: reč na kraju reda");
        b.Reset("x\ny", "    ");
        b.SelectLine(0);
        check(b.SelectedText == "x\n", "izbor: red");

        // lepljenje sa Windows krajevima redova
        b.Reset("", "    ");
        b.Insert("a\r\nb\rc");
        check(b.Text == "a\nb\nc", "tekst: lepljenje sređuje krajeve redova");

        // pretraga i zamena
        b.Reset("Pod pod\nnode\nPOD", "    ");
        check(b.Find("pod") && At() == "0:3" && b.SelectedText == "Pod", "pretraga: prvi pogodak, bez obzira na slova");
        check(b.Find("pod") && At() == "0:7" && b.Find("pod") && At() == "2:3" && b.Find("pod") && At() == "0:3", "pretraga: sledeći i u krug");
        check(b.Find("pod", backwards: true) && At() == "2:3" && b.Find("pod", backwards: true) && At() == "0:7", "pretraga: unazad i u krug");
        check(!b.Find("nema") && !b.Find(""), "pretraga: nema pogotka");
        b.SetCaret(default);
        check(!b.ReplaceCurrent("pod", "svc") && b.SelectedText == "Pod", "zamena: prvo samo nađe");
        check(b.ReplaceCurrent("pod", "svc") && b.Line(0) == "svc pod" && b.SelectedText == "pod", "zamena: zameni i nađi sledeći");
        check(b.ReplaceAll("pod", "svc") == 2 && b.Text == "svc svc\nnode\nsvc", "zamena: sve");
        b.Undo();
        check(b.Text == "svc pod\nnode\nPOD", "zamena: sve je jedan korak poništavanja");
        check(b.ReplaceAll("nema", "x") == 0, "zamena: bez pogotka");
        b.Reset("aaaa", "    ");
        check(b.ReplaceAll("aa", "aaa") == 2 && b.Text == "aaaaaa", "zamena: tekst koji sadrži traženo");
    }

    // nasumične radnje: ništa ne puca, kursor ostaje u tekstu, a poništavanje svega vraća početak i ponavljanje kraj
    private static void Random(Action<bool, string> check)
    {
        var random = new System.Random(2026);
        string[] pieces = ["a", " ", "ž", "😀", "\t", "\n", "foo bar", "  x\n  y", ".", ""];
        var ok = true;
        var problem = "";
        for (var round = 0; round < 300 && ok; round++)
        {
            var start = "prvi red\n  drugi, red\n\ntreći 😀 kraj";
            var b = new TextBuffer(start);
            try
            {
                for (var i = 0; i < 60; i++)
                {
                    var select = random.Next(3) == 0;
                    switch (random.Next(18))
                    {
                        case 0 or 1 or 2: b.Insert(pieces[random.Next(pieces.Length)]); break;
                        case 3: b.Backspace(random.Next(4) == 0); break;
                        case 4: b.Delete(random.Next(4) == 0); break;
                        case 5: b.NewLine(); break;
                        case 6: b.Tab(random.Next(2) == 0); break;
                        case 7: b.MoveLeft(select, random.Next(3) == 0); break;
                        case 8: b.MoveRight(select, random.Next(3) == 0); break;
                        case 9: b.MoveVertical(random.Next(-3, 4), select); break;
                        case 10: b.SetCaret(new TextPos(random.Next(-1, 8), random.Next(-1, 20)), select); break;
                        case 11: b.SelectAll(); break;
                        case 12: b.SelectWord(new TextPos(random.Next(8), random.Next(20))); break;
                        case 13: b.Undo(); break;
                        case 14: b.Redo(); break;
                        case 15: b.ReplaceAll(random.Next(2) == 0 ? "r" : "😀", pieces[random.Next(pieces.Length)]); break;
                        case 16: b.Find("e", select); break;
                        default: b.MoveHome(select); break;
                    }

                    foreach (var p in new[] { b.Caret, b.Anchor })
                        if (p != b.Snap(p)) throw new InvalidOperationException($"mesto van teksta ili usred znaka: {p}");
                }

                while (b.Redo()) { }
                var final = b.Text;
                while (b.Undo()) { }
                if (b.Text != start) (ok, problem) = (false, $"krug {round}: poništavanje daje drugi tekst");
                if (b.IsModified) (ok, problem) = (false, $"krug {round}: posle poništavanja i dalje 'izmenjen'");
                while (b.Redo()) { }
                if (b.Text != final) (ok, problem) = (false, $"krug {round}: ponavljanje daje drugi tekst");
            }
            catch (Exception e)
            {
                (ok, problem) = (false, $"krug {round}: {e.GetType().Name}: {e.Message}");
            }
        }

        check(ok, $"tekst: 300 krugova nasumičnih radnji {problem}");
    }

    private static async Task Files(Action<bool, string> check)
    {
        var dir = Path.Combine(Path.GetTempPath(), "cab-tekst-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string At(string name) => Path.Combine(dir, name);
        string Bytes(string name) => Convert.ToHexString(File.ReadAllBytes(At(name)));
        async Task<(TextDocument? Document, string? Error)> Load(string name) => await TextFiles.LoadAsync(At(name));

        File.WriteAllBytes(At("lf.txt"), "č\nb\n"u8.ToArray());
        var (lf, _) = await Load("lf.txt");
        check(lf is { Text: "č\nb\n", NewLine: "\n", HasBom: false, Stamp: not null }, "fajl: UTF-8 sa LF");

        File.WriteAllBytes(At("crlf.txt"), [0xEF, 0xBB, 0xBF, .. "a\r\nb\r\n"u8.ToArray()]);
        var (crlf, _) = await Load("crlf.txt");
        check(crlf is { Text: "a\nb\n", NewLine: "\r\n", HasBom: true }, "fajl: CRLF i BOM se pamte");
        var saved = await TextFiles.SaveAsync(At("crlf.txt"), crlf! with { Text = "a\nc\n" });
        check(saved.Error is null && !saved.Changed && Bytes("crlf.txt") == "EFBBBF610D0A630D0A", $"fajl: upis zadržava CRLF i BOM ({Bytes("crlf.txt")})");
        check(Directory.GetFiles(dir).Length == 2, "fajl: pomoćni fajl se briše");

        File.WriteAllBytes(At("mix.txt"), "a\r\nb\n"u8.ToArray());
        var (mix, _) = await Load("mix.txt");
        await TextFiles.SaveAsync(At("mix.txt"), mix!);
        check(mix!.NewLine == "\n" && Bytes("mix.txt") == "610D0A620A", "fajl: mešani krajevi redova ostaju");

        // promena na disku
        File.WriteAllText(At("lf.txt"), "drugi program\n");
        var conflict = await TextFiles.SaveAsync(At("lf.txt"), lf! with { Text = "moje" });
        check(conflict is { Changed: true, Error: null } && File.ReadAllText(At("lf.txt")) == "drugi program\n", "fajl: promenjen na disku se ne prepisuje sam");
        var forced = await TextFiles.SaveAsync(At("lf.txt"), lf with { Text = "moje" }, overwrite: true);
        check(forced.Error is null && File.ReadAllText(At("lf.txt")) == "moje", "fajl: prepisivanje posle potvrde");
        var again = await TextFiles.SaveAsync(At("lf.txt"), lf with { Text = "opet", Stamp = forced.Stamp });
        check(again is { Changed: false, Error: null }, "fajl: sledeći upis sa novim stanjem");

        var (fresh, freshError) = await Load("novi.txt");
        check(fresh is { Text: "", Stamp: null } && freshError is null && !File.Exists(At("novi.txt")), "fajl: nepostojeći daje prazan dokument");
        var created = await TextFiles.SaveAsync(At("novi.txt"), fresh! with { Text = "zdravo" });
        check(created.Error is null && File.ReadAllText(At("novi.txt")) == "zdravo", "fajl: nastaje pri upisu");
        check((await TextFiles.SaveAsync(At("novi.txt"), fresh)).Changed, "fajl: pojavio se u međuvremenu, pita se");

        File.WriteAllBytes(At("bin"), [1, 2, 0, 3]);
        File.WriteAllBytes(At("latin"), [0x61, 0xE8, 0x62]);
        File.WriteAllBytes(At("big"), Enumerable.Repeat((byte)'a', TextFiles.MaxBytes + 1).ToArray());
        File.WriteAllBytes(At("limit"), Enumerable.Repeat((byte)'a', TextFiles.MaxBytes).ToArray());
        check((await Load("bin")).Error!.Contains("nije tekstualni"), "fajl: binarni se odbija");
        check((await Load("latin")).Error!.Contains("UTF-8"), "fajl: drugi zapis se odbija");
        check((await Load("big")).Error!.Contains("veći od 5 MB"), "fajl: prevelik se odbija");
        check((await Load("limit")).Error is null, "fajl: tačno na granici se otvara");
        check((await TextFiles.LoadAsync(dir)).Error!.Contains("fascikla"), "fajl: fascikla");
        check((await TextFiles.LoadAsync(At(Path.Combine("nema", "x")))).Error!.Contains("ne postoji"), "fajl: nema fascikle");

        File.WriteAllText(At("zakljucan"), "x");
        File.SetAttributes(At("zakljucan"), FileAttributes.ReadOnly);
        var (locked, _) = await Load("zakljucan");
        var denied = await TextFiles.SaveAsync(At("zakljucan"), locked! with { Text = "y" });
        check(denied.Error is not null && denied.Error.Contains("dozvolu") && File.ReadAllText(At("zakljucan")) == "x"
              && Directory.GetFiles(dir, "*.cab-sacuvaj").Length == 0, $"fajl: samo za čitanje se ne menja ({denied.Error})");
        File.SetAttributes(At("zakljucan"), FileAttributes.Normal);
        check((await TextFiles.SaveAsync(dir, new TextDocument("x"))).Error is not null, "fajl: upis u fasciklu javlja grešku");

        Directory.Delete(dir, true);
    }

    private static void Images(Action<bool, string> check)
    {
        byte[] Jpeg(int orientation, bool little)
        {
            byte[] Two(int v) => little ? [(byte)v, (byte)(v >> 8)] : [(byte)(v >> 8), (byte)v];
            byte[] Four(int v) => little ? [.. Two(v), 0, 0] : [0, 0, .. Two(v)];
            byte[] tiff =
            [
                .. Encoding.ASCII.GetBytes(little ? "II" : "MM"), .. Two(42), .. Four(8), .. Two(2),
                .. Two(0x010F), .. Two(2), .. Four(1), .. Four(0),                       // proizvođač: preskače se
                .. Two(0x0112), .. Two(3), .. Four(1), .. Two(orientation), 0, 0,
                .. Four(0),
            ];
            byte[] body = [.. "Exif\0\0"u8.ToArray(), .. tiff];
            var length = body.Length + 2;
            // segment APP0 ispred EXIF-a, kao u pravim fajlovima
            return [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. body, 0xFF, 0xDA, 0, 2, 0xFF, 0xD9];
        }

        ImageOrientation[] expected = [new(0), new(0, true), new(180), new(180, true), new(270, true), new(90), new(90, true), new(270)];
        for (var o = 1; o <= 8; o++)
            check(ImageFiles.Orientation(Jpeg(o, o % 2 == 0)) == expected[o - 1], $"slika: EXIF orijentacija {o}");
        check(ImageFiles.Orientation(Jpeg(6, true)) == new ImageOrientation(90) && ImageFiles.Orientation(Jpeg(6, false)) == new ImageOrientation(90),
            "slika: oba redosleda bajtova");
        var cut = Jpeg(6, false);
        var safe = true;
        for (var n = 0; n < cut.Length; n++) safe &= ImageFiles.Orientation(cut.AsSpan(0, n)) is { Degrees: 0 or 90 };
        var noise = new System.Random(5);
        for (var i = 0; i < 20000; i++)
        {
            var bytes = (byte[])cut.Clone();
            for (var k = 0; k < 4; k++) bytes[noise.Next(2, bytes.Length)] = (byte)noise.Next(256);
            ImageFiles.Orientation(bytes);
        }

        check(safe && ImageFiles.Orientation("PNG....."u8) == default, "slika: odsečen, pokvaren i drugi format ne ruše ništa");

        var dir = Path.Combine(Path.GetTempPath(), "cab-slike-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "pod.png"));
        foreach (var name in new[] { "b.JPG", "A.png", "c.webp", ".tajna.png", "tekst.txt", "d.gif" }) File.WriteAllText(Path.Combine(dir, name), "");
        check(string.Join(",", ImageFiles.InFolder(dir).Select(Path.GetFileName)) == "A.png,b.JPG,c.webp,d.gif", "slika: spisak slika u fascikli");
        check(ImageFiles.InFolder(Path.Combine(dir, "nema")).Count == 0, "slika: nestala fascikla");
        check(ImageFiles.IsImage("x.JPEG") && !ImageFiles.IsImage("x.svg") && ImageFiles.IsUnsupported("a.tar.gz") && ImageFiles.IsUnsupported("x.PDF")
              && !ImageFiles.IsUnsupported("Makefile") && !ImageFiles.IsUnsupported("x.yaml") && !ImageFiles.IsUnsupported("x.svg"), "slika: vrste fajlova");
        Directory.Delete(dir, true);
    }
}
