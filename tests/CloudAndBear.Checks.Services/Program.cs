using System.Net.Sockets;
using CloudAndBear.Ui.Services;

// isti izvršni fajl služi i kao lažni kubectl
if (KubectlStub.IsStubCall(args)) return KubectlStub.Run(args);
if (AmixerStub.IsStubCall(args)) return AmixerStub.Run(args);
if (UsbStub.IsStubCall(args)) return UsbStub.Run(args);
if (BluetoothStub.IsStubCall(args)) return BluetoothStub.Run(args);
if (AptStub.IsStubCall(args)) return AptStub.Run(args);
if (SystemStub.IsStubCall(args)) return SystemStub.Run(args);
if (WpctlStub.IsStubCall(args)) return WpctlStub.Run(args);

var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
}

// samo arhive: na Linuxu (veze, prava, xz), bez ostalih provera
if (args is ["--archives"])
{
    await ArchiveChecks.Run(Check);
    Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
    return failures;
}

async Task<Exception?> Catch(Func<Task> action)
{
    try
    {
        await action();
        return null;
    }
    catch (Exception e)
    {
        return e;
    }
}

// ================= Docker =================
var socketPath = Path.Combine(Path.GetTempPath(), $"cab-docker-{Environment.ProcessId}.sock");
using (var server = new FakeDockerServer(socketPath))
{
    var docker = new DockerEngineService(socketPath);

    var list = await docker.ListAsync();
    Check(list.Count == 3, $"Docker: tri kontejnera ({list.Count})");
    Check(list.Select(c => c.Name).SequenceEqual(["api", "Cache", "web"]), $"Docker: sortirano bez obzira na velika slova i prvo ime ({string.Join(",", list.Select(c => c.Name))})");
    var web = list.Single(c => c.Name == "web");
    Check(web.Id == "3f2a9c1d7b0e" && web.Id.Length == 12, "Docker: id skraćen na 12 znakova");
    Check(web.Ports == "8080->80/tcp", $"Docker: IPv4 i IPv6 daju jedan port ('{web.Ports}')");
    Check(list.Single(c => c.Name == "api").Ports == "9000/tcp", "Docker: port bez javnog dela");
    Check(list.Single(c => c.Name == "Cache").State == "exited" && list.Single(c => c.Name == "Cache").Ports == "", "Docker: zaustavljen kontejner bez portova");

    await docker.StartAsync("c5d7e90b3a14");
    await docker.StopAsync("c5d7e90b3a14");
    await docker.RestartAsync("3f2a9c1d7b0e");
    await docker.RemoveAsync("c5d7e90b3a14");
    Check(server.Requests.Contains("POST /containers/c5d7e90b3a14/start HTTP/1.1")
          && server.Requests.Contains("POST /containers/c5d7e90b3a14/stop?t=10 HTTP/1.1")
          && server.Requests.Contains("POST /containers/3f2a9c1d7b0e/restart?t=10 HTTP/1.1")
          && server.Requests.Contains("DELETE /containers/c5d7e90b3a14 HTTP/1.1"), "Docker: start, stop, restart i brisanje šalju prave zahteve");

    Check(await Catch(() => docker.StartAsync("already")) is null, "Docker: 304 (već pokrenut) nije greška");

    var e404 = await Catch(() => docker.StartAsync("missing"));
    Check(e404 is InvalidOperationException && e404.Message == "No such container: missing", $"Docker: 404 daje poruku Dockera ('{e404?.Message}')");
    var e409 = await Catch(() => docker.RemoveAsync("running"));
    Check(e409 is InvalidOperationException && e409.Message.Contains("container is running"), "Docker: 409 pri brisanju pokrenutog kontejnera");
    var e500 = await Catch(() => docker.RemoveAsync("plain"));
    Check(e500 is InvalidOperationException && e500.Message.Contains("InternalServerError"), $"Docker: telo koje nije JSON daje kod statusa ('{e500?.Message}')");

    var logs = await docker.LogsAsync("3f2a9c1d7b0e", 8);
    var logLines = logs.Split('\n');
    Check(logLines[0] == "started" && logLines[1] == "listening on :80" && logLines[2] == "warn: slow disk" && !logs.Contains('\u001b'), "Docker: ispis iz okvira, bez boja");
    Check(logLines[3].Length == 161 && logLines[3].EndsWith('…'), "Docker: duge linije se skraćuju na 160 znakova");
    var tty = await docker.LogsAsync("tty-container", 8);
    Check(tty == "ready\nsecond", $"Docker: ispis sa TTY-em (običan tekst) ('{tty.Replace("\n", "|")}')");
    var last2 = await docker.LogsAsync("3f2a9c1d7b0e", 2);
    Check(last2.Split('\n').Length == 2, "Docker: traženi broj poslednjih linija");
}

var missing = new DockerEngineService(Path.Combine(Path.GetTempPath(), "nema-docker-soketa.sock"));
var down = await Catch(() => missing.ListAsync());
var socketInChain = false;
for (var e = down; e is not null; e = e.InnerException) socketInChain |= e is SocketException;
Check(down is HttpRequestException && socketInChain, $"Docker: bez soketa dolazi HttpRequestException sa SocketException ({down?.GetType().Name})");

// ================= kubectl (lažni) =================
var kubeconfig = Path.Combine(Path.GetTempPath(), "moj-kubeconfig");
File.WriteAllText(kubeconfig, "apiVersion: v1\n");
var kube = new KubectlService(Environment.ProcessPath!, kubeconfig);
Check(kube.KubeconfigPath == kubeconfig, "kubectl: kubeconfig iz konstruktora");

var (contexts, current, ctxError) = await kube.ContextsAsync();
Check(ctxError is null && contexts.SequenceEqual(["dev", "prod", "broken"]), $"kubectl: konteksti ({string.Join(",", contexts)})");
Check(current == "prod-moj-kubeconfig", $"kubectl: KUBECONFIG stiže u okruženje programa ('{current}')");

var (pods, podsError) = await kube.PodsAsync("dev");
Check(podsError is null && pods.Count == 6, $"kubectl: šest podova ({pods.Count}, greška '{podsError}')");
PodInfo P(string name) => pods.Single(p => p.Name == name);
Check(pods.Select(p => p.Namespace + "/" + p.Name).SequenceEqual(pods.Select(p => p.Namespace + "/" + p.Name).Order(StringComparer.Ordinal)), "kubectl: podovi sortirani po namespace-u i imenu");
Check(P("api-1") is { Ready: "1/1", Status: "Running", Restarts: 0, Age: "3d", Node: "n1" }, $"kubectl: zdrav pod ({P("api-1")})");
Check(P("web-2") is { Ready: "1/2", Status: "CrashLoopBackOff", Restarts: 4, Age: "5h" }, $"kubectl: CrashLoopBackOff, spremnost 1/2, ponovna pokretanja zbirno ({P("web-2")})");
Check(P("job-3") is { Ready: "0/1", Status: "Completed", Age: "40m" }, $"kubectl: završen posao ({P("job-3")})");
Check(P("dying-4").Status == "Terminating", "kubectl: pod koji se gasi (deletionTimestamp)");
Check(P("pending-5") is { Ready: "0/1", Status: "Pending", Node: "—", Age: "4m" }, $"kubectl: pod na čekanju bez čvora ({P("pending-5")})");
Check(P("evicted-6").Status == "Evicted", "kubectl: razlog iz statusa (Evicted)");

var (nodes, nodesError) = await kube.NodesAsync("dev");
Check(nodesError is null && nodes.Select(n => n.Name).SequenceEqual(["n1", "n2", "n3", "n4"]), "kubectl: čvorovi sortirani po imenu");
Check(nodes[0] is { Status: "Ready", Roles: "control-plane,etcd", Version: "v1.32.2", Age: "40d" }, $"kubectl: čvor sa ulogama ({nodes[0]})");
Check(nodes[1] is { Status: "Ready,SchedulingDisabled", Roles: "worker" }, $"kubectl: čvor sa isključenim rasporedom ({nodes[1]})");
Check(nodes[2] is { Status: "NotReady", Roles: "—" } && nodes[3].Status == "Unknown", "kubectl: NotReady i čvor bez uslova (Unknown)");

var (noPods, brokenError) = await kube.PodsAsync("broken");
Check(noPods.Count == 0 && brokenError == "Unable to connect to the server: dial tcp 127.0.0.1:6443: connect: connection refused", $"kubectl: greška bez tehničkih linija ('{brokenError}')");

// ================= pravi kubectl (ako postoji) =================
var realKubectl = new[] { @"C:\Program Files\Docker\Docker\resources\bin\kubectl.exe", "/usr/local/bin/kubectl", "/usr/bin/kubectl" }.FirstOrDefault(File.Exists);
if (realKubectl is null)
{
    Console.WriteLine("SKIP  pravi kubectl nije pronađen");
}
else
{
    var cfg = Path.Combine(Path.GetTempPath(), "cab-real-kubeconfig");
    File.WriteAllText(cfg, """
        apiVersion: v1
        kind: Config
        current-context: laboratorija
        clusters:
        - name: c1
          cluster: {server: "https://127.0.0.1:1"}
        - name: c2
          cluster: {server: "https://127.0.0.1:2"}
        users:
        - name: u
          user: {token: abc}
        contexts:
        - name: laboratorija
          context: {cluster: c1, user: u}
        - name: produkcija
          context: {cluster: c2, user: u}
        """);
    var real = new KubectlService(realKubectl, cfg);
    var (rc, rcur, rerr) = await real.ContextsAsync();
    Check(rerr is null && rc.SequenceEqual(["laboratorija", "produkcija"]) && rcur == "laboratorija", $"pravi kubectl: konteksti ({string.Join(",", rc)}, tekući '{rcur}', greška '{rerr}')");
    var (_, perr) = await real.PodsAsync("laboratorija");
    Check(!string.IsNullOrWhiteSpace(perr) && !System.Text.RegularExpressions.Regex.IsMatch(perr!, @"^[EWIF]\d{4} "), $"pravi kubectl: klaster ne odgovara, poruka bez tehničkih linija ('{perr}')");
    var (_, nerr) = await real.NodesAsync("produkcija");
    Check(!string.IsNullOrWhiteSpace(nerr), "pravi kubectl: čvorovi druge veze isto javljaju grešku");
    var nokube = new KubectlService(@"C:\nema\kubectl-nema.exe", cfg);
    var (_, _, miss) = await nokube.ContextsAsync();
    Check(miss is not null && miss.Contains("nije instaliran"), $"kubectl koji ne postoji: '{miss}'");
}

