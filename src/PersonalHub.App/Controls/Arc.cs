using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace PersonalHub.App.Controls;

/// <summary>Curved strokes for the ring charts. Turns run clockwise from the top, 1 being all the way around.</summary>
internal static class Arc
{
    public static Path Stroke(double center, double radius, double from, double to, Brush brush, double thickness, bool isRounded = true)
    {
        // An arc whose ends meet would vanish, so a full circle stops just short.
        to = Math.Min(to, from + 0.9999);
        var figure = new PathFigure { StartPoint = At(center, radius, from) };
        figure.Segments.Add(new ArcSegment
        {
            Point = At(center, radius, to),
            Size = new Size(radius, radius),
            IsLargeArc = to - from > 0.5,
            SweepDirection = SweepDirection.Clockwise,
        });
        var cap = isRounded ? PenLineCap.Round : PenLineCap.Flat;
        return new Path
        {
            Data = new PathGeometry { Figures = { figure } },
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = cap,
            StrokeEndLineCap = cap,
        };
    }

    private static Point At(double center, double radius, double turn)
    {
        var angle = (turn * 2 * Math.PI) - (Math.PI / 2);
        return new Point(center + (radius * Math.Cos(angle)), center + (radius * Math.Sin(angle)));
    }
}
