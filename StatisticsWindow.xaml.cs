using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using DrawingTime.Models;
using MediaColor = System.Windows.Media.Color;
using WpfBrushes = System.Windows.Media.Brushes;

namespace DrawingTime;

public partial class StatisticsWindow : Window
{
    private readonly MainWindow _mainWindow;
    private DateTime _displayMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private int _displayYear = DateTime.Today.Year;
    private bool _canClose;

    public StatisticsWindow(MainWindow mainWindow)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        Closing += OnClosing;
    }

    public void Refresh()
    {
        var today = DateTime.Today;
        var weekStart = StartOfWeek(today);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        TodayWorkText.Text = MainWindow.FormatCompactDuration(GetRecord(today).WorkSeconds);
        WeekWorkText.Text = MainWindow.FormatCompactDuration(SumWork(weekStart, weekStart.AddDays(6)));
        MonthWorkText.Text = MainWindow.FormatCompactDuration(SumWork(monthStart, monthEnd));

        RefreshTodayBreakdown(GetRecord(today));
        RefreshWeeklyChart(weekStart);
        RefreshCalendar();
        RefreshMonthlyStats();
    }

    public void AllowClose() => _canClose = true;

    private void RefreshTodayBreakdown(DailyActivityRecord record)
    {
        var total = record.WorkSeconds + record.DistractionSeconds + record.IdleSeconds;
        var focusPercent = total <= 0 ? 0 : record.WorkSeconds / total * 100;

        FocusPercentText.Text = $"{focusPercent:0}%";
        FocusProgressBar.Value = focusPercent;
        WorkBreakdownText.Text = MainWindow.FormatCompactDuration(record.WorkSeconds);
        DistractionBreakdownText.Text = MainWindow.FormatCompactDuration(record.DistractionSeconds);
        IdleBreakdownText.Text = MainWindow.FormatCompactDuration(record.IdleSeconds);
        AwayBreakdownText.Text = MainWindow.FormatCompactDuration(record.AwaySeconds);
    }

    private void RefreshWeeklyChart(DateTime weekStart)
    {
        var records = Enumerable.Range(0, 7)
            .Select(offset => (Date: weekStart.AddDays(offset), Record: GetRecord(weekStart.AddDays(offset))))
            .ToList();
        var maxTotal = Math.Max(1, records.Max(item =>
            item.Record.WorkSeconds +
            item.Record.DistractionSeconds +
            item.Record.IdleSeconds +
            item.Record.AwaySeconds));

        WeeklyChartItems.ItemsSource = records.Select(item => new WeeklyDayView
        {
            DayLabel = GetKoreanDayLabel(item.Date.DayOfWeek),
            WorkHeight = ScaleHeight(item.Record.WorkSeconds, maxTotal),
            DistractionHeight = ScaleHeight(item.Record.DistractionSeconds, maxTotal),
            IdleHeight = ScaleHeight(item.Record.IdleSeconds, maxTotal),
            AwayHeight = ScaleHeight(item.Record.AwaySeconds, maxTotal),
            WorkText = item.Record.WorkSeconds <= 0
                ? ""
                : MainWindow.FormatCompactDuration(item.Record.WorkSeconds)
        }).ToList();
    }

    private void RefreshCalendar()
    {
        CalendarMonthText.Text = $"{_displayMonth.Year}년 {_displayMonth.Month}월";
        var monthEnd = _displayMonth.AddMonths(1).AddDays(-1);
        var firstCalendarDate = StartOfWeek(_displayMonth);
        var monthRecords = Enumerable.Range(0, monthEnd.Day)
            .Select(day => GetRecord(new DateTime(_displayMonth.Year, _displayMonth.Month, day + 1)))
            .ToList();
        var maxWork = Math.Max(1, monthRecords.Max(record => record.WorkSeconds));

        CalendarItems.ItemsSource = Enumerable.Range(0, 42)
            .Select(offset => CreateCalendarDay(firstCalendarDate.AddDays(offset), maxWork))
            .ToList();

        var totalWork = monthRecords.Sum(record => record.WorkSeconds);
        var activeDays = monthRecords.Count(record => record.WorkSeconds > 0);
        CalendarTotalText.Text = MainWindow.FormatCompactDuration(totalWork);
        CalendarActiveDaysText.Text = $"{activeDays}일";
        CalendarAverageText.Text = MainWindow.FormatCompactDuration(
            activeDays == 0 ? 0 : totalWork / activeDays);
    }

    private CalendarDayView CreateCalendarDay(DateTime date, double maxWork)
    {
        var record = GetRecord(date);
        var sessionCount = _mainWindow.GetSessionCount(date);
        var isCurrentMonth = date.Month == _displayMonth.Month && date.Year == _displayMonth.Year;
        var intensity = record.WorkSeconds <= 0 ? 0 : Math.Clamp(record.WorkSeconds / maxWork, 0.15, 1);
        var green = MediaColor.FromArgb(
            (byte)(35 + 150 * intensity),
            70,
            181,
            122);

        return new CalendarDayView
        {
            Date = date,
            DayText = date.Day.ToString(),
            WorkText = record.WorkSeconds > 0
                ? $"{MainWindow.FormatCompactDuration(record.WorkSeconds)} · {sessionCount}회"
                : sessionCount > 0 ? $"세션 {sessionCount}회" : "",
            Background = record.WorkSeconds <= 0
                ? new SolidColorBrush(MediaColor.FromRgb(255, 255, 255))
                : new SolidColorBrush(green),
            BorderBrush = date.Date == DateTime.Today
                ? new SolidColorBrush(MediaColor.FromRgb(242, 140, 95))
                : WpfBrushes.Transparent,
            Foreground = intensity > 0.65 ? WpfBrushes.White : new SolidColorBrush(MediaColor.FromRgb(37, 34, 31)),
            Opacity = isCurrentMonth ? 1 : 0.32
        };
    }

    private void CalendarDayButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: DateTime date })
        {
            return;
        }

        var detailsWindow = new DayDetailsWindow(_mainWindow, date)
        {
            Owner = this
        };
        detailsWindow.ShowDialog();
    }

    private DailyActivityRecord GetRecord(DateTime date) =>
        _mainWindow.ActivityRecords.TryGetValue(MainWindow.DateKey(date), out var record)
            ? record
            : new DailyActivityRecord();

    private double SumWork(DateTime start, DateTime end)
    {
        var total = 0d;
        for (var date = start.Date; date <= end.Date; date = date.AddDays(1))
        {
            total += GetRecord(date).WorkSeconds;
        }

        return total;
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-daysSinceMonday);
    }

    private static double ScaleHeight(double seconds, double maxTotal) =>
        seconds <= 0 ? 0 : Math.Max(2, seconds / maxTotal * 150);

    private static string GetKoreanDayLabel(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "월",
        DayOfWeek.Tuesday => "화",
        DayOfWeek.Wednesday => "수",
        DayOfWeek.Thursday => "목",
        DayOfWeek.Friday => "금",
        DayOfWeek.Saturday => "토",
        DayOfWeek.Sunday => "일",
        _ => ""
    };

    private void PreviousMonthButton_OnClick(object sender, RoutedEventArgs e)
    {
        _displayMonth = _displayMonth.AddMonths(-1);
        RefreshCalendar();
    }

    private void NextMonthButton_OnClick(object sender, RoutedEventArgs e)
    {
        _displayMonth = _displayMonth.AddMonths(1);
        RefreshCalendar();
    }

    private void RefreshMonthlyStats()
    {
        MonthlyStatsYearText.Text = $"{_displayYear}년";
        MonthlyStatsItems.ItemsSource = Enumerable.Range(1, 12)
            .Select(month =>
            {
                var monthStart = new DateTime(_displayYear, month, 1);
                var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                var records = Enumerable.Range(1, monthEnd.Day)
                    .Select(day => GetRecord(new DateTime(_displayYear, month, day)))
                    .ToList();
                var workSeconds = records.Sum(record => record.WorkSeconds);
                var focusSeconds = workSeconds
                                   + records.Sum(record => record.DistractionSeconds)
                                   + records.Sum(record => record.IdleSeconds);
                var focusPercent = focusSeconds <= 0 ? 0 : workSeconds / focusSeconds * 100;
                var sessionCount = _mainWindow.Sessions.Count(session =>
                    session.StartedAt.Year == _displayYear && session.StartedAt.Month == month);

                return new MonthlyStatView
                {
                    Year = _displayYear,
                    Month = month,
                    MonthLabel = $"{month}월",
                    WorkTime = MainWindow.FormatCompactDuration(workSeconds),
                    SessionCount = $"세션 {sessionCount}회",
                    FocusText = $"집중 {focusPercent:0}%",
                    FocusPercent = focusPercent
                };
            })
            .ToList();
    }

    private void MonthlyStatButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: MonthlyStatView month })
        {
            return;
        }

        new MonthlyDetailsWindow(_mainWindow, month.Year, month.Month)
        {
            Owner = this
        }.ShowDialog();
    }

    private void PreviousYearButton_OnClick(object sender, RoutedEventArgs e)
    {
        _displayYear--;
        RefreshMonthlyStats();
    }

    private void NextYearButton_OnClick(object sender, RoutedEventArgs e)
    {
        _displayYear++;
        RefreshMonthlyStats();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_canClose)
        {
            return;
        }

        e.Cancel = true;
        Hide();
    }
}
