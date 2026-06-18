using System.Windows.Media;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;

namespace DrawingTime.Models;

public sealed class WeeklyDayView
{
    public string DayLabel { get; init; } = "";
    public double WorkHeight { get; init; }
    public double DistractionHeight { get; init; }
    public double IdleHeight { get; init; }
    public double AwayHeight { get; init; }
    public string WorkText { get; init; } = "";
}

public sealed class CalendarDayView
{
    public string DayText { get; init; } = "";
    public string WorkText { get; init; } = "";
    public WpfBrush Background { get; init; } = WpfBrushes.Transparent;
    public WpfBrush BorderBrush { get; init; } = WpfBrushes.Transparent;
    public WpfBrush Foreground { get; init; } = WpfBrushes.Black;
    public double Opacity { get; init; } = 1;
}
