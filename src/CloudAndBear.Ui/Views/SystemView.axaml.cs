using Avalonia.Controls;

namespace CloudAndBear.Ui.Views;

public partial class SystemView : UserControl
{
    /// <summary>Ispod ove širine kartice opterećenja (procesor, memorija, disk, baterija) idu jedna ispod druge.</summary>
    public const double OneColumnBelow = 520;

    private bool? _oneColumn;

    public SystemView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyWidth(e.NewSize.Width);
    }

    /// <summary>Kartice opterećenja su u jednoj koloni (uzak prozor).</summary>
    public bool IsOneColumn => _oneColumn == true;

    /// <summary>
    /// U uskom prozoru (četvrtina ekrana pri slaganju) dve kolone kartica seku brojeve ("0.8 GB / 3"): tada su kartice
    /// jedna ispod druge.
    /// </summary>
    public void ApplyWidth(double width)
    {
        var oneColumn = width > 0 && width < OneColumnBelow;
        if (width <= 0 || oneColumn == _oneColumn) return;

        _oneColumn = oneColumn;
        LoadGrid.ColumnDefinitions = new ColumnDefinitions(oneColumn ? "*" : "*,*");
        LoadGrid.RowDefinitions = new RowDefinitions(oneColumn ? "Auto,Auto,Auto,Auto" : "Auto,Auto");
        for (var i = 0; i < LoadGrid.Children.Count; i++)
        {
            Grid.SetColumn(LoadGrid.Children[i], oneColumn ? 0 : i % 2);
            Grid.SetRow(LoadGrid.Children[i], oneColumn ? i : i / 2);
        }
    }
}
