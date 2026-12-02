using System.Drawing;
using System.Windows.Forms;
using Targem.Core;
using WpfApplication = System.Windows.Application;

namespace Targem.UI;

/// <summary>Notification-area icon with the app menu (WinForms NotifyIcon on the WPF dispatcher).</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;

    public TrayIcon(Action translateClipboard, Action openSettings, Action exit)
    {
        var menu = new ContextMenuStrip { RightToLeft = RightToLeft.Yes, ShowImageMargin = false };
        menu.Items.Add("תרגום תוכן הלוח", null, (_, _) => translateClipboard());
        menu.Items.Add("הגדרות…", null, (_, _) => openSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("יציאה", null, (_, _) => exit());

        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "תרגם",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) openSettings(); };
    }

    public void SetTooltip(string text) => _icon.Text = text.Length > 63 ? text[..63] : text;

    public void ShowBalloon(string title, string text, bool warning = false) =>
        _icon.ShowBalloonTip(6000, title, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);

    private static Icon LoadIcon()
    {
        try
        {
            var info = WpfApplication.GetResourceStream(new Uri("pack://application:,,,/Assets/targem.ico"));
            if (info is not null)
            {
                using var stream = info.Stream;
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Loading tray icon failed", ex);
        }
        return SystemIcons.Application;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
