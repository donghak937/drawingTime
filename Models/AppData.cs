namespace DrawingTime.Models;

public sealed class AppData
{
    // Legacy fields are retained so existing users' recorded work time can be migrated.
    public List<string> RegisteredPrograms { get; set; } = [];
    public Dictionary<string, double> DailySeconds { get; set; } = [];
    public List<string> WorkPrograms { get; set; } = [];
    public List<string> DistractionPrograms { get; set; } = [];
    public Dictionary<string, DailyActivityRecord> DailyActivity { get; set; } = [];
    public double? WidgetLeft { get; set; }
    public double? WidgetTop { get; set; }
    public bool IsWidgetVisible { get; set; } = true;
    public WidgetSizePreset WidgetSize { get; set; } = WidgetSizePreset.Medium;
    public double? CustomWidgetSize { get; set; }
    public int WidgetScalePercent { get; set; } = 100;
    public double? DetailsLeft { get; set; }
    public double? DetailsTop { get; set; }
}

public sealed class DailyActivityRecord
{
    public double WorkSeconds { get; set; }
    public double DistractionSeconds { get; set; }
    public double IdleSeconds { get; set; }
    public double AwaySeconds { get; set; }

    public double GetSeconds(ActivityState state) => state switch
    {
        ActivityState.Work => WorkSeconds,
        ActivityState.Distraction => DistractionSeconds,
        ActivityState.Idle => IdleSeconds,
        ActivityState.Away => AwaySeconds,
        _ => 0
    };

    public void AddSeconds(ActivityState state, double seconds)
    {
        switch (state)
        {
            case ActivityState.Work:
                WorkSeconds += seconds;
                break;
            case ActivityState.Distraction:
                DistractionSeconds += seconds;
                break;
            case ActivityState.Idle:
                IdleSeconds += seconds;
                break;
            case ActivityState.Away:
                AwaySeconds += seconds;
                break;
        }
    }
}

public enum ActivityState
{
    Work,
    Distraction,
    Idle,
    Away
}

public enum ProgramCategory
{
    Work,
    Distraction
}

public enum WidgetSizePreset
{
    Small,
    Medium,
    Large
}

public sealed record RunningProgram(string DisplayName, string ProcessName)
{
    public override string ToString() => DisplayName;
}

public sealed record RegisteredProgramItem(string ProcessName, ProgramCategory Category)
{
    public string DisplayName => $"{ProcessName}.exe";
    public string CategoryLabel => Category == ProgramCategory.Work ? "작업" : "딴짓";
}
