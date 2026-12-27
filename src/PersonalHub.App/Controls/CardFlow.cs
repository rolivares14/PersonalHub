using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PersonalHub.App.Controls;

/// <summary>Flows a grid's cards across 12 columns, using a different set of widths as the space shrinks.</summary>
internal sealed class CardFlow
{
    private const int ColumnCount = 12;

    private readonly Grid _grid;
    private readonly int[] _wide;
    private readonly int[] _medium;
    private readonly int[] _narrow;
    private int[]? _current;

    /// <summary>Each array gives the columns taken by each child of the grid, in order.</summary>
    public CardFlow(Grid grid, int[] wide, int[] medium, int[] narrow)
    {
        (_grid, _wide, _medium, _narrow) = (grid, wide, medium, narrow);
        for (var i = 0; i < ColumnCount; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        grid.SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    private void Arrange(double width)
    {
        var spans = width >= 900 ? _wide : width >= 480 ? _medium : _narrow;
        if (ReferenceEquals(spans, _current))
        {
            return;
        }

        _current = spans;
        var (row, column) = (0, 0);
        for (var i = 0; i < _grid.Children.Count; i++)
        {
            if (column + spans[i] > ColumnCount)
            {
                (row, column) = (row + 1, 0);
            }

            var card = (FrameworkElement)_grid.Children[i];
            Grid.SetRow(card, row);
            Grid.SetColumn(card, column);
            Grid.SetColumnSpan(card, spans[i]);
            column += spans[i];
        }

        _grid.RowDefinitions.Clear();
        for (var i = 0; i <= row; i++)
        {
            _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
    }
}
