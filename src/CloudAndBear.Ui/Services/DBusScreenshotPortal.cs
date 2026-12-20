using System.Text;
using Tmds.DBus.Protocol;

namespace CloudAndBear.Ui.Services;

/// <summary>Portal za snimak ekrana: programi (Flatpak, pregledači) traže snimak, a desktop ga pravi.</summary>
public interface IScreenshotPortal
{
    /// <param name="capture">
    /// Dobija ime programa koji traži snimak. Pravi snimak (tačno: korisnik bira deo ekrana) i vraća putanju do PNG-a, ili null kad je odustao ili nije uspelo.
    /// Zove se sa niti magistrale.
    /// </param>
    void Start(Func<string, bool, Task<string?>> capture);

    /// <summary>Deljenje ekrana preko iste veze; zove se pre <see cref="Start"/>.</summary>
    ScreenCastPortal? Cast { get; set; }
}

/// <summary>Za pregled na PC-u i provere: portala nema.</summary>
public sealed class NoScreenshotPortal : IScreenshotPortal
{
    public ScreenCastPortal? Cast { get; set; }

    public void Start(Func<string, bool, Task<string?>> capture)
    {
    }
}

/// <summary>
/// Pozadinska strana portala <c>org.freedesktop.impl.portal.Screenshot</c> na sesijskoj magistrali, pod imenom
/// <c>org.freedesktop.impl.portal.desktop.cloudandbear</c> (fajl <c>cloudandbear.portal</c> kaže xdg-desktop-portal-u da
/// nas pita). Podržan je metod <c>Screenshot</c>; <c>PickColor</c> se odbija.
/// </summary>
public sealed class DBusScreenshotPortal : IScreenshotPortal, IDisposable
{
    public const string BusName = "org.freedesktop.impl.portal.desktop.cloudandbear";

    private const string ObjectPath = "/org/freedesktop/portal/desktop";
    private const string Interface = "org.freedesktop.impl.portal.Screenshot";
    private const uint Version = 2;

    // odgovor portala: 0 uspeh, 1 korisnik je odustao, 2 greška
    private const uint Success = 0, Cancelled = 1;

    private const string Introspection = """
        <interface name="org.freedesktop.impl.portal.Screenshot">
          <method name="Screenshot">
            <arg type="o" name="handle" direction="in"/>
            <arg type="s" name="app_id" direction="in"/>
            <arg type="s" name="parent_window" direction="in"/>
            <arg type="a{sv}" name="options" direction="in"/>
            <arg type="u" name="response" direction="out"/>
            <arg type="a{sv}" name="results" direction="out"/>
          </method>
          <property name="version" type="u" access="read"/>
        </interface>
        """;

    private readonly Action<string> _log;
    private DBusConnection? _connection;
    private Func<string, bool, Task<string?>>? _capture;
    private int _started;

    public ScreenCastPortal? Cast { get; set; }

    public DBusScreenshotPortal(Action<string>? log = null)
    {
        _log = log ?? Console.Error.WriteLine;
    }

    /// <summary>Adresa fajla kakvu portal vraća programu (<c>file:///home/...</c>, sa kodiranim razmacima i našim slovima).</summary>
    public static string FileUri(string path) =>
        "file://" + string.Join('/', path.Replace('\\', '/').Split('/').Select(Uri.EscapeDataString));

    public void Start(Func<string, bool, Task<string?>> capture)
    {
        _capture = capture;
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;

        try
        {
            if (DBusAddress.Session is not { Length: > 0 } address)
            {
                _log("Portal za snimak: nema sesijske D-Bus magistrale.");
                return;
            }

            var connection = new DBusConnection(address);
            await connection.ConnectAsync().ConfigureAwait(false);
            connection.AddMethodHandler(new Handler(this));
            if (Cast is { } cast)
            {
                cast.Attach(connection);
                connection.AddMethodHandler(new SessionHandler(cast));
            }

            if (!await connection.TryRequestNameAsync(BusName, RequestNameOptions.None).ConfigureAwait(false))
                _log("Portal za snimak: ime na magistrali je zauzeto.");
            _connection = connection;
            // xdg-desktop-portal čita naše mogućnosti kad se pokrene; pri pokretanju desktopa krene pre nego što smo na
            // magistrali, pa bi deljenje ekrana prijavio kao nedostupno. Zato se pokreće iznova tek sada.
            if (OperatingSystem.IsLinux())
                _ = ProcessRunner.RunAsync("systemctl", ["--user", "try-restart", "--no-block", "xdg-desktop-portal.service"], timeoutSeconds: 10);
        }
        catch (Exception e)
        {
            _log("Portal za snimak: " + e.Message);
        }
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }

