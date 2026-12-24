using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperMaster
{
    /// <summary>
    /// Apple 风格配色、字体、96-DPI 缩放与圆角绘制。
    /// 所有尺寸以 96 DPI 为基准，经 Dp() 换算，AutoScaleMode=None。
    /// </summary>
    internal static class Theme
    {
        // 画布与表面
        public static readonly Color Canvas = Color.FromArgb(245, 245, 247);
        public static readonly Color Surface = Color.FromArgb(255, 255, 255);
        public static readonly Color Surface2 = Color.FromArgb(251, 251, 253);
        public static readonly Color Hover = Color.FromArgb(250, 250, 250);
        public static readonly Color Line = Color.FromArgb(20, 0, 0, 0);
        public static readonly Color Line2 = Color.FromArgb(30, 0, 0, 0);

        // 文字
        public static readonly Color Ink = Color.FromArgb(29, 29, 31);
        public static readonly Color Ink2 = Color.FromArgb(110, 110, 115);
        public static readonly Color Ink3 = Color.FromArgb(134, 134, 139);
        public static readonly Color Ink4 = Color.FromArgb(174, 174, 178);

        // 强调与状态
        public static readonly Color Blue = Color.FromArgb(0, 113, 227);
        public static readonly Color BlueHover = Color.FromArgb(0, 119, 237);
        public static readonly Color BlueSoft = Color.FromArgb(232, 242, 253);
        public static readonly Color Green = Color.FromArgb(29, 122, 76);
        public static readonly Color TrackOff = Color.FromArgb(210, 210, 215);
        public static readonly Color Danger = Color.FromArgb(179, 38, 30);

        // 状态圆点（柔和、非纯色）
        public static readonly Color DotOk = Color.FromArgb(52, 168, 96);
        public static readonly Color DotOff = Color.FromArgb(214, 78, 68);
        public static readonly Color DotIdle = Color.FromArgb(174, 174, 178);

        public static int Dp(float value, int dpi) => (int)Math.Round(value * dpi / 96f);
        public static int Dp(Control c, float value) => Dp(value, c.DeviceDpi);

        private static bool HasFont(string name)
        {
            foreach (var f in FontFamily.Families)
                if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static Font _font13, _font135, _font12, _font125, _font11, _font115, _font19, _font22, _font23, _font14, _fontMono11, _fontMono12, _fontBold13, _fontSemi14, _fontSemi19, _fontSemi22, _fontSemi23, _fontMed11, _fontMed125, _fontMed135, _fontMed14;
        private static int _fontDpi;

        private static void EnsureFonts(int dpi)
        {
            if (_fontDpi == dpi && _font13 != null) return;
            _fontDpi = dpi;
            string family = HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
            string mono = HasFont("Cascadia Mono") ? "Cascadia Mono" : "Consolas";

            // 以 CSS px 为基准，按 DPI 换算为像素字号（Point 会再被 GDI+ 放大一次，不可用）
            Func<float, FontStyle, string, Font> mk = (size, style, fam) =>
                new Font(fam, size * dpi / 96f, style, GraphicsUnit.Pixel);

            _font11 = mk(11, FontStyle.Regular, family);
            _font115 = mk(11.5f, FontStyle.Regular, family);
            _font12 = mk(12, FontStyle.Regular, family);
            _font125 = mk(12.5f, FontStyle.Regular, family);
            _font13 = mk(13, FontStyle.Regular, family);
            _font135 = mk(13.5f, FontStyle.Regular, family);
            _font14 = mk(14, FontStyle.Regular, family);
            _font19 = mk(19, FontStyle.Regular, family);
            _font22 = mk(22, FontStyle.Regular, family);
            _font23 = mk(23, FontStyle.Regular, family);
            _fontMono11 = mk(11, FontStyle.Regular, mono);
            _fontMono12 = mk(12, FontStyle.Regular, mono);
            _fontBold13 = mk(13, FontStyle.Bold, family);
            _fontSemi14 = mk(14, FontStyle.Bold, family);
            _fontSemi19 = mk(19, FontStyle.Bold, family);
            _fontSemi22 = mk(22, FontStyle.Bold, family);
            _fontSemi23 = mk(23, FontStyle.Bold, family);
            _fontMed11 = mk(11, FontStyle.Bold, family);
            _fontMed125 = mk(12.5f, FontStyle.Bold, family);
            _fontMed135 = mk(13.5f, FontStyle.Bold, family);
            _fontMed14 = mk(14, FontStyle.Bold, family);
        }
        public static Font F(TextRole role, int dpi)
        {
            EnsureFonts(dpi);
            switch (role)
            {
                case TextRole.Caption: return _font11;
                case TextRole.SubCaption: return _font115;
                case TextRole.Body12: return _font12;
                case TextRole.Body125: return _font125;
                case TextRole.Body: return _font13;
                case TextRole.BodyStrong: return _fontMed135;
                case TextRole.RowName: return _fontMed135;
                case TextRole.Brand: return _fontSemi14;
                case TextRole.Title: return _fontSemi19;
                case TextRole.AboutTitle: return _fontSemi22;
                case TextRole.OnboardTitle: return _fontSemi23;
                case TextRole.MonoCaption: return _fontMono11;
                case TextRole.Mono: return _fontMono12;
                case TextRole.Medium11: return _fontMed11;
                case TextRole.Medium125: return _fontMed125;
                case TextRole.Nav: return _font14;
                case TextRole.NavActive: return _fontMed14;
                default: return _fontBold13;
            }
        }

        public static Font F(TextRole role, Control c) => F(role, c.DeviceDpi);

        public static void ApplyWindowChrome(Form form)
        {
            IntPtr h = form.Handle;
            int dark = 0; // 浅色标题栏
            DwmSetWindowAttribute(h, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(h, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE
        }

        public static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
        {
            using var path = RoundPath(r, radius);
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }

        public static void BorderRound(Graphics g, Color color, RectangleF r, float radius, float width)
        {
            using var path = RoundPath(r, radius);
            using var pen = new Pen(color, width);
            g.DrawPath(pen, path);
        }

        public static void DrawLine(Graphics g, Color color, float x1, float y1, float x2, float y2, float width = 1f)
        {
            using var pen = new Pen(color, width);
            g.DrawLine(pen, x1, y1, x2, y2);
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect,
            StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center,
            bool ellipsis = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            using var fmt = new StringFormat
            {
                Alignment = h,
                LineAlignment = v,
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.FitBlackBox,
                Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None
            };
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, rect, fmt);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }

    internal enum TextRole
    {
        Caption, SubCaption, Body12, Body125, Body, BodyStrong, RowName,
        Brand, Title, AboutTitle, OnboardTitle,
        MonoCaption, Mono, Medium11, Medium125, Bold, Nav, NavActive
    }
}
