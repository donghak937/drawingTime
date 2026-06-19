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
    public DateTime Date { get; init; }
    public string DayText { get; init; } = "";
    public string WorkText { get; init; } = "";
    public WpfBrush Background { get; init; } = WpfBrushes.Transparent;
    public WpfBrush BorderBrush { get; init; } = WpfBrushes.Transparent;
    public WpfBrush Foreground { get; init; } = WpfBrushes.Black;
    public double Opacity { get; init; } = 1;
}

public sealed class SessionDetailView
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string TimeRange { get; init; } = "";
    public string TotalTime { get; init; } = "";
    public string WorkTime { get; init; } = "";
    public string DistractionTime { get; init; } = "";
    public string IdleTime { get; init; } = "";
    public string AwayTime { get; init; } = "";
}

public sealed class MonthlyStatView
{
    public int Year { get; init; }
    public int Month { get; init; }
    public string MonthLabel { get; init; } = "";
    public string WorkTime { get; init; } = "";
    public string SessionCount { get; init; } = "";
    public string FocusText { get; init; } = "";
    public double FocusPercent { get; init; }
}

public sealed class WeeklyStatView
{
    public string WeekLabel { get; init; } = "";
    public string DateRange { get; init; } = "";
    public string WorkTime { get; init; } = "";
    public string SessionCount { get; init; } = "";
    public string FocusText { get; init; } = "";
    public double FocusPercent { get; init; }
}
