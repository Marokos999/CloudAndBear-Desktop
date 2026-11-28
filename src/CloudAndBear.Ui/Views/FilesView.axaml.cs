using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class FilesView : UserControl
{
    public FilesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is FilesViewModel files) files.PropertyChanged += OnChanged;
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not FilesViewModel files) return;

        // polje za ime dobija tastaturu čim se pojavi, a posle njega (i posle novog foldera) opet spisak
        if (e.PropertyName == nameof(FilesViewModel.IsNaming) && files.IsNaming)
            Dispatcher.UIThread.Post(() =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            });
        else if (e.PropertyName is nameof(FilesViewModel.Selected) && files.Selected is not null && IsKeyboardFocusWithin && !NameBox.IsFocused)
            FileList.FocusSelected();
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as FilesViewModel)?.Open.Execute(null);
}
