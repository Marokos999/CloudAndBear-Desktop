using System.Net.Sockets;
using System.Text;
using CloudAndBear.Ui.Services;

/// <summary>Zahtevi za otvaranje (<c>--open</c>) preko utičnice desktopa.</summary>
public static class OpenRequestChecks
{
    public static void Run(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("cab-o").FullName;
        var file = Path.Combine(folder, "beleške č.txt");
        File.WriteAllText(file, "x");
        var socket = OpenRequests.SocketPath(folder);
        File.WriteAllText(socket, "ostatak");   // od prošlog pokretanja

        var asked = new List<string>();
        int Open(StringWriter error, params string[] arguments) => OpenRequests.Run(arguments, folder, error);
        bool Got(params string[] expected)
        {
            lock (asked)
            {
                var ok = asked.SequenceEqual(expected);
                asked.Clear();
                return ok;
            }
        }

        try
        {
            using (var requests = new OpenRequests(socket))
            {
                requests.Requested += path =>
                {
                    lock (asked) asked.Add(path);
                };

                var error = new StringWriter();
                check(Open(error, file) == 0 && Got(file) && error.ToString() == "", $"otvaranje: fajl stiže desktopu ({error})");
                check(Open(error, new Uri(file).AbsoluteUri) == 0 && Got(file), "otvaranje: adresa file: sa razmacima i našim slovima");
                check(Open(error, folder, file) == 0 && Got(folder, file), "otvaranje: folder, i više odjednom");
                var current = Directory.GetCurrentDirectory();
                Directory.SetCurrentDirectory(folder);
                check(Open(error, "beleške č.txt") == 0 && Got(file), "otvaranje: relativna putanja od pozivaoca");
                Directory.SetCurrentDirectory(current);
                check(Open(error) == 0 && Got(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "otvaranje: bez argumenata kućni folder");

                var missing = new StringWriter();
                check(Open(missing, Path.Combine(folder, "nema")) == 1 && Got() && missing.ToString().Contains("Ne postoji"),
                    $"otvaranje: nepostojeći fajl ({missing.ToString().Trim()})");
                var web = new StringWriter();
                check(Open(web, "https://example.org", file) == 1 && Got(file) && web.ToString().Contains("samo fajlove"),
                    "otvaranje: adresa sa mreže se odbija, ostalo prolazi");

                // neispravan pozivalac: relativna putanja, predugačko, veza bez kraja
                string Raw(byte[] message)
                {
                    using var raw = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    raw.ReceiveTimeout = 10_000;
                    raw.Connect(new UnixDomainSocketEndPoint(socket));
                    try
                    {
                        raw.Send(message);
                        raw.Shutdown(SocketShutdown.Send);
                        var answer = new byte[200];
                        return Encoding.UTF8.GetString(answer, 0, raw.Receive(answer));
                    }
                    catch (SocketException)
                    {
                        return "";
                    }
                }

                check(Raw(Encoding.UTF8.GetBytes("etc/passwd\0")).StartsWith("Putanja mora biti puna") && Got(), "otvaranje: relativna putanja kroz utičnicu se odbija");
                check(Raw(new byte[40_000].Select(_ => (byte)'a').ToArray()) == "" && Raw("bez kraja"u8.ToArray()) == "" && Got(),
                    "otvaranje: predugačka i nedovršena poruka se odbacuju");
                using var idle = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                idle.Connect(new UnixDomainSocketEndPoint(socket));
                check(Open(error, file) == 0 && Got(file), "otvaranje: zaglavljen pozivalac ne zadržava ostale");
            }

            var off = new StringWriter();
            check(!File.Exists(socket) && Open(off, file) == 1 && off.ToString().Contains("Desktop nije pokrenut"), "otvaranje: bez desktopa kaže zašto");
            check(OpenRequests.Run([file], null, off) == 1 && off.ToString().Contains("XDG_RUNTIME_DIR"), "otvaranje: bez sesije");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
