using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PersonalHub.Core.Finance;

namespace PersonalHub.App.Controls;

/// <summary>Shares of one total. The legend lists every value, so nothing depends on color or hovering.</summary>
public sealed partial class DonutChart : UserControl
{
    private const double Center = 90;
    private const double Radius = 80;
    private const double Thickness = 16;

    /// <summary>The space between slices, as a share of the ring.</summary>
    private const double Gap = 0.008;

    /// <summary>What one rounded end adds to a slice. A slice too small for two of them gets square ends, so it is not drawn too large.</summary>
    private const double Cap = Thickness / 2 / (2 * Math.PI * Radius);

    private IReadOnlyList<CategorySpending> _items = [];

    public DonutChart()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Draw();
    }

    public void Show(IReadOnlyList<CategorySpending> items)
    {
        _items = items;
        AutomationProperties.SetName(this, "Spending by category: "
            + string.Join(", ", items.Select(i => $"{i.Category} {i.Amount:C0}")));
        Draw();
    }

    private void Draw()
    {
        Slices.Children.Clear();
        Legend.Children.Clear();
        ShowCenter(null);

        var start = 0.0;
        foreach (var item in _items)
        {
            var brush = ThemeBrush.Get(this, $"HubChart{item.Slot}Brush");
            var gap = _items.Count > 1 ? Gap / 2 : 0;
            var isRounded = item.Share > (2 * (Cap + gap)) + 0.005;
            var inset = gap + (isRounded ? Cap : 0);
            var slice = Arc.Stroke(Center, Radius, start + inset, start + Math.Max(item.Share - inset, inset + 0.001), brush, Thickness, isRounded);
            slice.PointerEntered += (_, _) => ShowCenter(item);
            slice.PointerExited += (_, _) => ShowCenter(null);
            Slices.Children.Add(slice);
            Legend.Children.Add(LegendRow(item, brush));
            start += item.Share;
        }
    }

    private void ShowCenter(CategorySpending? item)
    {
        CenterAmount.Text = (item?.Amount ?? _items.Sum(i => i.Amount)).ToString("C0");
        CenterLabel.Text = item?.Category ?? "Total";
    }

    private Grid LegendRow(CategorySpending item, Brush brush)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });

        row.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = brush, VerticalAlignment = VerticalAlignment.Center });
        Add(1, new TextBlock { Text = item.Category, TextTrimming = TextTrimming.CharacterEllipsis });
        Add(2, new TextBlock { Text = item.Share.ToString("P0"), Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Right });
        Add(3, new TextBlock { Text = item.Amount.ToString("C0"), HorizontalAlignment = HorizontalAlignment.Right });
        return row;

        void Add(int column, TextBlock text)
        {
            Grid.SetColumn(text, column);
            row.Children.Add(text);
        }
    }
}
