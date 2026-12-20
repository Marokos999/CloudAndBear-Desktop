using System.Diagnostics;
using CloudAndBear.Ui.Services;

/// <summary>Proba prave kamere (V4L2) na uređaju: <c>./CloudAndBear.Probe.Wayland --camera</c>. Ništa ne menja trajno.</summary>
internal static class CameraProbe
{
    /// <summary>Snima jednu pravu sliku posle nekoliko sekundi (da se ekspozicija smiri): <c>--camera-shot slika.bmp</c>.</summary>
    public static int Shot(string path, int? sharpness = null)
    {
        var service = new LinuxCameraService();
        var camera = service.List().FirstOrDefault();
        if (camera is null)
        {
            Console.WriteLine("nema kamere");
            return 1;
        }

        using var session = service.Open(camera.Device, null, out var problem);
        if (session is null)
        {
            Console.WriteLine($"ne otvara se: {problem}");
            return 1;
        }

        CameraFrame? last = null;
        var frames = 0;
        session.Frame += frame =>
        {
            last = frame;
            frames++;
        };
        var before = session.Controls().FirstOrDefault(c => c.Id == 0x0098091B);
        if (sharpness is { } wanted && before is not null) Console.WriteLine($"oštrina {before.Value} -> {wanted}: {session.Set(before.Id, wanted)}");
        foreach (var control in session.Controls()) Console.WriteLine($"  {control.Name} = {control.Value}");
        Thread.Sleep(4000);
        if (sharpness is not null && before is not null) session.Set(before.Id, before.Value);   // posle slike se vraća
        if (last is null)
        {
            Console.WriteLine("nema slika");
            return 1;
        }

        // BMP 32 bita, redovi odozgo (negativna visina)
        using var file = new BinaryWriter(File.Create(path));
        file.Write((byte)0x42);
        file.Write((byte)0x4D);
        file.Write(54 + last.Pixels.Length);
        file.Write(0);
        file.Write(54);
        file.Write(40);
        file.Write(last.Width);
        file.Write(-last.Height);
        file.Write((short)1);
        file.Write((short)32);
        file.Write(0);
        file.Write(last.Pixels.Length);
        file.Write(2835);
        file.Write(2835);
        file.Write(0);
        file.Write(0);
        file.Write(last.Pixels);
        Console.WriteLine($"{frames} slika, {last.Width}x{last.Height}, prosek {last.Pixels.Where((_, i) => i % 4 != 3).Average(b => (double)b):0}");
        return 0;
    }

    /// <summary>Fotografija kao iz programa Kamera (izoštrena, uvećana): <c>--camera-photo slika.png širina izoštravanje</c>.</summary>
    public static int Photo(string path, int width, int sharpen)
    {
        var service = new LinuxCameraService();
        var camera = service.List().FirstOrDefault();
        using var session = camera is null ? null : service.Open(camera.Device, null, out _);
        if (session is null)
        {
            Console.WriteLine("kamera se ne otvara");
            return 1;
        }

        CameraFrame? last = null;
        CameraFrame? first = null;
        session.Frame += frame =>
        {
            first = frame;
            last = CameraImage.Denoise(last, frame);
        };
        Thread.Sleep(4000);
        if (last is null) return 1;

        var watch = Stopwatch.StartNew();
        var live = CameraImage.Sharpen(last, sharpen);
        var liveMs = watch.Elapsed.TotalMilliseconds;
        File.WriteAllBytes(path, CameraImage.Png(last, width, sharpen));
        File.WriteAllBytes(path + ".bez.png", CameraImage.Png(first!, width, 0));   // sirova slika kamere, za poređenje
        Console.WriteLine($"{CameraImage.PhotoSize(last.Width, last.Height, width)}, izoštravanje žive slike {liveMs:0.0} ms, fotografija {watch.ElapsedMilliseconds} ms");
        return 0;
    }

    public static int Run()
    {
        var service = new LinuxCameraService();
        var cameras = service.List();
        Console.WriteLine($"kamera: {cameras.Count}");
        var failures = 0;
        foreach (var camera in cameras)
        {
            var sizes = service.Sizes(camera.Device);
            Console.WriteLine($"{camera.Device} '{camera.Name}' veličine: {string.Join(", ", sizes)}");
            foreach (var size in sizes.Take(2).Cast<CameraSize?>().Prepend(null))
            {
                using var session = service.Open(camera.Device, size, out var problem);
                if (session is null)
                {
                    Console.WriteLine($"FAIL  otvaranje {size}: {problem}");
                    failures++;
                    continue;
                }

                var frames = 0;
                CameraFrame? last = null;
                session.Frame += frame =>
                {
                    last = frame;
                    Interlocked.Increment(ref frames);
                };
                session.Stopped += reason => Console.WriteLine($"stalo: {reason}");
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 2000) Thread.Sleep(50);

                var ok = frames > 5 && last is not null && last.Pixels.Length == last.Width * last.Height * 4;
                var average = last is null ? 0 : last.Pixels.Where((_, i) => i % 4 != 3).Average(b => (double)b);
                var varied = last is not null && last.Pixels.Where((_, i) => i % 4 == 1).Distinct().Count() > 4;
                Console.WriteLine($"{(ok ? "OK    " : "FAIL  ")}{size?.ToString() ?? "podrazumevano"} -> {session.Size}: {frames} slika za 2 s, prosek {average:0}, {(varied ? "slika ima sadržaj" : "slika je jednobojna")}");
                if (!ok) failures++;

                if (size is null)
                {
                    var controls = session.Controls();
                    foreach (var control in controls)
                        Console.WriteLine($"  {control.Name} [{control.Minimum}..{control.Maximum}] = {control.Value} (podrazumevano {control.Default}){(control.IsToggle ? " prekidač" : "")}");
                    // jedno podešavanje se pomeri i vrati
                    if (controls.FirstOrDefault(c => !c.IsToggle && c.Maximum > c.Minimum) is { } first)
                    {
                        var other = first.Value == first.Maximum ? first.Minimum : first.Maximum;
                        var set = session.Set(first.Id, other) && session.Controls().First(c => c.Id == first.Id).Value == other;
                        var back = session.Set(first.Id, first.Value);
                        Console.WriteLine($"{(set && back ? "OK    " : "FAIL  ")}podešavanje '{first.Name}' se menja i vraća");
                        if (!set || !back) failures++;
                    }

                    // dok je kamera otvorena, drugo otvaranje se odbija sa razlogom
                    using var second = service.Open(camera.Device, null, out var busy);
                    Console.WriteLine($"{(second is null ? "OK    " : "FAIL  ")}drugo otvaranje: '{busy}'");
                    if (second is not null) failures++;
                }
            }
        }

        Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
        return failures;
    }
}
