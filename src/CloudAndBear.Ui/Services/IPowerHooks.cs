namespace CloudAndBear.Ui.Services;

/// <summary>Tasteri koje računar ima pored tastature.</summary>
public enum PowerKey
{
    /// <summary>Taster za napajanje.</summary>
    Power,

    /// <summary>Taster za mirovanje (sleep).</summary>
    Sleep,
}

/// <summary>
/// Poklopac laptopa i tasteri za napajanje: uređaj javlja šta se desilo (sa svoje niti), a desktop odlučuje šta se radi
/// (vidi <see cref="PowerSettings"/>). Pregled na PC-u ih nema.
/// </summary>
public interface IPowerHooks
{
    /// <summary>Računar ima poklopac (laptop).</summary>
    bool HasLid { get; }

    bool IsLidClosed { get; }

    /// <summary>Poklopac je zatvoren (true) ili otvoren (false).</summary>
    event Action<bool>? LidChanged;

    event Action<PowerKey>? KeyPressed;
}

/// <summary>Bez poklopca i tastera (pregled na PC-u, i uređaj dok ih ne nađe).</summary>
public sealed class NoPowerHooks : IPowerHooks
{
    public bool HasLid => false;

    public bool IsLidClosed => false;

    public event Action<bool>? LidChanged
    {
        add { }
        remove { }
    }

    public event Action<PowerKey>? KeyPressed
    {
        add { }
        remove { }
    }
}

/// <summary>Poklopac i tasteri koje pokreće kod (provere i pregled).</summary>
public sealed class FakePowerHooks : IPowerHooks
{
    public bool HasLid { get; set; } = true;

    public bool IsLidClosed { get; private set; }

    public event Action<bool>? LidChanged;

    public event Action<PowerKey>? KeyPressed;

    public void SetLid(bool closed)
    {
        IsLidClosed = closed;
        LidChanged?.Invoke(closed);
    }

    public void Press(PowerKey key) => KeyPressed?.Invoke(key);
}
