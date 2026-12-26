using System;
using System.Drawing;
using System.Windows.Forms;

namespace AntigravityQuotaTracker
{
    public sealed class TrayManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _statusItem;
        private readonly Icon _trayIcon;

        public event Action? RefreshRequested;
        public event Action? ResetPositionRequested;
        public event Action? ExitRequested;

        public TrayManager()
        {
            _menu = new ContextMenuStrip();

            _statusItem = new ToolStripMenuItem("Loading Antigravity limits…") { Enabled = false };
            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new ToolStripSeparator());

            var refreshItem = new ToolStripMenuItem("Refresh now");
            refreshItem.Click += (_, _) => RefreshRequested?.Invoke();
            _menu.Items.Add(refreshItem);

            var resetItem = new ToolStripMenuItem("Reset position");
            resetItem.Click += (_, _) => ResetPositionRequested?.Invoke();
            _menu.Items.Add(resetItem);

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => ExitRequested?.Invoke();
            _menu.Items.Add(exitItem);

            _trayIcon = IconRenderer.CreateAppTrayIcon(64);

            _notifyIcon = new NotifyIcon
            {
                Icon = _trayIcon,
                Text = "Antigravity Quota Tracker • Loading…",
                ContextMenuStrip = _menu,
                Visible = true
            };
        }

        public void ShowContextMenuAtCursor()
        {
            _menu.Show(Cursor.Position);
        }

        public void UpdateQuota(QuotaSnapshot snapshot, QuotaGroup? activeGroup)
        {
            if (!snapshot.IsSuccess || activeGroup == null)
            {
                _statusItem.Text = snapshot.Error ?? "No data available";
                SetNotifyText("Antigravity Quota Tracker • Read error");
                return;
            }

            string wText = activeGroup.Weekly != null ? $"{activeGroup.Weekly.RemainingPercent}%" : "--";
            string fText = activeGroup.FiveHour != null ? $"{activeGroup.FiveHour.RemainingPercent}%" : "--";

            _statusItem.Text = $"{activeGroup.Name}: 7D {wText} | 5H {fText}";
            SetNotifyText($"Antigravity Quota Tracker\n{activeGroup.Name}\n7D: {wText}  |  5H: {fText} remaining");
        }

        private void SetNotifyText(string text)
        {
            _notifyIcon.Text = text.Length <= 127 ? text : text.Substring(0, 126) + "…";
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _trayIcon.Dispose();
            _menu.Dispose();
        }
    }
}
