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
            if (remainingPercent <= 20)
                return (Color.FromArgb(255, 220, 38, 38), Color.FromArgb(255, 153, 27, 27));     // Dark Red (≤ 20%)
            if (remainingPercent <= 40)
                return (Color.FromArgb(255, 234, 88, 12), Color.FromArgb(255, 194, 65, 12));     // Dark Orange (21–40%)
            if (remainingPercent <= 60)
                return (Color.FromArgb(255, 202, 138, 4), Color.FromArgb(255, 161, 98, 7));      // Dark Yellow (41–60%)

            return (Color.FromArgb(255, 22, 163, 74), Color.FromArgb(255, 21, 128, 61));         // Dark Green (> 60%)
        }

        public static Icon CreateAppTrayIcon(int size = 64)
        {
            using var bmp = RenderMinimalTrayIcon(size);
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

        /// <summary>
        /// Renders an ultra-minimal, razor-sharp 16–64px system tray icon echoing the AQT Double Orbit
        /// logo with zero unreadable text and no usage indicator (clean concentric arcs + center dot).
        /// </summary>
        public static Bitmap RenderMinimalTrayIcon(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            Color teal = Color.FromArgb(255, 20, 184, 166);     // #14B8A6
            Color sky = Color.FromArgb(255, 56, 189, 248);      // #38BDF8
            Color emerald = Color.FromArgb(255, 16, 185, 129);  // #10B981
            Color amber = Color.FromArgb(255, 245, 158, 11);    // #F59E0B

            // 1. Clean thick outer orbit ring (Teal -> Sky) on transparent background
            float outerThick = Math.Max(2.2f, size * 0.125f);
            float outerInset = outerThick * 0.62f;
            var outerRect = new RectangleF(outerInset, outerInset, size - outerInset * 2f, size - outerInset * 2f);

            using (var outerBrush = new LinearGradientBrush(
                new PointF(outerRect.Left, outerRect.Bottom),
                new PointF(outerRect.Right, outerRect.Top),
                teal, sky))
            using (var outerPen = new Pen(outerBrush, outerThick)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawEllipse(outerPen, outerRect);
            }

            // 2. Clean inner orbit arc (Emerald -> Amber)
            float innerThick = Math.Max(2.0f, size * 0.115f);
            float innerInset = size * 0.255f;
            var innerRect = new RectangleF(innerInset, innerInset, size - innerInset * 2f, size - innerInset * 2f);

            using (var innerBrush = new LinearGradientBrush(
                new PointF(innerRect.Left, innerRect.Top),
                new PointF(innerRect.Right, innerRect.Bottom),
                emerald, amber))
            using (var innerPen = new Pen(innerBrush, innerThick)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                g.DrawArc(innerPen, innerRect, -110f, 250f);
            }

            // 3. Crisp center dot (telemetry core)
            float dotSize = Math.Max(3.0f, size * 0.19f);
            float dotPos = (size - dotSize) / 2f;
            using (var dotBrush = new SolidBrush(Color.FromArgb(255, 241, 245, 249)))
                g.FillEllipse(dotBrush, dotPos, dotPos, dotSize, dotSize);

            return bmp;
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

        /// <summary>
        /// Renders an original Double Orbit gauge logo with the AQT monogram
        /// (distinct slate/teal/sky/amber/emerald palette, free of Google trademark colors or arch marks).
        /// </summary>
        public static Bitmap RenderDoubleOrbitAppLogo(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float pad = size * 0.03f;
            var circleRect = new RectangleF(pad, pad, size - pad * 2f, size - pad * 2f);

            // 1. Deep slate-navy circular badge
            using (var bgPath = new GraphicsPath())
            {
                bgPath.AddEllipse(circleRect);
                using var bgBrush = new PathGradientBrush(bgPath)
                {
                    CenterPoint = new PointF(size * 0.42f, size * 0.28f),
                    CenterColor = Color.FromArgb(255, 28, 37, 54),
                    SurroundColors = new[] { Color.FromArgb(255, 9, 12, 18) }
                };
                g.FillEllipse(bgBrush, circleRect);
            }

            // Original telemetry gauge palette (teal, sky, emerald, amber)
            Color teal = Color.FromArgb(255, 20, 184, 166);     // #14B8A6
            Color sky = Color.FromArgb(255, 14, 165, 233);      // #0EA5E9
            Color emerald = Color.FromArgb(255, 16, 185, 129);  // #10B981
            Color amber = Color.FromArgb(255, 245, 158, 11);    // #F59E0B

            // 2. Outer orbit ring (7D): Teal -> Sky
            float outerThick = Math.Max(2.2f, size * 0.062f);
            float outerInset = size * 0.095f;
            var outerRect = new RectangleF(outerInset, outerInset, size - outerInset * 2f, size - outerInset * 2f);

            float innerThick = Math.Max(2.0f, size * 0.056f);
            float innerInset = size * 0.21f;
            var innerRect = new RectangleF(innerInset, innerInset, size - innerInset * 2f, size - innerInset * 2f);

            using (var trackPen1 = new Pen(Color.FromArgb(46, 148, 163, 184), outerThick))
                g.DrawEllipse(trackPen1, outerRect);
            using (var trackPen2 = new Pen(Color.FromArgb(46, 148, 163, 184), innerThick))
                g.DrawEllipse(trackPen2, innerRect);

            using (var outerBrush = new LinearGradientBrush(
                new PointF(outerRect.Left, outerRect.Bottom),
                new PointF(outerRect.Right, outerRect.Top),
                teal, sky))
            {
                using var outerPen = new Pen(outerBrush, outerThick)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawArc(outerPen, outerRect, -90f, 285f);
            }

            // Inner orbit ring (5H): Emerald -> Amber
            using (var innerBrush = new LinearGradientBrush(
                new PointF(innerRect.Left, innerRect.Top),
                new PointF(innerRect.Right, innerRect.Bottom),
                emerald, amber))
            {
                using var innerPen = new Pen(innerBrush, innerThick)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawArc(innerPen, innerRect, -90f, 235f);
            }

            // 3. Original crisp "AQT" monogram centered inside the dual orbit rings
            string label = "AQT";
            float fontSize = size * 0.21f;
            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            var textRect = new RectangleF(0, size * 0.02f, size, size);

            using (var shadow = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
                g.DrawString(label, font, shadow, new RectangleF(textRect.X, textRect.Y + Math.Max(0.8f, size * 0.015f), textRect.Width, textRect.Height), sf);
            using (var fg = new SolidBrush(Color.FromArgb(255, 241, 245, 249)))
                g.DrawString(label, font, fg, textRect, sf);

            return bmp;
        }

        public static void SaveMultiSizeIco(string outputPath, int sampleDisplayPercent = 78, int sampleRemainingPercent = 78)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            var pngBuffers = new List<(int size, byte[] data)>();

            foreach (var s in sizes)
            {
                using var bmp = RenderDoubleOrbitAppLogo(s);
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
