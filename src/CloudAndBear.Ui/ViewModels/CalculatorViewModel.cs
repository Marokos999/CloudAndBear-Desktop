using System.Collections.ObjectModel;
using System.Windows.Input;
using CloudAndBear.Ui.Editing;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Kalkulator: izraz se kuca ili unosi dugmadima, rezultat se vidi odmah, a "=" (Enter) ga prenosi u izraz i pamti u
/// istoriji. Računa <see cref="Calc"/>, isti koji računa u pretrazi pokretača.
/// </summary>
public sealed class CalculatorViewModel : ViewModelBase
{
    /// <summary>Koliko se računa pamti u istoriji (najnoviji je dole).</summary>
    public const int HistoryLimit = 20;

    private string _expression = "";

    public CalculatorViewModel()
    {
        KeyCommand = new RelayCommand(key => Expression += key as string ?? "");
        ClearCommand = new RelayCommand(() => Expression = "");
        BackCommand = new RelayCommand(() => Expression = _expression.Length > 0 ? _expression[..^1] : "");
        EqualsCommand = new RelayCommand(Equals);
    }

    public ObservableCollection<string> History { get; } = [];

    public ICommand KeyCommand { get; }

    public ICommand ClearCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand EqualsCommand { get; }

    public string Expression
    {
        get => _expression;
        set
        {
            if (!Set(ref _expression, value ?? "")) return;

            Raise(nameof(Preview));
            Raise(nameof(IsInvalid));
        }
    }

    /// <summary>Rezultat izraza dok se kuca; prazno dok izraz nije ispravan (ili je samo broj).</summary>
    public string Preview => Calc.LooksLikeExpression(_expression) && Calc.Result(_expression) is { } result ? "= " + result : "";

    /// <summary>Izraz je upisan, ali ne može da se izračuna (na primer deljenje nulom ili otvorena zagrada).</summary>
    public bool IsInvalid => _expression.Trim().Length > 0 && !Calc.TryEvaluate(_expression, out _);

    /// <summary>"=": rezultat postaje izraz (da se nastavi računanje), a račun ide u istoriju.</summary>
    public void Equals()
    {
        if (Calc.Result(_expression) is not { } result) return;

        if (_expression.Trim() != result)
        {
            History.Add($"{_expression.Trim()} = {result}");
            while (History.Count > HistoryLimit) History.RemoveAt(0);
        }

        Expression = result;
    }
}
