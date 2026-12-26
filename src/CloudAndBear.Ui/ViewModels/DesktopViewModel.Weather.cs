using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Vreme u kalendaru (uz obaveštenja): temperatura i opis za mesto iz Podešavanja. Bez upisanog mesta se ništa ne traži
/// i red se ne vidi. Čita se pri pokretanju, kad se mesto promeni i na pola sata.
/// </summary>
public sealed partial class DesktopViewModel
{
    public static readonly TimeSpan WeatherEvery = TimeSpan.FromMinutes(30);

    private WeatherInfo? _weather;
    private string _weatherPlace = "";
    private DateTime _weatherAt = DateTime.MinValue;
    private bool _readingWeather;

    public bool HasWeather => _weather is not null;

    public string WeatherText => _weather?.Summary ?? "";

    /// <summary>Samo temperatura, za traku ("12 °C"); ceo opis je u oblačiću i u kalendaru.</summary>
    public string WeatherShort => _weather is { } now ? $"{Math.Round(now.Temperature).ToString(System.Globalization.CultureInfo.InvariantCulture)} °C" : "";

    /// <summary>Otkucaj sata: čita vreme kad je mesto novo ili je prošlo pola sata.</summary>
    public void CheckWeather(DateTime nowUtc)
    {
        var place = Services.Settings.Current.WeatherPlace.Trim();
        if (place == _weatherPlace && nowUtc - _weatherAt < WeatherEvery) return;

        _ = RefreshWeatherAsync(nowUtc);
    }

    public async Task RefreshWeatherAsync(DateTime nowUtc)
    {
        if (_readingWeather) return;

        _readingWeather = true;
        try
        {
            _weatherPlace = Services.Settings.Current.WeatherPlace.Trim();
            _weatherAt = nowUtc;
            _weather = _weatherPlace.Length == 0 ? null : await Services.Weather.GetAsync(_weatherPlace);
            Raise(nameof(HasWeather));
            Raise(nameof(WeatherText));
            Raise(nameof(WeatherShort));
        }
        finally
        {
            _readingWeather = false;
        }
    }
}
