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
            using var bmp = RenderDoubleOrbitAppLogo(size);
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
        /// Renders the Double Orbit app logo with the exact Google Antigravity rainbow arch colors
        /// (blue bottom legs, green left, yellow/orange top, red/coral right).
        /// </summary>
        public static Bitmap RenderDoubleOrbitAppLogo(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pad = size * 0.03f;
            var circleRect = new RectangleF(pad, pad, size - pad * 2f, size - pad * 2f);

            // 1. Deep obsidian circular badge matching Antigravity dark theme
            using (var bgPath = new GraphicsPath())
            {
                bgPath.AddEllipse(circleRect);
                using var bgBrush = new PathGradientBrush(bgPath)
                {
                    CenterPoint = new PointF(size * 0.44f, size * 0.30f),
                    CenterColor = Color.FromArgb(255, 32, 34, 42),
                    SurroundColors = new[] { Color.FromArgb(255, 11, 12, 16) }
                };
                g.FillEllipse(bgBrush, circleRect);
            }

            // Palette sampled from Google Antigravity icon
            Color agBlue = Color.FromArgb(255, 56, 152, 255);    // #3898FF
            Color agCyan = Color.FromArgb(255, 66, 185, 255);    // #42B9FF
            Color agGreen = Color.FromArgb(255, 87, 200, 91);    // #57C85B
            Color agYellow = Color.FromArgb(255, 251, 198, 45);  // #FBC62D
            Color agOrange = Color.FromArgb(255, 255, 130, 56);  // #FF8238
            Color agRed = Color.FromArgb(255, 240, 82, 82);      // #F05252
            Color agViolet = Color.FromArgb(255, 132, 112, 255); // #8470FF

            // 2. Double Orbit concentric rings
            float outerThick = Math.Max(2.2f, size * 0.055f);
            float outerInset = size * 0.095f;
            var outerRect = new RectangleF(outerInset, outerInset, size - outerInset * 2f, size - outerInset * 2f);

            float innerThick = Math.Max(2.0f, size * 0.052f);
            float innerInset = size * 0.205f;
            var innerRect = new RectangleF(innerInset, innerInset, size - innerInset * 2f, size - innerInset * 2f);

            using (var trackPen1 = new Pen(Color.FromArgb(42, 148, 163, 184), outerThick))
                g.DrawEllipse(trackPen1, outerRect);
            using (var trackPen2 = new Pen(Color.FromArgb(42, 148, 163, 184), innerThick))
                g.DrawEllipse(trackPen2, innerRect);

            // Outer ring arc: Cyan -> Blue -> Green -> Yellow
            using (var outerBrush = new LinearGradientBrush(
                new PointF(outerRect.Left, outerRect.Bottom),
                new PointF(outerRect.Right, outerRect.Top),
                agBlue, agYellow))
            {
                outerBrush.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { agCyan, agBlue, agGreen, agYellow },
                    Positions = new[] { 0f, 0.32f, 0.68f, 1f }
                };
                using var outerPen = new Pen(outerBrush, outerThick)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawArc(outerPen, outerRect, -95f, 290f);
            }

            // Inner ring arc: Yellow -> Orange -> Red -> Violet -> Blue
            using (var innerBrush = new LinearGradientBrush(
                new PointF(innerRect.Left, innerRect.Top),
                new PointF(innerRect.Right, innerRect.Bottom),
                agOrange, agBlue))
            {
                innerBrush.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { agYellow, agOrange, agRed, agViolet, agBlue },
                    Positions = new[] { 0f, 0.25f, 0.55f, 0.80f, 1f }
                };
                using var innerPen = new Pen(innerBrush, innerThick)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawArc(innerPen, innerRect, -65f, 260f);
            }

            // 3. Center Google Antigravity rainbow arch (smooth multi-segment bezier stroke)
            float xL = size * 0.355f;
            float xR = size * 0.645f;
            float xC = size * 0.50f;
            float yBot = size * 0.635f;
            float yTop = size * 0.345f;

            using var archPath = new GraphicsPath();
            // Sweeping smooth inverted-U arch reminiscent of the Antigravity icon
            archPath.AddBezier(
                new PointF(xL, yBot),
                new PointF(size * 0.415f, yBot * 0.86f),
                new PointF(size * 0.435f, yTop),
                new PointF(xC, yTop));
            archPath.AddBezier(
                new PointF(xC, yTop),
                new PointF(size * 0.565f, yTop),
                new PointF(size * 0.585f, yBot * 0.86f),
                new PointF(xR, yBot));

            float archWidth = Math.Max(2.4f, size * 0.082f);

            // Soft horizontal rainbow sweep: left leg (blue -> green), apex (yellow -> orange), right leg (red -> blue)
            using (var archBrush = new LinearGradientBrush(
                new PointF(xL - size * 0.02f, yBot),
                new PointF(xR + size * 0.02f, yTop),
                agBlue, agRed))
            {
                archBrush.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { agBlue, agGreen, agYellow, agOrange, agRed, agBlue },
                    Positions = new[] { 0f, 0.28f, 0.48f, 0.62f, 0.82f, 1f }
                };

                // Soft glow behind arch
                using var glowPen = new Pen(Color.FromArgb(65, agBlue), archWidth * 1.4f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawPath(glowPen, archPath);

                using var archPen = new Pen(archBrush, archWidth)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawPath(archPen, archPath);
            }

            // Extra subtle yellow-orange apex highlight + blue base bridge so it matches the uploaded Antigravity mark closely
            using (var apexBrush = new PathGradientBrush(new[]
            {
                new PointF(xC - size * 0.14f, yTop + size * 0.12f),
                new PointF(xC, yTop - size * 0.05f),
                new PointF(xC + size * 0.14f, yTop + size * 0.12f)
            }))
            {
                apexBrush.CenterPoint = new PointF(xC, yTop + size * 0.03f);
                apexBrush.CenterColor = Color.FromArgb(140, agYellow);
                apexBrush.SurroundColors = new[] { Color.Transparent, Color.Transparent, Color.Transparent };
                using var apexPen = new Pen(apexBrush, archWidth * 0.8f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawPath(apexPen, archPath);
            }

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
