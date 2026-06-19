using System.Drawing;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace DrawingTime.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ToolStripMenuItem _timeMenuItem;
    private readonly Icon _icon;

    public TrayIconService(Action openDetails, Action showWidget, Action exitApplication)
    {
        _icon = CreateApplicationIcon();
        _timeMenuItem = new Forms.ToolStripMenuItem("오늘 00:00")
        {
            Enabled = false
        };

        var contextMenu = new Forms.ContextMenuStrip();
        contextMenu.Items.Add(_timeMenuItem);
        contextMenu.Items.Add(new Forms.ToolStripSeparator());
        contextMenu.Items.Add("시간 확인", null, (_, _) => openDetails());
        contextMenu.Items.Add("위젯 보이기", null, (_, _) => showWidget());
        contextMenu.Items.Add(new Forms.ToolStripSeparator());
        contextMenu.Items.Add("DrawingTime 종료", null, (_, _) => exitApplication());

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "DrawingTime",
            ContextMenuStrip = contextMenu,
            Visible = true
        };
        _notifyIcon.MouseClick += (_, eventArgs) =>
        {
            if (eventArgs.Button == Forms.MouseButtons.Left)
            {
                openDetails();
            }
        };
    }

    public void UpdateTime(double seconds, bool isCounting)
    {
        var time = MainWindow.FormatDuration(seconds);
        _timeMenuItem.Text = $"오늘 {time}";
        _notifyIcon.Text = isCounting
            ? $"DrawingTime · 측정 중 · {time}"
            : $"DrawingTime · 오늘 {time}";
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }

    private static Icon CreatePlaceholderIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            using var outerBrush = new SolidBrush(Color.FromArgb(255, 242, 140, 95));
            using var innerBrush = new SolidBrush(Color.FromArgb(255, 255, 253, 252));
            graphics.FillRectangle(outerBrush, 3, 3, 26, 26);
            graphics.FillRectangle(innerBrush, 7, 7, 18, 18);
        }

        var iconHandle = bitmap.GetHicon();
        try
        {
            using var temporaryIcon = Icon.FromHandle(iconHandle);
            return (Icon)temporaryIcon.Clone();
        }
        finally
        {
            DestroyIcon(iconHandle);
        }
    }

    private static Icon CreateApplicationIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/icon.ico", UriKind.Absolute));
            if (resource is null)
            {
                return CreatePlaceholderIcon();
            }

            using (resource.Stream)
            using (var icon = new Icon(resource.Stream))
            {
                return (Icon)icon.Clone();
            }
        }
        catch (Exception)
        {
            return CreatePlaceholderIcon();
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
