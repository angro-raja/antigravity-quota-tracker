using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace AntigravityQuotaTracker
{
    public enum RingKind
    {
        Weekly,
        FiveHour
    }

    public static class IconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static (Color start, Color end) GetGradientColors(int remainingPercent, RingKind kind)
        {
            if (remainingPercent <= 15)
                return (Color.FromArgb(255, 251, 113, 133), Color.FromArgb(255, 225, 29, 72));   // Coral Red
            if (remainingPercent <= 30)
                return (Color.FromArgb(255, 252, 211, 77), Color.FromArgb(255, 245, 158, 11));   // Amber

            return kind == RingKind.Weekly
                ? (Color.FromArgb(255, 56, 189, 248), Color.FromArgb(255, 99, 102, 241))         // Cyan -> Indigo (7D)
                : (Color.FromArgb(255, 96, 165, 250), Color.FromArgb(255, 192, 132, 252));       // Blue -> Violet (5H)
        }

        public static Icon CreateTrayIcon(int displayPercent, int remainingPercentForColor, RingKind kind = RingKind.FiveHour, int size = 64)
        {
            using var bmp = RenderBitmap(displayPercent, remainingPercentForColor, kind, size, showPercentSign: size >= 96);
            var hIcon = bmp.GetHicon();
            try
            {
                using var temp = Icon.FromHandle(hIcon);
                return (Icon)temp.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        public static Bitmap RenderBitmap(int displayPercent, int remainingPercentForColor, RingKind kind, int size, bool showPercentSign)
        {
            displayPercent = Math.Clamp(displayPercent, 0, 100);
            remainingPercentForColor = Math.Clamp(remainingPercentForColor, 0, 100);

            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float pad = Math.Max(1f, size * 0.03f);
            float diameter = size - pad * 2f;
            var circleRect = new RectangleF(pad, pad, diameter, diameter);

            var (accentStart, accentEnd) = GetGradientColors(remainingPercentForColor, kind);

            // 1. Deep obsidian circular badge
            using (var bgPath = new GraphicsPath())
            {
                bgPath.AddEllipse(circleRect);
                using var bgBrush = new PathGradientBrush(bgPath)
                {
                    CenterPoint = new PointF(size * 0.44f, size * 0.30f),
                    CenterColor = Color.FromArgb(255, 24, 32, 56),
                    SurroundColors = new[] { Color.FromArgb(255, 8, 10, 18) }
                };
                g.FillEllipse(bgBrush, circleRect);
            }

            // 2. Subtle stylized Antigravity arch silhouette inside badge
            var gState = g.Save();
            using (var clipPath = new GraphicsPath())
            {
                clipPath.AddEllipse(circleRect);
                g.SetClip(clipPath);

                using var archPath = new GraphicsPath();
                archPath.AddBezier(
                    new PointF(size * 0.16f, size * 0.90f),
                    new PointF(size * 0.32f, size * 0.20f),
                    new PointF(size * 0.68f, size * 0.20f),
                    new PointF(size * 0.84f, size * 0.90f));

                using var archPen = new Pen(Color.FromArgb(58, accentStart), size * 0.10f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawPath(archPen, archPath);

                using var innerPen = new Pen(Color.FromArgb(42, accentEnd), size * 0.045f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawPath(innerPen, archPath);
            }
            g.Restore(gState);

            // 3. Outer circular progress ring track
            float ringThickness = Math.Max(2.6f, size * 0.095f);
            float ringInset = pad + ringThickness * 0.88f;
            var ringRect = new RectangleF(ringInset, ringInset, size - ringInset * 2f, size - ringInset * 2f);

            using (var trackPen = new Pen(Color.FromArgb(72, 148, 163, 184), ringThickness)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawEllipse(trackPen, ringRect);
            }

            // 4. Progress arc
            if (displayPercent > 0)
            {
                float sweepAngle = (displayPercent / 100f) * 360f;
                if (sweepAngle >= 359.5f) sweepAngle = 359.5f;

                using var gradBrush = new LinearGradientBrush(
                    new PointF(0, 0),
                    new PointF(size, size),
                    accentStart,
                    accentEnd);

                using var progPen = new Pen(gradBrush, ringThickness)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };

                g.DrawArc(progPen, ringRect, -90f, sweepAngle);
            }

            // 5. Crisp percentage text
            string text = showPercentSign ? $"{displayPercent}%" : $"{displayPercent}";
            float fontSize = showPercentSign
                ? (displayPercent == 100 ? size * 0.24f : size * 0.28f)
                : (displayPercent == 100 ? size * 0.30f : size * 0.37f);

            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };

            var textRect = new RectangleF(0, size * 0.03f, size, size);

            using (var shadowBrush = new SolidBrush(Color.FromArgb(165, 0, 0, 0)))
            {
                g.DrawString(text, font, shadowBrush, new RectangleF(textRect.X, textRect.Y + Math.Max(0.8f, size * 0.02f), textRect.Width, textRect.Height), sf);
            }

            using (var textBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252)))
            {
                g.DrawString(text, font, textBrush, textRect, sf);
            }

            return bmp;
        }

        public static void SaveMultiSizeIco(string outputPath, int sampleDisplayPercent = 78, int sampleRemainingPercent = 78)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            var pngBuffers = new List<(int size, byte[] data)>();

            foreach (var s in sizes)
            {
                using var bmp = RenderBitmap(sampleDisplayPercent, sampleRemainingPercent, RingKind.FiveHour, s, showPercentSign: s >= 64);
                using var ms = new MemoryStream();
                bmp.Save(ms, ImageFormat.Png);
                pngBuffers.Add((s, ms.ToArray()));
            }

            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
            using var bw = new BinaryWriter(fs);

            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)pngBuffers.Count);

            int offset = 6 + (16 * pngBuffers.Count);
            foreach (var (s, data) in pngBuffers)
            {
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)data.Length);
                bw.Write((uint)offset);
                offset += data.Length;
            }

            foreach (var (_, data) in pngBuffers)
                bw.Write(data);
        }
    }
}