// ---- zvuk (ALSA preko amixer-a) ----
{
    // ispisi kakve pravi amixer daje
    var stereo = AlsaAudioService.Parse("Simple mixer control 'Master',0\n  Capabilities: pvolume pswitch\n  Playback channels: Front Left - Front Right\n  Limits: Playback 0 - 65536\n  Mono:\n  Front Left: Playback 52428 [80%] [on]\n  Front Right: Playback 45875 [70%] [on]\n");
    Check(stereo is { Available: true, Volume: 80, Muted: false, CanMute: true }, $"zvuk: stereo, jačina je veća od kanala ({stereo})");
    var mono = AlsaAudioService.Parse("  Limits: Playback 0 - 87\n  Mono: Playback 0 [0%] [-65.25dB] [off]\n");
    Check(mono is { Volume: 0, Muted: true, CanMute: true }, "zvuk: utišan mono");
    var noSwitch = AlsaAudioService.Parse("  Capabilities: pvolume\n  Front Left: Playback 200 [78%] [-11.00dB]\n");
    Check(noSwitch is { Volume: 78, Muted: false, CanMute: false }, "zvuk: kontrola bez prekidača (PCM) ne može da se utiša");
    Check(AlsaAudioService.Parse("  Capabilities: cvolume cswitch\n  Front Left: Capture 31 [49%] [on]\n") is null, "zvuk: kontrola samo za snimanje nema jačinu reprodukcije");
    Check(AlsaAudioService.Parse("") is null, "zvuk: prazan ispis");

    var dir = Path.Combine(Path.GetTempPath(), "cab-audio-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var cardsFile = Path.Combine(dir, "cards");
    File.WriteAllText(cardsFile, " 0 [HDMI           ]: HDA-Intel - HDA ATI HDMI\n                      HDA ATI HDMI at 0xf7e60000 irq 33\n 1 [PCH            ]: HDA-Intel - HDA Intel PCH\n                      HDA Intel PCH at 0xf7e30000 irq 32\n");
    var stateFile = Path.Combine(dir, "state");
    File.WriteAllText(stateFile, "50 on");
    Environment.SetEnvironmentVariable("CAB_AMIXER_STATE", stateFile);

    var audio = new AlsaAudioService(Environment.ProcessPath!, cardsFile);
    var now = await audio.GetAsync();
    Check(now is { Available: true, Volume: 50, Muted: false }, $"zvuk: nalazi karticu sa kontrolom Master, preskače HDMI ({now.Volume} %, {now.Problem})");
    var calls = File.ReadAllLines(stateFile + ".log");
    Check(calls.Contains("-c 0 sget Master") && calls.Contains("-c 1 sget Master") && calls[^1] == "-M -c 1 sget Master", $"zvuk: pretraga kartica, pa čitanje sa -M ({calls[^1]})");
    var set = await audio.SetVolumeAsync(40);
    Check(set.Volume == 40 && File.ReadAllLines(stateFile + ".log")[^1] == "-M -c 1 sset Master 40% unmute", "zvuk: postavljanje jačine uključuje zvuk");
    Check((await audio.ToggleMuteAsync()).Muted && (await audio.ToggleMuteAsync()).Muted == false, "zvuk: utišaj pa vrati");
    await audio.ToggleMuteAsync();
    Check(await audio.SetVolumeAsync(55) is { Volume: 55, Muted: false }, "zvuk: pomeranje jačine posle utišavanja vraća zvuk");
    Check((await audio.SetVolumeAsync(150)).Volume == 100 && (await audio.SetVolumeAsync(-3)).Volume == 0, "zvuk: jačina se ograničava na 0..100");

    File.Move(stateFile, stateFile + ".off");   // kartica nestala
    var gone = await audio.GetAsync();
    Check(!gone.Available && gone.Problem.Length > 0, $"zvuk: kartica nestala ('{gone.Problem}')");
    File.Move(stateFile + ".off", stateFile);
    Check((await audio.GetAsync()).Available, "zvuk: kartica se vratila, ponovo se nalazi");

    var noCards = await new AlsaAudioService(Environment.ProcessPath!, Path.Combine(dir, "nema")).GetAsync();
    Check(noCards is { Available: false, Problem: "nema zvučne kartice" }, $"zvuk: bez kartice ('{noCards.Problem}')");
    var noProgram = await new AlsaAudioService(Path.Combine(dir, "amixer-nema.exe"), cardsFile).GetAsync();
    Check(!noProgram.Available && noProgram.Problem.Contains("alsa-utils"), $"zvuk: bez amixer-a ('{noProgram.Problem}')");

    Environment.SetEnvironmentVariable("CAB_AMIXER_STATE", null);
    Directory.Delete(dir, true);
}

// ---- zvuk (PipeWire preko wpctl-a i pw-dump-a) ----
{
    Check(PipeWireAudioService.Parse("Volume: 0.35") is { Available: true, Volume: 35, Muted: false, CanMute: true }, "pipewire: jačina");
    Check(PipeWireAudioService.Parse("Volume: 0.00 [MUTED]") is { Volume: 0, Muted: true }
          && PipeWireAudioService.Parse("Volume: 1.45") is { Volume: 145 } && PipeWireAudioService.Parse("Volume: 2.10") is { Volume: 150 },
        "pipewire: utišano, pojačanje preko 100 % se vidi, a više od 150 % se prikazuje kao 150");
    Check(PipeWireAudioService.Parse("Node '9999' not found") is null && PipeWireAudioService.Parse("") is null, "pipewire: drugi ispis nije jačina");
    Check(PipeWireAudioService.ParseOutputs("nije json").Count == 0 && PipeWireAudioService.ParseOutputs("{}").Count == 0
          && PipeWireAudioService.ParseOutputs("[1, {\"id\": 3}]").Count == 0, "pipewire: neispravan spisak izlaza ne ruši");

    // izlazi iste kartice (zvučnik i tri HDMI) imaju ista početna imena: u uskom spisku se razlikuju tek posle skidanja zajedničkog dela
    {
        const string card = "Alder Lake PCH-P High Definition Audio Controller ";
        static string Sink(int id, string node, string description) =>
            "{\"id\": " + id + ", \"info\": {\"props\": {\"media.class\": \"Audio/Sink\", \"node.name\": \"" + node
            + "\", \"node.description\": \"" + description + "\"}}}";
        const string metadata = "{\"id\": 50, \"metadata\": [{\"key\": \"default.audio.sink\", \"value\": {\"name\": \"alsa_hdmi1\"}}], \"props\": {\"metadata.name\": \"default\"}}";
        var json = "[" + string.Join(",", Sink(40, "alsa_speaker", card + "Speaker"), Sink(41, "alsa_hdmi1", card + "HDMI / DisplayPort 1 Output"),
            Sink(42, "alsa_hdmi2", card + "HDMI / DisplayPort 2 Output"), metadata) + "]";
        var outputs = PipeWireAudioService.ParseOutputs(json);
        Check(outputs.Select(o => o.Name).SequenceEqual(["HDMI / DisplayPort 1 Output", "HDMI / DisplayPort 2 Output", "Speaker"])
              && outputs.Single(o => o.Selected).Id == 41, $"pipewire: izlazi iste kartice se razlikuju ({string.Join(" | ", outputs.Select(o => o.Name))})");
        Check(PipeWireAudioService.Distinguish(["Zvučnici"]).SequenceEqual(["Zvučnici"])
              && PipeWireAudioService.Distinguish(["USB Audio", "Built-in Audio"]).SequenceEqual(["USB Audio", "Built-in Audio"])
              && PipeWireAudioService.Distinguish(["HDMI 1", "HDMI 1"]).SequenceEqual(["HDMI 1", "HDMI 1 (2)"])
              && PipeWireAudioService.Distinguish(["Kartica HDMI", "Kartica"]).SequenceEqual(["Kartica HDMI", "Kartica"]),
            "pipewire: bez zajedničkog početka imena ostaju, ista dobijaju broj, a nijedno ne ostaje prazno");
    }

    var stateFile = Path.Combine(Path.GetTempPath(), "cab-wpctl-" + Guid.NewGuid().ToString("N"));
    File.WriteAllText(stateFile, "0.40;0;55");
    Environment.SetEnvironmentVariable("CAB_WPCTL_STATE", stateFile);
    var alsa = new FakeAudioService();
    var sound = new PipeWireAudioService(alsa, Environment.ProcessPath!, Environment.ProcessPath!);
    string[] Calls() => File.Exists(stateFile + ".log") ? File.ReadAllLines(stateFile + ".log") : [];

    var now = await sound.GetAsync();
    Check(now is { Available: true, Volume: 40, Muted: false }, $"pipewire: čita jačinu uz upozorenja na izlazu za greške ({now.Volume}, '{now.Problem}')");
    Check(now.Outputs.SequenceEqual([new AudioOutput(71, "WH-1000XM4", false), new AudioOutput(55, "Zvučnici laptopa", true)]),
        $"pipewire: izlazi po imenu, izabran podrazumevani ({string.Join("; ", now.Outputs)})");
    File.Delete(stateFile + ".log");
    var set = await sound.SetVolumeAsync(65);
    Check(set is { Volume: 65, Muted: false } && set.Outputs.Count == 2 && !Calls().Contains("--no-colors")
          && Calls().Contains("set-volume -l 1.5 @DEFAULT_AUDIO_SINK@ 0.65") && Calls().Contains("set-mute @DEFAULT_AUDIO_SINK@ 0"),
        $"pipewire: postavlja jačinu i vraća zvuk, bez ponovnog čitanja izlaza ({string.Join(" | ", Calls())})");
    Check((await sound.ToggleMuteAsync()).Muted && !(await sound.ToggleMuteAsync()).Muted, "pipewire: utišaj pa vrati");
    await sound.ToggleMuteAsync();
    Check(await sound.SetVolumeAsync(130) is { Volume: 130, Muted: false } && (await sound.SetVolumeAsync(200)).Volume == 150 && (await sound.SetVolumeAsync(-5)).Volume == 0,
        "pipewire: granice 0..150 (preko 100 je pojačanje)");
    var mic = await sound.SetInputVolumeAsync(30);
    Check(mic is { Available: true, Volume: 30 } && Calls().Contains("set-volume @DEFAULT_AUDIO_SOURCE@ 0.30") && PipeWireAudioService.ParseOutputs("[]", "Audio/Source", "default.audio.source").Count == 0,
        $"pipewire: jačina mikrofona ({mic.Volume})");
    await sound.SetVolumeAsync(0);
    var chosen = await sound.SelectOutputAsync(71);
    Check(Calls().Contains("set-default 71") && chosen.Outputs.Single(o => o.Selected).Name == "WH-1000XM4", "pipewire: izbor izlaza");
    Check(alsa.Sets == 0, "pipewire: dok radi, ALSA se ne dira");

    File.WriteAllText(stateFile, "nema-izlaza");
    var none = await sound.GetAsync();
    File.Delete(stateFile + ".log");
    var untouched = await sound.SetVolumeAsync(30);
    Check(none is { Available: false, Problem: "nema zvučnog izlaza" } && !untouched.Available && alsa.Sets == 0 && !Calls().Any(c => c.StartsWith("set-")),
        $"pipewire: bez izlaza ('{none.Problem}')");
    File.WriteAllText(stateFile, "nema-veze");
    var back = await sound.GetAsync();
    Check(back.Available && back.Volume == 60 && back.Outputs.Count == 2 && (await sound.SetVolumeAsync(20)).Volume == 20 && alsa.Sets == 1
          && (await sound.ToggleMuteAsync()).Muted, "pipewire: kad ne radi, koristi se ALSA");
    var absent = new PipeWireAudioService(alsa, stateFile + "-nema-programa", stateFile + "-nema-programa");
    Check((await absent.GetAsync()).Volume == 20, "pipewire: kad nije instaliran, koristi se ALSA");

    Environment.SetEnvironmentVariable("CAB_WPCTL_STATE", null);
    File.Delete(stateFile);
    File.Delete(stateFile + ".log");
}

// ---- kamera: pretvaranje slike i imena podešavanja ----
{
    // dva piksela YUYV: beo i crn (U i V na sredini), pa crven
    var target = new byte[4 * 4];
    LinuxCameraService.YuyvToBgra([235, 128, 16, 128, 81, 90, 81, 240], 2, 2, 4, target);
    Check(target[0] == 235 && target[1] == 235 && target[2] == 235 && target[3] == 255 && target[4] == 16 && target[6] == 16, $"kamera: YUYV bez boje daje sivo ({target[0]}, {target[4]})");
    Check(target[10] > 200 && target[8] < 60 && target[9] < 60 && target[11] == 255, $"kamera: YUYV crvena ({target[10]}, {target[9]}, {target[8]})");
    var shortRow = new byte[2 * 2 * 4];
    LinuxCameraService.YuyvToBgra([100, 128, 100, 128], 2, 2, 4, shortRow);
    Check(shortRow[0] == 100 && shortRow[8] == 0, "kamera: nepotpuna slika ne ruši");
    Check(LinuxCameraService.ControlName(0x00980900, "Brightness") == "Svetlina" && LinuxCameraService.ControlName(0x12345, "Zoom") == "Zoom", "kamera: imena podešavanja");
    Check(new LinuxCameraService(Path.Combine(Path.GetTempPath(), "cab-nema-kamere")).List().Count == 0, "kamera: bez uređaja je spisak prazan");

    // izoštravanje: ravna površina ostaje ista, ivica postaje jača; uvećanje čuva odnos strana
    byte[] Gray(int w, int h, Func<int, int, byte> at)
    {
        var p = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            (p[(y * w + x) * 4], p[(y * w + x) * 4 + 1], p[(y * w + x) * 4 + 2], p[(y * w + x) * 4 + 3]) = (at(x, y), at(x, y), at(x, y), 255);
        return p;
    }

    var flat = new CameraFrame(8, 8, Gray(8, 8, (_, _) => 120));
    Check(CameraImage.Sharpen(flat, 100).Pixels.SequenceEqual(flat.Pixels) && ReferenceEquals(CameraImage.Sharpen(flat, 0), flat), "kamera: izoštravanje ne menja ravnu površinu; 0 ga isključuje");
    var edge = new CameraFrame(8, 8, Gray(8, 8, (x, _) => (byte)(x < 4 ? 100 : 140)));
    var sharp = CameraImage.Sharpen(edge, 100).Pixels;
    Check(sharp[(3 * 8 + 3) * 4] < 100 && sharp[(3 * 8 + 4) * 4] > 140 && sharp[(3 * 8 + 1) * 4] == 100 && sharp[(3 * 8 + 3) * 4 + 3] == 255,
        $"kamera: izoštravanje pojačava ivicu ({sharp[(3 * 8 + 3) * 4]}, {sharp[(3 * 8 + 4) * 4]})");
    var weak = CameraImage.Sharpen(edge, 30).Pixels;
    Check(weak[(3 * 8 + 3) * 4] > sharp[(3 * 8 + 3) * 4] && weak[(3 * 8 + 3) * 4] < 100, "kamera: slabije izoštravanje menja manje");
    // smanjenje šuma: mala promena se meša sa prethodnom slikom, velika (pokret) se uzima odmah
    var calm = new CameraFrame(12, 12, Gray(12, 12, (_, _) => 100));
    // usamljen piksel sa jakim šumom (128) i pokret (desna polovina postaje 200)
    var noisy = new CameraFrame(12, 12, Gray(12, 12, (x, y) => (byte)(x >= 7 ? 200 : x == 2 && y == 2 ? 128 : 100)));
    var cleaned = CameraImage.Denoise(calm, noisy).Pixels;
    Check(cleaned[(2 * 12 + 2) * 4] == 107 && cleaned[(5 * 12 + 9) * 4] == 200 && cleaned[(5 * 12 + 1) * 4] == 100 && cleaned[3] == 255 && ReferenceEquals(CameraImage.Denoise(null, noisy), noisy)
          && ReferenceEquals(CameraImage.Denoise(new CameraFrame(2, 2, new byte[16]), noisy), noisy), $"kamera: smanjenje šuma meša male promene, pokret ostaje ({cleaned[(2 * 12 + 2) * 4]}, {cleaned[(5 * 12 + 9) * 4]})");
    Check(CameraImage.PhotoSize(640, 480, 2560) == new CameraSize(2560, 1920) && CameraImage.PhotoSize(640, 480, 0) == new CameraSize(640, 480)
          && CameraImage.PhotoSize(1920, 1080, 1280) == new CameraSize(1920, 1080), "kamera: veličina fotografije čuva odnos strana i ne smanjuje sliku");
}

// ---- svetlina: /sys/class/backlight (ovde izmišljen folder) ----
{
    var root = Path.Combine(Path.GetTempPath(), "cab-backlight-" + Environment.ProcessId);
    if (Directory.Exists(root)) Directory.Delete(root, true);
    Directory.CreateDirectory(root);
    string Screen(string name, string type, int max, int current)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        File.WriteAllText(Path.Combine(dir, "type"), type + "\n");
        File.WriteAllText(Path.Combine(dir, "max_brightness"), max + "\n");
        File.WriteAllText(Path.Combine(dir, "brightness"), current + "\n");
        return Path.Combine(dir, "brightness");
    }

    var screens = new LinuxBrightnessService(root);
    Check(!screens.Get().Available && !screens.Set(50).Available, "svetlina: bez uređaja nije dostupna");
    Check(!new LinuxBrightnessService(Path.Combine(root, "nema")).Get().Available, "svetlina: bez foldera nije dostupna");

    var raw = Screen("intel_backlight", "raw", 1000, 500);
    var firmware = Screen("acpi_video0", "firmware", 7, 3);
    Check(screens.Get() is { Available: true, Percent: 43 }, $"svetlina: bira firmware pre raw ({screens.Get().Percent} %)");
    Check(screens.Set(48).Percent == 57 && File.ReadAllText(firmware) == "4", "svetlina: na ekranu sa 7 stepeni mala promena pomera jedan stepen");
    Check(screens.Set(52).Percent == 43 && File.ReadAllText(firmware) == "3", "svetlina: i nadole");
    Check(screens.Set(0).Percent == 14 && File.ReadAllText(firmware) == "1", "svetlina: najniži stepen nije ugašen ekran");
    Check(screens.Set(300).Percent == 100 && File.ReadAllText(firmware) == "7", "svetlina: najviše 100 %");
    Check(File.ReadAllText(raw) == "500\n", "svetlina: drugi uređaj se ne dira");

    Directory.Delete(Path.GetDirectoryName(firmware)!, true);
    var nvidia = Screen("intel_backlight", "raw", 255, 128);
    Check(screens.Set(60).Percent == 60 && File.ReadAllText(nvidia) == "153", "svetlina: procenat se prevodi u stepene uređaja");
    Check(screens.Set(1).Percent == 5 && File.ReadAllText(nvidia) == "13", "svetlina: najmanje 5 %");

    File.SetAttributes(nvidia, FileAttributes.ReadOnly);
    if (!OperatingSystem.IsLinux() || Environment.UserName != "root")
    {
        var denied = screens.Set(80);
        Check(denied is { Available: true, Percent: 5 } && denied.Problem.Contains("dozvol"), $"svetlina: bez dozvole javlja zašto ('{denied.Problem}')");
    }

    File.SetAttributes(nvidia, FileAttributes.Normal);
    Directory.Delete(root, true);
}

