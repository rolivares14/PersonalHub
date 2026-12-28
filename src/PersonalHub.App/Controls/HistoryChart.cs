using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PersonalHub.Core.Dashboard;
using PersonalHub.Core.Fitness;
using Windows.Foundation;

namespace PersonalHub.App.Controls;

/// <summary>A fitness history as bars or a line, with the target as a dashed line. A long one scrolls sideways, starting at the latest.</summary>
public sealed partial class HistoryChart : UserControl
{
    private const double AxisWidth = 52;
    private const double AxisHeight = 24;
    private const double ScrollBarSpace = 14;
    private const double TopSpace = 8;
    private const double LabelWidth = 64;
    private const double NarrowestStep = 14;
    private const double WidestStep = 96;

    private readonly Canvas _axis = new() { Width = AxisWidth };
    private readonly Canvas _plot = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _scroller;
    private readonly Border _tip = new() { Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Visibility = Visibility.Collapsed };
    private readonly TextBlock _tipText = new() { FontSize = 12 };

    private IReadOnlyList<HistoryPoint> _points = [];
    private HistorySpan _span;
    private double? _target;
    private bool _isLine;
    private double _step;

    public HistoryChart()
    {
        _scroller = new ScrollViewer
        {
            Content = _plot,
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _tip.Child = _tipText;
        var overlay = new Canvas { IsHitTestVisible = false };
        overlay.Children.Add(_tip);
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_scroller, 1);
        Grid.SetColumn(overlay, 1);
        layout.Children.Add(_axis);
        layout.Children.Add(_scroller);
        layout.Children.Add(overlay);
        Content = layout;

        _scroller.SizeChanged += (_, _) => Draw();
        _plot.SizeChanged += (_, _) => ShowLatest();
        ActualThemeChanged += (_, _) => Draw();
        _plot.PointerMoved += OnPointerMoved;
        _plot.PointerExited += (_, _) => _tip.Visibility = Visibility.Collapsed;
        _plot.Tapped += (_, e) =>
        {
            if (PointAt(e.GetPosition(_plot).X) is { } point) Picked?.Invoke(this, point);
        };
    }

    /// <summary>Raised when a bar or point is clicked.</summary>
    public event EventHandler<HistoryPoint>? Picked;

    /// <param name="isLine">A line on an axis that starts near the lowest value, instead of bars from zero.</param>
    public void Show(IReadOnlyList<HistoryPoint> points, HistorySpan span, double? target, bool isLine, string description)
    {
        (_points, _span, _target, _isLine) = (points, span, target, isLine);
        AutomationProperties.SetName(this, points.Count == 0
            ? "Nothing to chart"
            : $"{description}, {points.Count} in all. Latest, {NameOf(points[^1])}: {points[^1].Detail}");
        Draw();
    }

    private void Draw()
    {
        _plot.Children.Clear();
        _axis.Children.Clear();
        _tip.Visibility = Visibility.Collapsed;
        var (width, height) = (_scroller.ActualWidth, _scroller.ActualHeight);
        if (_points.Count == 0 || width <= 0 || height <= AxisHeight + ScrollBarSpace + TopSpace) return;

        _step = Math.Clamp(width / _points.Count, NarrowestStep, WidestStep);
        _plot.Width = Math.Max(width, _step * _points.Count);
        _plot.Height = height;
        var bottom = height - AxisHeight - ScrollBarSpace;
        var values = _points.Where(p => p.Value is not null).Select(p => p.Value!.Value).Concat(_target is { } goal ? [goal] : []).ToList();
        var (low, high) = _isLine ? ChartScale.NiceRange(values.Min(), values.Max()) : (0, ChartScale.NiceCeiling(values.Max()));
        double Y(double value) => bottom - ((bottom - TopSpace) * (value - low) / (high - low));

        foreach (var value in (double[])[low, (low + high) / 2, high])
        {
            AddLine(Y(value), "HubBorderBrush", isDashed: false);
            // Half a workout is not a thing.
            if ((value > 0 || _isLine) && (high > 2 || value == Math.Floor(value))) AddLabel(_axis, value.ToString("#,##0.#"), 0, Y(value) - 8);
        }

        if (_isLine) AddCurve(Y);
        else AddBars(Y, bottom);
        if (_target is { } target) AddLine(Y(target), "HubGoodBrush", isDashed: true);

        var every = (int)Math.Ceiling(LabelWidth / _step);
        for (var i = _points.Count - 1; i >= 0; i -= every)
        {
            var label = AddLabel(_plot, ShortName(_points[i].From), 0, bottom + 6);
            Canvas.SetLeft(label, Math.Clamp(Middle(i) - (WidthOf(label) / 2), 0, _plot.Width - WidthOf(label)));
        }

        ShowLatest();
    }

