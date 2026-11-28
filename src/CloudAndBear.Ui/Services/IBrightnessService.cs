namespace CloudAndBear.Ui.Services;

/// <param name="Available">Ima ekran čija se svetlina menja (laptop); stoni monitor obično nema.</param>
/// <param name="Percent">Trenutna svetlina 0..100.</param>
/// <param name="Problem">Zašto svetlina nije dostupna ili zašto promena nije uspela.</param>
public sealed record BrightnessState(bool Available, int Percent, string Problem = "")
{
    public static BrightnessState Unavailable(string problem) => new(false, 0, problem);
}

/// <summary>Svetlina ekrana.</summary>
public interface IBrightnessService
{
    BrightnessState Get();

    /// <summary>
    /// Postavlja svetlinu. Ekran se nikad ne gasi: najmanja vrednost je 5 % (bar jedan stepen). Promena uvek pomera bar
    /// jedan stepen u traženom smeru, i na ekranima sa malo stepeni.
    /// </summary>
    BrightnessState Set(int percent);
}