// ---- prenosivi diskovi: lsblk i udisksctl (lažni, isti izvršni fajl) ----
{
    var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-usb-" + Environment.ProcessId)).FullName;
    var stateFile = Path.Combine(dir, "lsblk.json");
    var partitions = Path.Combine(dir, "partitions");
    var mounts = Path.Combine(dir, "mounts");
    File.WriteAllText(partitions, "1");
    File.WriteAllText(mounts, "1");
    Environment.SetEnvironmentVariable("CAB_USB_STATE", stateFile);

    // izlaz lsblk 2.41 (skraćen): sistemski NVMe, USB stik sa dve particije, živi USB, prazan čitač kartica,
    // stik bez particija, šifrovan disk i kartica u čitaču
    const string json = """
        {"blockdevices": [
          {"name":"nvme0n1","path":"/dev/nvme0n1","type":"disk","rm":false,"hotplug":false,"size":512110190592,"fstype":null,"label":null,"mountpoints":[null],"model":"SAMSUNG","tran":"nvme",
           "children":[{"name":"nvme0n1p2","path":"/dev/nvme0n1p2","type":"part","rm":false,"size":500000000000,"fstype":"ext4","label":null,"mountpoints":["/"]}]},
          {"name":"sda","path":"/dev/sda","type":"disk","rm":true,"hotplug":true,"size":30752636928,"fstype":null,"label":null,"mountpoints":[null],"model":"Ultra   ","tran":"usb",
           "children":[
             {"name":"sda1","path":"/dev/sda1","type":"part","rm":true,"size":30000000000,"fstype":"exfat","label":"PODACI NAŠI","mountpoints":["/media/cloudandbear/PODACI NAŠI"]},
             {"name":"sda2","path":"/dev/sda2","type":"part","rm":true,"size":500000000,"fstype":"vfat","label":null,"mountpoints":[null]},
             {"name":"sda3","path":"/dev/sda3","type":"part","rm":true,"size":1000,"fstype":null,"label":null,"mountpoints":[null]}]},
          {"name":"sdb","path":"/dev/sdb","type":"disk","rm":true,"hotplug":true,"size":8000000000,"fstype":"iso9660","label":"CLOUDANDBEAR","mountpoints":[null],"model":"Live stik","tran":"usb",
           "children":[{"name":"sdb1","path":"/dev/sdb1","type":"part","rm":true,"size":2000000000,"fstype":"iso9660","label":"CLOUDANDBEAR","mountpoints":["/run/live/medium"]}]},
          {"name":"sdc","path":"/dev/sdc","type":"disk","rm":true,"hotplug":true,"size":0,"fstype":null,"label":null,"mountpoints":[null],"model":"Card Reader","tran":"usb"},
          {"name":"sdd","path":"/dev/sdd","type":"disk","rm":"0","hotplug":"1","size":"2000398934016","fstype":"ntfs","label":"Arhiva","mountpoints":[],"model":null,"tran":"usb"},
          {"name":"sde","path":"/dev/sde","type":"disk","rm":false,"hotplug":true,"size":1000000000000,"fstype":null,"label":null,"mountpoints":[null],"model":"Elements","tran":"usb",
           "children":[{"name":"sde1","path":"/dev/sde1","type":"part","rm":false,"size":999000000000,"fstype":"crypto_LUKS","label":null,"mountpoints":[null]}]},
          {"name":"mmcblk0","path":"/dev/mmcblk0","type":"disk","rm":false,"hotplug":true,"size":64000000000,"fstype":null,"label":null,"mountpoints":[null],"model":null,"tran":"mmc",
           "children":[{"name":"mmcblk0p1","path":"/dev/mmcblk0p1","type":"part","rm":false,"size":63900000000,"fstype":"exfat","label":"FOTO","mountpoints":[null]}]},
          {"name":"sr0","path":"/dev/sr0","type":"rom","rm":true,"hotplug":true,"size":1073741312,"fstype":null,"label":null,"mountpoints":[null],"model":"DVD","tran":"sata"}
        ]}
        """;

    var parsed = LinuxUsbService.Parse(json);
    var names = string.Join(",", parsed.Drives.Select(d => d.Device));
    Check(parsed.Available && names == "/dev/sda,/dev/sdd,/dev/sde,/dev/mmcblk0", $"disk: samo prenosivi, bez sistemskog, živog, praznog čitača i DVD-a ({names})");
    var stick = parsed.Drives[0];
    Check(stick.Name == "Ultra" && stick.Volumes.Count == 2 && stick.Volumes[0] is { Label: "PODACI NAŠI", FileSystem: "exfat", MountPoint: "/media/cloudandbear/PODACI NAŠI", CanMount: true }
          && stick.Volumes[1].MountPoint is null, "disk: particije sa fajl sistemom, montirana i nemontirana");
    Check(parsed.Drives[1] is { Name: "Prenosivi disk", Size: 2000398934016 } && parsed.Drives[1].Volumes.Single() is { Device: "/dev/sdd", FileSystem: "ntfs" }, "disk: bez particija i modela, brojevi kao tekst");
    Check(!parsed.Drives[2].Volumes.Single().CanMount, "disk: šifrovan deo se ne montira");
    Check(parsed.Drives[3].Volumes.Single().Label == "FOTO", "disk: kartica u čitaču (mmc)");
    Check(!LinuxUsbService.Parse("nije json").Available && !LinuxUsbService.Parse("{}").Available, "disk: nerazumljiv izlaz");

    File.WriteAllText(stateFile, json);
    var usb = new LinuxUsbService(Environment.ProcessPath!, Environment.ProcessPath!, partitions, mounts);
    int Lsblk() => File.ReadAllLines(stateFile + ".log").Count(l => l.StartsWith("-J"));
    for (var i = 0; i < 8; i++) await usb.GetAsync();
    Check(Lsblk() == 3, $"disk: bez promene lsblk se pokreće samo dok se stanje ne slegne ({Lsblk()})");
    File.WriteAllText(partitions, "2");
    await usb.GetAsync();
    Check(Lsblk() == 4, "disk: nova particija odmah pokreće čitanje");
    Check(File.ReadAllLines(stateFile + ".log")[0] == "-J -b -o NAME,PATH,TYPE,RM,HOTPLUG,SIZE,FSTYPE,LABEL,MOUNTPOINTS,MODEL,TRAN", "disk: argumenti za lsblk");

    var mounted = await usb.MountAsync("/dev/sda2");
    Check(mounted is { Ok: true, Message: "/media/cloudandbear/PODACI NAŠI" }, $"disk: montiranje vraća folder ('{mounted.Message}')");
    Check(File.ReadAllLines(stateFile + ".log")[^1] == "mount -b /dev/sda2 --no-user-interaction", "disk: montiranje bez pitanja za lozinku");
    var removed = await usb.RemoveAsync(stick);
    Check(removed is { Ok: true, Message: "" } && File.ReadAllLines(stateFile + ".log")[^2..] is ["unmount -b /dev/sda1 --no-user-interaction", "power-off -b /dev/sda --no-user-interaction"],
        "disk: uklanjanje demontira montirano pa isključuje uređaj");

    File.WriteAllText(stateFile + ".fail", "DeviceBusy: target is busy");
    var busy = await usb.RemoveAsync(stick);
    Check(!busy.Ok && busy.Message.Contains("zauzet") && File.ReadAllLines(stateFile + ".log")[^1].StartsWith("unmount"), $"disk: zauzet disk se ne isključuje ('{busy.Message}')");
    File.WriteAllText(stateFile + ".fail", "NotAuthorizedCanObtain: Not authorized to perform operation");
    Check((await usb.MountAsync("/dev/sda2")).Message.Contains("dozvolu"), "disk: bez dozvole");

    File.Delete(stateFile);
    File.WriteAllText(partitions, "3");
    var broken = await usb.GetAsync();
    Check(!broken.Available && broken.Problem.Contains("lsblk"), $"disk: greška lsblk-a ('{broken.Problem}')");
    var none = await new LinuxUsbService(Path.Combine(dir, "nema.exe"), Path.Combine(dir, "nema.exe"), partitions, mounts).MountAsync("/dev/sda1");
    Check(none.Message == "udisks2 nije instaliran", $"disk: bez udisks2 ('{none.Message}')");

    Environment.SetEnvironmentVariable("CAB_USB_STATE", null);
    Directory.Delete(dir, true);
}

