using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DrawingTime.Models;
using DrawingTime.Services;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;

namespace DrawingTime;

public partial class DetailsWindow : Window
{
    private readonly MainWindow _mainWindow;
    private bool _canClose;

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

    private void WidgetSizeButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string sizeName } &&
            Enum.TryParse<WidgetSizePreset>(sizeName, out var size))
        {
            _mainWindow.SetWidgetSize(size);
            RefreshWidgetControls();
        }
    }

    private void RefreshWidgetControls()
    {
        WidgetVisibilityButton.Content = _mainWindow.IsWidgetVisible ? "위젯 숨기기" : "위젯 보이기";
        WidgetSizeLabel.Text = _mainWindow.IsCustomWidgetSize
            ? $"위젯 크기 · {_mainWindow.WidgetPixelSize:0}px"
            : "위젯 크기";

        var selectedBrush = new SolidColorBrush(MediaColor.FromRgb(242, 140, 95));
        var normalBrush = new SolidColorBrush(MediaColor.FromRgb(244, 239, 235));
        SmallSizeButton.Background = !_mainWindow.IsCustomWidgetSize && _mainWindow.WidgetSize == WidgetSizePreset.Small ? selectedBrush : normalBrush;
        MediumSizeButton.Background = !_mainWindow.IsCustomWidgetSize && _mainWindow.WidgetSize == WidgetSizePreset.Medium ? selectedBrush : normalBrush;
        LargeSizeButton.Background = !_mainWindow.IsCustomWidgetSize && _mainWindow.WidgetSize == WidgetSizePreset.Large ? selectedBrush : normalBrush;
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Hide();

    private void Header_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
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
