using System.Windows;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Authenticator.App;

/// <summary>Notification-area icon: click to show/hide, right-click for quick code copy and app actions.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly MainWindow _window;
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _copyMenu;
    private readonly Forms.ToolStripMenuItem _startupItem;
    private bool _hintShown;

    public TrayIcon(MainWindow window, Action exit)
    {
        _window = window;

        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream;
        var icon = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);

        _copyMenu = new Forms.ToolStripMenuItem("Copy code");
        _startupItem = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        _startupItem.Click += (_, _) => ToggleStartup();

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem("Open Authenticator", null, (_, _) => _window.ShowFromTray()) { Font = new Drawing.Font(menu.Font, Drawing.FontStyle.Bold) });
        menu.Items.Add(_copyMenu);
        menu.Items.Add(new Forms.ToolStripMenuItem("Scan screen for QR code", null, (_, _) => _window.ScanFromTray()));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_startupItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Exit", null, (_, _) => exit()));
        menu.Opening += (_, _) => RefreshMenu();

        _icon = new Forms.NotifyIcon
        {
            Icon = icon,
            Text = "Authenticator",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) _window.ShowFromTray();
        };
    }

    private void RefreshMenu()
    {
        _startupItem.Checked = StartupRegistration.IsEnabled;

        _copyMenu.DropDownItems.Clear();
        var accounts = _window.Accounts.OrderBy(a => a.Title).ThenBy(a => a.Subtitle).ToList();
        if (accounts.Count == 0)
        {
            _copyMenu.DropDownItems.Add(new Forms.ToolStripMenuItem("No accounts yet") { Enabled = false });
            return;
        }
        foreach (var account in accounts)
        {
            var label = account.Subtitle.Length > 0 ? $"{account.Title} ({account.Subtitle})" : account.Title;
            var item = account; // capture
            _copyMenu.DropDownItems.Add(new Forms.ToolStripMenuItem(label.Replace("&", "&&"), null, (_, _) => _window.CopyCode(item)));
        }
    }

    private void ToggleStartup()
    {
        try
        {
            StartupRegistration.Set(_startupItem.Checked);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            _startupItem.Checked = !_startupItem.Checked;
            MessageBox.Show("Couldn't change the startup setting: " + ex.Message, "Authenticator", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Shows the "still running" balloon the first time the window is hidden.</summary>
    public void ShowHiddenHint()
    {
        if (_hintShown) return;
        _hintShown = true;
        _icon.ShowBalloonTip(3000, "Authenticator is still running",
            "Click the tray icon to open it, or right-click to copy a code. Use Exit in that menu to quit.", Forms.ToolTipIcon.None);
    }

    public void Notify(string text) => _icon.ShowBalloonTip(2000, "Authenticator", text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
