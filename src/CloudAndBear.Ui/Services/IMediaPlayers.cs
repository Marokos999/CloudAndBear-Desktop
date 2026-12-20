using Tmds.DBus.Protocol;

namespace CloudAndBear.Ui.Services;

/// <summary>Šta taster za muziku traži od programa koji pušta zvuk.</summary>
public enum MediaAction
{
    PlayPause,
    Next,
    Previous,
    Stop,
}

/// <summary>Šta se trenutno pušta: naslov, izvođač i da li svira.</summary>
public sealed record MediaInfo(string Title, string Artist, bool IsPlaying);

/// <summary>Programi koji puštaju muziku ili video (pregledač, plejer) i primaju tastere za muziku.</summary>
public interface IMediaPlayers
{
    /// <summary>Šalje radnju programu koji trenutno pušta (ako nijedan ne pušta, prvom prijavljenom).</summary>
    /// <returns>Da li postoji program koji je radnju primio.</returns>
    Task<bool> SendAsync(MediaAction action);

    /// <summary>Šta pušta program kome bi radnja otišla; null kad nijedan nije prijavljen.</summary>
    Task<MediaInfo?> CurrentAsync();
}

/// <summary>Bez plejera (pregled na PC-u).</summary>
public sealed class NoMediaPlayers : IMediaPlayers
{
    public Task<bool> SendAsync(MediaAction action) => Task.FromResult(false);

    public Task<MediaInfo?> CurrentAsync() => Task.FromResult<MediaInfo?>(null);
}

/// <summary>
/// Plejeri na sesijskoj D-Bus magistrali po MPRIS-u (<c>org.mpris.MediaPlayer2.*</c>): tako se javljaju Firefox, mpv, VLC
/// i Bluetooth uređaji (<c>mpris-proxy</c>).
/// </summary>
public sealed class MprisMediaPlayers : IMediaPlayers
{
    private const string Prefix = "org.mpris.MediaPlayer2.";
    private const string PlayerPath = "/org/mpris/MediaPlayer2";
    private const string PlayerInterface = "org.mpris.MediaPlayer2.Player";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DBusConnection? _connection;

    public async Task<bool> SendAsync(MediaAction action)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var connection = await ConnectAsync().ConfigureAwait(false);
            if (connection is null) return false;

            var players = (await connection.ListServicesAsync().ConfigureAwait(false))
                .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
            if (players.Count == 0) return false;

            // radnju dobija onaj koji pušta; ako nijedan ne pušta (pauza), prvi po imenu
            var target = players[0];
            foreach (var player in players)
            {
                if (await StatusAsync(connection, player).ConfigureAwait(false) != "Playing") continue;
                target = player;
                break;
            }

            await connection.CallMethodAsync(Call(connection, target, PlayerInterface, action.ToString())).ConfigureAwait(false);
            return true;
        }
        catch (Exception e)
        {
            // plejer koji ne ume radnju ili prekinuta veza: sledeći taster pokušava ispočetka
            Console.Error.WriteLine("Tasteri za muziku: " + e.Message);
            _connection?.Dispose();
            _connection = null;
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MediaInfo?> CurrentAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var connection = await ConnectAsync().ConfigureAwait(false);
            if (connection is null) return null;

            var players = (await connection.ListServicesAsync().ConfigureAwait(false))
                .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
            if (players.Count == 0) return null;

            var target = players[0];
            var playing = false;
            foreach (var player in players)
            {
                if (await StatusAsync(connection, player).ConfigureAwait(false) != "Playing") continue;
                target = player;
                playing = true;
                break;
            }

            var (title, artist) = await MetadataAsync(connection, target).ConfigureAwait(false);
            // plejer bez naslova (tek otvoren): ime programa iz imena na magistrali
            if (title.Length == 0) title = target[Prefix.Length..].Split('.')[0];
            return new MediaInfo(title, artist, playing);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Muzika: " + e.Message);
            _connection?.Dispose();
            _connection = null;
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    // Metadata je a{sv} u varijanti: naslov je niska, a izvođači niz niski
    private static async Task<(string Title, string Artist)> MetadataAsync(DBusConnection connection, string player)
    {
        try
        {
            return await connection.CallMethodAsync(Call(connection, player, "org.freedesktop.DBus.Properties", "Get", PlayerInterface, "Metadata"), static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadSignature();   // potpis varijante (a{sv}); sledi sam rečnik
                var data = reader.ReadDictionaryOfStringToVariantValue();
                var title = data.TryGetValue("xesam:title", out var t) && t.Type == VariantValueType.String ? t.GetString() : "";
                var artist = data.TryGetValue("xesam:artist", out var a) && a.Type == VariantValueType.Array ? string.Join(", ", a.GetArray<string>()) : "";
                return (title, artist);
            }).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException)
        {
            return ("", "");
        }
    }

    private async Task<DBusConnection?> ConnectAsync()
    {
        if (_connection is not null) return _connection;
        if (DBusAddress.Session is not { Length: > 0 } address) return null;

        var connection = new DBusConnection(address);
        await connection.ConnectAsync().ConfigureAwait(false);
        return _connection = connection;
    }

    // poruka se piše van async metode: MessageWriter ne sme da pređe preko await
    private static MessageBuffer Call(DBusConnection connection, string player, string iface, string member, params string[] arguments)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(player, PlayerPath, iface, member, arguments.Length == 0 ? null : new string('s', arguments.Length));
        foreach (var argument in arguments) writer.WriteString(argument);
        return writer.CreateMessage();
    }

    private static async Task<string?> StatusAsync(DBusConnection connection, string player)
    {
        try
        {
            return await connection.CallMethodAsync(Call(connection, player, "org.freedesktop.DBus.Properties", "Get", PlayerInterface, "PlaybackStatus"), static (message, _) =>
            {
                var value = message.GetBodyReader().ReadVariantValue();
                return value.Type == VariantValueType.String ? value.GetString() : null;
            }).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException)
        {
            return null;
        }
    }
}
