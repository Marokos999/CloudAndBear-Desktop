using System.Globalization;
using Avalonia.Data.Converters;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Ikona mesta u bočnoj traci Fajlova: kuća, preuzimanja, slike, ceo računar, korpa, diskovi.</summary>
public sealed class PlaceIconConverter : IValueConverter
{
    public static PlaceIconConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Avalonia.Media.Geometry.Parse(For(value as Place));

    public static string For(Place? place) => place switch
    {
        null => Icons.Folder,
        { Name: "Moji fajlovi" } => Icons.Home,
        { Name: "Preuzimanja" } => Icons.Download,
        { Name: "Slike" } => Icons.Image,
        { Name: "Ceo računar" } or { Path: "/" } => Icons.Computer,
        { Name: "Korpa" } => Icons.Trash,
        { Path: var path } when path.StartsWith("/media/", StringComparison.Ordinal) || path.StartsWith("/run/media/", StringComparison.Ordinal) => Icons.Usb,
        _ => Icons.Folder,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
