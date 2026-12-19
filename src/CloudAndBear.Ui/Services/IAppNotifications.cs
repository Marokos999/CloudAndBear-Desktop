using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>Obaveštenje koje je poslao spoljni program (pregledač, klijent pošte).</summary>
public sealed partial record AppNotification(string App, string Summary, string Body)
{
    /// <summary>Najduži tekst koji ide u obaveštenje desktopa.</summary>
    public const int MaxLength = 240;

    [GeneratedRegex("<[^>]*>")] private static partial Regex Markup();

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    /// <summary>
    /// Jedan red za obaveštenje desktopa: "Program: naslov — tekst". Oznake u tekstu (<c>&lt;b&gt;</c>, veze) se izbacuju,
    /// prelomi postaju razmaci, a predugačak tekst se skraćuje.
    /// </summary>
    public string ToText()
    {
        static string Clean(string text) =>
            Spaces().Replace(System.Net.WebUtility.HtmlDecode(Markup().Replace(text, "")), " ").Trim();

        var app = Clean(App);
        var summary = Clean(Summary);
        var body = Clean(Body);
        var message = summary.Length > 0 && body.Length > 0 ? $"{summary} — {body}" : summary + body;
        // program koji se ponavlja u naslovu ("Firefox: Firefox") ne piše se dvaput
        var text = app.Length == 0 || message.StartsWith(app, StringComparison.OrdinalIgnoreCase) ? message
            : message.Length == 0 ? app
            : $"{app}: {message}";
        return text.Length <= MaxLength ? text : text[..(MaxLength - 1)].TrimEnd() + "…";
    }
}

/// <summary>Obaveštenja spoljnih programa (<c>org.freedesktop.Notifications</c>); stižu sa pozadinske niti.</summary>
public interface IAppNotifications
{
    event Action<AppNotification>? Received;

    /// <summary>Počinje da prima obaveštenja (jednom, pri pokretanju desktopa).</summary>
    void Start();
}

/// <summary>Bez obaveštenja programa (pregled na PC-u).</summary>
public sealed class NoAppNotifications : IAppNotifications
{
    public event Action<AppNotification>? Received
    {
        add { }
        remove { }
    }

    public void Start()
    {
    }
}
