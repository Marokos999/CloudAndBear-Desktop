namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljena svetlina za pregled na PC-u i za proveru.</summary>
public sealed class FakeBrightnessService : IBrightnessService
{
    private int _percent = 70;

    /// <summary>Test može da glumi stoni računar, bez podešavanja svetline.</summary>
    public bool Available { get; set; } = true;

    public BrightnessState Get() =>
        Available ? new BrightnessState(true, _percent) : BrightnessState.Unavailable("ovaj ekran nema podešavanje svetline");

    public BrightnessState Set(int percent)
    {
        if (Available) _percent = Math.Clamp(percent, LinuxBrightnessService.MinimumPercent, 100);
        return Get();
    }
}