// ---- Bluetooth: bluetoothctl (lažni, isti izvršni fajl) i razgovor pri uparivanju ----
{
    var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-bt-" + Environment.ProcessId)).FullName;
    var stateFile = Path.Combine(dir, "state");
    File.WriteAllText(stateFile, "on");
    Environment.SetEnvironmentVariable("CAB_BT_STATE", stateFile);
    string[] Calls() => File.ReadAllLines(stateFile + ".log");

    ScriptedSession? talk = null;
    var script = new Func<string, string[]>(_ => []);
    var bt = new LinuxBluetoothService(Environment.ProcessPath!, Environment.ProcessPath!, () => talk = new ScriptedSession(script));

    var state = await bt.GetAsync();
    var list = string.Join(",", state.Devices.Select(d => d.Name));
    Check(state is { Available: true, Powered: true } && list == "Miš MX,33-22-33-44-55-66,Abeceda,Zvučnik",
        $"bluetooth: povezani pa upareni pa ostali po imenu, bezimeni samo ako je uparen ({list})");
    Check(state.Devices[0] is { Paired: true, Connected: true, Address: "22:22:33:44:55:66" } && !state.Devices[3].Paired, "bluetooth: stanje uređaja");
    Check(Calls().SequenceEqual(["show", "devices", "devices Paired", "devices Connected"]), "bluetooth: naredbe za stanje");

    Check((await bt.SetPowerAsync(false)).Ok && !(await bt.GetAsync()).Powered, "bluetooth: isključivanje");
    File.WriteAllText(stateFile, "blocked");
    Check((await bt.SetPowerAsync(true)).Ok && Calls().Contains("unblock bluetooth") && File.ReadAllText(stateFile) == "on", "bluetooth: blokiran prekidačem se odblokira pa uključi");
    Check((await bt.ScanAsync(1)).Ok && Calls()[^1] == "--timeout 1 scan on", "bluetooth: traženje uređaja");
    Check((await bt.ConnectAsync("22:22:33:44:55:66")).Ok && (await bt.DisconnectAsync("22:22:33:44:55:66")).Ok && (await bt.ForgetAsync("22:22:33:44:55:66")).Ok,
        "bluetooth: povezivanje, prekid, zaboravljanje");
    var audio = await bt.ConnectAsync("11:22:33:44:55:66");
    Check(!audio.Ok && audio.Message.Contains("zvuk preko Bluetooth-a"), $"bluetooth: slušalice bez podrške za zvuk ('{audio.Message}')");

    // uparivanje: potvrda koda (telefon), pitanje stiže bez novog reda i u delovima
    const string address = "55:22:33:44:55:66";
    script = line => line switch
    {
        $"pair {address}" => [$"Attempting to pair with {address}\n", "Request confirmation\n\u001b[1;39m[agent] Confirm pass", "key 135790 (yes/no): "],
        "yes" => ["yes\n[CHG] Device " + address + " Paired: yes\nPairing successful\n"],
        "no" => ["Failed to pair: org.bluez.Error.AuthenticationFailed\n"],
        _ => [],
    };
    var ask = new Prompts { Answer = true };
    var paired = await bt.PairAsync(address, ask);
    Check(paired.Ok && ask.Log.SequenceEqual(["confirm 135790"]) && talk!.Written.SequenceEqual(["default-agent", "scan on", $"pair {address}", "yes", "quit"]) && talk.Disposed,
        $"bluetooth: potvrda koda ({paired.Message}; {string.Join(" / ", talk!.Written)})");
    Check(Calls()[^2] == $"trust {address}" && Calls()[^1] == $"connect {address}", "bluetooth: posle uparivanja pouzdan i povezan");
    ask = new Prompts { Answer = false };
    var refused = await bt.PairAsync(address, ask);
    Check(!refused.Ok && refused.Message.Contains("odbijeno"), $"bluetooth: odbijen kod ('{refused.Message}')");

    // tastatura: kod se prikazuje jednom, iako ga uređaj ponavlja posle svakog znaka
    script = line => line.StartsWith("pair") ? ["[agent] Passkey: 48", "2913\n", "[agent] Passkey: 482913\n", "Pairing successful\n"] : [];
    ask = new Prompts();
    Check((await bt.PairAsync(address, ask)).Ok && ask.Log.SequenceEqual(["code 482913"]), $"bluetooth: kod za tastaturu ({string.Join(",", ask.Log)})");

    // stari uređaj traži PIN; ukucan PIN se ne tumači kao kod za prikaz
    script = line => line.StartsWith("pair") ? ["[agent] Enter PIN code: "]
        : line == "0000" ? ["0000\n", "Pairing successful\n"] : [];
    ask = new Prompts { Pin = "0000" };
    Check((await bt.PairAsync(address, ask)).Ok && ask.Log.SequenceEqual(["pin"]) && talk!.Written.Contains("0000"), $"bluetooth: PIN ({string.Join(",", ask.Log)})");
    ask = new Prompts { Pin = null };
    var gaveUp = await bt.PairAsync(address, ask);
    Check(!gaveUp.Ok && gaveUp.Message == "uparivanje otkazano" && talk!.Written.Contains($"cancel-pairing {address}"), "bluetooth: odustajanje od PIN-a");

    script = line => line.StartsWith("pair") ? ["Failed to pair: org.bluez.Error.AlreadyExists\n"] : [];
    Check((await bt.PairAsync(address, new Prompts())).Ok, "bluetooth: već uparen se samo poveže");
    // sistem je zaboravio pronađen uređaj: traženje ga vrati, pa se uparivanje ponovi
    var tries = 0;
    script = line => !line.StartsWith("pair") ? []
        : ++tries == 1 ? [$"Device {address} not available\n", "[NEW] Device 11:11:11:11:11:11 Tuđi\n", $"[NEW] Device {address} Telefon\n"]
        : ["Pairing successful\n"];
    Check((await bt.PairAsync(address, new Prompts())).Ok && tries == 2, $"bluetooth: zaboravljen uređaj se nađe pa upari ({tries})");
    script = line => line.StartsWith("pair") ? [$"Device {address} not available\n"] : [];
    bt.FindTimeout = TimeSpan.FromMilliseconds(300);
    var far = await bt.PairAsync(address, new Prompts());
    Check(far.Message.Contains("dometu"), $"bluetooth: uređaj van dometa ('{far.Message}')");
    script = line => line.StartsWith("pair") ? ["<kraj>"] : [];
    Check((await bt.PairAsync(address, new Prompts())).Message == "bluetoothctl se zatvorio", "bluetooth: program se zatvorio");
    script = _ => [];
    bt.PairTimeout = TimeSpan.FromMilliseconds(300);
    var silent = await bt.PairAsync(address, new Prompts());
    Check(!silent.Ok && silent.Message.Contains("na vreme") && talk!.Written.Contains($"cancel-pairing {address}"), $"bluetooth: uređaj ne odgovara ('{silent.Message}')");
    bt.PairTimeout = TimeSpan.FromSeconds(30);
    using (var stop = new CancellationTokenSource(200))
        Check((await bt.PairAsync(address, new Prompts(), stop.Token)).Message == "uparivanje otkazano", "bluetooth: korisnik otkazuje");

    File.WriteAllText(stateFile, "none");
    var none = await bt.GetAsync();
    Check(!none.Available && none.Problem.Contains("nema Bluetooth"), $"bluetooth: računar bez njega ('{none.Problem}')");
    var noBluez = await new LinuxBluetoothService(Path.Combine(dir, "nema.exe")).GetAsync();
    Check(noBluez.Problem == "bluez nije instaliran", $"bluetooth: bez bluez-a ('{noBluez.Problem}')");

    Environment.SetEnvironmentVariable("CAB_BT_STATE", null);
    Directory.Delete(dir, true);
}

