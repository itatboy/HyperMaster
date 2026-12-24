using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace HyperMaster
{
    /// <summary>矢量图标：与定稿 SVG 对应的 GDI+ 绘制，任意 DPI 清晰。</summary>
    internal enum IconKind { Usb, Vm, AutoMount, Settings, About }

    internal static class Icons
    {
        public static void Draw(Graphics g, IconKind kind, RectangleF box, Color color, float scale)
        {
            float w = box.Width / 24f, h = box.Height / 24f;
            float s = Math.Min(w, h);
            float ox = box.X + (box.Width - 24 * s) / 2f;
            float oy = box.Y + (box.Height - 24 * s) / 2f;
            float sw = 1.6f * scale * s;

            using var pen = new Pen(color, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            Func<double, float> X = v => (float)(ox + v * s);
            Func<double, float> Y = v => (float)(oy + v * s);

            switch (kind)
            {
                case IconKind.Usb:
                    // 简化版 USB 三叉标识（与关于页应用图标同一造型）：主干 + 顶部箭头 + 底端圆点，左支方块、右支圆点
                    g.DrawLine(pen, X(12), Y(20.0), X(12), Y(4.8));
                    g.DrawLine(pen, X(12), Y(15.2), X(7.4), Y(11.2));
                    g.DrawLine(pen, X(7.4), Y(11.2), X(7.4), Y(8.6));
                    g.DrawLine(pen, X(12), Y(12.6), X(16.9), Y(8.6));
                    g.DrawLine(pen, X(16.9), Y(8.6), X(16.9), Y(7.8));
                    using (var solid = new SolidBrush(color))
                    {
                        g.FillPolygon(solid, new[]
                        {
                            new PointF(X(12), Y(1.4)), new PointF(X(8.8), Y(5.8)), new PointF(X(15.2), Y(5.8))
                        });
                        g.FillEllipse(solid, X(10.1), Y(17.9), 3.8f * s, 3.8f * s);
                        using (var sq = Theme.RoundPath(new RectangleF(X(5.8), Y(5.8), 3.2f * s, 3.2f * s), 0.7f * s))
                            g.FillPath(solid, sq);
                        g.FillEllipse(solid, X(15.2), Y(4.8), 3.4f * s, 3.4f * s);
                    }
                    break;

                case IconKind.Vm:
                    using (var p1 = Theme.RoundPath(new RectangleF(X(3), Y(4), 18 * s, 6 * s), 1.5f * s))
                    using (var p2 = Theme.RoundPath(new RectangleF(X(3), Y(14), 18 * s, 6 * s), 1.5f * s))
                    {
                        g.DrawPath(pen, p1);
                        g.DrawPath(pen, p2);
                    }
                    using (var dot = new SolidBrush(color))
                    {
                        g.FillEllipse(dot, X(6.2), Y(6.2), 1.6f * s, 1.6f * s);
                        g.FillEllipse(dot, X(6.2), Y(16.2), 1.6f * s, 1.6f * s);
                    }
                    break;

                case IconKind.AutoMount:
                    g.DrawLine(pen, X(12), Y(3), X(12), Y(12));
                    g.DrawLine(pen, X(12), Y(12), X(9), Y(9));
                    g.DrawLine(pen, X(12), Y(12), X(15), Y(9));
                    g.DrawLine(pen, X(5), Y(15), X(5), Y(18));
                    g.DrawArc(pen, X(5), Y(16), 4 * s, 4 * s, 180, 90);
                    g.DrawLine(pen, X(7), Y(20), X(17), Y(20));
                    g.DrawArc(pen, X(15), Y(16), 4 * s, 4 * s, 0, 90);
                    g.DrawLine(pen, X(19), Y(18), X(19), Y(15));
                    break;

                case IconKind.Settings:
                    g.DrawEllipse(pen, X(9), Y(9), 6 * s, 6 * s);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        float x1 = X(12) + (float)Math.Cos(a) * 7.2f * s;
                        float y1 = Y(12) + (float)Math.Sin(a) * 7.2f * s;
                        float x2 = X(12) + (float)Math.Cos(a) * 9.6f * s;
                        float y2 = Y(12) + (float)Math.Sin(a) * 9.6f * s;
                        g.DrawLine(pen, x1, y1, x2, y2);
                    }
                    break;

                case IconKind.About:
                    g.DrawEllipse(pen, X(3), Y(3), 18 * s, 18 * s);
                    g.DrawLine(pen, X(12), Y(11), X(12), Y(16));
                    using (var dot = new SolidBrush(color))
                        g.FillEllipse(dot, X(11.2), Y(7.6), 1.6f * s, 1.6f * s);
                    break;
            }
        }

        /// <summary>按定稿 SVG 64x64 绘制蓝色圆角 USB 应用图标。</summary>
        public static Bitmap AppBitmap(int size)
        {
            int ss = 4;
            int px = size * ss;
            var bmp = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float k = px / 64f;
                using (var bg = Theme.RoundPath(new RectangleF(0, 0, px, px), 15 * k))
                using (var brush = new SolidBrush(Theme.Blue))
                    g.FillPath(brush, bg);

                using var white = new Pen(Color.White, 3.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                using var wb = new SolidBrush(Color.White);
                g.FillEllipse(wb, (32 - 3.4f) * k, (15 - 3.4f) * k, 6.8f * k, 6.8f * k);
                g.DrawLine(white, 32 * k, 19 * k, 32 * k, 44 * k);
                g.DrawLine(white, 32 * k, 34 * k, 23.5f * k, 28.2f * k);
                g.DrawLine(white, 23.5f * k, 28.2f * k, 23.5f * k, 39.8f * k);
                g.DrawLine(white, 32 * k, 29.5f * k, 40 * k, 24 * k);
                g.FillEllipse(wb, (40 - 2.6f) * k, (22 - 2.6f) * k, 5.2f * k, 5.2f * k);
                using (var sq = Theme.RoundPath(new RectangleF(16.2f * k, 36.2f * k, 5.2f * k, 5.2f * k), 1.2f * k))
                    g.FillPath(wb, sq);
                g.FillPolygon(wb, new[] { new PointF(32 * k, 47 * k), new PointF(25.2f * k, 41.6f * k), new PointF(38.8f * k, 41.6f * k) });
            }
            var result = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawImage(bmp, 0, 0, size, size);
            }
            bmp.Dispose();
            return result;
        }
    }
}
