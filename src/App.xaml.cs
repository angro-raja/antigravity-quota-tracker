using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace AntigravityQuotaTracker
{
    public partial class App : Application
    {
        private Mutex? _singleInstanceMutex;
        private AppSettings _settings = null!;
        private QuotaService _quotaService = null!;
        private RingWidgetWindow _weeklyWindow = null!;
        private RingWidgetWindow _fiveHourWindow = null!;
        private TrayManager _trayManager = null!;
        private DispatcherTimer _pollTimer = null!;
        private DispatcherTimer _topmostTimer = null!;
        private QuotaSnapshot? _lastSnapshot;
        private bool _isRefreshing;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            DispatcherUnhandledException += (_, ex) =>
            {
                LogError(ex.Exception);
                ex.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            {
                if (ex.ExceptionObject is Exception err)
                    LogError(err);
            };

            // CLI helper to generate multi-size round logo .ico
            if (e.Args.Length >= 2 && string.Equals(e.Args[0], "--generate-icon", StringComparison.OrdinalIgnoreCase))
            {
                var targetPath = Path.GetFullPath(e.Args[1]);
                int pct = 78;
                if (e.Args.Length >= 3 && int.TryParse(e.Args[2], out var parsedPct))
                    pct = parsedPct;

                IconRenderer.SaveMultiSizeIco(targetPath, pct, pct);
                Shutdown(0);
                return;
            }

            _singleInstanceMutex = new Mutex(initiallyOwned: true, "antigravity-quota-tracker_SingleInstance", out bool isNewInstance);
            if (!isNewInstance)
            {
                Shutdown(0);
                return;
            }

            _settings = AppSettings.Load();
            _quotaService = new QuotaService();

            _weeklyWindow = new RingWidgetWindow(RingKind.Weekly, _settings);
            _fiveHourWindow = new RingWidgetWindow(RingKind.FiveHour, _settings);
            _trayManager = new TrayManager(_settings);

            WireEvents();

            if (_settings.ShowWidgets)
            {
                _weeklyWindow.Show();
                _fiveHourWindow.Show();
                ApplyPositions();
                _weeklyWindow.EnsureTopmost();
                _fiveHourWindow.EnsureTopmost();
            }

            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Max(15, _settings.PollIntervalSeconds))
            };
            _pollTimer.Tick += async (_, _) => await RefreshQuotaAsync();
            _pollTimer.Start();

            // Fast lightweight Z-order guard: only re-asserts topmost when the taskbar jumps above us
            // (eliminates flicker when clicking apps on the startbar/taskbar)
            _topmostTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            int tickCount = 0;
            _topmostTimer.Tick += (_, _) =>
            {
                if (!_settings.ShowWidgets) return;

                tickCount++;
                // Check taskbar position occasionally (every ~2s) without unnecessary repaints
                if (_settings.DockToTaskbar && tickCount % 16 == 0)
                    ApplyPositions();

                if (_weeklyWindow.IsBehindTaskbar())
                    _weeklyWindow.EnsureTopmost();

                if (_fiveHourWindow.IsBehindTaskbar())
                    _fiveHourWindow.EnsureTopmost();
            };
            _topmostTimer.Start();

            _ = RefreshQuotaAsync();
        }

        private void WireEvents()
        {
            _weeklyWindow.ContextMenuRequested += () => _trayManager.ShowContextMenuAtCursor();
            _fiveHourWindow.ContextMenuRequested += () => _trayManager.ShowContextMenuAtCursor();

            _weeklyWindow.RefreshRequested += async () => await RefreshQuotaAsync();
            _fiveHourWindow.RefreshRequested += async () => await RefreshQuotaAsync();

            _weeklyWindow.CustomPositionChanged += (x, y) =>
            {
                _settings.DockToTaskbar = false;
                _settings.CustomWeeklyLeft = x;
                _settings.CustomWeeklyTop = y;
                _settings.Save();
            };

            _fiveHourWindow.CustomPositionChanged += (x, y) =>
            {
                _settings.DockToTaskbar = false;
                _settings.CustomFiveHourLeft = x;
                _settings.CustomFiveHourTop = y;
                _settings.Save();
            };

            _trayManager.RefreshRequested += async () => await RefreshQuotaAsync();

            _trayManager.GroupSelected += name =>
            {
                _settings.SelectedGroupName = name;
                _settings.Save();
                ApplyLatestSnapshot();
            };

            _trayManager.DisplayModeChanged += showUsed =>
            {
                _settings.ShowUsedPercent = showUsed;
                _settings.Save();
                ApplyLatestSnapshot();
            };

            _trayManager.WidgetsVisibilityChanged += visible =>
            {
                _settings.ShowWidgets = visible;
                _settings.Save();
                if (visible)
                {
                    _weeklyWindow.Show();
                    _fiveHourWindow.Show();
                    ApplyPositions();
                    _weeklyWindow.EnsureTopmost();
                    _fiveHourWindow.EnsureTopmost();
                }
                else
                {
                    _weeklyWindow.Hide();
                    _fiveHourWindow.Hide();
                }
            };

            _trayManager.DockToTaskbarChanged += dock =>
            {
                _settings.DockToTaskbar = dock;
                _settings.Save();
                if (dock) ApplyPositions();
            };

            _trayManager.CompactModeChanged += compact =>
            {
                _settings.CompactMode = compact;
                _settings.Save();
                _weeklyWindow.ApplySizeMode();
                _fiveHourWindow.ApplySizeMode();
                ApplyPositions();
                ApplyLatestSnapshot();
            };

            _trayManager.ClickThroughChanged += clickThrough =>
            {
                _settings.ClickThrough = clickThrough;
                _settings.Save();
                _weeklyWindow.ApplyWindowStyles();
                _fiveHourWindow.ApplyWindowStyles();
            };

            _trayManager.ExitRequested += ShutdownApp;
        }

        private void ApplyPositions()
        {
            if (_settings.DockToTaskbar)
            {
                var (scaleX, scaleY) = _weeklyWindow.GetDpiScale();
                var (weeklyPos, fiveHourPos) = TaskbarHelper.GetDockedPositions(
                    _weeklyWindow.WidgetSizeDip,
                    _settings.TopOffset,
                    _settings.IconGap,
                    scaleX,
                    scaleY);

                if (Math.Abs(_weeklyWindow.Left - weeklyPos.X) > 0.5 || Math.Abs(_weeklyWindow.Top - weeklyPos.Y) > 0.5)
                {
                    _weeklyWindow.Left = weeklyPos.X;
                    _weeklyWindow.Top = weeklyPos.Y;
                }

                if (Math.Abs(_fiveHourWindow.Left - fiveHourPos.X) > 0.5 || Math.Abs(_fiveHourWindow.Top - fiveHourPos.Y) > 0.5)
                {
                    _fiveHourWindow.Left = fiveHourPos.X;
                    _fiveHourWindow.Top = fiveHourPos.Y;
                }
            }
            else
            {
                _weeklyWindow.Left = _settings.CustomWeeklyLeft;
                _weeklyWindow.Top = _settings.CustomWeeklyTop;
                _fiveHourWindow.Left = _settings.CustomFiveHourLeft;
                _fiveHourWindow.Top = _settings.CustomFiveHourTop;
            }
        }

        private async Task RefreshQuotaAsync()
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            try
            {
                var snapshot = await _quotaService.FetchAsync();
                _lastSnapshot = snapshot;
                ApplyLatestSnapshot();
            }
            catch (Exception ex)
            {
                LogError(ex);
            }
            finally
            {
                _isRefreshing = false;
            }
        }

        private void ApplyLatestSnapshot()
        {
            if (_lastSnapshot == null) return;

            var activeGroup = _lastSnapshot.Groups.FirstOrDefault(g =>
                string.Equals(g.Name, _settings.SelectedGroupName, StringComparison.OrdinalIgnoreCase))
                ?? _lastSnapshot.Groups.FirstOrDefault();

            _weeklyWindow.UpdateBucket(activeGroup?.Weekly, activeGroup, _lastSnapshot);
            _fiveHourWindow.UpdateBucket(activeGroup?.FiveHour, activeGroup, _lastSnapshot);
            _trayManager.UpdateQuota(_lastSnapshot, activeGroup);
        }

        private static void LogError(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.AppDataDir);
                var logPath = Path.Combine(AppSettings.AppDataDir, "error.log");
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
            catch { }
        }

        private void ShutdownApp()
        {
            _pollTimer?.Stop();
            _topmostTimer?.Stop();
            _trayManager?.Dispose();
            _weeklyWindow?.Close();
            _fiveHourWindow?.Close();
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
            Shutdown(0);
        }
    }
}
