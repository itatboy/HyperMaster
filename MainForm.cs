using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HyperMaster
{
    internal sealed class MainForm : Form
    {
        private enum View { Devices, Settings, About }

        private sealed class Device
        {
            public string BusId, VidPid, Name, State;
        }

        // 设备页头部各段高度（96 DPI 逻辑像素）
        private const int HeadH = 56;
        private const int ColH = 32;
        private const int SideW = 168;
        private const int NavTop = 20, NavH = 38, NavGap = 4, NavPadX = 10, NavBottom = 16;

        private readonly List<Device> _devices = new List<Device>();
        private readonly Bitmap _appIcon48 = Icons.AppBitmap(48);
        private readonly Bitmap _appIcon52 = Icons.AppBitmap(52);

        private bool _installed, _busy, _installing, _booted;
        private string _installError = "";
        private View _view = View.Devices;

        // 侧栏（固定宽度）
        private readonly Panel _sidebar = new Panel();
        private readonly HvCanvas _sidebarPaint = new HvCanvas();
        private readonly HvNavItem _navDevices = new HvNavItem(IconKind.Usb, "USB 设备");
        private readonly HvNavItem _navVm = new HvNavItem(IconKind.Vm, "虚拟机");
        private readonly HvNavItem _navAuto = new HvNavItem(IconKind.AutoMount, "自动挂载");
        private readonly HvNavItem _navSettings = new HvNavItem(IconKind.Settings, "设置");
        private readonly HvNavItem _navAbout = new HvNavItem(IconKind.About, "关于");

        // 主区
        private readonly Panel _stage = new Panel();
        private readonly Panel _viewDevices = new Panel();
        private readonly Panel _viewSettings = new Panel();
        private readonly Panel _viewAbout = new Panel();
        private readonly HvCanvas _devicesTop = new HvCanvas();
        private readonly Panel _tbody = new Panel();
        private readonly HvCanvas _empty = new HvCanvas();
        private readonly HvStatusDot _statusDot = new HvStatusDot();
        private readonly ToolTip _dotTip = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 4000 };

        // 未安装引导（位于设备页头部下方）
        private readonly Panel _onboard = new Panel();
        private readonly HvCanvas _onboardPaint = new HvCanvas();
        private readonly HvButton _installBtn = new HvButton("安装 usbipd-win", BtnKind.Primary);
        private readonly HvButton _manualBtn = new HvButton("手动下载安装程序", BtnKind.Link);

        // 设置页
        private readonly HvCanvas _settingsTop = new HvCanvas();
        private readonly HvCanvas _settingsPane = new HvCanvas();

        // 关于页
        private readonly HvCanvas _aboutPaint = new HvCanvas();

        private readonly HvToast _toast = new HvToast();
        private readonly System.Windows.Forms.Timer _autoTimer = new System.Windows.Forms.Timer { Interval = 3000 };

        private int Dp(float v) => Theme.Dp(v, DeviceDpi);
        private int SidebarAboutY => ClientSize.Height - Dp(NavBottom) - Dp(NavH);
        private int SidebarSettingsY => SidebarAboutY - Dp(NavGap) - Dp(NavH);

        public MainForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "HyperMaster";
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(900, 600);
            Size = new Size(1140, 760);
            BackColor = Theme.Canvas;
            Font = Theme.F(TextRole.Body, DeviceDpi);
            DoubleBuffered = true;
            ShowInTaskbar = true;

            BuildSidebar();
            BuildStage();
            BuildDevices();
            BuildSettings();
            BuildAbout();

            Controls.Add(_sidebar);
            Controls.Add(_stage);
            Controls.Add(_toast);
            _toast.BringToFront();

            _navDevices.Click += (_, _) => SetView(View.Devices);
            _navSettings.Click += (_, _) => SetView(View.Settings);
            _navAbout.Click += (_, _) => SetView(View.About);
            _navVm.Enabled = false;
            _navAuto.Enabled = false;

            _installBtn.Click += async (_, _) => await InstallUsbipd();
            _manualBtn.Click += (_, _) => OpenUrl("https://github.com/dorssel/usbipd-win/releases/latest");

            // 自动刷新始终开启，仅设备页可见时执行
            _autoTimer.Tick += async (_, _) =>
            {
                if (_installed && _view == View.Devices && !_busy)
                    await RefreshDevices();
            };

            Shown += async (_, _) =>
            {
                Theme.ApplyWindowChrome(this);
                SetView(View.Devices);
                await Boot();
                _autoTimer.Start();
            };
            FormClosed += (_, _) => { _autoTimer.Stop(); _dotTip.Dispose(); _appIcon48.Dispose(); _appIcon52.Dispose(); };
        }

        private void BuildSidebar()
        {
            _sidebar.BackColor = Theme.Canvas;
            _sidebar.Controls.Add(_sidebarPaint);
            // 侧栏只保留底部（设置/关于）分隔线，不显示图标与标题
            _sidebarPaint.Draw = g =>
            {
                int sepY = SidebarSettingsY - Dp(12);
                Theme.DrawLine(g, Theme.Line, Dp(12), sepY, _sidebar.Width - Dp(12), sepY);
            };
            _sidebar.Controls.AddRange(new Control[] { _navDevices, _navVm, _navAuto, _navSettings, _navAbout });
            _sidebarPaint.SendToBack(); // WinForms: index 0 为最上层，画布须沉底
        }

        private void BuildStage()
        {
            _stage.BackColor = Theme.Surface;
            _stage.Controls.Add(_viewDevices);
            _stage.Controls.Add(_viewSettings);
            _stage.Controls.Add(_viewAbout);
            _viewDevices.BackColor = Theme.Surface;
            _viewSettings.BackColor = Theme.Surface;
            _viewAbout.BackColor = Theme.Surface;
        }

        private void BuildDevices()
        {
            _devicesTop.Draw = g =>
            {
                int w = _devicesTop.Width;
                int headH = Dp(HeadH), colH = Dp(ColH);

                Theme.DrawText(g, "USB 设备", Theme.F(TextRole.Title, DeviceDpi), Theme.Ink,
                    new RectangleF(Dp(24), 0, Math.Max(Dp(80), w - Dp(280)), headH));

                Theme.DrawLine(g, Theme.Line, 0, headH, w, headH);
                if (!_installed) return;

                // 仅两列：设备 / 共享；右边界与设备行共用同一参考宽度，保证列对齐
                int tableW = TableWidth();
                var f = Theme.F(TextRole.Medium11, DeviceDpi);
                float pad = Dp(24);
                Theme.DrawText(g, "设备", f, Theme.Ink3,
                    new RectangleF(pad, headH, Math.Max(Dp(60), tableW - pad - Dp(24) - Dp(36) - Dp(20) - pad), colH));
                Theme.DrawText(g, "共享", f, Theme.Ink3,
                    new RectangleF(tableW - pad - Dp(36), headH, Dp(36), colH), StringAlignment.Center);
                Theme.DrawLine(g, Theme.Line, 0, headH + colH, w, headH + colH);
            };

            _tbody.AutoScroll = true;
            _tbody.BackColor = Theme.Surface;
            _empty.BackColor = Theme.Surface;
            _empty.Visible = false;
            _empty.Draw = g =>
            {
                Theme.DrawText(g, "未检测到可共享的 USB 设备", Theme.F(TextRole.Body, DeviceDpi), Theme.Ink3,
                    new RectangleF(0, Dp(60), TableWidth(), Dp(30)), StringAlignment.Center);
            };

            // 未安装引导
            _onboard.BackColor = Theme.Surface;
            _onboardPaint.Draw = g =>
            {
                int w = _onboardPaint.Width, h = _onboardPaint.Height;
                int cx = w / 2, cy = h / 2;
                int icon = Dp(48);
                g.DrawImage(_appIcon48, cx - icon / 2, cy - Dp(200), icon, icon);
                Theme.DrawText(g, "需要安装 usbipd-win", Theme.F(TextRole.OnboardTitle, DeviceDpi), Theme.Ink,
                    new RectangleF(cx - Dp(200), cy - Dp(130), Dp(400), Dp(34)), StringAlignment.Center);
                Theme.DrawText(g, "安装官方驱动与后台服务后，",
                    Theme.F(TextRole.Body, DeviceDpi), Theme.Ink2,
                    new RectangleF(cx - Dp(200), cy - Dp(88), Dp(400), Dp(20)), StringAlignment.Center);
                Theme.DrawText(g, "即可把物理 USB 设备共享给 WSL 与 Hyper-V 虚拟机。",
                    Theme.F(TextRole.Body, DeviceDpi), Theme.Ink2,
                    new RectangleF(cx - Dp(200), cy - Dp(66), Dp(400), Dp(20)), StringAlignment.Center);
                Theme.DrawText(g, "需要管理员权限 · 支持 Windows 10 / 11",
                    Theme.F(TextRole.Caption, DeviceDpi), Theme.Ink3,
                    new RectangleF(cx - Dp(200), cy + Dp(96), Dp(400), Dp(20)), StringAlignment.Center);
                if (!string.IsNullOrEmpty(_installError))
                {
                    Theme.DrawText(g, _installError, Theme.F(TextRole.MonoCaption, DeviceDpi), Theme.Danger,
                        new RectangleF(cx - Dp(200), cy + Dp(124), Dp(400), Dp(60)), StringAlignment.Center, StringAlignment.Near);
                }
            };
            _onboard.Controls.Add(_onboardPaint);
            _onboard.Controls.Add(_installBtn);
            _onboard.Controls.Add(_manualBtn);
            _onboardPaint.SendToBack();

            _viewDevices.Controls.Add(_onboard);
            _viewDevices.Controls.Add(_tbody);
            _viewDevices.Controls.Add(_empty);
            _viewDevices.Controls.Add(_devicesTop);
            _viewDevices.Controls.Add(_statusDot);
            _devicesTop.SendToBack();
            _onboard.BringToFront();
            _statusDot.BringToFront();
        }

        private void BuildSettings()
        {
            _viewSettings.Controls.Add(_settingsTop);
            _viewSettings.Controls.Add(_settingsPane);
            _settingsPane.SendToBack();
            _settingsTop.SendToBack();

            _settingsTop.Draw = g =>
            {
                int w = _settingsTop.Width;
                Theme.DrawText(g, "设置", Theme.F(TextRole.Title, DeviceDpi), Theme.Ink,
                    new RectangleF(Dp(24), Dp(10), w - Dp(48), Dp(28)));
                Theme.DrawLine(g, Theme.Line, 0, Dp(62), w, Dp(62));
            };

            _settingsPane.Draw = g =>
            {
                int x = Dp(32), y = Dp(28), w = Math.Min(Dp(520), _settingsPane.Width - Dp(64));
                int h = Dp(52);
                Theme.FillRound(g, Theme.Surface, new RectangleF(x, y, w, h), Dp(10));
                Theme.BorderRound(g, Theme.Line, new RectangleF(x, y, w, h), Dp(10), 1f);
                Theme.DrawText(g, "管理员权限", Theme.F(TextRole.Body, DeviceDpi), Theme.Ink,
                    new RectangleF(x + Dp(16), y + Dp(8), w - Dp(180), Dp(20)));
                Theme.DrawText(g, "已以管理员身份运行，可共享与取消共享设备", Theme.F(TextRole.Caption, DeviceDpi), Theme.Ink3,
                    new RectangleF(x + Dp(16), y + Dp(28), w - Dp(32), Dp(18)));
            };
        }

        private void BuildAbout()
        {
            _viewAbout.Controls.Add(_aboutPaint);
            _aboutPaint.SendToBack();
            _aboutPaint.Draw = g =>
            {
                int w = _viewAbout.Width, h = _viewAbout.Height;
                int cx = w / 2;
                int icon = Dp(52);
                g.DrawImage(_appIcon52, cx - icon / 2, h / 2 - Dp(180), icon, icon);
                Theme.DrawText(g, "HyperMaster", Theme.F(TextRole.AboutTitle, DeviceDpi), Theme.Ink,
                    new RectangleF(cx - Dp(160), h / 2 - Dp(110), Dp(320), Dp(32)), StringAlignment.Center);
                Theme.DrawText(g, "版本 1.0", Theme.F(TextRole.Body12, DeviceDpi), Theme.Ink3,
                    new RectangleF(cx - Dp(160), h / 2 - Dp(76), Dp(320), Dp(20)), StringAlignment.Center);
                Theme.DrawText(g, "Hyper-V 的轻量图形界面，",
                    Theme.F(TextRole.Body, DeviceDpi), Theme.Ink2,
                    new RectangleF(cx - Dp(200), h / 2 - Dp(34), Dp(400), Dp(20)), StringAlignment.Center);
                Theme.DrawText(g, "让虚拟机与外设连接更简单。",
                    Theme.F(TextRole.Body, DeviceDpi), Theme.Ink2,
                    new RectangleF(cx - Dp(200), h / 2 - Dp(12), Dp(400), Dp(20)), StringAlignment.Center);
                Theme.DrawText(g, "Windows 10 / 11 · 免安装运行", Theme.F(TextRole.Caption, DeviceDpi), Theme.Ink3,
                    new RectangleF(cx - Dp(160), h / 2 + Dp(40), Dp(320), Dp(20)), StringAlignment.Center);
            };
        }

        private void SetView(View v)
        {
            _view = v;
            _navDevices.Active = v == View.Devices;
            _navSettings.Active = v == View.Settings;
            _navAbout.Active = v == View.About;
            _viewDevices.Visible = v == View.Devices;
            _viewSettings.Visible = v == View.Settings;
            _viewAbout.Visible = v == View.About;
            Relayout();
        }

        // 设备表格（行与表头）的参考宽度：滚动条宽度始终预留，避免右侧控件被滚动条或面板边缘压住
        private int TableWidth()
        {
            int w = _tbody.ClientSize.Width;
            if (w <= 0) w = _stage.Width;
            // 滚动条已显示时 ClientSize 已扣除其宽度，仅在未显示时预留，避免重复扣减
            return Math.Max(Dp(240), w - (_tbody.VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth));
        }

        // 同步头部状态圆点的颜色与悬停提示
        private void ApplyStatus()
        {
            var state = !_booted ? HvStatusDot.DotState.Idle : _installed ? HvStatusDot.DotState.Ok : HvStatusDot.DotState.Off;
            _statusDot.State = state;
            string tip = !_booted ? "正在检测 usbipd…" : _installed ? "usbipd 已安装" : "usbipd 尚未安装";
            if (_dotTip.GetToolTip(_statusDot) != tip) _dotTip.SetToolTip(_statusDot, tip);
        }

        private void Relayout()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            int sideW = Dp(SideW);
            _sidebar.Bounds = new Rectangle(0, 0, sideW, ClientSize.Height);
            _stage.Bounds = new Rectangle(sideW, 0, ClientSize.Width - sideW, ClientSize.Height);

            // 侧栏内部：顶部不再留给图标与标题
            _sidebarPaint.Bounds = new Rectangle(0, 0, sideW, ClientSize.Height);
            int navX = Dp(NavPadX), navW = sideW - Dp(NavPadX * 2), navY = Dp(NavTop), navH = Dp(NavH), navGap = Dp(NavGap);
            _navDevices.Bounds = new Rectangle(navX, navY, navW, navH);
            _navVm.Bounds = new Rectangle(navX, navY + navH + navGap, navW, navH);
            _navAuto.Bounds = new Rectangle(navX, navY + (navH + navGap) * 2, navW, navH);
            int bottomY = SidebarSettingsY;
            _navSettings.Bounds = new Rectangle(navX, bottomY, navW, navH);
            _navAbout.Bounds = new Rectangle(navX, bottomY + navH + navGap, navW, navH);

            // 各视图铺满主区
            foreach (var v in new[] { _viewDevices, _viewSettings, _viewAbout })
                v.Bounds = new Rectangle(0, 0, _stage.Width, _stage.Height);

            // 设备视图
            int headH = Dp(HeadH), colH = Dp(ColH), topH = headH + colH;
            _devicesTop.Bounds = new Rectangle(0, 0, _stage.Width, topH);
            // 状态圆点与「共享」列（表头文字 / 开关）同轴居中，落在共享列正上方
            int dotBox = Dp(20);
            int shareCenter = TableWidth() - Dp(24) - Dp(18);
            _statusDot.Bounds = new Rectangle(shareCenter - dotBox / 2, (headH - dotBox) / 2, dotBox, dotBox);
            ApplyStatus();

            int bodyY = _installed ? topH : headH;
            int bodyH = Math.Max(Dp(20), _stage.Height - bodyY);
            _tbody.Visible = _installed;
            _tbody.Bounds = new Rectangle(0, bodyY, _stage.Width, bodyH);
            _empty.Bounds = new Rectangle(0, bodyY, _stage.Width, bodyH);

            _onboard.Visible = _booted && !_installed;
            _onboard.Bounds = new Rectangle(0, headH, _stage.Width, Math.Max(Dp(20), _stage.Height - headH));
            _onboardPaint.Bounds = new Rectangle(0, 0, _onboard.Width, _onboard.Height);
            int ocx = _onboard.Width / 2, ocy = _onboard.Height / 2;
            _installBtn.Bounds = new Rectangle(ocx - Dp(84), ocy - Dp(28), Dp(168), Dp(38));
            _manualBtn.Bounds = new Rectangle(ocx - Dp(110), ocy + Dp(50), Dp(220), Dp(28));

            // 设置视图
            _settingsTop.Bounds = new Rectangle(0, 0, _stage.Width, Dp(62));
            _settingsPane.Bounds = new Rectangle(0, Dp(62), _stage.Width, Math.Max(Dp(20), _stage.Height - Dp(62)));
            _settingsPane.Redraw();

            // 关于页
            _aboutPaint.Bounds = new Rectangle(0, 0, _stage.Width, _stage.Height);

            // Toast
            int toastW = Math.Min(Dp(520), Math.Max(Dp(160), _toastWidth()));
            _toast.Bounds = new Rectangle((ClientSize.Width - toastW) / 2, ClientSize.Height - Dp(26) - Dp(34), toastW, Dp(34));

            RenderRows();
            _sidebarPaint.Redraw();
            _devicesTop.Redraw();
            _empty.Redraw();
            _aboutPaint.Redraw();
            _onboardPaint.Redraw();
        }

        private int _toastWidth()
        {
            return _toastWidth(_toast.Message);
        }

        private int _toastWidth(string msg)
        {
            if (string.IsNullOrEmpty(msg)) msg = " ";
            using var g = CreateGraphics();
            return (int)Math.Ceiling(g.MeasureString(msg, Theme.F(TextRole.Body125, DeviceDpi)).Width) + Dp(32);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }
        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            Relayout();
        }

        private async Task Boot()
        {
            try
            {
                var status = await Task.Run(() => Usbipd.GetStatus());
                _installed = Convert.ToBoolean(status["installed"]);
                if (_installed) await RefreshDevices();
            }
            catch { }
            finally
            {
                _booted = true;
                SetView(View.Devices);
            }
        }

        private async Task RefreshDevices()
        {
            if (_busy || !_installed) return;
            _busy = true;
            try
            {
                var result = await Task.Run(() => Usbipd.GetDevices());
                if (result.ContainsKey("error") && result["error"] != null)
                    throw new Exception(result["error"].ToString());
                var arr = result["devices"] as System.Collections.IEnumerable;
                var list = new List<Device>();
                if (arr != null)
                {
                    foreach (var item in arr)
                    {
                        var d = (Dictionary<string, object>)item;
                        list.Add(new Device
                        {
                            BusId = Get(d, "busid"), VidPid = Get(d, "vidpid"),
                            Name = Get(d, "name"), State = Get(d, "state")
                        });
                    }
                }
                _devices.Clear();
                _devices.AddRange(list);
            }
            catch { }
            finally { _busy = false; Ui(() => { RenderRows(); _devicesTop.Redraw(); }); }
        }

        private static string Get(Dictionary<string, object> d, string key) =>
            d.TryGetValue(key, out var v) && v != null ? v.ToString() : "";

        private void RenderRows()
        {
            if (!IsHandleCreated || IsDisposed) return;
            _tbody.SuspendLayout();
            var existing = new Dictionary<string, HvDeviceRow>();
            foreach (HvDeviceRow row in _tbody.Controls)
                existing[row.BusId] = row;

            foreach (var kv in existing)
            {
                if (!_devices.Any(d => d.BusId == kv.Key)) { _tbody.Controls.Remove(kv.Value); kv.Value.Dispose(); }
            }
            int rowH = Dp(60);
            int rowW = TableWidth();
            int y = 0;
            foreach (var d in _devices)
            {
                if (!existing.TryGetValue(d.BusId, out var row))
                {
                    row = new HvDeviceRow(d.BusId, d.Name, d.VidPid, d.State);
                    row.ToggleRequested += (_, busId) => Ui(() => { _ = ToggleShare(busId); });
                    _tbody.Controls.Add(row);
                }
                else
                {
                    row.Update(d.Name, d.VidPid, d.State);
                }
                row.Bounds = new Rectangle(0, y, rowW, rowH);
                y += rowH;
            }
            _tbody.AutoScrollMinSize = new Size(0, y);
            _tbody.ResumeLayout();
            _empty.Visible = _installed && _view == View.Devices && _devices.Count == 0;
            _empty.Redraw();
            _devicesTop.Redraw();
        }

        private async Task ToggleShare(string busId)
        {
            var d = _devices.FirstOrDefault(x => x.BusId == busId);
            if (d == null || _busy) return;
            bool sharing = d.State == "none";
            try
            {
                _busy = true;
                if (sharing)
                {
                    Check(await Task.Run(() => Usbipd.InvokePrivileged("bind", busId)));
                }
                else
                {
                    if (d.State == "attached")
                        Check(await Task.Run(() => Usbipd.Detach(busId)));
                    Check(await Task.Run(() => Usbipd.InvokePrivileged("unbind", busId)));
                }
                await RefreshDevices();
                Toast(sharing ? "已设为共享" : "已取消共享");
            }
            catch (Exception ex) { Toast(ex.Message); await RefreshDevices(); }
            finally { _busy = false; }
        }

        private static void Check(Dictionary<string, object> r)
        {
            if (r.TryGetValue("error", out var e) && e != null)
                throw new Exception(e.ToString());
        }

        private async Task InstallUsbipd()
        {
            if (_installing) return;
            _installing = true;
            _installError = "";
            _installBtn.Enabled = false;
            _installBtn.Text = "正在安装…";
            try
            {
                var result = await Task.Run(() => Usbipd.Install());
                if (result.TryGetValue("error", out var e) && e != null) throw new Exception(e.ToString());

                var status = await Task.Run(() => Usbipd.GetStatus());
                _installed = Convert.ToBoolean(status["installed"]);
                if (_installed)
                {
                    await RefreshDevices();
                    Toast("安装完成");
                }
                else
                {
                    _installError = "尚未检测到 usbipd-win，请确认安装程序已完成，然后重启本工具。";
                }
            }
            catch (Exception ex)
            {
                _installError = ex.Message;
            }
            finally
            {
                _installing = false;
                _installBtn.Enabled = true;
                _installBtn.Text = "重试安装";
                SetView(View.Devices);
            }
        }

        private void Toast(string msg)
        {
            Ui(() =>
            {
                int w = _toastWidth(msg);
                _toast.Bounds = new Rectangle((ClientSize.Width - w) / 2, ClientSize.Height - Dp(26) - Dp(34), w, Dp(34));
                _toast.Show(msg);
            });
        }

        private void Ui(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(new Action(() => { if (!IsDisposed) action(); }));
                else action();
            }
            catch { }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }
    }
}
