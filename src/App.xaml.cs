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
        private const string DefaultGroupName = "Gemini Models";
        private const int PollIntervalSeconds = 60;

        private Mutex? _singleInstanceMutex;
        private AppSettings _settings = null!;
        private QuotaService _quotaService = null!;
        private RingWidgetWindow _weeklyWindow = null!;
        private RingWidgetWindow _fiveHourWindow = null!;
        private TrayManager _trayManager = null!;
        private DispatcherTimer _pollTimer = null!;
        private DispatcherTimer _topmostTimer = null!;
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

            if (e.Args.Length >= 2 && string.Equals(e.Args[0], "--generate-icon", StringComparison.OrdinalIgnoreCase))
            {
                var targetPath = Path.GetFullPath(e.Args[1]);
                IconRenderer.SaveMultiSizeIco(targetPath);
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
            _weeklyWindow = new RingWidgetWindow(RingKind.Weekly, _settings.LayoutMode, _settings.LockIcons);
            _fiveHourWindow = new RingWidgetWindow(RingKind.FiveHour, _settings.LayoutMode, _settings.LockIcons);
            _trayManager = new TrayManager(_settings.LayoutMode, _settings.UseCustomPosition, _settings.LockIcons);

            _weeklyWindow.ContextMenuRequested += () => _trayManager.ShowContextMenuAtCursor();
            _fiveHourWindow.ContextMenuRequested += () => _trayManager.ShowContextMenuAtCursor();
            _weeklyWindow.RefreshRequested += async () => await RefreshQuotaAsync();
            _fiveHourWindow.RefreshRequested += async () => await RefreshQuotaAsync();
            _weeklyWindow.WindowDragged += OnWindowDragged;
            _fiveHourWindow.WindowDragged += OnWindowDragged;
            _weeklyWindow.DragCompleted += OnDragCompleted;
            _fiveHourWindow.DragCompleted += OnDragCompleted;

            _trayManager.RefreshRequested += async () => await RefreshQuotaAsync();
            _trayManager.LockToggled += OnLockToggled;
            _trayManager.LayoutChangeRequested += OnLayoutChangeRequested;
            _trayManager.ResetPositionRequested += OnResetPositionRequested;
            _trayManager.ExitRequested += ShutdownApp;

            _weeklyWindow.Show();
            _fiveHourWindow.Show();
            ApplyPositions();
            _weeklyWindow.EnsureTopmost();
            _fiveHourWindow.EnsureTopmost();

            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(PollIntervalSeconds)
            };
            _pollTimer.Tick += async (_, _) => await RefreshQuotaAsync();
            _pollTimer.Start();

            int tickCount = 0;
            _topmostTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _topmostTimer.Tick += (_, _) =>
            {
                if (_weeklyWindow.IsDragging || _fiveHourWindow.IsDragging)
                    return;

                tickCount++;
                if (tickCount % 8 == 0 && !_settings.UseCustomPosition)
                    ApplyPositions();

                if (_weeklyWindow.IsBehindTaskbar())
                    _weeklyWindow.EnsureTopmost();

                if (_fiveHourWindow.IsBehindTaskbar())
                    _fiveHourWindow.EnsureTopmost();
            };
            _topmostTimer.Start();

            _ = RefreshQuotaAsync();
        }

        private void OnWindowDragged(RingKind kind, double newLeft, double newTop)
        {
            var anchor = TaskbarHelper.GetWeeklyAnchorFromDraggedKind(kind, new Point(newLeft, newTop), _settings.LayoutMode);
            anchor = TaskbarHelper.ClampWeeklyAnchorToScreen(anchor, _settings.LayoutMode);
            var (weeklyPos, fiveHourPos) = TaskbarHelper.GetPairFromWeeklyAnchor(anchor, _settings.LayoutMode);

            _settings.UseCustomPosition = true;
            _settings.CustomX = weeklyPos.X;
            _settings.CustomY = weeklyPos.Y;

            SetWindowCoordinates(weeklyPos, fiveHourPos);
        }

        private void OnDragCompleted()
        {
            _settings.Save();
            _trayManager.UpdateSettingsState(_settings.LayoutMode, _settings.UseCustomPosition, _settings.LockIcons);
        }

        private void OnLockToggled()
        {
            _settings.LockIcons = !_settings.LockIcons;
            _weeklyWindow.SetLocked(_settings.LockIcons);
            _fiveHourWindow.SetLocked(_settings.LockIcons);
            _settings.Save();
            _trayManager.UpdateSettingsState(_settings.LayoutMode, _settings.UseCustomPosition, _settings.LockIcons);
        }

        private void OnLayoutChangeRequested(RingLayoutMode newMode)
        {
            var oldMode = _settings.LayoutMode;
            _settings.LayoutMode = newMode;
            _weeklyWindow.SetLayoutMode(newMode);
            _fiveHourWindow.SetLayoutMode(newMode);

            if (_settings.UseCustomPosition && oldMode != newMode)
            {
                double oldW = oldMode == RingLayoutMode.SideBySide
                    ? (TaskbarHelper.SideBySideSizeDip * 2.0 + TaskbarHelper.SideBySideGapDip)
                    : TaskbarHelper.StackedSizeDip;
                double oldH = oldMode == RingLayoutMode.SideBySide
                    ? TaskbarHelper.SideBySideSizeDip
                    : (TaskbarHelper.StackedSizeDip * 2.0 + TaskbarHelper.StackedGapDip);

                double newW = newMode == RingLayoutMode.SideBySide
                    ? (TaskbarHelper.SideBySideSizeDip * 2.0 + TaskbarHelper.SideBySideGapDip)
                    : TaskbarHelper.StackedSizeDip;
                double newH = newMode == RingLayoutMode.SideBySide
                    ? TaskbarHelper.SideBySideSizeDip
                    : (TaskbarHelper.StackedSizeDip * 2.0 + TaskbarHelper.StackedGapDip);

                double adjustedX = _settings.CustomX + (oldW - newW) / 2.0;
                double adjustedY = _settings.CustomY + (oldH - newH);

                var clamped = TaskbarHelper.ClampWeeklyAnchorToScreen(
                    new Point(adjustedX, adjustedY),
                    newMode);
                _settings.CustomX = clamped.X;
                _settings.CustomY = clamped.Y;
            }

            _settings.Save();
            ApplyPositions();
            _trayManager.UpdateSettingsState(_settings.LayoutMode, _settings.UseCustomPosition, _settings.LockIcons);
        }

        private void OnResetPositionRequested()
        {
            _settings.UseCustomPosition = false;
            _settings.Save();
            ApplyPositions();
            _trayManager.UpdateSettingsState(_settings.LayoutMode, _settings.UseCustomPosition, _settings.LockIcons);
        }

        private void ApplyPositions()
        {
            Point weeklyPos;
            Point fiveHourPos;

            if (_settings.UseCustomPosition)
            {
                var clamped = TaskbarHelper.ClampWeeklyAnchorToScreen(
                    new Point(_settings.CustomX, _settings.CustomY),
                    _settings.LayoutMode);
                (weeklyPos, fiveHourPos) = TaskbarHelper.GetPairFromWeeklyAnchor(clamped, _settings.LayoutMode);
            }
            else
            {
                var (scaleX, scaleY) = _weeklyWindow.GetDpiScale();
                (weeklyPos, fiveHourPos) = TaskbarHelper.GetDockedPositions(
                    _settings.LayoutMode,
                    scaleX,
                    scaleY);
            }

            SetWindowCoordinates(weeklyPos, fiveHourPos);
        }

        private void SetWindowCoordinates(Point weeklyPos, Point fiveHourPos)
        {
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

        private async Task RefreshQuotaAsync()
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            try
            {
                var snapshot = await _quotaService.FetchAsync();
                var activeGroup = snapshot.Groups.FirstOrDefault(g =>
                    string.Equals(g.Name, DefaultGroupName, StringComparison.OrdinalIgnoreCase))
                    ?? snapshot.Groups.FirstOrDefault();

                _weeklyWindow.UpdateBucket(activeGroup?.Weekly, activeGroup, snapshot);
                _fiveHourWindow.UpdateBucket(activeGroup?.FiveHour, activeGroup, snapshot);
                _trayManager.UpdateQuota(snapshot, activeGroup);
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

        private static void LogError(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.AppDataDir);
                var logPath = Path.Combine(AppPaths.AppDataDir, "error.log");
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
