using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>Kako se piše datum.</summary>
public enum DateStyle
{
    /// <summary>2.12.2026.</summary>
    Serbian,

    /// <summary>02/12/2026</summary>
    European,

    /// <summary>2026-12-02</summary>
    Iso,

    /// <summary>12/2/2026</summary>
    American,
}

/// <summary>Sat i datum u traci: 24 ili 12 sati i oblik datuma.</summary>
public sealed record FormatSettings(bool Hours24 = true, DateStyle Date = DateStyle.Serbian)
{
    public static FormatSettings Normalize(FormatSettings f) => f with { Date = Enum.IsDefined(f.Date) ? f.Date : DateStyle.Serbian };

    public string Time(DateTime time) =>
        time.ToString(Hours24 ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);

    public string ShortDate(DateTime day) => Date switch
    {
        DateStyle.European => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        DateStyle.Iso => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateStyle.American => $"{day.Month}/{day.Day}/{day.Year}",
        _ => $"{day.Day}.{day.Month}.{day.Year}.",
    };
}
