using System.Windows;
using DrawingTime.Models;
using WpfButton = System.Windows.Controls.Button;
using WpfMessageBox = System.Windows.MessageBox;

namespace DrawingTime;

public partial class DayDetailsWindow : Window
{
    private readonly MainWindow _mainWindow;
    private readonly DateTime _date;

    public DayDetailsWindow(MainWindow mainWindow, DateTime date)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        _date = date.Date;
        RefreshData();
    }

    private void RefreshData()
    {
        var sessions = _mainWindow.GetSessions(_date);
        var dailyRecord = _mainWindow.ActivityRecords.TryGetValue(MainWindow.DateKey(_date), out var record)
            ? record
            : new DailyActivityRecord();

        DateTitleText.Text = $"{_date:yyyy년 M월 d일}";
        SessionCountText.Text = $"총 {sessions.Count}개 세션";
        WorkTotalText.Text = MainWindow.FormatCompactDuration(dailyRecord.WorkSeconds);
        DistractionTotalText.Text = MainWindow.FormatCompactDuration(dailyRecord.DistractionSeconds);
        IdleTotalText.Text = MainWindow.FormatCompactDuration(dailyRecord.IdleSeconds);
        AwayTotalText.Text = MainWindow.FormatCompactDuration(dailyRecord.AwaySeconds);

        SessionList.ItemsSource = sessions.Select((session, index) => new SessionDetailView
        {
            Id = session.Id,
            Name = string.IsNullOrWhiteSpace(session.Name) ? $"세션 {index + 1}" : session.Name,
            TimeRange = $"{session.StartedAt:HH:mm} - {(session.EndedAt ?? DateTime.Now):HH:mm}",
            TotalTime = MainWindow.FormatDuration(session.TotalSeconds),
            WorkTime = MainWindow.FormatDuration(session.WorkSeconds),
            DistractionTime = MainWindow.FormatDuration(session.DistractionSeconds),
            IdleTime = MainWindow.FormatDuration(session.IdleSeconds),
            AwayTime = MainWindow.FormatDuration(session.AwaySeconds)
        }).ToList();

        EmptyText.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SessionList.Visibility = sessions.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void DeleteSessionButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { Tag: string sessionId })
        {
            return;
        }

        var result = WpfMessageBox.Show(
            this,
            "이 세션 기록을 삭제할까요? 삭제한 기록은 복구할 수 없습니다.",
            "세션 기록 삭제",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _mainWindow.DeleteSession(sessionId);
        RefreshData();
    }

    private void DeleteDayButton_OnClick(object sender, RoutedEventArgs e)
    {
        var result = WpfMessageBox.Show(
            this,
            $"{_date:M월 d일}의 모든 기록을 삭제할까요? 삭제한 기록은 복구할 수 없습니다.",
            "날짜 기록 전체 삭제",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _mainWindow.DeleteDay(_date);
        Close();
    }
}
