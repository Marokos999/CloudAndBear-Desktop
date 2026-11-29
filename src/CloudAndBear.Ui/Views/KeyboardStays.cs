using Avalonia.Input;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Klik mišem na traku ili na dugme prozora ne uzima tastaturu: ostaje u aktivnom prozoru. Tasterom Tab se do dugmadi i
/// dalje stiže.
/// </summary>
internal static class KeyboardStays
{
    public static void Ignore(InputElement area) => area.AddHandler(InputElement.GettingFocusEvent, (_, e) =>
    {
        if (e.NavigationMethod == NavigationMethod.Pointer) e.TryCancel();
    });
}
