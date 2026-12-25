using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AntigravityQuotaTracker
{
    public sealed class TrayManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly AppSettings _settings;

        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _groupMenu;
        private readonly ToolStripMenuItem _showUsedItem;
        private readonly ToolStripMenuItem _showWidgetsItem;
        private readonly ToolStripMenuItem _dockItem;
        private readonly ToolStripMenuItem _compactItem;
        private readonly ToolStripMenuItem _clickThroughItem;
        private readonly ToolStripMenuItem _autoStartItem;

        private Icon? _currentIcon;
        private int _lastIconDisplayPct = -1;
        private int _lastIconRemainingPct = -1;

        public event Action? RefreshRequested;
        public event Action<string>? GroupSelected;
        public event Action<bool>? DisplayModeChanged;
        public event Action<bool>? WidgetsVisibilityChanged;
        public event Action<bool>? DockToTaskbarChanged;
        public event Action<bool>? CompactModeChanged;
        public event Action<bool>? ClickThroughChanged;
        public event Action? ExitRequested;

        public TrayManager(AppSettings settings)
        {
            _settings = settings;
            _menu = new ContextMenuStrip();

            _statusItem = new ToolStripMenuItem("Laadin Antigravity limiite…") { Enabled = false };
            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new ToolStripSeparator());

            var refreshItem = new ToolStripMenuItem("Uuenda kohe");
            refreshItem.Click += (_, _) => RefreshRequested?.Invoke();
            _menu.Items.Add(refreshItem);

            _groupMenu = new ToolStripMenuItem("Mudeligrupp");
            _menu.Items.Add(_groupMenu);

            _menu.Items.Add(new ToolStripSeparator());

            _showUsedItem = new ToolStripMenuItem("Näita kasutatud % (mitte alles %)")
            {
                CheckOnClick = true,
                Checked = _settings.ShowUsedPercent
            };
            _showUsedItem.CheckedChanged += (_, _) => DisplayModeChanged?.Invoke(_showUsedItem.Checked);
            _menu.Items.Add(_showUsedItem);

            _showWidgetsItem = new ToolStripMenuItem("Näita taskbar-vidinaid (7D + 5H)")
            {
                CheckOnClick = true,
                Checked = _settings.ShowWidgets
            };
            _showWidgetsItem.CheckedChanged += (_, _) => WidgetsVisibilityChanged?.Invoke(_showWidgetsItem.Checked);
            _menu.Items.Add(_showWidgetsItem);

            _dockItem = new ToolStripMenuItem("Dokitud taskbarile (automaatne asukoht)")
            {
                CheckOnClick = true,
                Checked = _settings.DockToTaskbar
            };
            _dockItem.CheckedChanged += (_, _) => DockToTaskbarChanged?.Invoke(_dockItem.Checked);
            _menu.Items.Add(_dockItem);

            _compactItem = new ToolStripMenuItem("Kompaktne suurus")
            {
                CheckOnClick = true,
                Checked = _settings.CompactMode
            };
            _compactItem.CheckedChanged += (_, _) => CompactModeChanged?.Invoke(_compactItem.Checked);
            _menu.Items.Add(_compactItem);

            _clickThroughItem = new ToolStripMenuItem("Läbiklikitav režiim (Click-through)")
            {
                CheckOnClick = true,
                Checked = _settings.ClickThrough
            };
            _clickThroughItem.CheckedChanged += (_, _) => ClickThroughChanged?.Invoke(_clickThroughItem.Checked);
            _menu.Items.Add(_clickThroughItem);

            _menu.Items.Add(new ToolStripSeparator());

            _autoStartItem = new ToolStripMenuItem("Käivita Windowsiga")
            {
                CheckOnClick = true,
                Checked = AutoStartHelper.IsEnabled()
            };
            _autoStartItem.CheckedChanged += (_, _) => AutoStartHelper.SetEnabled(_autoStartItem.Checked);
            _menu.Items.Add(_autoStartItem);

            _menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Välju");
            exitItem.Click += (_, _) => ExitRequested?.Invoke();
            _menu.Items.Add(exitItem);

            _currentIcon = IconRenderer.CreateTrayIcon(78, 78, RingKind.FiveHour, 64);

            _notifyIcon = new NotifyIcon
            {
                Icon = _currentIcon,
                Text = "antigravity-quota-tracker • Laadin…",
                ContextMenuStrip = _menu,
                Visible = true
            };

            _notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    _showWidgetsItem.Checked = !_showWidgetsItem.Checked;
            };
        }

        public void ShowContextMenuAtCursor()
        {
            _autoStartItem.Checked = AutoStartHelper.IsEnabled();
            _menu.Show(Cursor.Position);
        }

        public void UpdateQuota(QuotaSnapshot snapshot, QuotaGroup? activeGroup)
        {
            PopulateGroups(snapshot.Groups, activeGroup?.Name);

            if (!snapshot.IsSuccess || activeGroup == null)
            {
                _statusItem.Text = snapshot.Error ?? "Andmed puuduvad";
                SetNotifyText("antigravity-quota-tracker • Viga lugemisel");
                return;
            }

            var weekly = activeGroup.Weekly;
            var fiveHour = activeGroup.FiveHour;

            string wText = weekly != null
                ? $"{(_settings.ShowUsedPercent ? weekly.UsedPercent : weekly.RemainingPercent)}%"
                : "--";
            string fText = fiveHour != null
                ? $"{(_settings.ShowUsedPercent ? fiveHour.UsedPercent : fiveHour.RemainingPercent)}%"
                : "--";

            string modeLabel = _settings.ShowUsedPercent ? "kasutatud" : "alles";
            _statusItem.Text = $"{activeGroup.Name}: 7D {wText} | 5H {fText} ({modeLabel})";

            SetNotifyText($"antigravity-quota-tracker\n{activeGroup.Name}\n7D: {wText}  |  5H: {fText} ({modeLabel})");

            var primaryBucket = fiveHour ?? weekly;
            if (primaryBucket != null)
            {
                int displayPct = _settings.ShowUsedPercent ? primaryBucket.UsedPercent : primaryBucket.RemainingPercent;
                int remainingPct = primaryBucket.RemainingPercent;

                if (displayPct != _lastIconDisplayPct || remainingPct != _lastIconRemainingPct)
                    UpdateTrayIcon(displayPct, remainingPct);
            }
        }

        private void PopulateGroups(List<QuotaGroup> groups, string? activeName)
        {
            _groupMenu.DropDownItems.Clear();

            foreach (var g in groups)
            {
                var item = new ToolStripMenuItem(g.Name)
                {
                    Checked = string.Equals(g.Name, activeName, StringComparison.OrdinalIgnoreCase)
                };
                var groupName = g.Name;
                item.Click += (_, _) => GroupSelected?.Invoke(groupName);
                _groupMenu.DropDownItems.Add(item);
            }

            _groupMenu.Enabled = groups.Count > 0;
        }

        private void UpdateTrayIcon(int displayPercent, int remainingPercent)
        {
            var newIcon = IconRenderer.CreateTrayIcon(displayPercent, remainingPercent, RingKind.FiveHour, 64);
            var oldIcon = _currentIcon;
            _currentIcon = newIcon;
            _notifyIcon.Icon = newIcon;
            oldIcon?.Dispose();

            _lastIconDisplayPct = displayPercent;
            _lastIconRemainingPct = remainingPercent;
        }

        private void SetNotifyText(string text)
        {
            _notifyIcon.Text = text.Length <= 127 ? text : text.Substring(0, 126) + "…";
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _currentIcon?.Dispose();
            _menu.Dispose();
        }
    }
}