// ---- paketi: apt-get -s, apt-cache, dpkg-query (lažni, isti izvršni fajl) ----
{
    var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-apt-" + Environment.ProcessId)).FullName;
    var log = Path.Combine(dir, "log");
    Environment.SetEnvironmentVariable("CAB_APT_LOG", log);
    var self = Environment.ProcessPath!;
    var apt = new LinuxSoftwareService(self, self, self, self);

    var (updates, error) = await apt.UpdatesAsync();
    Check(error is null && string.Join(",", updates.Select(u => u.Name)) == "cloudandbear-desktop,libnew1,openssl", $"paketi: nadogradnje po imenu ({string.Join(",", updates.Select(u => u.Name))})");
    Check(updates.Single(u => u.Name == "openssl") is { OldVersion: "3.5.1-1", NewVersion: "3.5.4-1~deb13u1" } && updates.Single(u => u.Name == "libnew1").OldVersion == "", "paketi: stara i nova verzija, novi paket bez stare");
    Check(File.ReadAllLines(log)[0] == "-s upgrade --with-new-pkgs", "paketi: proba nadogradnje ne menja ništa");

    var (found, searchError) = await apt.SearchAsync("htop");
    Check(searchError is null && string.Join(",", found.Select(p => p.Name)) == "htop,htop-doc,libhtop-dev,aha", $"paketi: tačno ime prvo, pogodak samo u opisu poslednji ({string.Join(",", found.Select(p => p.Name))})");
    Check(found[0].Installed && !found[1].Installed, "paketi: instaliran je samo onaj sa stanjem installed");
    await apt.SearchAsync("-o Dpkg::x=1 g++");
    Check(File.ReadAllLines(log).Contains(@"search o Dpkg::x=1 g\+\+"), "paketi: upit ne može da postane opcija, znakovi obrasca su zaštićeni");
    Check((await apt.SearchAsync("   ")).Results.Count == 0, "paketi: prazan upit");

    var details = await apt.DetailsAsync("htop");
    Check(details is { Version: "3.4.1-5", InstalledVersion: "3.4.1-5", DownloadBytes: 152340, InstalledKb: 434 }
          && details.Description == "interactive processes viewer\nHtop is an ncursed-based process viewer.\n\nIt can be scrolled.", $"paketi: opis ({details?.Description.Replace("\n", "|")})");
    Check(await apt.DetailsAsync("nepostoji") is null, "paketi: nepoznat paket nema opis");
    var plan = await apt.PlanAsync("mc", remove: false);
    Check(plan is { Error: null } && plan.Install.SequenceEqual(["mc-data", "mc"]) && plan.Remove.Count == 0, "paketi: proba instalacije sa zavisnostima");
    Check((await apt.PlanAsync("mc", remove: true)).Remove.SequenceEqual(["mc", "mc-plugins"]), "paketi: proba uklanjanja");
    Check((await apt.PlanAsync("nema", remove: false)).Error == "Unable to locate package nema", "paketi: greška probe");

    Check(apt.Upgrade() is { Program: "pkexec" } up && up.Arguments.SequenceEqual(["/usr/lib/cloudandbear/apt-run", "upgrade"])
          && apt.Install("g++").Arguments.SequenceEqual(["/usr/lib/cloudandbear/apt-run", "install", "g++"])
          && apt.Refresh().Arguments[^1] == "update", "paketi: izmene idu preko pkexec i pomoćne skripte");
    foreach (var bad in new[] { "-y", "mc;reboot", "../x", "Mc", "a b", "" })
        Check(await Catch(() => Task.FromResult(apt.Remove(bad))) is ArgumentException, $"paketi: ime '{bad}' se odbija");

    // instalacioni fajlovi
    string Deb(string name)
    {
        var path = Path.Combine(dir, name + "_1.90.2_amd64.deb");
        File.WriteAllText(path, "x");
        return path;
    }
    var code = Deb("code");
    var (file, problem) = await apt.InspectFileAsync(code);
    Check(problem is null && file is { Name: "code", Version: "1.90.2", InstalledKb: 380000, InstalledVersion: "", Maintainer: "Microsoft <paketi@example.org>" }
          && file.Description == "Code editing. Redefined.\nVisual editor.\n\nSecond paragraph." && file.Plan is { Error: null } && file.Plan.Install.SequenceEqual(["libnss3", "code"]),
        $"instaler: sadržaj fajla i proba instalacije ({problem}; {file?.Plan.Error})");
    Check(File.ReadAllLines(log).Contains("-s install " + code), "instaler: proba ne menja ništa");
    Check((await apt.InspectFileAsync(Deb("fali"))).File?.Plan.Error is { } lacking && lacking.StartsWith("nedostaje libgtk-4-1 (>= 4.18)"), "instaler: kaže šta nedostaje");
    Check((await apt.InspectFileAsync(Deb("rusi"))).File?.Plan.Error == "uklonio bi i cloudandbear-desktop", "instaler: ne sme da ukloni desktop");
    Check((await apt.InspectFileAsync(Deb("sudo"))).File?.Plan.Error == "ovo je deo sistema i ne menja se fajlom", "instaler: paket sistema se ne menja fajlom");
    Check((await apt.InspectFileAsync(Deb("arm"))).File?.Plan.Error == "program je za arm64, a ovaj računar je amd64" || LinuxSoftwareService.Architecture == "arm64",
        "instaler: pogrešna arhitektura");
    Check((await apt.InspectFileAsync(Deb("pokvaren"))) is { File: null, Problem: { } broken } && broken.Contains("not a Debian format archive"), "instaler: pokvaren fajl");
    Check((await apt.InspectFileAsync(Deb("bezimena"))).Problem?.Contains("nema ime paketa") == true, "instaler: bez imena paketa");
    foreach (var bad in new[] { "relativno.deb", Path.Combine(dir, "nema.deb"), code + ".txt", "-y.deb" })
    {
        Check((await apt.InspectFileAsync(bad)).Problem == "Fajl nije pronađen.", $"instaler: '{Path.GetFileName(bad)}' se ne čita");
        Check(await Catch(() => Task.FromResult(apt.InstallFile(bad))) is ArgumentException, $"instaler: '{Path.GetFileName(bad)}' se ne instalira");
    }
    Check(apt.InstallFile(code) is { Program: "pkexec" } install && install.Arguments.SequenceEqual(["/usr/lib/cloudandbear/apt-run", "install-file", code]),
        "instaler: instalacija ide preko pkexec i pomoćne skripte");
    Check((await apt.ProgramsOfAsync("code")).SequenceEqual(["code", "vendor-code-url"]), "instaler: programi koje je paket doneo");

    var group = Path.Combine(dir, "group");
    var passwd = Path.Combine(dir, "passwd");
    File.WriteAllText(group, "root:x:0:\nsudo:x:27:drugi,marko,sistem,bezljuske\n");
    File.WriteAllText(passwd, "root:x:0:0::/root:/bin/bash\nsistem:x:900:900::/:/bin/bash\nbezljuske:x:1000:1000::/h:/usr/sbin/nologin\ndrugi:x:1002:1002::/home/drugi:/bin/bash\nmarko:x:1001:1001::/home/marko:/bin/bash\n");
#pragma warning disable CA1416 // čitanje spiskova ne zavisi od sistema
    static string? Admin(string group, string passwd, string user = "cloudandbear") =>
        new LinuxAccountService(group: group, users: passwd, userName: user).AdminUser;
#pragma warning restore CA1416
    Check(Admin(group, passwd) == "marko", $"paketi: administrator je prvi običan korisnik iz grupe sudo ({Admin(group, passwd)})");
    Check(Admin(group, passwd, "drugi") is null, "paketi: kad desktop radi kao administrator, poseban terminal ne treba");
    File.WriteAllText(group, "sudo:x:27:\n");
    Check(Admin(group, passwd) is null, "paketi: prazna grupa sudo = nema administratora");

    Environment.SetEnvironmentVariable("CAB_APT_LOG", null);
    Directory.Delete(dir, true);
}

