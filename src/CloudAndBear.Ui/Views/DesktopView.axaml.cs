using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class DesktopView : UserControl
{
    private readonly DesktopViewModel _desktop;

    // na PC-u izmišljeni podaci, na Linuxu pravi (vidi DesktopServices.Create)
    public DesktopView() : this(DesktopServices.Create())
    {
    }

    public DesktopView(DesktopServices services)
    {
        _desktop = new DesktopViewModel(services);
        InitializeComponent();
        DataContext = _desktop;

        // maksimizovan prozor popunjava radnu površinu (sve iznad trake)
        Workspace.SizeChanged += (_, e) => _desktop.SetWorkArea(e.NewSize.Width, e.NewSize.Height);

        // kad se pokretač otvori, kursor ide u polje za pretragu
        _desktop.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DesktopViewModel.IsLauncherOpen) && _desktop.IsLauncherOpen)
                Dispatcher.UIThread.Post(() => SearchBox.Focus());
            if (e.PropertyName == nameof(DesktopViewModel.IsVolumeOpen) && _desktop.IsVolumeOpen)
                // strelice odmah menjaju jačinu, ili svetlinu kad je prozor otvoren njenim dugmetom
                Dispatcher.UIThread.Post(() => (_desktop.IsBrightnessFocused && _desktop.HasBrightness ? BrightnessSlider : VolumeSlider).Focus());
            // tastatura ide na prvo dugme prozora sa diskovima (Escape ga zatvara)
            if (e.PropertyName == nameof(DesktopViewModel.IsUsbOpen) && _desktop.IsUsbOpen)
                Dispatcher.UIThread.Post(() => UsbPopup.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus());
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // prečice rade bez obzira gde je fokus (na uređaju nema prozora, koren je TopLevel)
        if (TopLevel.GetTopLevel(this) is not { } top) return;

        // spisak prečica je u DesktopShortcuts (terminal ga koristi da ih ne proguta)
        foreach (var shortcut in DesktopShortcuts.All)
        {
            var run = shortcut.Run;
            var whenLocked = shortcut.WhenLocked;
            top.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(shortcut.Key, shortcut.Modifiers),
                // zaključan ekran i prvo pokretanje ne smeju da otvaraju pokretač ni da menjaju prozore
                Command = new RelayCommand(() =>
                {
                    if (!_desktop.IsCovered || whenLocked) run(_desktop);
                }),
            });
        }

        // svaki unos odlaže automatsko zaključavanje (i kad ga neka kontrola obradi)
        void Activity(object? sender, RoutedEventArgs args) => _desktop.NotifyActivity();
        top.AddHandler(PointerMovedEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(PointerPressedEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(PointerWheelChangedEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(KeyDownEvent, Activity, RoutingStrategies.Tunnel, handledEventsToo: true);

        // na uređaju (nije prozor) crtamo sopstveni kursor, jer ga Avalonia ne crta
        if (top is not Window)
        {
            top.AddHandler(PointerMovedEvent, (_, moved) =>
            {
                var p = moved.GetPosition(this);
                Canvas.SetLeft(MouseCursor, p.X);
                Canvas.SetTop(MouseCursor, p.Y);
                MouseCursor.IsVisible = true;
            }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        }
    }

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e) =>
        _desktop.CloseLauncher();

    private void OnNoticePressed(object? sender, PointerPressedEventArgs e) =>
        _desktop.DismissNotice();

    private void OnVolumeBackdropPressed(object? sender, PointerPressedEventArgs e) =>
        _desktop.IsVolumeOpen = false;

    private void OnUsbBackdropPressed(object? sender, PointerPressedEventArgs e) =>
        _desktop.IsUsbOpen = false;

    private void OnUsbKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;

        _desktop.IsUsbOpen = false;
        e.Handled = true;
    }

    private void OnVolumeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter)) return;

        _desktop.IsVolumeOpen = false;
        e.Handled = true;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _desktop.MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                _desktop.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                _desktop.OpenSelected();
                e.Handled = true;
                break;
            case Key.Escape:
                _desktop.CloseLauncher();
                e.Handled = true;
                break;
        }
    }
}
