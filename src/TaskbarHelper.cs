using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace AntigravityQuotaTracker
{
    public static class TaskbarHelper
    {
        public const double StackedSizeDip = 38.0;
        public const double SideBySideSizeDip = 30.0;
        public const double StackedGapDip = 6.0;
        public const double SideBySideGapDip = 3.0;
        public const double BottomMarginDip = 8.0;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        public static double GetRingSizeDip(RingLayoutMode mode)
        {
            return mode == RingLayoutMode.SideBySide ? SideBySideSizeDip : StackedSizeDip;
        }

        public static (Point weeklyPos, Point fiveHourPos) GetPairFromWeeklyAnchor(Point weeklyPos, RingLayoutMode mode)
        {
            if (mode == RingLayoutMode.SideBySide)
            {
                return (weeklyPos, new Point(weeklyPos.X + SideBySideSizeDip + SideBySideGapDip, weeklyPos.Y));
            }

            return (weeklyPos, new Point(weeklyPos.X, weeklyPos.Y + StackedSizeDip + StackedGapDip));
        }

        public static Point GetWeeklyAnchorFromDraggedKind(RingKind draggedKind, Point newWindowPos, RingLayoutMode mode)
        {
            if (draggedKind == RingKind.Weekly)
                return newWindowPos;

            if (mode == RingLayoutMode.SideBySide)
                return new Point(newWindowPos.X - SideBySideSizeDip - SideBySideGapDip, newWindowPos.Y);

            return new Point(newWindowPos.X, newWindowPos.Y - StackedSizeDip - StackedGapDip);
        }

        public static Point ClampWeeklyAnchorToScreen(Point weeklyPos, RingLayoutMode mode)
        {
            double pairWidth = mode == RingLayoutMode.SideBySide
                ? (SideBySideSizeDip * 2.0 + SideBySideGapDip)
                : StackedSizeDip;
            double pairHeight = mode == RingLayoutMode.SideBySide
                ? SideBySideSizeDip
                : (StackedSizeDip * 2.0 + StackedGapDip);

            double minX = SystemParameters.VirtualScreenLeft;
            double minY = SystemParameters.VirtualScreenTop;
            double maxX = minX + SystemParameters.VirtualScreenWidth - pairWidth;
            double maxY = minY + SystemParameters.VirtualScreenHeight - pairHeight;

            return new Point(
                Math.Clamp(weeklyPos.X, minX, Math.Max(minX, maxX)),
                Math.Clamp(weeklyPos.Y, minY, Math.Max(minY, maxY)));
        }

        /// <summary>
        /// Computes DIP coordinates for the 7D and 5H circular rings.
        /// On a vertical taskbar (including StartIsBack / StartAllBack and bottom taskbar widgets
        /// like BatteryHub), docks cleanly at the bottom of the app list area right above
        /// bottom widgets and TrayNotifyWnd so it never overlaps the Start button or pinned apps.
        /// </summary>
        public static (Point weeklyPos, Point fiveHourPos) GetDockedPositions(
            RingLayoutMode layoutMode,
            double dpiScaleX,
            double dpiScaleY)
        {
            dpiScaleX = Math.Max(0.5, dpiScaleX);
            dpiScaleY = Math.Max(0.5, dpiScaleY);

            double ringSize = GetRingSizeDip(layoutMode);

            var tbHwnd = FindWindow("Shell_TrayWnd", null);
            if (tbHwnd != IntPtr.Zero && GetWindowRect(tbHwnd, out var rect) && rect.Width > 0 && rect.Height > 0)
            {
                double tbLeft = rect.Left / dpiScaleX;
                double tbTop = rect.Top / dpiScaleY;
                double tbWidth = rect.Width / dpiScaleX;
                double tbHeight = rect.Height / dpiScaleY;

                // Vertical taskbar (left or right edge)
                if (tbHeight > tbWidth * 2.0 && tbWidth >= 28 && tbWidth <= 180)
                {
                    int bottomAnchorPx = FindVerticalTaskbarBottomAnchorPx(tbHwnd, rect);
                    double bottomLimitDip = (bottomAnchorPx / dpiScaleY) - BottomMarginDip;
                    double minTopDip = tbTop + 50.0; // Stay below Start orb

                    if (layoutMode == RingLayoutMode.SideBySide)
                    {
                        double totalWidth = ringSize * 2.0 + SideBySideGapDip;
                        double x1 = tbLeft + (tbWidth - totalWidth) / 2.0;
                        double y = Math.Max(minTopDip, bottomLimitDip - ringSize);
                        return GetPairFromWeeklyAnchor(new Point(x1, y), layoutMode);
                    }
                    else
                    {
                        double totalHeight = ringSize * 2.0 + StackedGapDip;
                        double x = tbLeft + (tbWidth - ringSize) / 2.0;
                        double y1 = Math.Max(minTopDip, bottomLimitDip - totalHeight);
                        return GetPairFromWeeklyAnchor(new Point(x, y1), layoutMode);
                    }
                }
            }

            // Fallback for horizontal or hidden taskbar: bottom-right corner above taskbar tray
            var workArea = SystemParameters.WorkArea;
            double pairW = layoutMode == RingLayoutMode.SideBySide
                ? (ringSize * 2.0 + SideBySideGapDip)
                : ringSize;
            double pairH = layoutMode == RingLayoutMode.SideBySide
                ? ringSize
                : (ringSize * 2.0 + StackedGapDip);

            double fx = workArea.Right - pairW - 12.0;
            double fy = workArea.Bottom - pairH - 12.0;
            return GetPairFromWeeklyAnchor(new Point(fx, fy), layoutMode);
        }

        private static int FindVerticalTaskbarBottomAnchorPx(IntPtr tbHwnd, RECT tbRect)
        {
            int anchorPx = tbRect.Bottom;
            bool foundAnchor = false;
            int midY = tbRect.Top + (tbRect.Height / 2);

            EnumChildWindows(tbHwnd, (child, _) =>
            {
                if (GetParent(child) != tbHwnd || !IsWindowVisible(child))
                    return true;

                if (!GetWindowRect(child, out var cr) || cr.Width <= 0 || cr.Height <= 0)
                    return true;

                var sb = new StringBuilder(128);
                GetClassNameW(child, sb, sb.Capacity);
                string cls = sb.ToString();

                if (string.Equals(cls, "ReBarWindow32", StringComparison.OrdinalIgnoreCase))
                {
                    if (cr.Bottom > tbRect.Top + 60 && cr.Bottom <= tbRect.Bottom)
                    {
                        anchorPx = Math.Min(anchorPx, cr.Bottom);
                        foundAnchor = true;
                    }
                }
                else if (string.Equals(cls, "TrayNotifyWnd", StringComparison.OrdinalIgnoreCase))
                {
                    if (cr.Top > tbRect.Top + 60 && cr.Top <= tbRect.Bottom)
                    {
                        anchorPx = Math.Min(anchorPx, cr.Top);
                        foundAnchor = true;
                    }
                }
                else if (!string.Equals(cls, "Start", StringComparison.OrdinalIgnoreCase))
                {
                    // Bottom-docked taskbar widgets (such as BatteryHub's WirelessBatteryWidget)
                    if (cr.Top >= midY && cr.Height < tbRect.Height / 2)
                    {
                        anchorPx = Math.Min(anchorPx, cr.Top);
                        foundAnchor = true;
                    }
                }

                return true;
            }, IntPtr.Zero);

            if (!foundAnchor)
            {
                anchorPx = Math.Max(tbRect.Top + 120, tbRect.Bottom - 220);
            }

            return anchorPx;
        }
    }
}
