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
        public const double SizeDip = 38.0;
        private const double GridSnapDip = 8.0;
        private const double TaskbarCenterSnapThresholdDip = 14.0;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int GW_HWNDPREV = 3;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOZORDER = 0x0004;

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

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        private readonly RingKind _kind;
        private HwndSource? _hwndSource;
        private bool _isDragging;
        private bool _dragMoved;
        private Point _dragStartScreenDip;
        private Point _dragStartWindowDip;

        public event Action? ContextMenuRequested;
        public event Action? RefreshRequested;
        public event Action<RingKind, double, double>? PositionChanged;

        public RingWidgetWindow(RingKind kind)
        {
            _kind = kind;
            InitializeComponent();

            Title = kind == RingKind.Weekly ? "AQT 7D" : "AQT 5H";
            KindLabel.Text = kind == RingKind.Weekly ? "7D" : "5H";

            Width = SizeDip;
            Height = SizeDip;

            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    long exStyle = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                    exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                    SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

                    _hwndSource = HwndSource.FromHwnd(hwnd);
                    _hwndSource?.AddHook(WndProc);
                }
                EnsureTopmost();
            };

            Closed += (_, _) => _hwndSource?.RemoveHook(WndProc);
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
            TipTitle.Text = _kind == RingKind.Weekly ? "7-Day Limit (7D)" : "5-Hour Limit (5H)";
            TipGroup.Text = group?.Name ?? "Quota";

            if (!snapshot.IsSuccess || bucket == null)
            {
                ValueText.Text = "--";
                RingArc.Data = null;
                TipDetails.Text = string.IsNullOrWhiteSpace(snapshot.Error) ? "No data available" : snapshot.Error;
                TipMeta.Text = "Click to retry  •  Alt+Drag to move";
                TipBarFill.Width = 0;
                return;
            }

            int remainingPct = bucket.RemainingPercent;
            ValueText.Text = $"{remainingPct}";

            var (cStart, cEnd) = IconRenderer.GetGradientColors(remainingPct, _kind);
            var wStart = Color.FromArgb(cStart.A, cStart.R, cStart.G, cStart.B);
            var wEnd = Color.FromArgb(cEnd.A, cEnd.R, cEnd.G, cEnd.B);

            ArcGradStart.Color = wStart;
            ArcGradEnd.Color = wEnd;
            TipAccentDot.Fill = new SolidColorBrush(wStart);
            TipBarFill.Background = new LinearGradientBrush(wStart, wEnd, 0);
            TipBarFill.Width = Math.Max(0, 205.0 * (remainingPct / 100.0));

            double margin = 3.8;
            double stroke = 2.8;
            double radius = (SizeDip - margin * 2.0 - stroke) / 2.0;
            double center = SizeDip / 2.0;

            RingArc.Data = BuildArcGeometry(center, center, radius, remainingPct);

            string resetLine = bucket.ResetTime.HasValue
                ? $"\nResets in: {FormatResetTime(bucket.ResetTime.Value)}"
                : string.Empty;

            TipDetails.Text = $"{remainingPct}% left  •  {bucket.UsedPercent}% used{resetLine}";
            TipMeta.Text = $"Updated {snapshot.FetchedAt:HH:mm:ss}  •  Alt+Drag to move";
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
            AnimateScale(1.06);
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            OuterRim.Stroke = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            AnimateScale(1.0);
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
            _dragMoved = false;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                var (scaleX, scaleY) = GetDpiScale();
                var cursorPx = System.Windows.Forms.Cursor.Position;
                _dragStartScreenDip = new Point(cursorPx.X / scaleX, cursorPx.Y / scaleY);
                _dragStartWindowDip = new Point(Left, Top);
                _isDragging = true;
                CaptureMouse();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_isDragging) return;

            if (e.LeftButton != MouseButtonState.Pressed || !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                FinishDrag();
                return;
            }

            var (scaleX, scaleY) = GetDpiScale();
            var cursorPx = System.Windows.Forms.Cursor.Position;
            var currentScreenDip = new Point(cursorPx.X / scaleX, cursorPx.Y / scaleY);

            double rawX = _dragStartWindowDip.X + (currentScreenDip.X - _dragStartScreenDip.X);
            double rawY = _dragStartWindowDip.Y + (currentScreenDip.Y - _dragStartScreenDip.Y);

            // Snap to crisp 8 DIP grid squares
            double snappedX = Math.Round(rawX / GridSnapDip) * GridSnapDip;
            double snappedY = Math.Round(rawY / GridSnapDip) * GridSnapDip;

            // Magnetic snap to the exact horizontal center of a vertical taskbar when nearby
            var (dockedWeekly, _) = TaskbarHelper.GetDockedPositions(SizeDip, 10.0, 8.0, scaleX, scaleY);
            if (Math.Abs(rawX - dockedWeekly.X) <= TaskbarCenterSnapThresholdDip)
                snappedX = dockedWeekly.X;

            if (Math.Abs(snappedX - Left) > 0.1 || Math.Abs(snappedY - Top) > 0.1)
            {
                Left = snappedX;
                Top = snappedY;
                _dragMoved = true;
            }
        }

        private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                bool moved = _dragMoved;
                FinishDrag();
                if (moved)
                    return;
            }

            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                PulseRefresh();
                RefreshRequested?.Invoke();
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_isDragging)
                FinishDrag();
        }

        private void FinishDrag()
        {
            _isDragging = false;
            if (IsMouseCaptured)
                ReleaseMouseCapture();

            if (_dragMoved)
            {
                PositionChanged?.Invoke(_kind, Left, Top);
                _dragMoved = false;
            }
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ContextMenuRequested?.Invoke();
        }
    }
}
