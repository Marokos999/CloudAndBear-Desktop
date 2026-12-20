using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class EditorTabsView : UserControl
{
    private EditorTabsViewModel? _vm;

    public EditorTabsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnChanged;
            _vm = DataContext as EditorTabsViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnChanged;
        };
    }

    // posle promene kartice tastatura ide u tekst novog dokumenta (osim kad taj dokument nešto pita)
    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditorTabsViewModel.Active)) return;

        Dispatcher.UIThread.Post(() =>
        {
            if (_vm is { Active.HasPrompt: false }) this.GetVisualDescendants().OfType<TextEditorControl>().FirstOrDefault()?.Focus();
        }, DispatcherPriority.Background);
    }
}
