using System.Net.Sockets;
using System.Text;

/// <summary>Najmanji mogući Docker Engine API na unix soketu: dovoljno da DockerEngineService prođe sve svoje putanje.</summary>
public sealed class FakeDockerServer : IDisposable
{
    private readonly Socket _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;

    public FakeDockerServer(string path)
    {
        Path = path;
        if (File.Exists(path)) File.Delete(path);
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(path));
        _listener.Listen(16);
        _loop = Task.Run(AcceptLoop);
    }

    public string Path { get; }

    public List<string> Requests { get; } = new();

    private async Task AcceptLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _listener.AcceptAsync(_cts.Token);
                _ = Task.Run(() => Handle(client));
            }
        }
        catch
        {
            // zatvaranje
        }
    }

    private async Task Handle(Socket client)
    {
        using var stream = new NetworkStream(client, ownsSocket: true);
        try
        {
            var buffer = new byte[8192];
            var request = new StringBuilder();
            while (!request.ToString().Contains("\r\n\r\n"))
            {
                var n = await stream.ReadAsync(buffer);
                if (n == 0) return;
                request.Append(Encoding.ASCII.GetString(buffer, 0, n));
            }

            var first = request.ToString().Split("\r\n")[0];   // npr. "POST /containers/x/start HTTP/1.1"
            lock (Requests) Requests.Add(first);
            var parts = first.Split(' ');
            var (status, contentType, body) = Route(parts[0], parts[1]);

            var head = $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {body.Length}\r\nConnection: close\r\nApi-Version: 1.47\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
            await stream.WriteAsync(body);
            await stream.FlushAsync();
        }
        catch
        {
            // klijent je prekinuo
        }
    }

    private static byte[] Json(string s) => Encoding.UTF8.GetBytes(s);

    private static byte[] Frame(byte stream, string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        var frame = new byte[8 + data.Length];
        frame[0] = stream;
        frame[4] = (byte)(data.Length >> 24);
        frame[5] = (byte)(data.Length >> 16);
        frame[6] = (byte)(data.Length >> 8);
        frame[7] = (byte)data.Length;
        data.CopyTo(frame, 8);
        return frame;
    }

    private (string Status, string ContentType, byte[] Body) Route(string method, string target)
    {
        var path = target.Split('?')[0];
        const string json = "application/json";

        if (method == "GET" && path == "/containers/json")
        {
            return ("200 OK", json, Json("""
            [
              {"Id":"3f2a9c1d7b0e5a4c8d9e0f1a2b3c4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e","Names":["/web"],"Image":"nginx:1.27","State":"running","Status":"Up 3 hours",
               "Ports":[{"IP":"0.0.0.0","PrivatePort":80,"PublicPort":8080,"Type":"tcp"},{"IP":"::","PrivatePort":80,"PublicPort":8080,"Type":"tcp"}]},
              {"Id":"c5d7e90b3a14f2e1d0c9b8a7968574635241fedcba9876543210fedcba987654","Names":["/Cache"],"Image":"redis:7","State":"exited","Status":"Exited (0) 2 hours ago","Ports":[]},
              {"Id":"a81c04e5d2f6b7a8c9d0e1f2031425364758697a8b9c0d1e2f30415263748596","Names":["/api","/web/alias"],"Image":"registry.local/api:1","State":"restarting","Status":"Restarting (1) 5 seconds ago",
               "Ports":[{"PrivatePort":9000,"Type":"tcp"}]}
            ]
            """));
        }

        if (path.EndsWith("/logs"))
        {
            if (path.Contains("tty")) return ("200 OK", "application/vnd.docker.raw-stream", Json("\u001b[32mready\u001b[0m\r\nsecond\r\n"));

            var multiplexed = Frame(1, "\u001b[1mstarted\u001b[0m\nlistening on :80\n").Concat(Frame(2, "warn: slow disk\n")).Concat(Frame(1, new string('x', 200) + "\n")).ToArray();
            return ("200 OK", "application/vnd.docker.multiplexed-stream", multiplexed);
        }

        if (path.Contains("/missing")) return ("404 Not Found", json, Json("""{"message":"No such container: missing"}"""));

        if (method == "POST" && path.EndsWith("/start"))
            return path.Contains("/already") ? ("304 Not Modified", json, []) : ("204 No Content", json, []);

        if (method == "POST" && (path.EndsWith("/stop") || path.EndsWith("/restart"))) return ("204 No Content", json, []);

        if (method == "DELETE")
            return path.Contains("/running")
                ? ("409 Conflict", json, Json("""{"message":"cannot remove container \"/running\": container is running: stop the container before removing or force remove"}"""))
                : path.Contains("/plain")
                    ? ("500 Internal Server Error", "text/plain", Json("greska bez JSON-a"))
                    : ("204 No Content", json, []);

        return ("404 Not Found", json, Json("""{"message":"page not found"}"""));
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Dispose();
        try { _loop.Wait(500); } catch { /* kraj */ }
        try { File.Delete(Path); } catch { /* već obrisano */ }
    }
}
