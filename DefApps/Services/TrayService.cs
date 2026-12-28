using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DefApps.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _guardToggleItem;
    private readonly Icon _trayIcon;
    private IntPtr _hIcon;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action<bool>? GuardToggleRequested;
    public event Action? ExitRequested;

    public TrayService(bool initialGuardEnabled)
    {
        _trayIcon = CreateShieldIcon(out _hIcon);

        var menu = new ContextMenuStrip();

        var openItem = new ToolStripMenuItem("打开 DefApps 主界面");
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        openItem.Click += (_, _) => OpenRequested?.Invoke();

        _guardToggleItem = new ToolStripMenuItem("实时防篡改守护")
        {
            CheckOnClick = false,
            Checked = initialGuardEnabled
        };
        _guardToggleItem.Click += (_, _) => GuardToggleRequested?.Invoke(!_guardToggleItem.Checked);

        var exitItem = new ToolStripMenuItem("退出 DefApps");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(openItem);
        menu.Items.Add(_guardToggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "DefApps — 默认应用防护",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke();
    }

    public void UpdateGuardState(bool enabled)
    {
        if (_disposed) return;
        _guardToggleItem.Checked = enabled;
        _notifyIcon.Text = enabled
            ? "DefApps — 实时防护运行中"
            : "DefApps — 防护已暂停";
    }

    public void ShowNotification(string title, string message, bool isWarning = false)
    {
        if (_disposed) return;
        _notifyIcon.ShowBalloonTip(
            5000,
            title,
            message,
            isWarning ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    private static Icon CreateShieldIcon(out IntPtr hIcon)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var path = new GraphicsPath();
            path.AddLine(16, 2, 28, 7);
            path.AddLine(28, 7, 27, 17);
            path.AddBezier(27, 17, 26, 24, 21, 28, 16, 30);
            path.AddBezier(16, 30, 11, 28, 6, 24, 5, 17);
            path.AddLine(5, 17, 4, 7);
            path.CloseFigure();

            using var fillBrush = new LinearGradientBrush(
                new Rectangle(0, 0, 32, 32),
                Color.FromArgb(255, 0, 120, 212),
                Color.FromArgb(255, 14, 122, 13),
                LinearGradientMode.ForwardDiagonal);
            g.FillPath(fillBrush, path);

            using var pen = new Pen(Color.White, 2.5f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(pen, new[] { new Point(10, 16), new Point(14, 20), new Point(22, 12) });
        }

        hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
        if (_hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }
    }
}
