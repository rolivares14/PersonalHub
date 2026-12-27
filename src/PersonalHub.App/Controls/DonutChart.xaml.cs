using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PersonalHub.Core.Finance;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace PersonalHub.App.Controls;

/// <summary>Shares of one total. The legend lists every value, so nothing depends on color or hovering.</summary>
public sealed partial class DonutChart : UserControl
{
    private const double Center = 90;
    private const double OuterRadius = 88;
    private const double InnerRadius = 60;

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
            var slice = new Path
            {
                Data = Ring(start, item.Share),
                Fill = brush,
                Stroke = ThemeBrush.Get(this, "HubCardBrush"),
                StrokeThickness = 2,
            };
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

    private static PathGeometry Ring(double start, double share)
    {
        // An arc whose ends meet would vanish, so a full circle stops just short.
        var end = start + Math.Min(share, 0.9999);
        var isLarge = end - start > 0.5;
        var figure = new PathFigure { StartPoint = At(start, OuterRadius), IsClosed = true };
        figure.Segments.Add(Arc(end, OuterRadius, SweepDirection.Clockwise));
        figure.Segments.Add(new LineSegment { Point = At(end, InnerRadius) });
        figure.Segments.Add(Arc(start, InnerRadius, SweepDirection.Counterclockwise));
        return new PathGeometry { Figures = { figure } };

        ArcSegment Arc(double to, double radius, SweepDirection direction) => new()
        {
            Point = At(to, radius),
            Size = new Size(radius, radius),
            IsLargeArc = isLarge,
            SweepDirection = direction,
        };
    }

    private static Point At(double turn, double radius)
    {
        var angle = (turn * 2 * Math.PI) - (Math.PI / 2);
        return new Point(Center + (radius * Math.Cos(angle)), Center + (radius * Math.Sin(angle)));
    }
}
