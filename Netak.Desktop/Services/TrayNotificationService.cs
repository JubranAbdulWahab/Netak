using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Netak.Desktop.Services;

public sealed class TrayNotificationService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;

    public event Action? ToggleWindowRequested;
    public event Action? ExitRequested;

    public TrayNotificationService()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("ظپطھط­ ظ†طھظƒ - Netak", null, (_, _) => ToggleWindowRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ط®ط±ظˆط¬ ظ†ظ‡ط§ط¦ظٹ", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "ظ†طھظƒ - ظ…طھط§ط¨ط¹ط© ط§ط³طھظ‡ظ„ط§ظƒ ط§ظ„ط¥ظ†طھط±ظ†طھ",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleWindowRequested?.Invoke();
            }
        };
    }

    public void UpdateTooltip(string remainingText, string speedText)
    {
        string text = $"ظ†طھظƒ | ظ…طھط¨ظ‚ظٹ: {remainingText} | {speedText}";
        _notifyIcon.Text = text.Length > 63 ? text[..63] : text;
    }

    public void ShowNotification(string title, string message, bool isWarning = true)
    {
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = message;
        _notifyIcon.BalloonTipIcon = isWarning ? ToolTipIcon.Warning : ToolTipIcon.Info;
        _notifyIcon.ShowBalloonTip(5000);
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "netak.ico");
            if (File.Exists(iconPath))
                return new Icon(iconPath);

            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
                return Icon.ExtractAssociatedIcon(Environment.ProcessPath) ?? SystemIcons.Shield;
        }
        catch { }

        return SystemIcons.Shield;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}