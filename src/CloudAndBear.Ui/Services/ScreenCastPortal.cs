using Tmds.DBus.Protocol;

namespace CloudAndBear.Ui.Services;

/// <summary>Izvor slike za deljenje ekrana: otvara tok u PipeWire-u i vraća njegov čvor i veličinu slike.</summary>
public interface IScreenCaster
{
    /// <summary>Otvara tok; baca izuzetak kad PipeWire ne radi.</summary>
    (uint Node, int Width, int Height) Start();

    void Stop();

    /// <summary>Tok je stao sam (greška ili je PipeWire ugašen).</summary>
    event Action? Stopped;
}

/// <summary>Za pregled na PC-u i provere: deljenja nema, ali se pamti šta je traženo.</summary>
public sealed class FakeScreenCaster : IScreenCaster
{
    public int Starts { get; private set; }

    public int Stops { get; private set; }

    public bool Fails { get; set; }

    public (uint Node, int Width, int Height) Start()
    {
        if (Fails) throw new IOException("nema PipeWire-a");

        Starts++;
        return (42, 1920, 1080);
    }

    public void Stop() => Stops++;

    public event Action? Stopped;

    public void RaiseStopped() => Stopped?.Invoke();
}

/// <summary>
/// Pozadinska strana portala <c>org.freedesktop.impl.portal.ScreenCast</c>: program (pregledač) preko
/// xdg-desktop-portal-a pravi sesiju, bira izvor i traži početak. Deli se uvek ceo ekran računara, jedna sesija u isto
/// vreme, i tek kad korisnik dozvoli. Odgovor nosi čvor PipeWire toka; sliku program čita sam iz PipeWire-a.
/// Živi na istoj vezi i putanji kao portal za snimak (<see cref="DBusScreenshotPortal"/>), koji mu prosleđuje pozive.
/// </summary>
public sealed class ScreenCastPortal
{
    public const string Interface = "org.freedesktop.impl.portal.ScreenCast";
    public const string SessionInterface = "org.freedesktop.impl.portal.Session";
    public const string SessionRoot = "/org/freedesktop/portal/desktop/session";

    public const string Introspection = """
        <interface name="org.freedesktop.impl.portal.ScreenCast">
          <method name="CreateSession">
            <arg type="o" name="handle" direction="in"/>
            <arg type="o" name="session_handle" direction="in"/>
            <arg type="s" name="app_id" direction="in"/>
            <arg type="a{sv}" name="options" direction="in"/>
            <arg type="u" name="response" direction="out"/>
            <arg type="a{sv}" name="results" direction="out"/>
          </method>
          <method name="SelectSources">
            <arg type="o" name="handle" direction="in"/>
            <arg type="o" name="session_handle" direction="in"/>
            <arg type="s" name="app_id" direction="in"/>
            <arg type="a{sv}" name="options" direction="in"/>
            <arg type="u" name="response" direction="out"/>
            <arg type="a{sv}" name="results" direction="out"/>
          </method>
          <method name="Start">
            <arg type="o" name="handle" direction="in"/>
            <arg type="o" name="session_handle" direction="in"/>
            <arg type="s" name="app_id" direction="in"/>
            <arg type="s" name="parent_window" direction="in"/>
            <arg type="a{sv}" name="options" direction="in"/>
            <arg type="u" name="response" direction="out"/>
            <arg type="a{sv}" name="results" direction="out"/>
          </method>
          <property name="AvailableSourceTypes" type="u" access="read"/>
          <property name="AvailableCursorModes" type="u" access="read"/>
          <property name="version" type="u" access="read"/>
        </interface>
        """;

    // izvori: 1 ekran; pokazivač: 1 sakriven, 2 utisnut u sliku
    private const uint SourceMonitor = 1, CursorModes = 1 | 2, Version = 5;
    private const uint Success = 0, Cancelled = 1, Failed = 2;

    private readonly IScreenCaster _caster;
    private readonly Func<string, Task<bool>> _allow;
    private readonly Action<bool> _changed;
    private readonly Action<string> _log;
    private readonly object _gate = new();
    private string? _session;       // sesija koja sada deli
    private DBusConnection? _connection;

    /// <param name="allow">Pita korisnika da li dati program sme da deli ekran.</param>
    /// <param name="changed">Javlja da deljenje počinje (tačno) ili prestaje.</param>
    public ScreenCastPortal(IScreenCaster caster, Func<string, Task<bool>> allow, Action<bool> changed, Action<string>? log = null)
    {
        _caster = caster;
        _allow = allow;
        _changed = changed;
        _log = log ?? Console.Error.WriteLine;
        caster.Stopped += () => End(signal: true);
    }

    /// <summary>Sesija koja sada deli ekran, ako je ima.</summary>
    public string? ActiveSession
    {
        get
        {
            lock (_gate) return _session;
        }
    }

    internal void Attach(DBusConnection connection) => _connection = connection;

    /// <summary>Korisnik prekida deljenje sa desktopa: tok se zatvara, a programu se javlja da je sesija gotova.</summary>
    public void StopSharing() => End(signal: true, stop: true);