// ---- fajlovi: pravi servis nad privremenim folderom ----
{
    var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-files-" + Environment.ProcessId)).FullName;
    if (Directory.Exists(root)) Directory.Delete(root, true);
    var home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
    var media = Directory.CreateDirectory(Path.Combine(root, "media", "STIK")).Parent!.FullName;
    Directory.CreateDirectory(Path.Combine(home, "Downloads"));
    File.WriteAllText(Path.Combine(home, "b.txt"), "bbb");
    File.WriteAllText(Path.Combine(home, ".skriven"), "x");
    Directory.CreateDirectory(Path.Combine(home, "a-folder", "unutra"));
    File.WriteAllText(Path.Combine(home, "a-folder", "unutra", "duboko.txt"), "dno");
    var files = new FileService(home, media);

    var places = string.Join(",", files.Places().Select(p => p.Name));
    Check(places == "Moji fajlovi,Preuzimanja,Disk: STIK,Ceo računar,Korpa", $"fajlovi: mesta ({places})");
    var listing = await files.ListAsync(home);
    var names = string.Join(",", listing.Entries.Select(e => e.Name));
    Check(listing.Error is null && names == "a-folder,Downloads,.skriven,b.txt", $"fajlovi: prvo fascikle, pa fajlovi, i skriveni ({names})");
    Check(listing.Entries.Single(e => e.Name == "b.txt") is { Size: 3, IsDirectory: false } && listing.Entries.Single(e => e.Name == ".skriven").IsHidden, "fajlovi: veličina i skriven");
    Check((await files.ListAsync(Path.Combine(home, "nema"))).Error!.Contains("ne postoji"), "fajlovi: nepostojeća fascikla");
    Check((await files.ListAsync(files.Trash)) is { Error: null, Entries.Count: 0 }, "fajlovi: prazna korpa pre prve upotrebe");

    Check(await files.CreateFolderAsync(home, "nova") is null && Directory.Exists(Path.Combine(home, "nova")), "fajlovi: nova fascikla");
    Check((await files.CreateFolderAsync(home, "nova"))!.Contains("već postoji"), "fajlovi: ista dvaput");
    foreach (var bad in new[] { "", " ", ".", "..", "a/b", @"a\b" })
        Check(await files.CreateFolderAsync(home, bad) is not null, $"fajlovi: ime '{bad}' se odbija");
    Check(await files.RenameAsync(Path.Combine(home, "b.txt"), "č š.txt") is null && File.Exists(Path.Combine(home, "č š.txt")), "fajlovi: preimenovanje (naša slova i razmak)");
    Check((await files.RenameAsync(Path.Combine(home, "č š.txt"), "nova"))!.Contains("već postoji"), "fajlovi: preimenovanje preko postojećeg se odbija");

    var nova = Path.Combine(home, "nova");
    Check(await files.TransferAsync([Path.Combine(home, "a-folder")], nova, move: false) is null
          && File.ReadAllText(Path.Combine(nova, "a-folder", "unutra", "duboko.txt")) == "dno" && Directory.Exists(Path.Combine(home, "a-folder")), "fajlovi: kopiranje fascikle");
    await files.TransferAsync([Path.Combine(home, "č š.txt")], home, move: false);
    await files.TransferAsync([Path.Combine(home, "č š.txt")], home, move: false);
    Check(File.Exists(Path.Combine(home, "č š (2).txt")) && File.Exists(Path.Combine(home, "č š (3).txt")), "fajlovi: kopija na isto mesto dobija broj");
    Check((await files.TransferAsync([Path.Combine(home, "a-folder")], Path.Combine(home, "a-folder", "unutra"), move: false))!.Contains("samu sebe"), "fajlovi: fascikla ne u samu sebe");
    Check(await files.TransferAsync([Path.Combine(home, "č š (2).txt")], nova, move: true) is null && !File.Exists(Path.Combine(home, "č š (2).txt")) && File.Exists(Path.Combine(nova, "č š (2).txt")), "fajlovi: premeštanje");
    Check(await files.TransferAsync([Path.Combine(nova, "č š (2).txt")], nova, move: true) is null && File.Exists(Path.Combine(nova, "č š (2).txt")), "fajlovi: premeštanje u istu fasciklu ne menja ništa");
    Check((await files.TransferAsync([Path.Combine(home, "nema.txt")], nova, move: false))!.Contains("više ne postoji"), "fajlovi: nepostojeći izvor");
    using (var stop = new CancellationTokenSource())
    {
        stop.Cancel();
        Check(await files.TransferAsync([Path.Combine(home, "a-folder")], nova, move: false, stop.Token) == "Radnja je prekinuta.", "fajlovi: prekid kopiranja");
    }

    // korpa
    var doomed = Path.Combine(home, "č š (3).txt");
    Check(await files.TrashAsync(doomed) is null && !File.Exists(doomed) && File.Exists(Path.Combine(files.Trash, "č š (3).txt")), "fajlovi: u korpu");
    var info = File.ReadAllText(Path.Combine(home, ".local", "share", "Trash", "info", "č š (3).txt.trashinfo"));
    Check(info.StartsWith("[Trash Info]\nPath=") && info.Contains("%C4%8D%20%C5%A1%20%283%29.txt") && info.Contains("DeletionDate="), $"fajlovi: zapis korpe po pravilima ({info.Split('\n')[1]})");
    File.WriteAllText(doomed, "novi");
    Check(await files.RestoreAsync(Path.Combine(files.Trash, "č š (3).txt")) is null && File.ReadAllText(doomed) == "novi" && File.Exists(Path.Combine(home, "č š (3) (2).txt")),
        "fajlovi: vraćanje ne prepisuje postojeći");
    await files.TrashAsync(nova);
    Check(!Directory.Exists(nova) && Directory.Exists(Path.Combine(files.Trash, "nova")), "fajlovi: fascikla u korpu");
    Check(await files.TrashAsync(files.Trash) is not null && await files.TrashAsync(home) is not null, "fajlovi: korpa i kućni folder ne idu u korpu");
    Check(await files.EmptyTrashAsync() is null && !Directory.EnumerateFileSystemEntries(files.Trash).Any(), "fajlovi: pražnjenje korpe");
    Check(await files.DeleteAsync(Path.Combine(home, "a-folder")) is null && !Directory.Exists(Path.Combine(home, "a-folder")), "fajlovi: trajno brisanje fascikle sa sadržajem");
    Check(await files.DeleteAsync(home) is not null && await files.DeleteAsync(root) is not null && Directory.Exists(home), "fajlovi: kućni folder (ni iznad njega) se ne briše");

    // veza: briše se samo veza (na Windowsu pravljenje veza traži posebnu dozvolu)
    var keep = Directory.CreateDirectory(Path.Combine(root, "cuvaj")).FullName;
    File.WriteAllText(Path.Combine(keep, "vazno.txt"), "ostaje");
    var link = Path.Combine(home, "veza");
    try
    {
        Directory.CreateSymbolicLink(link, keep);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        link = "";
    }

    if (link.Length > 0)
    {
        Check((await files.ListAsync(home)).Entries.Single(e => e.Name == "veza") is { IsLink: true, IsDirectory: true }, "fajlovi: veza ka fascikli");
        await files.TransferAsync([link], Path.Combine(home, "Downloads"), move: false);
        Check(new FileInfo(Path.Combine(home, "Downloads", "veza")).LinkTarget is not null, "fajlovi: veza se kopira kao veza");
        Check(await files.DeleteAsync(link) is null && File.Exists(Path.Combine(keep, "vazno.txt")), "fajlovi: brisanje veze ne dira cilj");
    }
    else Console.WriteLine("      (veze se ovde ne mogu napraviti: preskočene tri provere)");

    Directory.Delete(root, true);
}