    // sesije deljenja ekrana: putanju bira xdg-desktop-portal, ispod zajedničkog korena
    private sealed class SessionHandler(ScreenCastPortal cast) : IPathMethodHandler
    {
        public string Path => ScreenCastPortal.SessionRoot;

        public bool HandlesChildPaths => true;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.IsDBusIntrospectRequest) context.ReplyIntrospectXml([]);
            else cast.HandleSession(context);
            return default;
        }
    }

    private sealed class Handler(DBusScreenshotPortal owner) : IPathMethodHandler
    {
        public string Path => ObjectPath;

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.IsDBusIntrospectRequest)
            {
                context.ReplyIntrospectXml(owner.Cast is null
                    ? [Encoding.UTF8.GetBytes(Introspection)]
                    : [Encoding.UTF8.GetBytes(Introspection), Encoding.UTF8.GetBytes(ScreenCastPortal.Introspection)]);
                return default;
            }

            if (owner.Cast?.TryHandle(context) == true) return default;

            var request = context.Request;
            if (context.IsPropertiesInterfaceRequest)
            {
                switch (request.MemberAsString)
                {
                    case "Get":
                        Reply(context, "v", (ref MessageWriter writer) => writer.WriteVariantUInt32(Version));
                        break;
                    case "GetAll":
                        Reply(context, "a{sv}", (ref MessageWriter writer) =>
                        {
                            var start = writer.WriteDictionaryStart();
                            writer.WriteDictionaryEntryStart();
                            writer.WriteString("version");
                            writer.WriteVariantUInt32(Version);
                            writer.WriteDictionaryEnd(start);
                        });
                        break;
                    default:
                        context.ReplyUnknownMethodError();
                        break;
                }

                return default;
            }

            if (request.InterfaceAsString is not (null or Interface) || request.MemberAsString != "Screenshot" || request.SignatureAsString != "ossa{sv}")
            {
                context.ReplyUnknownMethodError();
                return default;
            }

            var reader = request.GetBodyReader();
            reader.ReadObjectPathAsString();   // zahtev se ne prekida spolja: snimak je gotov odmah ili ga korisnik otkaže sam
            var app = reader.ReadString();     // program
            reader.ReadString();               // njegov prozor
            var options = reader.ReadDictionaryOfStringToVariantValue();
            var interactive = options.TryGetValue("interactive", out var value) && value.Type == VariantValueType.Bool && value.GetBool();

            // snimak čeka nit prikaza (i možda korisnika): odgovor stiže kasnije
            context.DisposesAsynchronously = true;
            _ = AnswerAsync(context, app, interactive);
            return default;
        }

        private async Task AnswerAsync(MethodContext context, string app, bool interactive)
        {
            try
            {
                string? path = null;
                try
                {
                    if (owner._capture is { } capture) path = await capture(app, interactive).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    owner._log("Portal za snimak: " + e.Message);
                }

                Reply(context, "ua{sv}", (ref MessageWriter writer) =>
                {
                    writer.WriteUInt32(path is null ? Cancelled : Success);
                    var start = writer.WriteDictionaryStart();
                    if (path is not null)
                    {
                        writer.WriteDictionaryEntryStart();
                        writer.WriteString("uri");
                        writer.WriteVariantString(FileUri(path));
                    }

                    writer.WriteDictionaryEnd(start);
                });
            }
            finally
            {
                context.Dispose();
            }
        }

        private delegate void Write(ref MessageWriter writer);

        private static void Reply(MethodContext context, string? signature, Write write)
        {
            if (context.NoReplyExpected) return;

            var writer = context.CreateReplyWriter(signature);
            try
            {
                write(ref writer);
                context.Reply(writer.CreateMessage());
            }
            finally
            {
                writer.Dispose();
            }
        }
    }
}
