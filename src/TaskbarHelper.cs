using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace AntigravityQuotaTracker
{
    public static class TaskbarHelper
    {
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

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        /// <summary>
        /// Computes DIP coordinates for two standalone taskbar-docked circular icons
        /// (7D on top, 5H below). On a vertical left/right taskbar, centers them inside
        /// the taskbar column at the top. On a horizontal taskbar, places them cleanly
        /// in the top-left corner of the desktop.
        /// </summary>
        public static (Point weeklyPos, Point fiveHourPos) GetDockedPositions(
            double windowSizeDip,
            double topOffsetDip,
            double gapDip,
            double dpiScaleX,
            double dpiScaleY)
        {
            var tbHwnd = FindWindow("Shell_TrayWnd", null);
            if (tbHwnd != IntPtr.Zero && GetWindowRect(tbHwnd, out var rect) && rect.Width > 0 && rect.Height > 0)
            {
                double tbLeft = rect.Left / Math.Max(0.5, dpiScaleX);
                double tbTop = rect.Top / Math.Max(0.5, dpiScaleY);
                double tbWidth = rect.Width / Math.Max(0.5, dpiScaleX);
                double tbHeight = rect.Height / Math.Max(0.5, dpiScaleY);

                // Vertical taskbar (height significantly larger than width)
                if (tbHeight > tbWidth * 2.0 && tbWidth >= 28 && tbWidth <= 140)
                {
                    double x = tbLeft + (tbWidth - windowSizeDip) / 2.0;
                    double y1 = tbTop + topOffsetDip;
                    double y2 = y1 + windowSizeDip + gapDip;
                    return (new Point(x, y1), new Point(x, y2));
                }
            }

            // Fallback for horizontal or hidden taskbar: sleek top-left corner
            var workArea = SystemParameters.WorkArea;
            double fx = workArea.Left + 10;
            double fy1 = workArea.Top + topOffsetDip;
            double fy2 = fy1 + windowSizeDip + gapDip;
            return (new Point(fx, fy1), new Point(fx, fy2));
        }
    }
}