// ---- servisi, dnevnici i vreme: systemctl, journalctl, timedatectl (lažni, isti izvršni fajl) ----
{
    var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-sys-" + Environment.ProcessId)).FullName;
    var log = Path.Combine(dir, "log");
    Environment.SetEnvironmentVariable("CAB_SYS_LOG", log);
    var self = Environment.ProcessPath!;

    var services = new LinuxUnitService(self, self);
    var (units, error) = await services.ListAsync();
    var names = string.Join(",", units.Select(u => u.Name));
    Check(error is null && names == "Apache2.service,getty@tty1.service,nginx.service,ssh.service",
        $"servisi: učitani i instalirani, bez šablona, aliasa i nepostojećih ({names})");
    Check(units.Single(u => u.Name == "ssh.service") is { Active: "active", Enabled: "enabled", Description: "OpenBSD Secure Shell server" }
          && units.Single(u => u.Name == "Apache2.service") is { Active: "inactive", Enabled: "disabled" }
          && units.Single(u => u.Name == "getty@tty1.service").Enabled == "enabled", "servisi: stanje i uključenost (i primerak šablona)");
    Check((await services.LogAsync("ssh.service")).Text.Contains("Started ssh.service"), "servisi: dnevnik");
    Check(File.ReadAllLines(log)[^1] == "-u ssh.service -b -n 300 --no-pager --no-hostname -o short", "servisi: dnevnik od pokretanja, poslednji redovi");
    Check((await services.LogAsync("prazan.service")).Error == "nema zapisa od pokretanja računara", "servisi: prazan dnevnik");
    Check((await services.LogAsync("tajni.service")).Error!.Contains("systemd-journal"), "servisi: bez pristupa dnevniku");
    var control = services.Control("restart", "ssh.service");
    Check(control.Program == "/bin/sh" && control.Arguments.TakeLast(2).SequenceEqual(["restart", "ssh.service"]) && !control.Arguments[1].Contains("ssh"),
        "servisi: ime servisa ide kao argument, ne u tekst naredbe");
    Check(control.Arguments[1].StartsWith("pkexec /usr/bin/systemctl \"$1\" \"$2\""), "servisi: izmena ide kroz pkexec (bez roka od 25 s za lozinku)");
    foreach (var (verb, unit) in new[] { ("kill", "ssh.service"), ("stop", "dbus.service"), ("restart", "cloudandbear-desktop.service"), ("start", "-H.service"), ("start", "a;b.service"), ("start", "ssh") })
        Check(await Catch(() => Task.FromResult(services.Control(verb, unit))) is ArgumentException, $"servisi: '{verb} {unit}' se odbija");
    Check(services.Control("start", "cloudandbear-desktop.service") is not null, "servisi: pokretanje zaštićenog je dozvoljeno");
    var noSystemd = await new LinuxUnitService(Path.Combine(dir, "nema.exe")).ListAsync();
    Check(noSystemd.Error!.Contains("nije instaliran"), "servisi: bez systemctl-a");

    var time = new LinuxTimeService(self);
    Check(await time.GetAsync() is { Available: true, Zone: "Europe/Belgrade", Automatic: true, Synchronized: false }, "vreme: stanje");
    Check((await time.ZonesAsync()).SequenceEqual(["Europe/Belgrade", "Europe/Berlin", "UTC"]), "vreme: zone");
    Check(await time.SetZoneAsync("Europe/Berlin") is null && (await time.GetAsync()).Zone == "Europe/Berlin"
          && File.ReadAllLines(log).Contains("set-timezone Europe/Berlin --no-ask-password"), "vreme: promena zone bez pitanja za lozinku");
    Check((await time.SetZoneAsync("--help"))!.Contains("Nepoznata"), "vreme: samo zona sa spiska");
    Check(await time.SetAutomaticAsync(false) == "Nalog nema dozvolu da menja vreme.", "vreme: bez dozvole");

    Environment.SetEnvironmentVariable("CAB_SYS_LOG", null);
    Directory.Delete(dir, true);

    var mounts = Path.Combine(Path.GetTempPath(), "cab-mounts-" + Environment.ProcessId);
    File.WriteAllText(mounts, "proc /proc proc rw 0 0\n/dev/nvme0n1p2 / ext4 rw 0 0\ntmpfs /run tmpfs rw 0 0\n/dev/nvme0n1p2 /var/snap ext4 rw 0 0\n"
        + "/dev/sda1 /media/marko/MOJ\\040DISK exfat rw 0 0\n/dev/sdb1 /media/marko/zauzet vfat rw 0 0\noverlay /var/lib/docker/x overlay rw 0 0\n");
    var system = new LinuxSystemService(mounts: mounts, size: m => m.EndsWith("zauzet") ? null : (10, 40));
    var volumes = system.Volumes();
    Check(string.Join("|", volumes.Select(v => $"{v.MountPoint}:{v.FileSystem}")) == "/:ext4|/media/marko/MOJ DISK:exfat",
        $"diskovi: samo pravi, jednom po uređaju, razmaci u imenu, nečitljivi se preskaču ({string.Join("|", volumes.Select(v => v.MountPoint))})");
    Check(volumes[0] is { Device: "/dev/nvme0n1p2", Used: 10, Total: 40 }, "diskovi: uređaj i zauzeće");
    File.Delete(mounts);
}

