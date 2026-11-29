using Avalonia.Controls;
using Avalonia.Input;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class QuickSettingsView : UserControl
{
    public QuickSettingsView()
    {
        InitializeComponent();
        // Enter na klizaču zatvara (dugmad Enter koriste sama)
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || DataContext is not DesktopViewModel desktop) return;

            desktop.IsQuickOpen = false;
            e.Handled = true;
        };
    }

    /// <summary>Tastatura na klizač jačine: strelice je odmah menjaju (Tab ide na ostalo).</summary>
    internal void FocusVolume() => VolumeSlider.Focus();
}