    /// <summary>Poziv na putanji portala; netačno kad nije za ovaj interfejs.</summary>
    public bool TryHandle(MethodContext context)
    {
        var request = context.Request;
        if (context.IsPropertiesInterfaceRequest)
        {
            var reader = request.GetBodyReader();
            if (request.MemberAsString is not ("Get" or "GetAll") || reader.ReadString() != Interface) return false;

            if (request.MemberAsString == "GetAll")
            {
                Reply(context, "a{sv}", (ref MessageWriter writer) =>
                {
                    var start = writer.WriteDictionaryStart();
                    Entry(ref writer, "AvailableSourceTypes", SourceMonitor);
                    Entry(ref writer, "AvailableCursorModes", CursorModes);
                    Entry(ref writer, "version", Version);
                    writer.WriteDictionaryEnd(start);
                });
                return true;
            }

            uint? value = reader.ReadString() switch
            {
                "AvailableSourceTypes" => SourceMonitor,
                "AvailableCursorModes" => CursorModes,
                "version" => Version,
                _ => null,
            };
            if (value is { } found) Reply(context, "v", (ref MessageWriter writer) => writer.WriteVariantUInt32(found));
            else context.ReplyUnknownMethodError();
            return true;
        }

        if (request.InterfaceAsString != Interface) return false;

        switch (request.MemberAsString, request.SignatureAsString)
        {
            case ("CreateSession", "oosa{sv}"):
            case ("SelectSources", "oosa{sv}"):
                // sesija se pamti tek na Start; izvor je uvek ceo ekran, pa se nema šta birati
                Reply(context, "ua{sv}", (ref MessageWriter writer) => Result(ref writer, Success, null));
                return true;
            case ("Start", "oossa{sv}"):
                var reader = request.GetBodyReader();
                reader.ReadObjectPathAsString();
                var session = reader.ReadObjectPathAsString();
                var app = reader.ReadString();
                context.DisposesAsynchronously = true;
                _ = StartAsync(context, session, app);
                return true;
            default:
                context.ReplyUnknownMethodError();
                return true;
        }
    }

    /// <summary>Poziv na putanji sesije: program ili portal zatvara sesiju.</summary>
    public void HandleSession(MethodContext context)
    {
        var request = context.Request;
        if (request.InterfaceAsString is null or SessionInterface && request.MemberAsString == "Close")
        {
            lock (_gate)
                if (_session == request.PathAsString) End(signal: false, stop: true);
            Reply(context, null, (ref MessageWriter _) => { });
            return;
        }

        if (context.IsPropertiesInterfaceRequest && request.MemberAsString == "GetAll")
        {
            Reply(context, "a{sv}", (ref MessageWriter writer) =>
            {
                var start = writer.WriteDictionaryStart();
                Entry(ref writer, "version", 1);
                writer.WriteDictionaryEnd(start);
            });
            return;
        }

        context.ReplyUnknownMethodError();
    }

    private async Task StartAsync(MethodContext context, string session, string app)
    {
        try
        {
            var response = Failed;
            (uint Node, int Width, int Height)? stream = null;
            try
            {
                if (!await _allow(app).ConfigureAwait(false)) response = Cancelled;
                else
                {
                    lock (_gate)
                    {
                        if (_session is not null) End(signal: true, stop: true);   // jedna sesija u isto vreme: nova zamenjuje staru
                        stream = _caster.Start();
                        _session = session;
                    }

                    response = Success;
                    _changed(true);
                    _log($"Deljenje ekrana: {(app.Length > 0 ? app : "program")} deli ekran ({stream.Value.Width}x{stream.Value.Height}).");
                }
            }
            catch (Exception e)
            {
                _log("Deljenje ekrana: " + e.Message);
            }

            Reply(context, "ua{sv}", (ref MessageWriter writer) => Result(ref writer, response, stream));
        }
        finally
        {
            context.Dispose();
        }
    }

    private void End(bool signal, bool stop = false)
    {
        string? session;
        lock (_gate)
        {
            session = _session;
            _session = null;
        }

        if (session is null) return;

        if (stop)
        {
            try
            {
                _caster.Stop();
            }
            catch (Exception e)
            {
                _log("Deljenje ekrana: " + e.Message);
            }
        }

        if (signal && _connection is { } connection)
        {
            try
            {
                var writer = connection.GetMessageWriter();
                writer.WriteSignalHeader(null, session, SessionInterface, "Closed", null);
                connection.TrySendMessage(writer.CreateMessage());
                writer.Dispose();
            }
            catch (Exception e)
            {
                _log("Deljenje ekrana: " + e.Message);
            }
        }

        _changed(false);
    }

    // odgovor: kod i rečnik; uz uspeh "streams" = niz (čvor, {position, size, source_type})
    private static void Result(ref MessageWriter writer, uint response, (uint Node, int Width, int Height)? stream)
    {
        writer.WriteUInt32(response);
        var start = writer.WriteDictionaryStart();
        if (stream is { } s)
        {
            writer.WriteDictionaryEntryStart();
            writer.WriteString("streams");
            writer.WriteSignature("a(ua{sv})");
            var array = writer.WriteArrayStart(DBusType.Struct);
            writer.WriteStructureStart();
            writer.WriteUInt32(s.Node);
            var properties = writer.WriteDictionaryStart();
            Pair(ref writer, "position", 0, 0);
            Pair(ref writer, "size", s.Width, s.Height);
            Entry(ref writer, "source_type", SourceMonitor);
            writer.WriteDictionaryEnd(properties);
            writer.WriteArrayEnd(array);
        }

        writer.WriteDictionaryEnd(start);
    }

    private static void Entry(ref MessageWriter writer, string name, uint value)
    {
        writer.WriteDictionaryEntryStart();
        writer.WriteString(name);
        writer.WriteVariantUInt32(value);
    }

    private static void Pair(ref MessageWriter writer, string name, int first, int second)
    {
        writer.WriteDictionaryEntryStart();
        writer.WriteString(name);
        writer.WriteSignature("(ii)");
        writer.WriteStructureStart();
        writer.WriteInt32(first);
        writer.WriteInt32(second);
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
