using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class CalculatorView : UserControl
{
    public CalculatorView()
    {
        InitializeComponent();
    }

    // prozor se otvara spreman za kucanje
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ExpressionBox.Focus();
    }

    // Enter računa; kursor ostaje na kraju, da se računanje nastavi kucanjem
    private void OnExpressionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not CalculatorViewModel calculator) return;

        calculator.Equals();
        ExpressionBox.CaretIndex = ExpressionBox.Text?.Length ?? 0;
        HistoryScroll.ScrollToEnd();
        e.Handled = true;
    }
}
