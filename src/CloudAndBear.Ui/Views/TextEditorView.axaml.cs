using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class TextEditorView : UserControl
{
    private TextEditorViewModel? _vm;

    public TextEditorView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnChanged;
            _vm = DataContext as TextEditorViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnChanged;
        };
    }

    // Escape bilo gde u prozoru zatvara pitanje ili pretragu
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || _vm is null) return;

        if (_vm.HasPrompt) _vm.Cancel.Execute(null);
        else if (_vm.IsFindVisible) _vm.HideFind.Execute(null);
        else return;

        e.Handled = true;
    }

    // tastatura ide tamo gde se sledeće kuca: u polje koje se pojavilo, a posle njega nazad u tekst
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;

        if (e.PropertyName == nameof(TextEditorViewModel.IsFindVisible))
        {
            if (_vm.IsFindVisible)
                Dispatcher.UIThread.Post(() =>
                {
                    FindBox.Focus();
                    FindBox.SelectAll();
                });
            else Dispatcher.UIThread.Post(() => Editor.Focus());
        }
        else if (e.PropertyName == nameof(TextEditorViewModel.Prompt))
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_vm is not { } vm) return;   // prozor je u međuvremenu zatvoren

                if (vm.IsAskingPath)
                {
                    PathBox.Focus();
                    PathBox.CaretIndex = PathBox.Text?.Length ?? 0;
                }
                else if (vm.IsAskingUnsaved) SaveAndClose.Focus(NavigationMethod.Tab);
                else if (vm.IsAskingOverwrite) KeepButton.Focus(NavigationMethod.Tab);
                else if (!vm.IsFindVisible) Editor.Focus();
            });
        }
    }
}
