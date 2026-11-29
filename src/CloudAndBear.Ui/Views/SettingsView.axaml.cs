using Avalonia.Controls;
using Avalonia.Input;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();

        // provera miša i tastature: sve što stigne se ispiše i tu ostaje
        InputArea.PointerPressed += (_, e) =>
        {
            Report(e.GetCurrentPoint(InputArea).Properties.PointerUpdateKind switch
            {
                PointerUpdateKind.LeftButtonPressed => "Miš: levi taster",
                PointerUpdateKind.RightButtonPressed => "Miš: desni taster",
                PointerUpdateKind.MiddleButtonPressed => "Miš: srednji taster (točkić)",
                PointerUpdateKind.XButton1Pressed => "Miš: bočni taster „nazad“",
                PointerUpdateKind.XButton2Pressed => "Miš: bočni taster „napred“",
                _ => "Miš: drugi taster",
            });
            InputArea.Focus();
            e.Handled = true;
        };
        InputArea.PointerWheelChanged += (_, e) =>
        {
            var (x, y) = (e.Delta.X, e.Delta.Y);
            Report("Točkić: " + (Math.Abs(y) >= Math.Abs(x) ? y > 0 ? "nagore" : "nadole" : x > 0 ? "ulevo" : "udesno"));
            e.Handled = true;
        };
        InputArea.KeyDown += (_, e) =>
        {
            var written = e.KeySymbol is { Length: > 0 } symbol && !char.IsControl(symbol[0]) && symbol != " " ? $" (piše „{symbol}“)" : "";
            Report($"Taster: {e.PhysicalKey}{written}");
            // Tab i dalje vodi na sledeću kontrolu
            if (e.Key != Key.Tab) e.Handled = true;
        };
    }

    private void Report(string what) => (DataContext as SettingsViewModel)?.ReportInput(what);
}
