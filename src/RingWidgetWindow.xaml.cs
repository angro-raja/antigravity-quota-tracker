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
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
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

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        private readonly RingKind _kind;
        private readonly AppSettings _settings;
        private bool _dragged;
        private Point _mouseDownPos;
        private HwndSource? _hwndSource;

        public event Action? ContextMenuRequested;
        public event Action? RefreshRequested;
        public event Action<double, double>? CustomPositionChanged;

        public double WidgetSizeDip => _settings.CompactMode ? 32 : 38;

        public RingWidgetWindow(RingKind kind, AppSettings settings)
        {
            _kind = kind;
            _settings = settings;
            InitializeComponent();

            Title = kind == RingKind.Weekly ? "AGY 7D" : "AGY 5H";
            KindLabel.Text = kind == RingKind.Weekly ? "7D" : "5H";

            ApplySizeMode();
            Opacity = _settings.Opacity;

            SourceInitialized += (_, _) =>
            {
                ApplyWindowStyles();
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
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
                // Prevent Windows from demoting our widget beneath the taskbar or normal windows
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

            // Walk upward in Z-order: if we encounter Shell_TrayWnd above us, we need to re-assert topmost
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

        public void ApplyWindowStyles()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;

            if (_settings.ClickThrough)
                exStyle |= WS_EX_TRANSPARENT;
            else
                exStyle &= ~WS_EX_TRANSPARENT;

            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
        }

        public void ApplySizeMode()
        {
            double size = WidgetSizeDip;
            Width = size;
            Height = size;

            bool compact = _settings.CompactMode;
            double ringMargin = compact ? 3.2 : 3.8;
            double stroke = compact ? 2.4 : 2.8;

            BgDisc.Margin = new Thickness(compact ? 1.5 : 2.0);
            OuterRim.Margin = new Thickness(compact ? 1.5 : 2.0);
            RingTrack.Margin = new Thickness(ringMargin);
            RingTrack.StrokeThickness = stroke;
            RingArc.StrokeThickness = stroke;

            ValueText.FontSize = compact ? 9.8 : 11.2;
            KindLabel.FontSize = compact ? 5.8 : 6.6;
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
            {
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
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
            string title = _kind == RingKind.Weekly ? "7-päeva limiit (7D)" : "5-tunni limiit (5H)";
            TipTitle.Text = title;
            TipGroup.Text = group?.Name ?? "Antigravity";

            if (!snapshot.IsSuccess || bucket == null)
            {
                ValueText.Text = "--";
                RingArc.Data = null;
                TipDetails.Text = string.IsNullOrWhiteSpace(snapshot.Error)
                    ? "Andmed puuduvad"
                    : snapshot.Error;
                TipMeta.Text = "Klõpsa uuesti proovimiseks";
                TipBarFill.Width = 0;
                return;
            }

            int remainingPct = bucket.RemainingPercent;
            int displayPct = _settings.ShowUsedPercent ? bucket.UsedPercent : remainingPct;

            ValueText.Text = $"{displayPct}";

            // Dynamic Antigravity gradient colors
            var (cStart, cEnd) = IconRenderer.GetGradientColors(remainingPct, _kind);
            var wStart = Color.FromArgb(cStart.A, cStart.R, cStart.G, cStart.B);
            var wEnd = Color.FromArgb(cEnd.A, cEnd.R, cEnd.G, cEnd.B);

            ArcGradStart.Color = wStart;
            ArcGradEnd.Color = wEnd;
            ArchWatermark.Stroke = new SolidColorBrush(Color.FromArgb(52, cStart.R, cStart.G, cStart.B));
            TipAccentDot.Fill = new SolidColorBrush(wStart);
            TipBarFill.Background = new LinearGradientBrush(wStart, wEnd, 0);
            TipBarFill.Width = Math.Max(0, 205.0 * (displayPct / 100.0));

            double size = WidgetSizeDip;
            double margin = _settings.CompactMode ? 3.2 : 3.8;
            double stroke = _settings.CompactMode ? 2.4 : 2.8;
            double radius = (size - margin * 2.0 - stroke) / 2.0;
            double center = size / 2.0;

            RingArc.Data = BuildArcGeometry(center, center, radius, displayPct);

            string resetLine = bucket.ResetTime.HasValue
                ? $"\nLähtestub: {FormatResetTime(bucket.ResetTime.Value)}"
                : string.Empty;

            TipDetails.Text = $"{remainingPct}% alles  •  {bucket.UsedPercent}% kasutatud{resetLine}";
            TipMeta.Text = $"Uuendatud {snapshot.FetchedAt:HH:mm:ss}  •  Klõps = värskenda";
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
                return "kohe";

            string countdown;
            if (diff.TotalDays >= 1)
                countdown = $"{(int)diff.TotalDays}p {diff.Hours}t";
            else if (diff.TotalHours >= 1)
                countdown = $"{(int)diff.TotalHours}t {diff.Minutes}m";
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
            if (_settings.ClickThrough) return;

            _dragged = false;
            _mouseDownPos = e.GetPosition(this);

            bool allowDrag = !_settings.DockToTaskbar || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (allowDrag)
            {
                try
                {
                    DragMove();
                    _dragged = true;
                }
                catch
                {
                    // Mouse may have been released before DragMove started.
                }
            }
        }

        private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_settings.ClickThrough) return;

            if (_dragged)
            {
                CustomPositionChanged?.Invoke(Left, Top);
                _dragged = false;
                return;
            }

            var delta = e.GetPosition(this) - _mouseDownPos;
            if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4)
            {
                PulseRefresh();
                RefreshRequested?.Invoke();
            }
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ContextMenuRequested?.Invoke();
        }
    }
}