// ---- folder stanja i prelazak na korisnika računara ----
{
    Func<string, string?> Env(params (string Key, string Value)[] pairs) => key => pairs.FirstOrDefault(p => p.Key == key).Value;
    var service = Env(("STATE_DIRECTORY", "/var/lib/cloudandbear"), ("HOME", "/var/lib/cloudandbear"));
    Check(!UserState.IsUserSession(service) && UserState.Folder(service) == "/var/lib/cloudandbear", "stanje: sistemski nalog koristi folder od systemd-a");
    var user = Env(("HOME", "/home/marko"));
    Check(UserState.IsUserSession(user) && UserState.Folder(user) == "/home/marko/.config/cloudandbear", "stanje: korisnik koristi ~/.config/cloudandbear");
    Check(UserState.Folder(Env(("HOME", "/home/marko"), ("XDG_CONFIG_HOME", "/x"))) == "/x/cloudandbear", "stanje: XDG_CONFIG_HOME");
    Check(!UserState.IsUserSession(Env()) && UserState.Folder(Env()) == "/var/lib/cloudandbear", "stanje: bez HOME-a kao sistemski nalog");

    var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cab-state-" + Environment.ProcessId)).FullName;
    var old = Directory.CreateDirectory(Path.Combine(root, "sistem")).FullName;
    var mine = Path.Combine(root, "korisnik", ".config", "cloudandbear");
    UserState.Adopt(mine, old);
    Check(!Directory.Exists(mine), "stanje: bez ranijih podešavanja ništa se ne prenosi (ide prvo pokretanje)");
    var first = new SettingsService(Path.Combine(mine, "settings.json"), new DesktopSettings(LockOnStart: true));
    Check(first.IsFirstRun && first.Current.LockOnStart, "stanje: nov korisnik podrazumevano zaključan pri pokretanju");
    File.WriteAllText(Path.Combine(old, "settings.json"), """{"AnimatedWallpaper": false, "AutoLockMinutes": 5, "LockOnStart": false}""");
    File.WriteAllText(Path.Combine(old, "layout"), "SR");
    UserState.Adopt(mine, old);
    var moved = new SettingsService(Path.Combine(mine, "settings.json"));
    Check(!moved.IsFirstRun && moved.Current is { AutoLockMinutes: 5, LockOnStart: true }, "stanje: podešavanja se prenose, uz zaključavanje pri pokretanju");
    Check(File.ReadAllText(Path.Combine(mine, "layout")) == "SR", "stanje: prenosi se i raspored tastature");
    moved.Update(s => s with { LockOnStart = false });
    UserState.Adopt(mine, old);
    Check(!new SettingsService(Path.Combine(mine, "settings.json")).Current.LockOnStart, "stanje: prenos samo jednom, izbor korisnika ostaje");

    // fajl iz vremena pre ML4W podrazumevanih vrednosti (nema polja Preset): isključeno zaključavanje se jednom uključuje na 10 minuta
    var presetFile = Path.Combine(root, "preset.json");
    File.WriteAllText(presetFile, """{"AutoLockMinutes": 0, "LockOnStart": true}""");
    var presetOld = new SettingsService(presetFile);
    Check(presetOld.Current is { AutoLockMinutes: 10, LockOnStart: true, AutoHide: true, Preset: 2 } && File.ReadAllText(presetFile).Contains("\"Preset\""),
        "podešavanja: stari fajl dobija zaključavanje posle 10 minuta i beleži verziju");
    presetOld.Update(s => s with { AutoLockMinutes = 0 });
    Check(new SettingsService(presetFile).Current.AutoLockMinutes == 0, "podešavanja: posle toga izbor 'nikad' ostaje");
    var presetOne = Path.Combine(root, "preset1.json");
    File.WriteAllText(presetOne, """{"AutoLockMinutes": 0, "AutoHide": false, "Preset": 1}""");
    Check(new SettingsService(presetOne).Current is { AutoLockMinutes: 0, AutoHide: true, Preset: 2 },
        "podešavanja: fajl sa prvom verzijom dobija samo sakrivanje trake, zaključavanje ostaje kako je");
    var presetTwo = Path.Combine(root, "preset2.json");
    File.WriteAllText(presetTwo, """{"AutoHide": false, "Preset": 2}""");
    Check(new SettingsService(presetTwo).Current is { AutoHide: false, Preset: 2 }, "podešavanja: fajl sa tekućom verzijom se ne dira");
    Check(new SettingsService().Current is { AutoLockMinutes: 10, AutoHide: false, Preset: 2 } && new TouchpadSettings().NaturalScroll && !new MouseSettings().NaturalScroll,
        "podešavanja: podrazumevano zaključavanje 10 minuta i prirodno pomeranje samo na dodirnoj tabli");
    Directory.Delete(root, true);
}

// ---- stanje mreže za ikonu u traci ----
{
    NetDevice Eth(string state, string name = "Žična") => new("eth0", "ethernet", state, name);
    NetDevice Wlan(string state, string name = "kuca") => new("wlan0", "wifi", state, name);
    var air = new List<WifiNetwork> { new("Kuca-5G", 70, "WPA2", true), new("Komsija", 99, "WPA2", false) };

    Check(NetworkStatus.From([]).Kind == LinkKind.Unknown, "mreža: nijedan vođen adapter = ne zna se (ne 'nema veze')");
    Check(NetworkStatus.From([Eth("unavailable"), Wlan("disconnected", "")]).Kind == LinkKind.Offline, "mreža: bez kabla i veze = nema veze");
    Check(NetworkStatus.From([Wlan("connecting (getting IP configuration)")]).Kind == LinkKind.Connecting, "mreža: povezivanje");
    Check(NetworkStatus.From([Wlan("connected"), Eth("connected", "Kabl")]) is { Kind: LinkKind.Wired, Name: "Kabl" }, "mreža: žična veza ima prednost nad Wi-Fi-jem");
    Check(NetworkStatus.From([Eth("unavailable"), Wlan("connected")], air) is { Kind: LinkKind.Wifi, Name: "Kuca-5G", Signal: 70, Limited: false }, "mreža: Wi-Fi sa signalom aktivne mreže (ne najjače)");
    Check(NetworkStatus.From([Wlan("connected", "profil")]) is { Kind: LinkKind.Wifi, Name: "profil", Signal: -1 }, "mreža: bez spiska mreža signal nije poznat");
    Check(NetworkStatus.From([Eth("connected (externally)")]) is { Kind: LinkKind.Wired, Limited: false }, "mreža: 'connected (externally)' je veza");
    Check(NetworkStatus.From([Wlan("connected (local only)")], air) is { Kind: LinkKind.Wifi, Limited: true }, "mreža: 'local only' = bez interneta");
    Check(NetworkStatus.From([Eth("connected (site only)")]).Limited, "mreža: 'site only' = bez interneta");

    var fake = new FakeNetworkService { Delay = TimeSpan.Zero };
    Check(await NetworkStatus.ReadAsync(fake) is { Kind: LinkKind.Wifi, Name: "Kuca-5G", Signal: 82 }, "mreža: čitanje kroz servis (izmišljena mreža)");
    await fake.DisconnectAsync("wlan0");
    Check((await NetworkStatus.ReadAsync(fake)).Kind == LinkKind.Offline, "mreža: posle prekida nema veze");
    if (!OperatingSystem.IsLinux())
    {
        var noNmcli = await NetworkStatus.ReadAsync(new NetworkManagerService());
        Check(noNmcli.Kind == LinkKind.Unknown && noNmcli.Problem.Contains("nije instaliran"), $"mreža: bez nmcli-ja stanje nije poznato ('{noNmcli.Problem}')");
    }
}

// ---- baterija: /sys/class/power_supply (ovde izmišljen folder) ----
{
    var power = Path.Combine(Path.GetTempPath(), "cab-power-" + Guid.NewGuid().ToString("N"));
    void Supply(string name, string status, string? capacity = "64")
    {
        var d = Path.Combine(power, name);
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "status"), status + "\n");
        if (capacity is not null) File.WriteAllText(Path.Combine(d, "capacity"), capacity + "\n");
    }

    var none = new LinuxSystemService(power);
    Check(!none.OnBattery() && none.Battery() is null, "baterija: bez foldera nema baterije i ne radi se na njoj");
    Supply("AC0", "Discharging", null);
    Supply("hidpp_battery_0", "Discharging");   // baterija miša
    Check(!new LinuxSystemService(power).OnBattery(), "baterija: baterija miša se ne računa");
    foreach (var status in new[] { "Charging", "Full", "Not charging", "Unknown" })
    {
        Supply("BAT0", status);
        Check(!new LinuxSystemService(power).OnBattery(), $"baterija: stanje '{status}' nije rad na bateriji");
    }

    Supply("BAT0", "Discharging");
    var discharging = new LinuxSystemService(power);
    Check(discharging.OnBattery() && discharging.Battery() is { Percent: 64, Status: "prazni se" }, "baterija: 'Discharging' je rad na bateriji (64 %)");
    Supply("BAT0", "Charging");
    Check(!discharging.OnBattery() && discharging.Battery() is { Status: "puni se" }, "baterija: priključen punjač se primećuje bez novog servisa");
    Directory.Delete(power, true);
}

// ================= Uređivač teksta i slike =================
await EditorChecks.Run(Check);

// ================= Programi za pokretač =================
DesktopEntryChecks.Run(Check);

// ================= Zahtevi za otvaranje =================
OpenRequestChecks.Run(Check);

// ================= Instalacija iz arhive =================
await ArchiveChecks.Run(Check);

Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures;
