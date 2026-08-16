using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace NoiseMonitor
{
    public class MainForm : Form
    {
        private Config _cfg;
        private MicCapture _mic;
        private Recorder _recorder;
        private DataLogger _logger;
        private PreRollBuffer _preRoll;

        private double _currentDb = 0;
        private DateTime _forceActiveUntil = DateTime.MinValue;
        private DateTime _forcePauseUntil = DateTime.MinValue;
        private bool _allowClose = false;
        private DateTime _unlockUntil = DateTime.MinValue;
        private int _guardTick = 0;
        private bool _lastInWindow = false;
        private string _lastStatus = "初始化";
        private int _lowSignalSeconds = 0;

        private Label _lblDb, _lblStatus, _lblClock, _lblSub;
        private Panel _spark;
        private List<double> _sparkData = new List<double>();
        private ContextMenuStrip _menu;
        private NotifyIcon _tray;
        private Timer _uiTimer, _engineTimer;

        private Point _dragStart;
        private bool _dragging;

        public MainForm(Config cfg)
        {
            _cfg = cfg;
            _logger = new DataLogger(cfg);
            _recorder = new Recorder(cfg);

            BuildUi();
            BuildMenu();
            BuildTray();

            _uiTimer = new Timer();
            _uiTimer.Interval = 200;
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            _engineTimer = new Timer();
            _engineTimer.Interval = 1000;
            _engineTimer.Tick += OnEngineTick;
            _engineTimer.Start();
        }

        private void BuildUi()
        {
            Text = AppInfo.MainWindowTitle;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(22, 24, 34);
            ClientSize = new Size(210, 138);
            if (_cfg.FloatX >= 0 && _cfg.FloatY >= 0)
            {
                try { Location = new Point(_cfg.FloatX, _cfg.FloatY); }
                catch { }
            }
            Font = ChartPainter.GetFont(9f, false);

            _lblDb = new Label();
            _lblDb.Text = "--.- dB";
            _lblDb.ForeColor = Color.FromArgb(90, 200, 120);
            _lblDb.Font = ChartPainter.GetFont(28f, true);
            _lblDb.Location = new Point(8, 4);
            _lblDb.AutoSize = false;
            _lblDb.Size = new Size(194, 46);
            _lblDb.TextAlign = ContentAlignment.MiddleCenter;

            _lblStatus = new Label();
            _lblStatus.Text = "初始化…";
            _lblStatus.ForeColor = Color.FromArgb(200, 210, 230);
            _lblStatus.Font = ChartPainter.GetFont(11f, true);
            _lblStatus.Location = new Point(8, 52);
            _lblStatus.AutoSize = false;
            _lblStatus.Size = new Size(194, 22);
            _lblStatus.TextAlign = ContentAlignment.MiddleCenter;

            _lblClock = new Label();
            _lblClock.Text = "";
            _lblClock.ForeColor = Color.FromArgb(170, 180, 205);
            _lblClock.Location = new Point(8, 76);
            _lblClock.AutoSize = false;
            _lblClock.Size = new Size(194, 20);
            _lblClock.TextAlign = ContentAlignment.MiddleCenter;

            _lblSub = new Label();
            _lblSub.Text = "";
            _lblSub.ForeColor = Color.FromArgb(120, 130, 155);
            _lblSub.Location = new Point(8, 96);
            _lblSub.AutoSize = false;
            _lblSub.Size = new Size(194, 16);
            _lblSub.TextAlign = ContentAlignment.MiddleCenter;

            _spark = new Panel();
            _spark.Location = new Point(8, 116);
            _spark.Size = new Size(194, 18);
            _spark.Paint += OnSparkPaint;

            Controls.Add(_lblDb);
            Controls.Add(_lblStatus);
            Controls.Add(_lblClock);
            Controls.Add(_lblSub);
            Controls.Add(_spark);
        }

        private void BuildMenu()
        {
            _menu = new ContextMenuStrip();
            _menu.Font = ChartPainter.GetFont(9f, false);

            ToolStripMenuItem mStatus = new ToolStripMenuItem("状态：请稍候…");
            mStatus.Enabled = false;
            _menu.Items.Add(mStatus);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem mSettings = new ToolStripMenuItem("设置…");
            mSettings.Click += delegate { if (Unlock()) OpenSettings(); };
            _menu.Items.Add(mSettings);

            ToolStripMenuItem mForce = new ToolStripMenuItem("立即开始检测（至时段结束/最长1小时）");
            mForce.Click += delegate
            {
                if (!Unlock()) return;
                _forceActiveUntil = TimeUtil.CurrentSlotEnd(_cfg.Slots, DateTime.Now);
                Log.Info("手动强制开始检测至 " + _forceActiveUntil.ToString("HH:mm"));
            };
            _menu.Items.Add(mForce);

            ToolStripMenuItem mPause = new ToolStripMenuItem("暂停检测");
            mPause.Click += delegate
            {
                if (!Unlock()) return;
                _forcePauseUntil = TimeUtil.NextSlotStart(_cfg.Slots, DateTime.Now);
                Log.Info("手动暂停至 " + _forcePauseUntil.ToString("HH:mm"));
                StopMic();
            };
            _menu.Items.Add(mPause);

            ToolStripMenuItem mExport = new ToolStripMenuItem("导出今日数据…");
            mExport.Click += delegate { if (Unlock()) ExportToday(); };
            _menu.Items.Add(mExport);

            ToolStripMenuItem mData = new ToolStripMenuItem("打开数据目录");
            mData.Click += delegate
            {
                if (!Unlock()) return;
                try { System.Diagnostics.Process.Start("explorer.exe", _cfg.DataDirectory()); }
                catch { }
            };
            _menu.Items.Add(mData);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem mAbout = new ToolStripMenuItem("关于");
            mAbout.Click += delegate
            {
                MessageBox.Show("晚自习噪声监控 " + AppInfo.Version + "\n\n实时分贝检测 / 定时记录折线图 / 超阈值自动录音\n监督进程守护：主程序被杀会自动恢复。\n数据目录: " + _cfg.DataDirectory() + "\n配置文件: " + _cfg.ConfigPath,
                    "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            _menu.Items.Add(mAbout);

            ToolStripMenuItem mExit = new ToolStripMenuItem("退出程序");
            mExit.Click += delegate
            {
                if (!Unlock()) return;
                DialogResult r = MessageBox.Show("确定退出吗？（监督进程会自动把它重新拉起来，如需彻底停用请先卸载守护）",
                    "退出", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes)
                {
                    _allowClose = true;
                    Close();
                }
            };
            _menu.Items.Add(mExit);

            ContextMenuStrip = _menu;
        }

        private void BuildTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = MakeIcon(Color.Gray);
            _tray.Visible = true;
            _tray.Text = "晚自习噪声监控";
            _tray.DoubleClick += delegate
            {
                if (Unlock()) OpenSettings();
            };
            ContextMenuStrip trayMenu = new ContextMenuStrip();
            trayMenu.Font = ChartPainter.GetFont(9f, false);
            ToolStripMenuItem tSettings = new ToolStripMenuItem("设置…");
            tSettings.Click += delegate { if (Unlock()) OpenSettings(); };
            trayMenu.Items.Add(tSettings);
            ToolStripMenuItem tExport = new ToolStripMenuItem("导出今日数据…");
            tExport.Click += delegate { if (Unlock()) ExportToday(); };
            trayMenu.Items.Add(tExport);
            ToolStripMenuItem tExit = new ToolStripMenuItem("退出程序");
            tExit.Click += delegate
            {
                if (!Unlock()) return;
                DialogResult r = MessageBox.Show("确定退出吗？（监督进程会自动把它重新拉起来）",
                    "退出", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes) { _allowClose = true; Close(); }
            };
            trayMenu.Items.Add(tExit);
            _tray.ContextMenuStrip = trayMenu;
        }

        private static Icon MakeIcon(Color c)
        {
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(c))
                    g.FillEllipse(b, 2, 2, 12, 12);
            }
            IntPtr h = bmp.GetHicon();
            Icon ic = (Icon)Icon.FromHandle(h).Clone();
            Native.CloseHandle(h);
            bmp.Dispose();
            return ic;
        }

        // ---------- 密码锁 ----------
        private bool Unlock()
        {
            if (DateTime.Now < _unlockUntil) return true;
            using (PasswordDialog dlg = new PasswordDialog("需要密码"))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (Hash.Sha256Hex(dlg.Password) == _cfg.PasswordHash)
                    {
                        _unlockUntil = DateTime.Now.AddMinutes(10);
                        return true;
                    }
                    MessageBox.Show("密码错误", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            return false;
        }

        private void OpenSettings()
        {
            using (SettingsForm f = new SettingsForm(_cfg, delegate { return _currentDb; }))
            {
                f.ShowDialog(this);
            }
            _unlockUntil = DateTime.MinValue; // 关闭设置后重新上锁
        }

        // ---------- 检测引擎 ----------
        private void OnEngineTick(object sender, EventArgs e)
        {
            try
            {
                DateTime now = DateTime.Now;
                bool inSlot = TimeUtil.InAnySlot(_cfg.Slots, now);
                if (_forceActiveUntil > now) inSlot = true;
                else if (_forcePauseUntil > now) inSlot = false;

                if (inSlot && _mic == null) StartMic();
                else if (!inSlot && _mic != null) StopMic();

                if (_mic != null)
                {
                    if (_mic.SampleRate != _cfg.SampleRate || _mic.DeviceId != (uint)_cfg.MicDeviceIndex)
                    {
                        // 采样率/设备变更：重启麦克风
                        StopMic();
                        StartMic();
                    }
                    if (_currentDb < 10)
                    {
                        _lowSignalSeconds++;
                        if (_lowSignalSeconds >= 5) _lastStatus = "无信号？检查麦克风";
                    }
                    else
                    {
                        _lowSignalSeconds = 0;
                    }
                    _logger.Tick(now, _currentDb, _recorder.Recording);
                }

                if (inSlot != _lastInWindow)
                {
                    _lastInWindow = inSlot;
                    Log.Info("状态切换: " + (inSlot ? "进入检测时段" : "进入待机"));
                }

                _guardTick++;
                if (_guardTick >= 10) // 每10秒检查守护
                {
                    _guardTick = 0;
                    CheckGuard();
                }
            }
            catch (Exception ex)
            {
                Log.Error("OnEngineTick: " + ex.Message);
            }
        }

        private DateTime _lastSvcAttempt = DateTime.MinValue;

        private void CheckGuard()
        {
            try
            {
                if (!ProcessUtil.IsWatchdogRunning())
                {
                    Log.Warn("看门狗进程不在，重新拉起");
                    ProcessUtil.LaunchWatchdog();
                }
                if (_cfg.AutostartEnabled && !ProcessUtil.IsServiceRunning() &&
                    (DateTime.Now - _lastSvcAttempt).TotalSeconds > 60)
                {
                    _lastSvcAttempt = DateTime.Now;
                    Log.Warn("守护服务未运行，尝试启动");
                    ProcessUtil.TryStartService();
                }
            }
            catch (Exception ex) { Log.Error("CheckGuard: " + ex.Message); }
        }

        private void StartMic()
        {
            try
            {
                if (MicCapture.DeviceCount == 0)
                {
                    _lastStatus = "无麦克风";
                    return;
                }
                _preRoll = new PreRollBuffer(_cfg.SampleRate * 2 * _cfg.PrerollSeconds);
                _recorder.SetPreRoll(_preRoll);
                _recorder.SetSampleRate(_cfg.SampleRate);

                _mic = new MicCapture();
                int blockBytes = _cfg.SampleRate * 2 / 10; // 100ms
                if (_cfg.MicDeviceIndex >= 0 && _cfg.MicDeviceIndex < MicCapture.DeviceCount)
                    _mic.Open(_cfg.SampleRate, blockBytes, (uint)_cfg.MicDeviceIndex);
                else
                    _mic.Open(_cfg.SampleRate, blockBytes);
                _mic.DataAvailable += OnMicData;
                _mic.Start();
                Log.Info("麦克风开启 " + _cfg.SampleRate + "Hz 设备=" +
                    (_cfg.MicDeviceIndex >= 0 ? MicCapture.DeviceName((uint)_cfg.MicDeviceIndex) : "系统默认"));
            }
            catch (MicException ex)
            {
                _lastStatus = "麦克风错误";
                Log.Error("StartMic: " + ex.Message);
                _mic = null;
            }
            catch (Exception ex)
            {
                _lastStatus = "麦克风错误";
                Log.Error("StartMic: " + ex.Message);
                _mic = null;
            }
        }

        private void StopMic()
        {
            MicCapture m = _mic;
            if (m == null) return;
            try { _recorder.ForceStop(DateTime.Now); }
            catch (Exception ex) { Log.Error("StopMic.ForceStop: " + ex.Message); }
            try { m.DataAvailable -= OnMicData; } catch { }
            try { m.Stop(); }
            catch (Exception ex) { Log.Error("StopMic.Stop: " + ex.Message); }
            try { m.Dispose(); }
            catch (Exception ex) { Log.Error("StopMic.Dispose: " + ex.Message); }
            _mic = null; // 无论如何都置空，避免状态卡在"录音中"
            Log.Info("麦克风关闭");
        }

        private void OnMicData(byte[] buf, int len)
        {
            try
            {
                double db = MicCapture.ComputeDb(buf, len, _cfg.DbBase, _cfg.CalibrationOffsetDb);
                _currentDb = db;
                _recorder.FeedDb(db, DateTime.Now);
                _recorder.FeedAudio(buf, len);
            }
            catch { }
        }

        // ---------- UI 刷新 ----------
        private void OnUiTick(object sender, EventArgs e)
        {
            try
            {
                DateTime now = DateTime.Now;
                bool inWindow = TimeUtil.InAnySlot(_cfg.Slots, now)
                    || _forceActiveUntil > now;
                if (_forcePauseUntil > now) inWindow = false;
                if (_mic != null && !inWindow)
                {
                    Log.Warn("UI发现不在检测时段但麦克风未停，强制停止");
                    StopMic();
                }
                bool recording = _recorder.Recording;

                string status;
                Color col;
                Color iconCol;
                if (_mic == null)
                {
                    if (inWindow)
                    {
                        status = "检测异常（麦克风未启动）";
                        col = Color.FromArgb(240, 170, 60);
                        iconCol = Color.Orange;
                    }
                    else
                    {
                        DateTime next = TimeUtil.NextSlotStart(_cfg.Slots, now);
                        status = "待机 · 下次 " + next.ToString("HH:mm");
                        col = Color.FromArgb(140, 150, 175);
                        iconCol = Color.Gray;
                    }
                }
                else if (recording)
                {
                    status = "录音中 ●";
                    col = Color.FromArgb(240, 90, 90);
                    iconCol = Color.Red;
                }
                else if (_lowSignalSeconds >= 5)
                {
                    status = "无信号？检查麦克风";
                    col = Color.FromArgb(240, 170, 60);
                    iconCol = Color.Orange;
                }
                else
                {
                    status = "检测中";
                    col = Color.FromArgb(90, 200, 120);
                    iconCol = Color.LimeGreen;
                }
                _lastStatus = status;

                _lblStatus.Text = status;
                _lblStatus.ForeColor = col;
                _lblDb.Text = _currentDb.ToString("0.0") + " dB";
                _lblDb.ForeColor = recording
                    ? Color.FromArgb(240, 90, 90)
                    : (_mic == null ? Color.FromArgb(140, 150, 175) : Color.FromArgb(90, 200, 120));
                _lblClock.Text = now.ToString("HH:mm:ss");
                string[] week = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                _lblSub.Text = now.ToString("M月d日 ") + week[(int)now.DayOfWeek] + "  录间:" + _cfg.SampleIntervalSeconds + "s";

                _sparkData.Add(_currentDb);
                if (_sparkData.Count > 240) _sparkData.RemoveAt(0);
                _spark.Invalidate();

                if (_tray != null)
                {
                    try { _tray.Icon = MakeIcon(iconCol); }
                    catch { }
                }
            }
            catch { }
        }

        private void OnSparkPaint(object sender, PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Rectangle r = _spark.ClientRectangle;
                g.Clear(Color.FromArgb(28, 31, 44));
                if (_sparkData.Count < 2) return;
                PointF[] pts = new PointF[_sparkData.Count];
                double min = 0, max = 200;
                for (int i = 0; i < _sparkData.Count; i++)
                {
                    double db = _sparkData[i];
                    if (db < min) db = min;
                    if (db > max) db = max;
                    float x = r.Left + (float)i / (_sparkData.Count - 1) * r.Width;
                    float y = r.Bottom - (float)((db - min) / (max - min)) * r.Height;
                    pts[i] = new PointF(x, y);
                }
                using (Pen p = new Pen(Color.FromArgb(90, 200, 120), 1f))
                    g.DrawLines(p, pts);
            }
            catch { }
        }

        // ---------- 拖拽 ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStart = e.Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point p = PointToScreen(e.Location);
                Location = new Point(p.X - _dragStart.X, p.Y - _dragStart.Y);
                _cfg.FloatX = Location.X;
                _cfg.FloatY = Location.Y;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            _cfg.Save();
        }

        // ---------- 关闭保护 ----------
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_allowClose)
            {
                e.Cancel = true;
                if (DateTime.Now >= _unlockUntil)
                {
                    MessageBox.Show("程序受密码保护，正在运行监控。\n如需操作请右键菜单输入密码。",
                        "晚自习噪声监控", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                _uiTimer.Stop();
                _engineTimer.Stop();
                StopMic();
                _cfg.Save();
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            }
            catch { }
            base.OnFormClosed(e);
        }

        // ---------- 导出 ----------
        private void ExportToday()
        {
            try
            {
                DateTime today = DateTime.Today;
                SaveFileDialog sfd = new SaveFileDialog();
                sfd.Filter = "PNG 图片|*.png";
                sfd.FileName = "噪声统计_" + today.ToString("yyyyMMdd") + ".png";
                sfd.Title = "导出今日折线图";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    List<SessionPoint> pts = DataLogger.LoadDay(_cfg, today);
                    using (Bitmap bmp = ChartPainter.Render(pts, 1400, 560, _cfg.RecordStartDb))
                        bmp.Save(sfd.FileName, ImageFormat.Png);
                    string csv = System.IO.Path.ChangeExtension(sfd.FileName, ".csv");
                    DataLogger.ExportCsv(_cfg, today, csv);
                    MessageBox.Show("已导出：\n" + sfd.FileName + "\n" + csv, "导出完成",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("导出失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
