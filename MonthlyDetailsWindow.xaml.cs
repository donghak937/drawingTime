using System.Windows;
using DrawingTime.Models;

namespace DrawingTime;

public partial class MonthlyDetailsWindow : Window
{
    public MonthlyDetailsWindow(MainWindow mainWindow, int year, int month)
    {
        InitializeComponent();
        MonthTitleText.Text = $"{year}년 {month}월 주간 통계";

        var monthStart = new DateTime(year, month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var firstWeekStart = StartOfWeek(monthStart);
        var weeks = new List<WeeklyStatView>();

        for (var weekStart = firstWeekStart; weekStart <= monthEnd; weekStart = weekStart.AddDays(7))
        {
            var visibleStart = weekStart < monthStart ? monthStart : weekStart;
            var visibleEnd = weekStart.AddDays(6) > monthEnd ? monthEnd : weekStart.AddDays(6);
            var records = Enumerable.Range(0, (visibleEnd - visibleStart).Days + 1)
                .Select(offset => GetRecord(mainWindow, visibleStart.AddDays(offset)))
                .ToList();
            var workSeconds = records.Sum(record => record.WorkSeconds);
            var focusSeconds = workSeconds
                               + records.Sum(record => record.DistractionSeconds)
                               + records.Sum(record => record.IdleSeconds);
            var focusPercent = focusSeconds <= 0 ? 0 : workSeconds / focusSeconds * 100;
            var sessionCount = mainWindow.Sessions.Count(session =>
                session.StartedAt.Date >= visibleStart && session.StartedAt.Date <= visibleEnd);

            weeks.Add(new WeeklyStatView
            {
                WeekLabel = $"{weeks.Count + 1}주차",
                DateRange = $"{visibleStart:M/d} - {visibleEnd:M/d}",
                WorkTime = MainWindow.FormatCompactDuration(workSeconds),
                SessionCount = $"세션 {sessionCount}회",
                FocusText = $"집중 {focusPercent:0}%",
                FocusPercent = focusPercent
            });
        }

        WeeklyStatsItems.ItemsSource = weeks;
    }

    private static DailyActivityRecord GetRecord(MainWindow mainWindow, DateTime date) =>
        mainWindow.ActivityRecords.TryGetValue(MainWindow.DateKey(date), out var record)
            ? record
            : new DailyActivityRecord();

    private static DateTime StartOfWeek(DateTime date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-daysSinceMonday);
    }
}
