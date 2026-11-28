using System.Net.Sockets;
using CloudAndBear.Ui.Services;

// isti izvršni fajl služi i kao lažni kubectl
if (KubectlStub.IsStubCall(args)) return KubectlStub.Run(args);
if (AmixerStub.IsStubCall(args)) return AmixerStub.Run(args);

var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK    " : "FAIL  ") + what);
    if (!ok) failures++;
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

Console.WriteLine(failures == 0 ? "SVE U REDU" : $"GRESAKA: {failures}");
return failures;
