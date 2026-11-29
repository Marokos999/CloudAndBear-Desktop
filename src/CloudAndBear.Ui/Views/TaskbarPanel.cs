using Avalonia;
using Avalonia.Controls;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Traka kao u Windows-u: prvo dete je na sredini ekrana, drugo uz desnu ivicu. Kad se sredina i desna strana ne mogu
/// mimoići, sredina se pomera ulevo (i skraćuje).
/// </summary>
public sealed class TaskbarPanel : Panel
{
    private const double Gap = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children is not [var middle, var right]) return base.MeasureOverride(availableSize);

        right.Measure(availableSize.WithWidth(double.PositiveInfinity));
        middle.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - right.DesiredSize.Width - 2 * Gap)));
        var width = double.IsInfinity(availableSize.Width) ? middle.DesiredSize.Width + right.DesiredSize.Width + 2 * Gap : availableSize.Width;
        return new Size(width, Math.Max(middle.DesiredSize.Height, right.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children is not [var middle, var right]) return base.ArrangeOverride(finalSize);

        var rightStart = finalSize.Width - right.DesiredSize.Width;
        var width = Math.Min(middle.DesiredSize.Width, Math.Max(0, rightStart - 2 * Gap));
        var left = Math.Clamp((finalSize.Width - width) / 2, Gap, Math.Max(Gap, rightStart - Gap - width));
        middle.Arrange(new Rect(Math.Round(left), 0, width, finalSize.Height));
        right.Arrange(new Rect(rightStart, 0, right.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
