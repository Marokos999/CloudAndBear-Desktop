using System.Text;
using Tmds.DBus.Protocol;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Servis obaveštenja na sesijskoj D-Bus magistrali (<c>org.freedesktop.Notifications</c>, specifikacija 1.2): programi
/// kao Firefox preko njega javljaju poruke, a desktop ih prikazuje kao svoja obaveštenja. Podržan je samo tekst (bez
/// dugmadi i slika); ako ime već drži drugi servis, ovaj ne radi ništa.
/// </summary>
public sealed class DBusNotificationServer : IAppNotifications, IDisposable
{
    private const string Name = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";

    private const string Introspection = """
        <interface name="org.freedesktop.Notifications">
          <method name="Notify">
            <arg type="s" name="app_name" direction="in"/>
            <arg type="u" name="replaces_id" direction="in"/>
            <arg type="s" name="app_icon" direction="in"/>
            <arg type="s" name="summary" direction="in"/>
            <arg type="s" name="body" direction="in"/>
            <arg type="as" name="actions" direction="in"/>
            <arg type="a{sv}" name="hints" direction="in"/>
            <arg type="i" name="expire_timeout" direction="in"/>
            <arg type="u" name="id" direction="out"/>
          </method>
          <method name="CloseNotification">
            <arg type="u" name="id" direction="in"/>
          </method>
          <method name="GetCapabilities">
            <arg type="as" name="capabilities" direction="out"/>
          </method>
          <method name="GetServerInformation">
            <arg type="s" name="name" direction="out"/>
            <arg type="s" name="vendor" direction="out"/>
            <arg type="s" name="version" direction="out"/>
            <arg type="s" name="spec_version" direction="out"/>
          </method>
          <signal name="NotificationClosed">
            <arg type="u" name="id"/>
            <arg type="u" name="reason"/>
          </signal>
          <signal name="ActionInvoked">
            <arg type="u" name="id"/>
            <arg type="s" name="action_key"/>
          </signal>
        </interface>
        """;

    private readonly Action<string> _log;
    private DBusConnection? _connection;
    private int _lastId;
    private int _started;

    public DBusNotificationServer(Action<string>? log = null)
    {
        _log = log ?? Console.Error.WriteLine;
    }

    public event Action<AppNotification>? Received;

    /// <summary>Da li ovaj servis drži ime na magistrali (posle <see cref="StartAsync"/>).</summary>
    public bool IsOwner { get; private set; }

    public void Start() => _ = StartAsync();

    public async Task StartAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;

        try
        {
            if (DBusAddress.Session is not { Length: > 0 } address)
            {
                _log("Obaveštenja programa: nema sesijske D-Bus magistrale.");
                return;
            }

            var connection = new DBusConnection(address);
            await connection.ConnectAsync().ConfigureAwait(false);
            connection.AddMethodHandler(new Handler(this));
            IsOwner = await connection.TryRequestNameAsync(Name, RequestNameOptions.None).ConfigureAwait(false);
            _connection = connection;
            if (!IsOwner) _log("Obaveštenja programa: drugi servis već prima obaveštenja.");
        }
        catch (Exception e)
        {
            _log("Obaveštenja programa: " + e.Message);
        }
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }

    private sealed class Handler(DBusNotificationServer owner) : IPathMethodHandler
    {
        public string Path => ObjectPath;

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.IsDBusIntrospectRequest)
            {
                context.ReplyIntrospectXml([Encoding.UTF8.GetBytes(Introspection)]);
                return default;
            }

            var request = context.Request;
            if (request.InterfaceAsString is not (null or Name))
            {
                context.ReplyUnknownMethodError();
                return default;
            }

            switch (request.MemberAsString)
            {
                case "Notify" when request.SignatureAsString == "susssasa{sv}i":
                {
                    var reader = request.GetBodyReader();
                    var app = reader.ReadString();
                    var replaces = reader.ReadUInt32();
                    reader.ReadString();   // ikona
                    var summary = reader.ReadString();
                    var body = reader.ReadString();
                    // dugmad, nagoveštaji i trajanje se ne koriste: obaveštenje je samo tekst
                    var id = replaces != 0 ? replaces : (uint)Interlocked.Increment(ref owner._lastId);
                    Reply(context, "u", (ref MessageWriter writer) => writer.WriteUInt32(id));
                    try
                    {
                        owner.Received?.Invoke(new AppNotification(app, summary, body));
                    }
                    catch (Exception e)
                    {
                        owner._log("Obaveštenja programa: " + e.Message);
                    }

                    break;
                }

                case "CloseNotification":
                    Reply(context, null, (ref MessageWriter _) => { });
                    break;

                case "GetCapabilities":
                    Reply(context, "as", (ref MessageWriter writer) => writer.WriteArray(new[] { "body" }));
                    break;

                case "GetServerInformation":
                    Reply(context, "ssss", (ref MessageWriter writer) =>
                    {
                        writer.WriteString("CloudAndBear");
                        writer.WriteString("CloudAndBear");
                        writer.WriteString("1");
                        writer.WriteString("1.2");
                    });
                    break;

                default:
                    context.ReplyUnknownMethodError();
                    break;
            }

            return default;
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
