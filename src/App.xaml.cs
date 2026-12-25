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
        private const double TopOffsetDip = 10.0;
        private const double IconGapDip = 8.0;

        private Mutex? _singleInstanceMutex;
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

            _quotaService = new QuotaService();
            _weeklyWindow = new RingWidgetWindow(RingKind.Weekly);
            _fiveHourWindow = new RingWidgetWindow(RingKind.FiveHour);
            _trayManager = new TrayManager();

            _weeklyWindow.ContextMenuRequested += () => _trayManager.ShowContextMenuAtCursor();
            _fiveHourWindow.ContextMenuRequested += () => _trayManager.ShowContextMenuAtCursor();
            _weeklyWindow.RefreshRequested += async () => await RefreshQuotaAsync();
            _fiveHourWindow.RefreshRequested += async () => await RefreshQuotaAsync();
            _trayManager.RefreshRequested += async () => await RefreshQuotaAsync();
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
                Interval = TimeSpan.FromMilliseconds(120)
            };
            _topmostTimer.Tick += (_, _) =>
            {
                tickCount++;
                if (tickCount % 16 == 0)
                    ApplyPositions();

                if (_weeklyWindow.IsBehindTaskbar())
                    _weeklyWindow.EnsureTopmost();

                if (_fiveHourWindow.IsBehindTaskbar())
                    _fiveHourWindow.EnsureTopmost();
            };
            _topmostTimer.Start();

            _ = RefreshQuotaAsync();
        }

        private void ApplyPositions()
        {
            var (scaleX, scaleY) = _weeklyWindow.GetDpiScale();
            var (weeklyPos, fiveHourPos) = TaskbarHelper.GetDockedPositions(
                RingWidgetWindow.SizeDip,
                TopOffsetDip,
                IconGapDip,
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
