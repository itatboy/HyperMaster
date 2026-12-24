using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HyperMaster
{
    internal enum BtnKind { Primary, Subtle, Link, Icon }

    /// <summary>双缓冲自绘控件基类：hover / pressed / 焦点环 / DPI 缩放。</summary>
    internal abstract class HvControl : Control
    {
        protected bool Hover, Pressed, FocusVisible;
        public Color Surface { get; set; } = Theme.Surface;

        protected HvControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.DoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
        }

        protected int Dp(float v) => Theme.Dp(v, DeviceDpi);
        protected Font F(TextRole role) => Theme.F(role, DeviceDpi);

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { FocusVisible = true; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { FocusVisible = false; Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys keyData) =>
            keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);

        protected void DrawFocus(Graphics g, RectangleF r, float radius)
        {
            // 定稿界面无焦点外框，保持视觉克制；保留方法便于后续扩展键盘焦点样式
        }
    }

    /// <summary>按钮：Primary 蓝色主操作 / Subtle 悬停填充 / Link 蓝色文字 / Icon 方形图标按钮。</summary>
    internal sealed class HvButton : HvControl, IButtonControl
    {
        private BtnKind _kind;
        private IconKind _icon;
        private bool _hasIcon;

        public HvButton(string text, BtnKind kind = BtnKind.Subtle)
        {
            _kind = kind;
            Text = text;
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = kind == BtnKind.Link ? Cursors.Hand : Cursors.Default;
            AccessibleRole = kind == BtnKind.Link ? AccessibleRole.Link : AccessibleRole.PushButton;
        }

        public HvButton(IconKind icon, string tip = "")
        {
            _kind = BtnKind.Icon;
            _icon = icon;
            _hasIcon = true;
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = tip;
            if (!string.IsNullOrEmpty(tip)) new ToolTip().SetToolTip(this, tip);
        }

        public BtnKind Kind => _kind;
        public bool Active { get; set; }
        public int ButtonHeight { get; set; } = 34;
        public int MinWidth { get; set; }
        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (DialogResult != DialogResult.None && FindForm() != null)
                FindForm().DialogResult = DialogResult;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && e.Modifiers == Keys.None)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                PerformClick();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0, 0, Width, Height);
            float radius = Dp(7);
            Color fore = Theme.Ink;
            bool enabled = Enabled;

            if (_kind == BtnKind.Primary)
            {
                Color fill = !enabled ? Color.FromArgb(115, 184, 245) :
                             Pressed ? Color.FromArgb(0, 96, 194) : Hover ? Theme.BlueHover : Theme.Blue;
                Theme.FillRound(g, fill, r, radius);
                fore = Color.White;
            }
            else if (_kind == BtnKind.Icon)
            {
                if (Active) Theme.FillRound(g, Theme.BlueSoft, r, radius);
                else if (enabled && (Hover || Pressed)) Theme.FillRound(g, Theme.Canvas, r, radius);
                fore = Active ? Theme.Blue : enabled ? (Hover ? Theme.Ink : Theme.Ink2) : Theme.Ink4;
            }
            else if (_kind == BtnKind.Subtle)
            {
                if (enabled && (Hover || Pressed)) Theme.FillRound(g, Theme.Canvas, r, radius);
                fore = enabled ? Theme.Ink : Theme.Ink4;
            }
            else // Link
            {
                fore = !enabled ? Theme.Ink4 : Theme.Blue;
            }

            if (_hasIcon)
            {
                Icons.Draw(g, _icon, new RectangleF(0, 0, Width, Height), fore, 1f);
            }
            else if (!string.IsNullOrEmpty(Text))
            {
                var font = _kind == BtnKind.Link ? F(TextRole.Medium125) : F(TextRole.Body125);
                if (_kind == BtnKind.Link && Hover)
                {
                    using var ul = new Font(font, FontStyle.Underline);
                    Theme.DrawText(g, Text, ul, fore, r, StringAlignment.Center, StringAlignment.Center);
                }
                else
                {
                    Theme.DrawText(g, Text, font, fore, r, StringAlignment.Center, StringAlignment.Center);
                }
            }
            DrawFocus(g, r, radius);
        }
    }

    /// <summary>iOS 风格开关（36 x 21）。</summary>
    internal sealed class HvToggle : HvControl
    {
        private bool _checked;
        public event EventHandler Toggled;

        public HvToggle()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked
        {
            get => _checked;
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }

        public void Flip()
        {
            if (!Enabled) return;
            _checked = !_checked;
            Invalidate();
            Toggled?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Flip(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && e.Modifiers == Keys.None)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Flip();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Math.Min(Height, Dp(21));
            // 轨道整体收在控件边界内（左右各留 1px），否则右侧圆角会被控件边缘裁平
            var r = new RectangleF(Dp(1), (Height - h) / 2f, Width - Dp(2), h);
            float rad = r.Height / 2f;
            Theme.FillRound(g, _checked ? Theme.Blue : Theme.TrackOff, r, rad);

            float knob = h - Dp(4);
            float x = _checked ? r.Right - Dp(2) - knob : r.Left + Dp(2);
            float y = r.Top + Dp(2);
            using (var shadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0)))
                g.FillEllipse(shadow, x, y + Dp(1), knob, knob);
            Theme.FillRound(g, Color.White, new RectangleF(x, y, knob, knob), knob / 2f);
            DrawFocus(g, r, rad);
        }
    }

    /// <summary>侧栏导航项：17px 图标 + 14px 文字，激活项半粗蓝字，禁用占位项弱化。</summary>
    internal sealed class HvNavItem : HvControl
    {
        private readonly IconKind _icon;
        private bool _active;

        public HvNavItem(IconKind icon, string text)
        {
            _icon = icon;
            Text = text;
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
        }

        public bool Active
        {
            get => _active;
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0, 0, Width, Height);
            float rad = Dp(8);
            bool enabled = Enabled;
            if (_active) Theme.FillRound(g, Theme.BlueSoft, r, rad);
            else if (enabled && Hover) Theme.FillRound(g, Color.FromArgb(10, 0, 0, 0), r, rad);

            // 文字与图标同色：启用项用主墨色保证存在感，激活项用强调蓝，禁用占位项退到第三级灰
            Color color = !enabled ? Theme.Ink3 : _active ? Theme.Blue : Theme.Ink;
            float iconBox = Dp(17);
            float x = Dp(11);
            Icons.Draw(g, _icon, new RectangleF(x, (Height - iconBox) / 2f, iconBox, iconBox), color, 1.1f);
            var font = F(_active ? TextRole.NavActive : TextRole.Nav);
            Theme.DrawText(g, Text, font, color,
                new RectangleF(x + iconBox + Dp(10), 0, Width - x - iconBox - Dp(18), Height));
            DrawFocus(g, r, rad);
        }
    }

    /// <summary>设备行：左侧设备名 + BUSID·VID:PID 副标题，右侧共享开关。</summary>
    internal sealed class HvDeviceRow : HvControl
    {
        private readonly HvToggle _toggle = new HvToggle();
        public string BusId { get; private set; }
        public string DeviceName { get; private set; }
        public string VidPid { get; private set; }
        public string State { get; private set; }
        public event EventHandler<string> ToggleRequested;

        public HvDeviceRow(string busId, string name, string vidPid, string state)
        {
            BusId = busId; DeviceName = name; VidPid = vidPid; State = state;
            _toggle.Checked = state != "none";
            _toggle.Toggled += (_, _) => ToggleRequested?.Invoke(this, BusId);
            Controls.Add(_toggle);
        }

        public void Update(string name, string vidPid, string state)
        {
            DeviceName = name; VidPid = vidPid; State = state;
            _toggle.Checked = state != "none";
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int right = Dp(24), sw = Dp(36);
            _toggle.Bounds = new Rectangle(Width - right - sw, (Height - Dp(21)) / 2, sw, Dp(21));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Hover) { using var hb = new SolidBrush(Theme.Hover); g.FillRectangle(hb, 0, 0, Width, Height); }

            float pad = Dp(24);
            float textW = Math.Max(Dp(60), Width - pad - Dp(24) - Dp(36) - Dp(20) - pad);

            Theme.DrawText(g, DeviceName, F(TextRole.RowName), Theme.Ink, new RectangleF(pad, Height / 2f - Dp(17), textW, Dp(20)));
            string sub = string.IsNullOrEmpty(VidPid) ? BusId : BusId + " · " + VidPid;
            Theme.DrawText(g, sub, F(TextRole.MonoCaption), Theme.Ink3, new RectangleF(pad, Height / 2f + Dp(3), textW, Dp(18)));

            Theme.DrawLine(g, Theme.Line, 0, Height - 1, Width, Height - 1);
        }
    }

    /// <summary>状态圆点：小圆核心 + 同色淡晕，用于指示 usbipd 是否已安装。</summary>
    internal sealed class HvStatusDot : HvControl
    {
        public enum DotState { Idle, Ok, Off }

        private DotState _state = DotState.Idle;

        public HvStatusDot()
        {
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = Theme.Surface;
        }

        public DotState State
        {
            get => _state;
            set { if (_state != value) { _state = value; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color core = _state == DotState.Ok ? Theme.DotOk : _state == DotState.Off ? Theme.DotOff : Theme.DotIdle;
            float cx = Width / 2f, cy = Height / 2f;

            // 淡晕：同色 14% 不透明度，边缘柔和
            float halo = Dp(18);
            using (var hb = new SolidBrush(Color.FromArgb(36, core)))
                g.FillEllipse(hb, cx - halo / 2f, cy - halo / 2f, halo, halo);

            float dot = Dp(8);
            using (var b = new SolidBrush(core))
                g.FillEllipse(b, cx - dot / 2f, cy - dot / 2f, dot, dot);
        }
    }

    /// <summary>通用自绘画布：用委托绘制标题栏、表头、分组卡片、关于页等区域。</summary>
    internal sealed class HvCanvas : HvControl
    {
        public Action<Graphics> Draw { get; set; }
        public HvCanvas() { SetStyle(ControlStyles.Selectable, false); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Draw?.Invoke(e.Graphics);
        }
        public void Redraw() => Invalidate();
    }

    /// <summary>底部 Toast 提示。</summary>
    internal sealed class HvToast : HvControl
    {
        private string _message = "";
        private double _alpha;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 30 };
        private readonly System.Windows.Forms.Timer _hide = new System.Windows.Forms.Timer { Interval = 3200 };

        public HvToast()
        {
            Visible = false;
            BackColor = Color.Transparent;
            _timer.Tick += (_, _) =>
            {
                _alpha += 0.12;
                if (_alpha >= 1) { _alpha = 1; _timer.Stop(); }
                Invalidate();
            };
            _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };
        }

        public string Message => _message;

        public void Show(string message)
        {
            _message = message;
            _alpha = 0;
            Visible = true;
            BringToFront();
            _timer.Start();
            _hide.Stop();
            _hide.Start();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Visible || string.IsNullOrEmpty(_message)) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int a = (int)Math.Round(235 * Math.Min(1, _alpha));
            Theme.FillRound(g, Color.FromArgb(a, 29, 29, 31),
                new RectangleF(0, 0, Width, Height), Dp(8));
            Theme.DrawText(g, _message, F(TextRole.Body125), Color.White,
                new RectangleF(Dp(16), 0, Width - Dp(32), Height), StringAlignment.Center, StringAlignment.Center);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Stop(); _hide.Stop(); _timer.Dispose(); _hide.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