    /// <summary>Waits for the layout, because before that there is nothing to scroll.</summary>
    private void ShowLatest() => DispatcherQueue.TryEnqueue(() => _scroller.ChangeView(_scroller.ScrollableWidth, null, null, disableAnimation: true));

    private double Middle(int index) => _step * (index + 0.5);

    private void AddBars(Func<double, double> y, double bottom)
    {
        var width = Math.Min(24, _step * 0.65);
        var color = ((SolidColorBrush)ThemeBrush.Get(this, "HubCopperBrush")).Color;
        for (var i = 0; i < _points.Count; i++)
        {
            if (_points[i].Value is not > 0) continue;
            var bar = new Border
            {
                Width = width,
                Height = Math.Max(1, bottom - y(_points[i].Value!.Value)),
                CornerRadius = new CornerRadius(width / 2),
                Background = new LinearGradientBrush
                {
                    EndPoint = new Point(0, 1),
                    GradientStops = { new() { Color = color }, new() { Color = Windows.UI.Color.FromArgb(0x59, color.R, color.G, color.B), Offset = 1 } },
                },
            };
            Canvas.SetLeft(bar, Middle(i) - (width / 2));
            Canvas.SetTop(bar, bottom - bar.Height);
            _plot.Children.Add(bar);
        }
    }

    private void AddCurve(Func<double, double> y)
    {
        var brush = ThemeBrush.Get(this, "HubCopperBrush");
        var line = new Polyline { Stroke = brush, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
        _plot.Children.Add(line);
        for (var i = 0; i < _points.Count; i++)
        {
            if (_points[i].Value is not { } value) continue;
            line.Points.Add(new Point(Middle(i), y(value)));
            var dot = new Ellipse { Width = 7, Height = 7, Fill = brush };
            Canvas.SetLeft(dot, Middle(i) - 3.5);
            Canvas.SetTop(dot, y(value) - 3.5);
            _plot.Children.Add(dot);
        }
    }

    private void AddLine(double y, string brush, bool isDashed) => _plot.Children.Add(new Line
    {
        X2 = _plot.Width, Y1 = y, Y2 = y, Stroke = ThemeBrush.Get(this, brush), StrokeThickness = isDashed ? 1.5 : 1,
        StrokeDashArray = isDashed ? [4, 4] : null,
    });

    private static TextBlock AddLabel(Canvas canvas, string text, double left, double top)
    {
        var label = new TextBlock { Text = text, FontSize = 12, Opacity = 0.75 };
        Canvas.SetLeft(label, left);
        Canvas.SetTop(label, top);
        canvas.Children.Add(label);
        return label;
    }

    private string ShortName(DateOnly from) => _span switch
    {
        HistorySpan.Month => from.ToString("MMM yyyy"),
        HistorySpan.Year => from.ToString("yyyy"),
        _ => from.ToString("MMM d"),
    };

    private string NameOf(HistoryPoint point) => _span switch
    {
        HistorySpan.Day => Display.FullDate(point.From),
        HistorySpan.Week => $"Week of {Display.LongDate(point.From)}",
        HistorySpan.Month => Display.Month(point.From),
        _ => ShortName(point.From),
    };

    private HistoryPoint? PointAt(double x) => _step > 0 && x >= 0 && (int)(x / _step) is var index && index < _points.Count ? _points[index] : null;

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (PointAt(e.GetCurrentPoint(_plot).Position.X) is not { } point)
        {
            _tip.Visibility = Visibility.Collapsed;
            return;
        }

        _tip.Background = ThemeBrush.Get(this, "HubCardBrush");
        _tip.BorderBrush = ThemeBrush.Get(this, "HubBorderBrush");
        _tipText.Text = $"{NameOf(point)}\n{point.Detail}";
        _tip.Visibility = Visibility.Visible;
        var x = e.GetCurrentPoint(_scroller).Position.X;
        var width = WidthOf(_tip);
        Canvas.SetLeft(_tip, x + 16 + width > _scroller.ActualWidth ? Math.Max(0, x - 16 - width) : x + 16);
        Canvas.SetTop(_tip, TopSpace);
    }

    private static double WidthOf(FrameworkElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return element.DesiredSize.Width;
    }
}
