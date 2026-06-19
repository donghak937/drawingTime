using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DrawingTime.Models;
using DrawingTime.Services;
using MediaColor = System.Windows.Media.Color;

namespace DrawingTime;

public partial class MainWindow : Window
{
    private static readonly TimeSpan WorkToDistractionGrace = TimeSpan.FromSeconds(5);

    private readonly DataStore _dataStore = new();
    private readonly WindowsActivityService _activityService = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _elapsedClock = Stopwatch.StartNew();
    private readonly AppData _data;
    private readonly IReadOnlyDictionary<ActivityState, ImageSource> _stateImages;

    private DetailsWindow? _detailsWindow;
    private StatisticsWindow? _statisticsWindow;
    private TrayIconService? _trayIconService;
    private TimeSpan _lastTickAt;
    private int _ticksSinceSave;
    private bool _isDragCandidate;
    private bool _wasDragged;
    private System.Windows.Point _dragStartScreenPosition;
    private double _dragStartLeft;
    private double _dragStartTop;
    private ActivityState? _effectiveState;
    private TimeSpan? _distractionCandidateAt;
    private StudySession? _activeSession;

    public MainWindow()
    {
        InitializeComponent();
        _stateImages = LoadStateImages();
        _data = _dataStore.Load();
        NormalizeAndMigrateData();

        Loaded += OnLoaded;
        Closing += OnClosing;

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += OnTimerTick;
    }

    public IReadOnlyList<string> WorkPrograms => _data.WorkPrograms;

    public IReadOnlyList<string> DistractionPrograms => _data.DistractionPrograms;

    public IReadOnlyDictionary<string, DailyActivityRecord> ActivityRecords => _data.DailyActivity;

    public double TodaySeconds => GetTodayRecord().WorkSeconds;

    public WindowsActivityService ActivityService => _activityService;

    public bool IsWidgetVisible => _data.IsWidgetVisible;

    public int WidgetScalePercent => _data.WidgetScalePercent;

    public bool IsSessionActive => _activeSession is not null;

    public TimeSpan CurrentSessionDuration => _activeSession is null
        ? TimeSpan.Zero
        : DateTime.Now - _activeSession.StartedAt;

    public double CurrentSessionWorkSeconds => _activeSession?.WorkSeconds ?? 0;

    public string ActiveSessionName => _activeSession?.Name ?? "";

    public double TodaySessionTotalSeconds => _data.Sessions
        .Where(session => session.StartedAt.Date == DateTime.Today)
        .Sum(session => session.TotalSeconds);

    public IReadOnlyList<StudySession> Sessions => _data.Sessions;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyWidgetSize(keepCenter: false);
        PositionWidget();
        _trayIconService = new TrayIconService(
            () => Dispatcher.BeginInvoke(ToggleDetails),
            () => Dispatcher.BeginInvoke(ShowWidget),
            () => Dispatcher.BeginInvoke(Close));

        if (!_data.IsWidgetVisible)
        {
            Hide();
        }

