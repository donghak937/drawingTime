using System.Diagnostics;
using System.Runtime.InteropServices;
using DrawingTime.Models;

namespace DrawingTime.Services;

public sealed class WindowsActivityService
{
    public const uint IdleThresholdMilliseconds = 60_000;
    public const uint AwayThresholdMilliseconds = 300_000;

    public ActivitySnapshot GetSnapshot(
        IReadOnlyCollection<string> workPrograms,
        IReadOnlyCollection<string> distractionPrograms)
    {
        var processName = GetForegroundProcessName();
        var idleMilliseconds = GetMillisecondsSinceLastInput();
        var isWorkProgram = processName is not null && workPrograms.Contains(
            processName,
            StringComparer.OrdinalIgnoreCase);
        var isDistractionProgram = processName is not null && distractionPrograms.Contains(
            processName,
            StringComparer.OrdinalIgnoreCase);

        var state = idleMilliseconds >= AwayThresholdMilliseconds
            ? ActivityState.Away
            : idleMilliseconds >= IdleThresholdMilliseconds
                ? ActivityState.Idle
                : isWorkProgram
                    ? ActivityState.Work
                    : ActivityState.Distraction;

        return new ActivitySnapshot(
            processName,
            state,
            idleMilliseconds,
            isWorkProgram,
            isDistractionProgram);
    }

    public IReadOnlyList<RunningProgram> GetVisiblePrograms()
    {
        var programs = new List<RunningProgram>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(process.MainWindowTitle))
                {
                    continue;
                }

                var processName = NormalizeProcessName(process.ProcessName);
                if (processName.Equals("DrawingTime", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                programs.Add(new RunningProgram(
                    $"{process.MainWindowTitle}  ·  {processName}.exe",
                    processName));
            }
            catch (InvalidOperationException)
            {
                // The process may exit while the list is being built.
            }
            finally
            {
                process.Dispose();
            }
        }

        return programs
            .GroupBy(program => program.ProcessName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(program => program.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string? GetForegroundProcessName()
    {
        var windowHandle = GetForegroundWindow();
        if (windowHandle == IntPtr.Zero)
        {
            return null;
        }

        GetWindowThreadProcessId(windowHandle, out var processId);
        if (processId == 0)
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            return NormalizeProcessName(process.ProcessName);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static uint GetMillisecondsSinceLastInput()
    {
        var info = new LastInputInfo
        {
            Size = (uint)Marshal.SizeOf<LastInputInfo>()
        };

        if (!GetLastInputInfo(ref info))
        {
            return uint.MaxValue;
        }

        return unchecked((uint)Environment.TickCount - info.Time);
    }

    private static string NormalizeProcessName(string processName) =>
        processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr windowHandle, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);
}

public sealed record ActivitySnapshot(
    string? ForegroundProcessName,
    ActivityState State,
    uint IdleMilliseconds,
    bool IsWorkProgram,
    bool IsDistractionProgram)
{
    public bool IsCounting => State == ActivityState.Work;
    public bool IsGracePeriod { get; init; }
    public double GraceSecondsRemaining { get; init; }
}
