using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Finance;
using Windows.Foundation;
using Windows.UI;

namespace PersonalHub.App.Controls;

/// <summary>Income and expenses side by side for each month. The Reports tab lists the same numbers.</summary>
public sealed partial class CashFlowChart : UserControl
{
    private const double AxisWidth = 52;
    private const double AxisHeight = 24;
    private const double TopSpace = 8;
    private const double BarGap = 2;

    private IReadOnlyList<MonthlyFlow> _months = [];

    public CashFlowChart()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Draw();
    }

    public void Show(IReadOnlyList<MonthlyFlow> months)
    {
        _months = months;
        AutomationProperties.SetName(this, "Cash flow: " + string.Join("; ", months.Select(Describe)));
        Draw();
    }

    private static string Describe(MonthlyFlow m) => $"{m.Month:MMM yyyy}, income {m.Income:C0}, expenses {m.Expenses:C0}";

    private double GroupWidth => (Plot.ActualWidth - AxisWidth) / _months.Count;

    private void Draw()
    {
        Plot.Children.Clear();
        Tip.Visibility = Visibility.Collapsed;
        var bottom = Plot.ActualHeight - AxisHeight;
        if (_months.Count == 0 || Plot.ActualWidth <= AxisWidth || bottom <= TopSpace)
        {
            return;
        }

        var max = ChartScale.NiceCeiling((double)_months.Max(m => Math.Max(m.Income, m.Expenses)));
        double Y(double value) => bottom - ((bottom - TopSpace) * value / max);

        foreach (var value in (double[])[0, max / 2, max])
        {
            Plot.Children.Add(new Line
            {
                X1 = AxisWidth, X2 = Plot.ActualWidth, Y1 = Y(value), Y2 = Y(value),
                Stroke = ThemeBrush.Get(this, "HubBorderBrush"), StrokeThickness = 1,
            });
            if (value > 0) AddLabel(value.ToString("C0"), 0, Y(value) - 8);
        }

        var barWidth = Math.Min(24, GroupWidth * 0.3);
        for (var i = 0; i < _months.Count; i++)
        {
            var middle = AxisWidth + (GroupWidth * (i + 0.5));
            AddBar(middle - barWidth - (BarGap / 2), _months[i].Income, "HubChart1Brush");
            AddBar(middle + (BarGap / 2), _months[i].Expenses, "HubChart0Brush");
            var label = AddLabel(_months[i].Month.ToString("MMM"), 0, bottom + 6);
            Canvas.SetLeft(label, middle - (WidthOf(label) / 2));
        }

        void AddBar(double left, decimal amount, string brush)
        {
            if (amount <= 0) return;
            var bar = new Border
            {
                Width = barWidth,
                Height = Math.Max(1, bottom - Y((double)amount)),
                CornerRadius = new CornerRadius(Math.Min(barWidth, 12) / 2),
                Background = Fade(((SolidColorBrush)ThemeBrush.Get(this, brush)).Color),
            };
            Canvas.SetLeft(bar, left);
            Canvas.SetTop(bar, bottom - bar.Height);
            Plot.Children.Add(bar);
        }
    }

    /// <summary>Full color at the top of the bar, dimmer toward its foot.</summary>
    private static LinearGradientBrush Fade(Color color) => new()
    {
        EndPoint = new Point(0, 1),
        GradientStops = { new() { Color = color }, new() { Color = Color.FromArgb(0x59, color.R, color.G, color.B), Offset = 1 } },
    };

    private TextBlock AddLabel(string text, double left, double top)
    {
        var label = new TextBlock { Text = text, FontSize = 12, Opacity = 0.75 };
        Canvas.SetLeft(label, left);
        Canvas.SetTop(label, top);
        Plot.Children.Add(label);
        return label;
    }

    private static double WidthOf(FrameworkElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return element.DesiredSize.Width;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private void OnPointerExited(object sender, PointerRoutedEventArgs e) => Tip.Visibility = Visibility.Collapsed;

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var x = e.GetCurrentPoint(Plot).Position.X;
        if (_months.Count == 0 || x < AxisWidth || x >= Plot.ActualWidth)
        {
            Tip.Visibility = Visibility.Collapsed;
            return;
        }

        var index = Math.Min(_months.Count - 1, (int)((x - AxisWidth) / GroupWidth));
        var month = _months[index];
        TipText.Text = $"{month.Month:MMMM yyyy}\nIncome {month.Income:C0}\nExpenses {month.Expenses:C0}\nNet {month.Net:C0}";
        Tip.Visibility = Visibility.Visible;
        var width = WidthOf(Tip);
        var middle = AxisWidth + (GroupWidth * (index + 0.5));
        var right = middle + (GroupWidth / 2);
        Canvas.SetLeft(Tip, right + width > Plot.ActualWidth ? middle - (GroupWidth / 2) - width : right);
        Canvas.SetTop(Tip, TopSpace);
    }
}
