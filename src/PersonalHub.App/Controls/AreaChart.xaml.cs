using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Finance;
using Windows.Foundation;

namespace PersonalHub.App.Controls;

/// <summary>A single money series over time, with a crosshair readout on hover.</summary>
public sealed partial class AreaChart : UserControl
{
    private const double AxisWidth = 52;
    private const double AxisHeight = 22;
    private const double TopSpace = 8;

    private IReadOnlyList<DatedAmount> _points = [];
    private double _min;
    private double _max = 1;

    public AreaChart() => InitializeComponent();

    /// <param name="description">What the values are, for screen readers.</param>
    /// <param name="fromZero">False draws a line only, on an axis that starts near the lowest value.</param>
    public void Show(IReadOnlyList<DatedAmount> points, string description, bool fromZero = true)
    {
        _points = points;
        var highest = points.Count == 0 ? 0 : (double)points.Max(p => p.Amount);
        (_min, _max) = fromZero || points.Count == 0
            ? (0, ChartScale.NiceCeiling(highest))
            : ChartScale.NiceRange((double)points.Min(p => p.Amount), highest);
        Area.Visibility = Display.VisibleIf(fromZero);
        AutomationProperties.SetName(this, points.Count == 0
            ? "Nothing to chart"
            : $"{description} from {Label(points[0].Date)} to {Label(points[^1].Date)}, ending at {points[^1].Amount:C2}");
        Draw();
    }

    private double PlotRight => Plot.ActualWidth;

    private double PlotBottom => Plot.ActualHeight - AxisHeight;

    /// <summary>Points sit at their date, since they can be any number of days apart.</summary>
    private double X(int index)
    {
        var days = _points[^1].Date.DayNumber - _points[0].Date.DayNumber;
        return days == 0 ? AxisWidth : AxisWidth + ((PlotRight - AxisWidth) * (_points[index].Date.DayNumber - _points[0].Date.DayNumber) / days);
    }

    /// <summary>The year is left out when all points share it.</summary>
    private string Label(DateOnly date) => date.ToString(_points[0].Date.Year == _points[^1].Date.Year ? "MMM d" : "MMM d, yyyy");

    private double Y(double value) => PlotBottom - ((PlotBottom - TopSpace) * (value - _min) / (_max - _min));

    private void Draw()
    {
        Hover.Visibility = Visibility.Collapsed;
        if (_points.Count == 0 || PlotRight <= AxisWidth || PlotBottom <= TopSpace)
        {
            return;
        }

        PlaceLine(TopLine, Y(_max));
        PlaceLine(MiddleLine, Y((_min + _max) / 2));
        PlaceLine(BaseLine, Y(_min));

        var line = new PointCollection();
        var area = new PointCollection { new Point(X(0), Y(_min)) };
        foreach (var point in Smooth([.. _points.Select((p, i) => new Point(X(i), Y((double)p.Amount)))]))
        {
            line.Add(point);
            area.Add(point);
        }

        area.Add(new Point(X(_points.Count - 1), Y(_min)));
        Curve.Points = line;
        Area.Points = area;

        var money = _max - _min < 4 ? "C2" : "C0";
        PlaceText(TopLabel, _max.ToString(money), 0, Y(_max) - 8);
        PlaceText(MiddleLabel, ((_min + _max) / 2).ToString(money), 0, Y((_min + _max) / 2) - 8);
        PlaceText(BaseLabel, _min == 0 ? "" : _min.ToString(money), 0, Y(_min) - 8);
        PlaceText(StartLabel, Label(_points[0].Date), AxisWidth, PlotBottom + 4);
        PlaceText(EndLabel, Label(_points[^1].Date), 0, PlotBottom + 4);
        Canvas.SetLeft(EndLabel, PlotRight - WidthOf(EndLabel));
    }

    /// <summary>
    /// Rounds the corners between points. The curve passes through every point and never rises above or falls below its neighbors,
    /// so it shows no high or low that is not in the data.
    /// </summary>
    private static IEnumerable<Point> Smooth(Point[] points)
    {
        const int Steps = 8;
        if (points.Length < 3) return points;

        var slopes = new double[points.Length - 1];
        for (var i = 0; i < slopes.Length; i++)
        {
            var width = points[i + 1].X - points[i].X;
            slopes[i] = width == 0 ? 0 : (points[i + 1].Y - points[i].Y) / width;
        }

        var tangents = new double[points.Length];
        (tangents[0], tangents[^1]) = (slopes[0], slopes[^1]);
        for (var i = 1; i < slopes.Length; i++)
        {
            var (before, after) = (slopes[i - 1], slopes[i]);
            tangents[i] = before * after <= 0 ? 0 : 2 * before * after / (before + after);
        }

        var curve = new List<Point> { points[0] };
        for (var i = 0; i < slopes.Length; i++)
        {
            var (a, b) = (points[i], points[i + 1]);
            var width = b.X - a.X;
            for (var step = 1; step <= Steps; step++)
            {
                var t = (double)step / Steps;
                var (t2, t3) = (t * t, t * t * t);
                curve.Add(new Point(
                    a.X + (width * t),
                    (((2 * t3) - (3 * t2) + 1) * a.Y) + ((t3 - (2 * t2) + t) * width * tangents[i])
                        + (((3 * t2) - (2 * t3)) * b.Y) + ((t3 - t2) * width * tangents[i + 1])));
            }
        }

        return curve;
    }

    private void PlaceLine(Line line, double y) =>
        (line.X1, line.X2, line.Y1, line.Y2) = (AxisWidth, PlotRight, y, y);

    private static void PlaceText(TextBlock text, string value, double left, double top)
    {
        text.Text = value;
        Canvas.SetLeft(text, left);
        Canvas.SetTop(text, top);
    }

    private static double WidthOf(FrameworkElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return element.DesiredSize.Width;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private void OnPointerExited(object sender, PointerRoutedEventArgs e) => Hover.Visibility = Visibility.Collapsed;

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_points.Count == 0 || PlotRight <= AxisWidth)
        {
            return;
        }

        var pointer = e.GetCurrentPoint(Plot).Position.X;
        var index = Enumerable.Range(0, _points.Count).MinBy(i => Math.Abs(X(i) - pointer));
        var (x, y) = (X(index), Y((double)_points[index].Amount));

        (Crosshair.X1, Crosshair.X2, Crosshair.Y1, Crosshair.Y2) = (x, x, TopSpace, PlotBottom);
        Canvas.SetLeft(Marker, x - (Marker.Width / 2));
        Canvas.SetTop(Marker, y - (Marker.Height / 2));
        TipText.Text = $"{Label(_points[index].Date)}: {_points[index].Amount:C2}";
        Hover.Visibility = Visibility.Visible;

        var tipWidth = WidthOf(Tip);
        Canvas.SetLeft(Tip, x + 12 + tipWidth > PlotRight ? x - 12 - tipWidth : x + 12);
        Canvas.SetTop(Tip, TopSpace);
    }
}
