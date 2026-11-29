using Avalonia;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Radna površina proširena na dva ekrana, u merama pogleda: glavni (traka, pokretač, zaključavanje) i drugi
/// (prozori i pozadina). Ekrani stoje jedan pored drugog, poravnati uz vrh.
/// </summary>
public sealed record ScreenLayout(Rect Primary, Rect Secondary);

public interface IScreenService
{
    /// <summary>Raspored dok je radna površina proširena; null kad je ekran jedan (ili se slika preslikava).</summary>
    ScreenLayout? Layout { get; }

    /// <summary>Raspored se promenio (javlja se na UI niti).</summary>
    event Action? Changed;
}

/// <summary>Jedan ekran dok neko ne zada drugačije: uređaj po priključenom monitoru, a provere ručno.</summary>
public sealed class ScreenService : IScreenService
{
    public ScreenLayout? Layout { get; private set; }

    public event Action? Changed;

    public void Set(ScreenLayout? layout)
    {
        if (layout == Layout) return;

        Layout = layout;
        Changed?.Invoke();
    }
}
