using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace PersonalHub.App.Controls;

/// <summary>Always seven equal columns, so a day can never slip under the wrong weekday.</summary>
public sealed partial class WeekPanel : Panel
{
    private const int Columns = 7;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width / Columns;
        foreach (var child in Children) child.Measure(new Size(width, double.PositiveInfinity));
        return new Size(availableSize.Width, RowHeight * Rows);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width / Columns;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Arrange(new Rect(i % Columns * width, i / Columns * RowHeight, width, RowHeight));
        }

        return finalSize;
    }

    private int Rows => (Children.Count + Columns - 1) / Columns;

    private double RowHeight => Children.Count == 0 ? 0 : Children.Max(c => c.DesiredSize.Height);
}
