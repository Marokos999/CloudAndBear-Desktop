namespace CloudAndBear.Ui.Services;

/// <summary>
/// Dozvole programa (uzor: strana "Application Permissions" u Plasmi): koji je program tražio deljenje ili snimak ekrana i
/// da li mu je to zabranjeno. Pamti se samo zabrana: dozvola se uvek daje iznova, jer se program koji nije u pesku
/// predstavlja sam, pa bi zapamćena dozvola mogla da pripadne i nekom ko se lažno predstavlja.
/// </summary>
public static class AppPermissions
{
    public const string Share = "share", Shot = "shot";

    public const string Ask = "ask", Deny = "deny";

    public static string Key(string app, string kind) => app + "|" + kind;

    public static bool IsDenied(IReadOnlyDictionary<string, string>? permissions, string app, string kind) =>
        app.Length > 0 && permissions is not null && permissions.TryGetValue(Key(app, kind), out var value) && value == Deny;

    /// <summary>Upisuje ili menja stavku; <paramref name="value"/> null je briše. Program bez oznake se ne pamti.</summary>
    public static IReadOnlyDictionary<string, string>? With(IReadOnlyDictionary<string, string>? permissions, string app, string kind, string? value)
    {
        if (app.Length == 0 || app.Contains('|')) return permissions;

        var changed = new Dictionary<string, string>(permissions ?? new Dictionary<string, string>());
        if (value is null) changed.Remove(Key(app, kind));
        else changed[Key(app, kind)] = value;
        return changed.Count == 0 ? null : changed;
    }

    public static string KindText(string kind) => kind == Share ? "Deljenje ekrana" : "Snimak ekrana";
}
