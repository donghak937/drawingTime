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
        StatusDot.Fill = new SolidColorBrush(MainWindow.GetStateColor(snapshot.State));
        StatusText.Text = GetStatusText(snapshot);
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

        try
        {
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
