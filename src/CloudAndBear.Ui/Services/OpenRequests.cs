using System.Net.Sockets;
using System.Text;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Utičnica preko koje <c>CloudAndBear.Device --open</c> (iz naših <c>.desktop</c> fajlova, dakle preko xdg-open-a i
/// drugih programa) traži od desktopa da otvori fajl ili folder. Utičnica je u <c>XDG_RUNTIME_DIR</c>, kome pristupa samo
/// korisnik. Poruka je putanja završena nulom, a odgovor "ok" ili razlog.
/// </summary>
public sealed class OpenRequests : IDisposable
{
    private const int Limit = 16_384;
    private const string Done = "ok";

    private readonly Socket _socket;
    private readonly string _path;
    private volatile bool _disposed;

    public OpenRequests(string path)
    {
        _path = path;
        File.Delete(path);   // ostatak od prošlog pokretanja (radi samo jedan desktop po korisniku)
        _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _socket.Bind(new UnixDomainSocketEndPoint(path));
        _socket.Listen(8);
        new Thread(Accept) { IsBackground = true, Name = "open-requests" }.Start();
    }

    /// <summary>Postojeći fajl ili folder koji treba otvoriti (stiže sa pozadinske niti).</summary>
    public event Action<string>? Requested;

    public static string SocketPath(string runtimeDirectory) => Path.Combine(runtimeDirectory, "cloudandbear-open.sock");

    private void Accept()
    {
        while (!_disposed)
        {
            try
            {
                var connection = _socket.Accept();
                Task.Run(() => Serve(connection));   // spor ili zaglavljen pozivalac ne zadržava ostale
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                if (!_disposed) Thread.Sleep(200);
            }
        }
    }

    private void Serve(Socket connection)
    {
        using (connection)
        {
            try
            {
                connection.ReceiveTimeout = connection.SendTimeout = 5000;
                if (Receive(connection) is not { } path) return;

                var answer = !Path.IsPathRooted(path) ? "Putanja mora biti puna: " + path
                    : !File.Exists(path) && !Directory.Exists(path) ? "Ne postoji: " + path
                    : Done;
                if (answer == Done) Requested?.Invoke(path);
                connection.Send(Encoding.UTF8.GetBytes(answer + "\0"));
            }
            catch (SocketException)
            {
                // pozivalac je otišao
            }
        }
    }

    // tekst do prve nule; null kad ga nema (veza zatvorena ili predugačko)
    private static string? Receive(Socket socket)
    {
        var data = new byte[Limit];
        var length = 0;
        while (length < data.Length)
        {
            var read = socket.Receive(data, length, data.Length - length, SocketFlags.None);
            if (read == 0) return null;

            var end = Array.IndexOf(data, (byte)0, length, read);
            if (end >= 0) return Encoding.UTF8.GetString(data, 0, end);
            length += read;
        }

        return null;
    }

    /// <summary>
    /// Komanda <c>--open</c>: šalje desktopu svaki fajl, folder ili <c>file:</c> adresu (bez argumenata kućni folder).
    /// Vraća izlazni kod; razlog neuspeha ide u <paramref name="error"/>.
    /// </summary>
    public static int Run(IReadOnlyList<string> arguments, string? runtimeDirectory, TextWriter error)
    {
        if (string.IsNullOrEmpty(runtimeDirectory))
        {
            error.WriteLine("Nema XDG_RUNTIME_DIR: desktop nije pokrenut za ovog korisnika.");
            return 1;
        }

        var targets = arguments.Count > 0 ? arguments : [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
        var result = 0;
        foreach (var target in targets)
        {
            if (Send(SocketPath(runtimeDirectory), target) is not { } problem) continue;

            error.WriteLine(problem);
            result = 1;
        }

        return result;
    }

    // null kad je desktop prihvatio, inače zašto nije
    private static string? Send(string socketPath, string target)
    {
        string path;
        if (target.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(target, UriKind.Absolute, out var address))
            path = address.LocalPath;
        else if (target.Contains("://", StringComparison.Ordinal)) return "Desktop otvara samo fajlove i foldere: " + target;
        else if (target.Length == 0) return "Prazna putanja.";
        else path = Path.GetFullPath(target);   // relativna putanja važi od fascikle pozivaoca

        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.ReceiveTimeout = socket.SendTimeout = 5000;
            socket.Connect(new UnixDomainSocketEndPoint(socketPath));
            socket.Send(Encoding.UTF8.GetBytes(path + "\0"));
            var answer = Receive(socket);
            return answer == Done ? null : answer ?? "Desktop nije odgovorio.";
        }
        catch (SocketException)
        {
            return "Desktop nije pokrenut (nema veze sa njim).";
        }
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _socket.Dispose();
        File.Delete(_path);
    }
}
