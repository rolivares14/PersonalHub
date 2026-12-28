using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PersonalHub.App.Controls;

/// <summary>A percentage as a thick rounded arc: a full ring, or an arch open at the bottom.</summary>
public sealed partial class RingGauge : UserControl
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge), new PropertyMetadata(0.0, (d, _) => ((RingGauge)d).Draw()));

    private const double Thickness = 14;

    private readonly Canvas _canvas = new();

    public RingGauge()
    {
        Content = _canvas;
        Loaded += (_, _) => Draw();
        ActualThemeChanged += (_, _) => Draw();
    }

    /// <summary>0 to 100.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public double Diameter { get; set; } = 160;

    /// <summary>How much of the circle 100% fills.</summary>
    public double Sweep { get; set; } = 1;

    private void Draw()
    {
        var center = Diameter / 2;
        var radius = center - (Thickness / 2);
        var start = Sweep < 1 ? -Sweep / 2 : 0;
        _canvas.Width = Diameter;
        _canvas.Height = Sweep > 0.5 ? Diameter : center + (Thickness / 2);
        _canvas.Children.Clear();
        _canvas.Children.Add(Arc.Stroke(center, radius, start, start + Sweep, ThemeBrush.Get(this, "HubBorderBrush"), Thickness));
        if (Value > 0)
        {
            _canvas.Children.Add(Arc.Stroke(center, radius, start, start + (Sweep * Math.Min(Value, 100) / 100), ThemeBrush.Get(this, "HubCopperBrush"), Thickness));
        }
    }
}
