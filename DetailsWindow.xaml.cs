using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DrawingTime.Models;
using DrawingTime.Services;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfComboBoxItem = System.Windows.Controls.ComboBoxItem;
using WpfSelectionChangedEventArgs = System.Windows.Controls.SelectionChangedEventArgs;

namespace DrawingTime;

public partial class DetailsWindow : Window
{
    private readonly MainWindow _mainWindow;
    private bool _canClose;
    private bool _isUpdatingWidgetScale;
    private bool _isUpdatingSessionName;

    public DetailsWindow(MainWindow mainWindow)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        Closing += OnClosing;
        RefreshRunningPrograms();
        RefreshRegisteredPrograms();
    }

    public void Refresh(ActivitySnapshot snapshot)
    {
        TodayTimeText.Text = MainWindow.FormatDuration(_mainWindow.TodaySeconds);
        var visibleState = _mainWindow.IsSessionActive ? snapshot.State : ActivityState.Away;
        StatusDot.Fill = new SolidColorBrush(MainWindow.GetStateColor(visibleState));
        StatusText.Text = _mainWindow.IsSessionActive
            ? GetStatusText(snapshot)
            : "오늘 세션 대기 중";
        SessionToggleButton.Content = _mainWindow.IsSessionActive ? "세션 종료" : "오늘 세션 시작";
        SessionToggleButton.Background = new SolidColorBrush(
            _mainWindow.IsSessionActive
                ? MediaColor.FromRgb(239, 104, 89)
                : MediaColor.FromRgb(70, 181, 122));
        TodaySessionSummaryText.Text =
            $"오늘 총 세션 {_mainWindow.GetSessionCount(DateTime.Today)}회 · " +
            MainWindow.FormatDuration(_mainWindow.TodaySessionTotalSeconds);
        CurrentSessionWorkText.Text = _mainWindow.IsSessionActive
            ? $"이번 세션 순수 작업 {MainWindow.FormatDuration(_mainWindow.CurrentSessionWorkSeconds)}"
            : "이번 세션 순수 작업 00:00";

        if (_mainWindow.IsSessionActive && SessionNameTextBox.Text != _mainWindow.ActiveSessionName)
        {
            _isUpdatingSessionName = true;
            SessionNameTextBox.Text = _mainWindow.ActiveSessionName;
            SessionNameTextBox.CaretIndex = SessionNameTextBox.Text.Length;
            _isUpdatingSessionName = false;
        }
        RefreshWidgetControls();
    }

    public void AllowClose() => _canClose = true;

    private static string GetStatusText(ActivitySnapshot snapshot)
    {
        if (snapshot.IsGracePeriod)
        {
            return $"작업중 · 딴짓 전환까지 {Math.Ceiling(snapshot.GraceSecondsRemaining)}초";
        }

        return snapshot.State switch
        {
            ActivityState.Work => $"작업중 · {snapshot.ForegroundProcessName}.exe",
            ActivityState.Distraction => $"딴짓중 · {snapshot.ForegroundProcessName ?? "알 수 없는 앱"}.exe",
            ActivityState.Idle => $"멍때림 · 입력 없음 {Math.Max(1, snapshot.IdleMilliseconds / 60_000)}분",
            ActivityState.Away => $"자리비움 · 입력 없음 {snapshot.IdleMilliseconds / 60_000}분",
            _ => "상태 확인 중"
        };
    }

    private void RefreshRunningPrograms()
    {
        var previouslySelected = (RunningProgramsComboBox.SelectedItem as RunningProgram)?.ProcessName;
        RunningProgramsComboBox.ItemsSource = _mainWindow.ActivityService.GetVisiblePrograms();

        if (previouslySelected is not null)
        {
            RunningProgramsComboBox.SelectedItem = RunningProgramsComboBox.Items
                .OfType<RunningProgram>()
                .FirstOrDefault(program => program.ProcessName.Equals(
                    previouslySelected,
                    StringComparison.OrdinalIgnoreCase));
        }

        if (RunningProgramsComboBox.SelectedIndex < 0 && RunningProgramsComboBox.Items.Count > 0)
        {
            RunningProgramsComboBox.SelectedIndex = 0;
        }
    }

    private void RefreshRegisteredPrograms()
    {
        RegisteredProgramsList.ItemsSource = null;
        RegisteredProgramsList.ItemsSource = _mainWindow.GetRegisteredProgramItems();
    }

    private void AddWorkProgramButton_OnClick(object sender, RoutedEventArgs e) =>
        AddSelectedProgram(ProgramCategory.Work);

    private void AddDistractionProgramButton_OnClick(object sender, RoutedEventArgs e) =>
        AddSelectedProgram(ProgramCategory.Distraction);

    private void AddSelectedProgram(ProgramCategory category)
    {
        if (RunningProgramsComboBox.SelectedItem is not RunningProgram program)
        {
            return;
        }

        _mainWindow.AddProgram(program.ProcessName, category);
        RefreshRegisteredPrograms();
    }

    private void RemoveProgramButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: RegisteredProgramItem item })
        {
            _mainWindow.RemoveProgram(item.ProcessName, item.Category);
            RefreshRegisteredPrograms();
        }
    }

    private void RefreshProgramsButton_OnClick(object sender, RoutedEventArgs e) => RefreshRunningPrograms();

    private void StatisticsButton_OnClick(object sender, RoutedEventArgs e) => _mainWindow.ShowStatistics();

    private void SessionToggleButton_OnClick(object sender, RoutedEventArgs e)
    {
        var wasActive = _mainWindow.IsSessionActive;
        _mainWindow.ToggleDailySession(SessionNameTextBox.Text);

        if (wasActive)
        {
            _isUpdatingSessionName = true;
            SessionNameTextBox.Clear();
            _isUpdatingSessionName = false;
        }
    }

    private void SessionNameTextBox_OnTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!_isUpdatingSessionName && _mainWindow.IsSessionActive)
        {
            _mainWindow.RenameActiveSession(SessionNameTextBox.Text);
        }
    }

    private void WidgetVisibilityButton_OnClick(object sender, RoutedEventArgs e) =>
        _mainWindow.ToggleWidgetVisibility();

    private void WidgetScaleComboBox_OnSelectionChanged(object sender, WpfSelectionChangedEventArgs e)
    {
        if (_isUpdatingWidgetScale)
        {
            return;
        }

        if (WidgetScaleComboBox.SelectedItem is WpfComboBoxItem { Tag: string percentText } &&
            int.TryParse(percentText, out var percent))
        {
            _mainWindow.SetWidgetScalePercent(percent);
        }
    }

    private void RefreshWidgetControls()
    {
        WidgetVisibilityButton.Content = _mainWindow.IsWidgetVisible ? "위젯 숨기기" : "위젯 보이기";

        _isUpdatingWidgetScale = true;
        WidgetScaleComboBox.SelectedItem = WidgetScaleComboBox.Items
            .OfType<WpfComboBoxItem>()
            .FirstOrDefault(item =>
                item.Tag is string percentText &&
                int.TryParse(percentText, out var percent) &&
                percent == _mainWindow.WidgetScalePercent);
        _isUpdatingWidgetScale = false;
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Hide();

    private void Header_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        // Include the transparent top padding around the rounded panel in the drag area.
        if (e.GetPosition(this).Y > 100)
        {
            return;
        }

        try
        {
            e.Handled = true;
            DragMove();
            _mainWindow.SaveDetailsPosition(Left, Top);
        }
        catch (InvalidOperationException)
        {
            // The mouse can be released between the event and DragMove on busy frames.
        }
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