        _lastTickAt = _elapsedClock.Elapsed;
        _timer.Start();
        UpdateActivity(GetCurrentSnapshot());
    }

    private ActivitySnapshot GetCurrentSnapshot()
    {
        var snapshot = _activityService.GetSnapshot(_data.WorkPrograms, _data.DistractionPrograms);

        if (_effectiveState is null)
        {
            _effectiveState = snapshot.State;
            return snapshot;
        }

        if (snapshot.State == ActivityState.Distraction && _effectiveState == ActivityState.Work)
        {
            _distractionCandidateAt ??= _elapsedClock.Elapsed;
            var elapsed = _elapsedClock.Elapsed - _distractionCandidateAt.Value;
            if (elapsed < WorkToDistractionGrace)
            {
                return snapshot with
                {
                    State = ActivityState.Work,
                    IsGracePeriod = true,
                    GraceSecondsRemaining = Math.Max(0, (WorkToDistractionGrace - elapsed).TotalSeconds)
                };
            }
        }

        _distractionCandidateAt = null;
        _effectiveState = snapshot.State;
        return snapshot;
    }

    private void PositionWidget()
    {
        if (_data.WidgetLeft is double savedLeft &&
            _data.WidgetTop is double savedTop &&
            IsPositionVisible(savedLeft, savedTop))
        {
            Left = savedLeft;
            Top = savedTop;
            return;
        }

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 12;
        Top = workArea.Top + 12;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        var now = _elapsedClock.Elapsed;
        var elapsedSeconds = Math.Min((now - _lastTickAt).TotalSeconds, 2);
        _lastTickAt = now;

        var snapshot = GetCurrentSnapshot();
        RollSessionAtMidnight();
        if (_activeSession is not null)
        {
            _activeSession.AddSeconds(snapshot.State, elapsedSeconds);
            _activeSession.LastUpdatedAt = DateTime.Now;
            GetTodayRecord().AddSeconds(snapshot.State, elapsedSeconds);
        }

        UpdateActivity(snapshot);
        _detailsWindow?.Refresh(snapshot);
        _statisticsWindow?.Refresh();
        _trayIconService?.UpdateTime(TodaySeconds, snapshot.IsCounting && IsSessionActive);

        _ticksSinceSave++;
        if (_ticksSinceSave >= 10)
        {
            SaveData();
            _ticksSinceSave = 0;
        }
    }

    private void UpdateActivity(ActivitySnapshot snapshot)
    {
        if (!IsSessionActive)
        {
            StateImage.Source = _stateImages[ActivityState.Away];
            CountingDot.Fill = new SolidColorBrush(GetStateColor(ActivityState.Away));
            ToolTip = $"세션 대기 중 · 오늘 작업 {FormatDuration(TodaySeconds)}";
            return;
        }

        StateImage.Source = _stateImages[snapshot.State];
        CountingDot.Fill = new SolidColorBrush(GetStateColor(snapshot.State));
        var graceText = snapshot.IsGracePeriod
            ? $" · 딴짓 전환까지 {Math.Ceiling(snapshot.GraceSecondsRemaining)}초"
            : "";
        ToolTip = $"{GetStateLabel(snapshot.State)}{graceText} · 오늘 작업 {FormatDuration(TodaySeconds)}";
    }

    public void ToggleDailySession(string? requestedName = null)
    {
        if (IsSessionActive)
        {
            StopDailySession(DateTime.Now);
        }
        else
        {
            StartDailySession(DateTime.Now, requestedName);
        }

        var snapshot = GetCurrentSnapshot();
        UpdateActivity(snapshot);
        _detailsWindow?.Refresh(snapshot);
        _statisticsWindow?.Refresh();
    }

    private void StartDailySession(DateTime startedAt, string? requestedName = null)
    {
        var sessionNumber = GetSessionCount(startedAt) + 1;
        var session = new StudySession
        {
            Name = string.IsNullOrWhiteSpace(requestedName)
                ? $"세션 {sessionNumber}"
                : requestedName.Trim(),
            StartedAt = startedAt,
            LastUpdatedAt = startedAt
        };
        _data.Sessions.Add(session);
        _activeSession = session;
        _effectiveState = null;
        _distractionCandidateAt = null;
        SaveData();
    }

    public void RenameActiveSession(string name)
    {
        if (_activeSession is null)
        {
            return;
        }

        _activeSession.Name = string.IsNullOrWhiteSpace(name)
            ? $"세션 {GetSessionCount(_activeSession.StartedAt)}"
            : name.Trim();
        SaveData();
    }

    private void StopDailySession(DateTime endedAt)
    {
        if (_activeSession is null)
        {
            return;
        }

        _activeSession.EndedAt = endedAt;
        _activeSession.LastUpdatedAt = endedAt;
        _activeSession = null;
        _effectiveState = null;
        _distractionCandidateAt = null;
        SaveData();
    }

    private void RollSessionAtMidnight()
    {
        if (_activeSession is null || _activeSession.StartedAt.Date == DateTime.Today)
        {
            return;
        }

        var midnight = DateTime.Today;
        var continuedName = _activeSession.Name;
        StopDailySession(midnight);
        StartDailySession(midnight, continuedName);
    }

    public int GetSessionCount(DateTime date) =>
        _data.Sessions.Count(session => session.StartedAt.Date == date.Date);

    public IReadOnlyList<StudySession> GetSessions(DateTime date) =>
        _data.Sessions
            .Where(session => session.StartedAt.Date == date.Date)
            .OrderBy(session => session.StartedAt)
            .ToList();

    public bool DeleteSession(string sessionId)
    {
        var session = _data.Sessions.FirstOrDefault(item => item.Id == sessionId);
        if (session is null)
        {
            return false;
        }

        if (_activeSession?.Id == sessionId)
        {
            _activeSession = null;
            _effectiveState = null;
            _distractionCandidateAt = null;
        }

        if (_data.DailyActivity.TryGetValue(DateKey(session.StartedAt), out var record))
        {
            record.WorkSeconds = Math.Max(0, record.WorkSeconds - session.WorkSeconds);
            record.DistractionSeconds = Math.Max(0, record.DistractionSeconds - session.DistractionSeconds);
            record.IdleSeconds = Math.Max(0, record.IdleSeconds - session.IdleSeconds);
            record.AwaySeconds = Math.Max(0, record.AwaySeconds - session.AwaySeconds);
        }

        _data.Sessions.Remove(session);
        SaveData();
        RefreshAfterRecordChange();
        return true;
    }

    public void DeleteDay(DateTime date)
    {
        if (_activeSession?.StartedAt.Date == date.Date)
        {
            _activeSession = null;
            _effectiveState = null;
            _distractionCandidateAt = null;
        }

        _data.Sessions.RemoveAll(session => session.StartedAt.Date == date.Date);
        _data.DailyActivity.Remove(DateKey(date));
        SaveData();
        RefreshAfterRecordChange();
    }

    private void RefreshAfterRecordChange()
    {
        var snapshot = GetCurrentSnapshot();
        UpdateActivity(snapshot);
        _detailsWindow?.Refresh(snapshot);
        _statisticsWindow?.Refresh();
    }

    private void CharacterSquare_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _isDragCandidate = true;
        _wasDragged = false;
        _dragStartScreenPosition = GetPointerScreenPosition(e);
        _dragStartLeft = Left;
        _dragStartTop = Top;
        CharacterSquare.CaptureMouse();
        e.Handled = true;
    }

    private void CharacterSquare_OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragCandidate || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var currentScreenPosition = GetPointerScreenPosition(e);
        var horizontalChange = currentScreenPosition.X - _dragStartScreenPosition.X;
        var verticalChange = currentScreenPosition.Y - _dragStartScreenPosition.Y;

        if (!_wasDragged &&
            Math.Abs(horizontalChange) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(verticalChange) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _wasDragged = true;
        Left = Clamp(
            _dragStartLeft + horizontalChange,
            SystemParameters.VirtualScreenLeft - Width + 18,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 18);
        Top = Clamp(
            _dragStartTop + verticalChange,
            SystemParameters.VirtualScreenTop - Height + 18,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 18);
        e.Handled = true;
    }

    private void CharacterSquare_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _isDragCandidate = false;
        CharacterSquare.ReleaseMouseCapture();

        if (_wasDragged)
        {
            _data.WidgetLeft = Left;
            _data.WidgetTop = Top;
            SaveData();
            e.Handled = true;
            return;
        }

        ToggleDetails();
        e.Handled = true;
    }

    private System.Windows.Point GetPointerScreenPosition(System.Windows.Input.MouseEventArgs e)
    {
        // WPF window coordinates are device-independent pixels. PointToScreen returns
        // physical pixels, which makes dragging too fast on 125%+ display scaling.
        var positionInWindow = e.GetPosition(this);
        return new System.Windows.Point(Left + positionInWindow.X, Top + positionInWindow.Y);
    }

    private void ToggleDetails()
    {
        if (_detailsWindow is { IsVisible: true })
        {
            if (_detailsWindow.WindowState == WindowState.Minimized)
            {
                _detailsWindow.WindowState = WindowState.Normal;
                _detailsWindow.Activate();
                return;
            }

            _detailsWindow.Hide();
            return;
        }

        _detailsWindow ??= new DetailsWindow(this);
        PositionDetailsWindow();
        _detailsWindow.Refresh(GetCurrentSnapshot());
        _detailsWindow.Show();
        _detailsWindow.Topmost = false;
        _detailsWindow.WindowState = WindowState.Normal;
        _detailsWindow.Activate();
    }

    public void ShowStatistics()
    {
        _statisticsWindow ??= new StatisticsWindow(this);
        _statisticsWindow.Refresh();
        _statisticsWindow.Show();
        _statisticsWindow.Topmost = false;
        _statisticsWindow.WindowState = WindowState.Normal;
        _statisticsWindow.Activate();
    }

    public void ShowWidget()
    {
        _data.IsWidgetVisible = true;
        Show();
        Topmost = true;
        SaveData();
    }

    public void HideWidgetToTray()
    {
        _detailsWindow?.Hide();
        _data.IsWidgetVisible = false;
        SaveData();
        Hide();
    }

    public void ToggleWidgetVisibility()
    {
        if (_data.IsWidgetVisible)
        {
            HideWidgetToTray();
        }
        else
        {
            ShowWidget();
        }
    }

    public void SetWidgetScalePercent(int percent)
    {
        var normalizedPercent = NormalizeWidgetScalePercent(percent);
        if (_data.WidgetScalePercent == normalizedPercent)
        {
            return;
        }

        _data.WidgetScalePercent = normalizedPercent;
        ApplyWidgetSize(keepCenter: true);
        _data.WidgetLeft = Left;
        _data.WidgetTop = Top;
        SaveData();
    }

    private void ApplyWidgetSize(bool keepCenter)
    {
        var oldCenterX = Left + Width / 2;
        var oldCenterY = Top + Height / 2;
        var scale = _data.WidgetScalePercent / 100d;
        var size = 72d * scale;

        Width = size;
        Height = size;
        CountingDot.Width = 9 * scale;
        CountingDot.Height = 9 * scale;

        if (keepCenter && IsLoaded)
        {
            Left = Clamp(
                oldCenterX - Width / 2,
                SystemParameters.VirtualScreenLeft - Width + 18,
                SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 18);
            Top = Clamp(
                oldCenterY - Height / 2,
                SystemParameters.VirtualScreenTop - Height + 18,
                SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 18);
            PositionDetailsWindow();
        }
    }

    private void HideToTrayMenuItem_OnClick(object sender, RoutedEventArgs e) => HideWidgetToTray();

    private void ExitMenuItem_OnClick(object sender, RoutedEventArgs e) => Close();

    private void PositionDetailsWindow()
    {
        if (_detailsWindow is null)
        {
            return;
        }

        if (_data.DetailsLeft is double savedLeft &&
            _data.DetailsTop is double savedTop &&
            IsDetailsPositionVisible(savedLeft, savedTop))
        {
            _detailsWindow.Left = Clamp(
                savedLeft,
                SystemParameters.VirtualScreenLeft + 12,
                SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - _detailsWindow.Width - 12);
            _detailsWindow.Top = Clamp(
                savedTop,
                SystemParameters.VirtualScreenTop + 12,
                SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - _detailsWindow.Height - 12);
            return;
        }

        var workArea = SystemParameters.WorkArea;
        if (!IsVisible)
        {
            _detailsWindow.Left = workArea.Right - _detailsWindow.Width - 12;
            _detailsWindow.Top = workArea.Bottom - _detailsWindow.Height - 12;
            return;
        }

        var desiredLeft = Left + Width - _detailsWindow.Width;
        var desiredTop = Top + Height + 4;
        if (desiredTop + _detailsWindow.Height > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        {
            desiredTop = Top - _detailsWindow.Height - 4;
        }

        _detailsWindow.Left = Clamp(
            desiredLeft,
            SystemParameters.VirtualScreenLeft + 12,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - _detailsWindow.Width - 12);
        _detailsWindow.Top = Clamp(
            desiredTop,
            SystemParameters.VirtualScreenTop + 12,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - _detailsWindow.Height - 12);
    }

    public void SaveDetailsPosition(double left, double top)
    {
        _data.DetailsLeft = left;
        _data.DetailsTop = top;
        SaveData();
    }

    private bool IsDetailsPositionVisible(double left, double top) =>
        _detailsWindow is not null &&
        double.IsFinite(left) &&
        double.IsFinite(top) &&
        left + _detailsWindow.Width >= SystemParameters.VirtualScreenLeft &&
        left <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
        top + _detailsWindow.Height >= SystemParameters.VirtualScreenTop &&
        top <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;

    public bool AddProgram(string processName, ProgramCategory category)
    {
        var normalized = NormalizeProcessName(processName);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var target = category == ProgramCategory.Work
            ? _data.WorkPrograms
            : _data.DistractionPrograms;
        var other = category == ProgramCategory.Work
            ? _data.DistractionPrograms
            : _data.WorkPrograms;

        other.RemoveAll(name => name.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (target.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        target.Add(normalized);
        target.Sort(StringComparer.OrdinalIgnoreCase);
        SaveData();
        return true;
    }

    public void RemoveProgram(string processName, ProgramCategory category)
    {
        var target = category == ProgramCategory.Work
            ? _data.WorkPrograms
            : _data.DistractionPrograms;
        target.RemoveAll(name => name.Equals(processName, StringComparison.OrdinalIgnoreCase));
        SaveData();
    }

    public IReadOnlyList<RegisteredProgramItem> GetRegisteredProgramItems() =>
        _data.WorkPrograms
            .Select(name => new RegisteredProgramItem(name, ProgramCategory.Work))
            .Concat(_data.DistractionPrograms.Select(name =>
                new RegisteredProgramItem(name, ProgramCategory.Distraction)))
            .OrderBy(item => item.Category)
            .ThenBy(item => item.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private void NormalizeAndMigrateData()
    {
        MigrateWidgetScale();
        CloseInterruptedSessions();

        if (_data.RegisteredPrograms.Count > 0)
        {
            _data.WorkPrograms.AddRange(_data.RegisteredPrograms);
        }

        _data.WorkPrograms = NormalizeProgramList(_data.WorkPrograms);
        _data.DistractionPrograms = NormalizeProgramList(_data.DistractionPrograms)
            .Where(name => !_data.WorkPrograms.Contains(name, StringComparer.OrdinalIgnoreCase))
            .ToList();

        foreach (var (date, seconds) in _data.DailySeconds)
        {
            if (!_data.DailyActivity.TryGetValue(date, out var record))
            {
                _data.DailyActivity[date] = new DailyActivityRecord { WorkSeconds = seconds };
            }
            else if (record.WorkSeconds <= 0 && seconds > 0)
            {
                record.WorkSeconds = seconds;
            }
        }

        _data.RegisteredPrograms.Clear();
        _data.DailySeconds.Clear();
        GetTodayRecord();
        SaveData();
    }

    private void CloseInterruptedSessions()
    {
        foreach (var session in _data.Sessions.Where(session => session.EndedAt is null))
        {
            session.EndedAt = session.LastUpdatedAt == default
                ? session.StartedAt
                : session.LastUpdatedAt;
        }

        foreach (var group in _data.Sessions.GroupBy(session => session.StartedAt.Date))
        {
            var sessionNumber = 1;
            foreach (var session in group.OrderBy(session => session.StartedAt))
            {
                if (string.IsNullOrWhiteSpace(session.Name))
                {
                    session.Name = $"세션 {sessionNumber}";
                }

                sessionNumber++;
            }
        }
    }

    private void MigrateWidgetScale()
    {
        if (_data.CustomWidgetSize is double customSize)
        {
            _data.WidgetScalePercent = NormalizeWidgetScalePercent(
                (int)Math.Round(customSize / 72d * 100));
        }
        else if (_data.WidgetSize != WidgetSizePreset.Medium)
        {
            _data.WidgetScalePercent = _data.WidgetSize == WidgetSizePreset.Small ? 75 : 125;
        }
        else
        {
            _data.WidgetScalePercent = NormalizeWidgetScalePercent(_data.WidgetScalePercent);
        }

        _data.CustomWidgetSize = null;
        _data.WidgetSize = WidgetSizePreset.Medium;
    }

    private static int NormalizeWidgetScalePercent(int percent)
    {
        var clamped = Math.Clamp(percent, 50, 300);
        return (int)Math.Round(clamped / 25d) * 25;
    }

    private static List<string> NormalizeProgramList(IEnumerable<string> programs) =>
        programs
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(NormalizeProcessName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string NormalizeProcessName(string processName)
    {
        var normalized = processName.Trim();
        return normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? normalized[..^4]
            : normalized;
    }

    private static IReadOnlyDictionary<ActivityState, ImageSource> LoadStateImages() =>
        new Dictionary<ActivityState, ImageSource>
        {
            [ActivityState.Work] = LoadImage("studying_transparent.png"),
            [ActivityState.Distraction] = LoadImage("playing_transparent.png"),
            [ActivityState.Idle] = LoadImage("idling_transparent.png"),
            [ActivityState.Away] = LoadImage("bye_transparent.png")
        };

    private static ImageSource LoadImage(string fileName)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(
            $"pack://application:,,,/transparent_images/{fileName}",
            UriKind.Absolute);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private DailyActivityRecord GetTodayRecord()
    {
        var key = DateKey(DateTime.Today);
        if (!_data.DailyActivity.TryGetValue(key, out var record))
        {
            record = new DailyActivityRecord();
            _data.DailyActivity[key] = record;
        }

        return record;
    }

    private void SaveData()
    {
        try
        {
            _dataStore.Save(_data);
        }
        catch (IOException)
        {
            // A later timer tick retries without interrupting measurement.
        }
        catch (UnauthorizedAccessException)
        {
            // Keep the widget usable if the data file is temporarily unavailable.
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _timer.Stop();
        StopDailySession(DateTime.Now);
        SaveData();
        _trayIconService?.Dispose();
        _detailsWindow?.AllowClose();
        _detailsWindow?.Close();
        _statisticsWindow?.AllowClose();
        _statisticsWindow?.Close();
    }

    private bool IsPositionVisible(double left, double top) =>
        left + Width >= SystemParameters.VirtualScreenLeft &&
        left <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
        top + Height >= SystemParameters.VirtualScreenTop &&
        top <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;

    private static double Clamp(double value, double minimum, double maximum) =>
        Math.Max(minimum, Math.Min(maximum, value));

    public static string DateKey(DateTime date) => date.ToString("yyyy-MM-dd");

    public static string GetStateLabel(ActivityState state) => state switch
    {
        ActivityState.Work => "작업중",
        ActivityState.Distraction => "딴짓중",
        ActivityState.Idle => "멍때림",
        ActivityState.Away => "자리비움",
        _ => "알 수 없음"
    };

    public static MediaColor GetStateColor(ActivityState state) => state switch
    {
        ActivityState.Work => MediaColor.FromRgb(70, 181, 122),
        ActivityState.Distraction => MediaColor.FromRgb(239, 104, 89),
        ActivityState.Idle => MediaColor.FromRgb(241, 183, 68),
        ActivityState.Away => MediaColor.FromRgb(166, 160, 155),
        _ => MediaColor.FromRgb(166, 160, 155)
    };

    public static string FormatDuration(double totalSeconds)
    {
        var duration = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{duration.Minutes:00}:{duration.Seconds:00}";
    }

    public static string FormatCompactDuration(double totalSeconds)
    {
        var duration = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        if (duration.TotalHours >= 1)
        {
            return $"{(int)duration.TotalHours}시간 {duration.Minutes}분";
        }

        return duration.TotalMinutes >= 1 ? $"{(int)duration.TotalMinutes}분" : $"{duration.Seconds}초";
    }
}
