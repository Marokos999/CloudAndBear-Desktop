using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace CloudAndBear.Ui.Services;

/// <summary>Trenutno vreme u mestu: temperatura u °C i opis.</summary>
public sealed record WeatherInfo(string Place, double Temperature, string Text)
{
    public string Summary => $"{Place}: {Math.Round(Temperature).ToString(CultureInfo.InvariantCulture)} °C, {Text}";
}

/// <summary>Vremenska prognoza za mesto koje korisnik upiše u Podešavanjima (prazno = isključeno, ništa se ne šalje).</summary>
public interface IWeatherService
{
    /// <returns>Vreme u mestu, ili null kad mesto nije nađeno ili nema mreže.</returns>
    Task<WeatherInfo?> GetAsync(string place);
}

/// <summary>Izmišljeno vreme za pregled i provere.</summary>
public sealed class FakeWeatherService : IWeatherService
{
    public WeatherInfo? Answer { get; set; }

    public List<string> Asked { get; } = [];

    public Task<WeatherInfo?> GetAsync(string place)
    {
        Asked.Add(place);
        return Task.FromResult(Answer is null ? null : Answer with { Place = place });
    }
}

/// <summary>
/// Vreme sa servisa Open-Meteo (bez naloga i ključa): prvo se po imenu traži mesto, pa trenutna temperatura i šifra
/// vremena. Servisu se šalje samo ime mesta koje je korisnik upisao.
/// </summary>
public sealed class OpenMeteoWeatherService(HttpClient? client = null) : IWeatherService
{
    private readonly HttpClient _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

    public async Task<WeatherInfo?> GetAsync(string place)
    {
        try
        {
            var found = ParsePlace(await _client.GetStringAsync(
                "https://geocoding-api.open-meteo.com/v1/search?count=1&language=sr&name=" + Uri.EscapeDataString(place)).ConfigureAwait(false));
            if (found is not { } spot) return null;

            var current = ParseCurrent(await _client.GetStringAsync(string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={spot.Latitude:0.###}&longitude={spot.Longitude:0.###}&current=temperature_2m,weather_code")).ConfigureAwait(false));
            return current is { } now ? new WeatherInfo(spot.Name, now.Temperature, Describe(now.Code)) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Prvo nađeno mesto iz odgovora pretrage: ime i koordinate.</summary>
    public static (string Name, double Latitude, double Longitude)? ParsePlace(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0) return null;

        var first = results[0];
        return first.TryGetProperty("name", out var name) && first.TryGetProperty("latitude", out var latitude) && first.TryGetProperty("longitude", out var longitude)
            ? (name.GetString() ?? "", latitude.GetDouble(), longitude.GetDouble())
            : null;
    }

    /// <summary>Trenutna temperatura i šifra vremena (WMO) iz odgovora prognoze.</summary>
    public static (double Temperature, int Code)? ParseCurrent(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("current", out var current) && current.TryGetProperty("temperature_2m", out var temperature)
               && current.TryGetProperty("weather_code", out var code)
            ? (temperature.GetDouble(), code.GetInt32())
            : null;
    }

    /// <summary>Opis vremena po šifri WMO.</summary>
    public static string Describe(int code) => code switch
    {
        0 => "vedro",
        1 => "pretežno vedro",
        2 => "promenljivo oblačno",
        3 => "oblačno",
        45 or 48 => "magla",
        51 or 53 or 55 or 56 or 57 => "rosulja",
        61 or 63 or 65 or 80 or 81 or 82 => "kiša",
        66 or 67 => "ledena kiša",
        71 or 73 or 75 or 77 or 85 or 86 => "sneg",
        95 or 96 or 99 => "grmljavina",
        _ => "promenljivo",
    };
}
