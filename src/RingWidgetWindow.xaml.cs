using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AntigravityQuotaTracker
{
    public partial class RingWidgetWindow : Window
    {
        private const double DragThresholdDip = 4.0;

        private const int GWL_EXSTYLE = -20;
        private const long WS_EX_TOOLWINDOW = 0x00000080L;
        private const long WS_EX_NOACTIVATE = 0x08000000L;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint GW_HWNDPREV = 3;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        private readonly RingKind _kind;
        private HwndSource? _hwndSource;
        private double _sizeDip = TaskbarHelper.StackedSizeDip;
        private double _ringMargin = 4.0;
        private double _ringStroke = 2.8;

        private bool _isLocked = true;
        private bool _isMouseDown;
        private bool _isDragging;
        private POINT _mouseDownCursorPx;
        private Point _dragStartWindowDip;

        private QuotaBucket? _lastBucket;
        private QuotaGroup? _lastGroup;
        private QuotaSnapshot? _lastSnapshot;

        public bool IsDragging => _isDragging;

        public event Action? ContextMenuRequested;
        public event Action? RefreshRequested;
        public event Action<RingKind, double, double>? WindowDragged;
        public event Action? DragCompleted;

        public RingWidgetWindow(RingKind kind, RingLayoutMode initialLayout, bool initialLocked)
        {
            _kind = kind;
            _isLocked = initialLocked;
            InitializeComponent();

            Title = kind == RingKind.Weekly ? "AQT 7D" : "AQT 5H";
            KindLabel.Text = kind == RingKind.Weekly ? "7D" : "5H";

            SetLayoutMode(initialLayout);

            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    long exStyle = GetWindowLongPtrSafe(hwnd, GWL_EXSTYLE).ToInt64();
                    exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                    SetWindowLongPtrSafe(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

                    _hwndSource = HwndSource.FromHwnd(hwnd);
                    _hwndSource?.AddHook(WndProc);
                }
                EnsureTopmost();
            };

            Closed += (_, _) => _hwndSource?.RemoveHook(WndProc);
        }

        private static IntPtr GetWindowLongPtrSafe(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        private static IntPtr SetWindowLongPtrSafe(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            return IntPtr.Size == 8
                ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
                : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        public void SetLocked(bool isLocked)
        {
            _isLocked = isLocked;
            _isMouseDown = false;
            _isDragging = false;
            RootGrid.Cursor = Cursors.Hand;
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }

            if (_lastSnapshot != null)
            {
                UpdateBucket(_lastBucket, _lastGroup, _lastSnapshot);
            }
        }

        public void SetLayoutMode(RingLayoutMode mode)
        {
            if (mode == RingLayoutMode.SideBySide)
            {
                _sizeDip = TaskbarHelper.SideBySideSizeDip;
                _ringMargin = 2.8;
                _ringStroke = 2.2;

                Width = _sizeDip;
                Height = _sizeDip;
                BgDisc.Margin = new Thickness(1.4);
                OuterRim.Margin = new Thickness(1.4);
                ArchWatermark.Margin = new Thickness(7, 9.5, 7, 7);
                ArchWatermark.StrokeThickness = 1.9;
                RingTrack.Margin = new Thickness(_ringMargin);
                RingTrack.StrokeThickness = _ringStroke;
                RingArc.StrokeThickness = _ringStroke;

                ValueText.FontSize = 9.3;
                ValueText.LineHeight = 9.2;
                KindLabel.FontSize = 5.6;
            }
            else
            {
                _sizeDip = TaskbarHelper.StackedSizeDip;
                _ringMargin = 4.0;
                _ringStroke = 2.8;

                Width = _sizeDip;
                Height = _sizeDip;
                BgDisc.Margin = new Thickness(2.0);
                OuterRim.Margin = new Thickness(2.0);
                ArchWatermark.Margin = new Thickness(9, 12, 9, 9);
                ArchWatermark.StrokeThickness = 2.4;
                RingTrack.Margin = new Thickness(_ringMargin);
                RingTrack.StrokeThickness = _ringStroke;
                RingArc.StrokeThickness = _ringStroke;

                ValueText.FontSize = 11.5;
                ValueText.LineHeight = 11.0;
                KindLabel.FontSize = 6.8;
            }

            if (_lastSnapshot != null)
            {
                UpdateBucket(_lastBucket, _lastGroup, _lastSnapshot);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero)
            {
                var wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                wp.flags &= ~SWP_NOZORDER;
                wp.hwndInsertAfter = HWND_TOPMOST;
                Marshal.StructureToPtr(wp, lParam, fDeleteOld: false);
            }
            return IntPtr.Zero;
        }

        public bool IsBehindTaskbar()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var tbHwnd = FindWindow("Shell_TrayWnd", null);
            if (hwnd == IntPtr.Zero || tbHwnd == IntPtr.Zero) return false;

            IntPtr cur = GetWindow(hwnd, GW_HWNDPREV);
            int guard = 0;
            while (cur != IntPtr.Zero && guard < 200)
            {
                if (cur == tbHwnd)
                    return true;
                cur = GetWindow(cur, GW_HWNDPREV);
                guard++;
            }
            return false;
        }

        public (double scaleX, double scaleY) GetDpiScale()
        {
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                var m = source.CompositionTarget.TransformToDevice;
                return (m.M11, m.M22);
            }
            return (1.0, 1.0);
        }

        public void EnsureTopmost()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        public void PulseRefresh()
        {
            var anim = new DoubleAnimation(1.0, 0.55, TimeSpan.FromMilliseconds(140))
            {
                AutoReverse = true,
                EasingFunction = new QuadraticEase()
            };
            RootGrid.BeginAnimation(OpacityProperty, anim);
        }

        public void UpdateBucket(QuotaBucket? bucket, QuotaGroup? group, QuotaSnapshot snapshot)
        {
            _lastBucket = bucket;
            _lastGroup = group;
            _lastSnapshot = snapshot;

            TipTitle.Text = _kind == RingKind.Weekly ? "7-Day Limit (7D)" : "5-Hour Limit (5H)";
            TipGroup.Text = group?.Name ?? "Antigravity";

            if (!snapshot.IsSuccess || bucket == null)
            {
                ValueText.Text = "--";
                RingArc.Data = null;
                TipDetails.Text = string.IsNullOrWhiteSpace(snapshot.Error) ? "No data available" : snapshot.Error;
                TipMeta.Text = _isLocked ? "Click to retry  •  Locked" : "Click to retry  •  Drag to move";
                TipBarFill.Width = 0;
                return;
            }

            int remainingPct = bucket.RemainingPercent;
            ValueText.Text = $"{remainingPct}";

            if (_sizeDip <= 31.0 && remainingPct >= 100)
                ValueText.FontSize = 8.4;
            else if (_sizeDip <= 31.0)
                ValueText.FontSize = 9.3;

            var (cStart, cEnd) = IconRenderer.GetGradientColors(remainingPct, _kind);
            var wStart = Color.FromArgb(cStart.A, cStart.R, cStart.G, cStart.B);
            var wEnd = Color.FromArgb(cEnd.A, cEnd.R, cEnd.G, cEnd.B);

            ArcGradStart.Color = wStart;
            ArcGradEnd.Color = wEnd;
            ArchWatermark.Stroke = new SolidColorBrush(Color.FromArgb(52, cStart.R, cStart.G, cStart.B));
            TipAccentDot.Fill = new SolidColorBrush(wStart);
            TipBarFill.Background = new LinearGradientBrush(wStart, wEnd, 0);
            TipBarFill.Width = Math.Max(0, 215.0 * (remainingPct / 100.0));

            double radius = (_sizeDip - _ringMargin * 2.0 - _ringStroke) / 2.0;
            double center = _sizeDip / 2.0;

            RingArc.Data = BuildArcGeometry(center, center, radius, remainingPct);

            string resetLine = bucket.ResetTime.HasValue
                ? $"\nResets in: {FormatResetTime(bucket.ResetTime.Value)}"
                : string.Empty;

            TipDetails.Text = $"{remainingPct}% left  •  {bucket.UsedPercent}% used{resetLine}";
            TipMeta.Text = _isLocked
                ? $"Updated {snapshot.FetchedAt:HH:mm:ss}  •  Click to refresh"
                : $"Updated {snapshot.FetchedAt:HH:mm:ss}  •  Click: refresh  •  Drag: move";
        }

        private static Geometry? BuildArcGeometry(double cx, double cy, double r, double percent)
        {
            percent = Math.Clamp(percent, 0.0, 100.0);
            if (percent <= 0.2)
                return null;

            double sweepDegrees = percent >= 99.9 ? 359.75 : (percent / 100.0) * 360.0;
            double startRad = -Math.PI / 2.0;
            double endRad = startRad + sweepDegrees * Math.PI / 180.0;

            var startPoint = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            var endPoint = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

            var figure = new PathFigure { StartPoint = startPoint, IsClosed = false, IsFilled = false };
            figure.Segments.Add(new ArcSegment
            {
                Point = endPoint,
                Size = new Size(r, r),
                IsLargeArc = sweepDegrees > 180.0,
                SweepDirection = SweepDirection.Clockwise
            });

            var geo = new PathGeometry();
            geo.Figures.Add(figure);
            return geo;
        }

        public static string FormatResetTime(DateTimeOffset resetUtc)
        {
            var local = resetUtc.ToLocalTime();
            var diff = resetUtc - DateTimeOffset.UtcNow;
            if (diff <= TimeSpan.Zero)
                return "now";

            string countdown;
            if (diff.TotalDays >= 1)
                countdown = $"{(int)diff.TotalDays}d {diff.Hours}h";
            else if (diff.TotalHours >= 1)
                countdown = $"{(int)diff.TotalHours}h {diff.Minutes}m";
            else
                countdown = $"{Math.Max(1, diff.Minutes)}m";

            return $"{countdown} ({local:dd.MM HH:mm})";
        }

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            OuterRim.Stroke = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            if (!_isDragging)
                AnimateScale(1.06);
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            OuterRim.Stroke = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            if (!_isDragging)
            {
                if (!IsMouseCaptured)
                    _isMouseDown = false;
                AnimateScale(1.0);
            }
        }

        private void AnimateScale(double target)
        {
            var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new QuadraticEase()
            };
            HoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            HoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            if (!GetCursorPos(out _mouseDownCursorPx))
                return;

            _dragStartWindowDip = new Point(Left, Top);
            _isMouseDown = true;
            _isDragging = false;
            CaptureMouse();
        }

        private void Window_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_isMouseDown || _isDragging)
                {
                    bool wasDragging = _isDragging;
                    _isMouseDown = false;
                    _isDragging = false;
                    RootGrid.Cursor = Cursors.Hand;
                    if (IsMouseCaptured)
                        ReleaseMouseCapture();
                    if (wasDragging)
                        DragCompleted?.Invoke();
                }
                return;
            }

            if (_isLocked || !_isMouseDown || !GetCursorPos(out var curPx))
                return;

            var (scaleX, scaleY) = GetDpiScale();
            double dxDip = (curPx.X - _mouseDownCursorPx.X) / Math.Max(0.5, scaleX);
            double dyDip = (curPx.Y - _mouseDownCursorPx.Y) / Math.Max(0.5, scaleY);

            if (!_isDragging && (Math.Abs(dxDip) >= DragThresholdDip || Math.Abs(dyDip) >= DragThresholdDip))
            {
                _isDragging = true;
                CardTooltip.IsOpen = false;
                AnimateScale(1.0);
                RootGrid.Cursor = Cursors.SizeAll;
            }

            if (_isDragging)
            {
                WindowDragged?.Invoke(_kind, _dragStartWindowDip.X + dxDip, _dragStartWindowDip.Y + dyDip);
            }
        }

        private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isMouseDown)
                return;

            bool wasDragging = _isDragging;
            _isMouseDown = false;
            _isDragging = false;
            RootGrid.Cursor = Cursors.Hand;
            if (IsMouseCaptured)
                ReleaseMouseCapture();

            if (wasDragging)
            {
                DragCompleted?.Invoke();
            }
            else
            {
                var pos = e.GetPosition(this);
                if (pos.X >= 0 && pos.Y >= 0 && pos.X <= ActualWidth && pos.Y <= ActualHeight)
                {
                    PulseRefresh();
                    RefreshRequested?.Invoke();
                }
            }
        }

        private void Window_LostMouseCapture(object sender, MouseEventArgs e)
        {
            bool wasDragging = _isDragging;
            _isMouseDown = false;
            _isDragging = false;
            RootGrid.Cursor = Cursors.Hand;

            if (wasDragging)
            {
                DragCompleted?.Invoke();
            }
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isMouseDown = false;
            _isDragging = false;
            RootGrid.Cursor = Cursors.Hand;
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            ContextMenuRequested?.Invoke();
        }
    }
}
