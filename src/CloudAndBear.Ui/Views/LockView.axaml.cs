using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class LockView : UserControl
{
    private DesktopViewModel? _desktop;

    public LockView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_desktop is not null) _desktop.Lock.FocusRequested -= FocusPassword;
        _desktop = DataContext as DesktopViewModel;
        if (_desktop is null) return;

        _desktop.Lock.FocusRequested += FocusPassword;
        if (_desktop.Lock.IsLocked) FocusPassword();   // desktop je pokrenut zaključan, pre nego što se pogled zakačio
    }

    // polje se prikazuje tek kad se ekran zaključa, pa fokus ide u sledeći red
    private void FocusPassword() => Dispatcher.UIThread.Post(() => PasswordBox.Focus());

    private void OnPasswordKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        _desktop?.Lock.UnlockCommand.Execute(null);
        e.Handled = true;
    }
}
