using Avalonia.Controls;
using Avalonia.Interactivity;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class NetworkView : UserControl
{
    public NetworkView() => InitializeComponent();

    private async void OnHomeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: DeviceRow row } box && DataContext is NetworkViewModel network)
            await network.SetHomeAsync(row, box.IsChecked == true);
    }
}
