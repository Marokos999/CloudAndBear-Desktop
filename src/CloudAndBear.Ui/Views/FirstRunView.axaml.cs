using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class FirstRunView : UserControl
{
    private DesktopViewModel? _desktop;

    public FirstRunView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_desktop is not null) _desktop.FirstRun.FocusRequested -= FocusStep;
        _desktop = DataContext as DesktopViewModel;
        if (_desktop is null) return;

        _desktop.FirstRun.FocusRequested += FocusStep;
        if (_desktop.FirstRun.IsActive) FocusStep();   // čarobnjak je počeo pre nego što se pogled zakačio
    }

    // kontrole koraka se prikazuju tek kad korak počne, pa fokus ide u sledeći red
    private void FocusStep() => Dispatcher.UIThread.Post(() =>
    {
        Control? target = _desktop?.FirstRun.Step switch
        {
            // spisak: fokus ide na izabranu stavku (sam ListBox ga ne zadržava)
            FirstRunStep.Keyboard => LayoutList.ContainerFromIndex(Math.Max(0, LayoutList.SelectedIndex)) ?? LayoutList,
            FirstRunStep.Password => NewPasswordBox,
            _ => NextButton,
        };
        target?.Focus();
    }, DispatcherPriority.Background);

    private void OnPasswordKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        _desktop?.FirstRun.NextCommand.Execute(null);
        e.Handled = true;
    }
}
