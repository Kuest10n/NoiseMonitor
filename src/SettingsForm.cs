using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace NoiseMonitor
{
    public class SettingsForm : Form
    {
        private Config _cfg;
        private Func<double> _currentDbProvider;

        private TabControl _tabs;
        private TabPage _tpBase, _tpSlot, _tpChart, _tpData, _tpSecurity, _tpGuard;

        // 基础
        private NumericUpDown _udStartDb, _udStopDb, _udInterval, _udPreroll, _udConfirm, _udStopDelay, _udMin, _udMaxMin;
        private ComboBox _cbSampleRate;

        // 时段
        private ListBox _lbSlots;

        // 图表
        private PictureBox _pic;
        private DateTimePicker _dpDate;
        private List<SessionPoint> _chartPts = new List<SessionPoint>();

        // 数据
        private TextBox _txtDataDir;
        private NumericUpDown _udKeepDays;

        // 安全
        private TextBox _txtOldPwd, _txtNewPwd, _txtNewPwd2;

        // 守护
        private Label _lblSvc, _lblTask, _lblWd;

        public SettingsForm(Config cfg, Func<double> currentDbProvider)
        {
            _cfg = cfg;
            _currentDbProvider = currentDbProvider;
            Text = "设置 - 晚自习噪声监控";
            Font = ChartPainter.GetFont(9.5f, false);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(720, 560);
            MinimizeBox = false;
            MaximizeBox = false;

            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;

            _tpBase = new TabPage("基础参数");
            _tpSlot = new TabPage("检测时段");
            _tpChart = new TabPage("折线图");
            _tpData = new TabPage("数据存储");
            _tpSecurity = new TabPage("安全");
            _tpGuard = new TabPage("守护与自启");

            _tabs.TabPages.Add(_tpBase);
            _tabs.TabPages.Add(_tpSlot);
            _tabs.TabPages.Add(_tpChart);
            _tabs.TabPages.Add(_tpData);
            _tabs.TabPages.Add(_tpSecurity);
            _tabs.TabPages.Add(_tpGuard);

            Button btnSave = new Button();
            btnSave.Text = "保存设置";
            btnSave.Size = new Size(110, 34);
            btnSave.Location = new Point(ClientSize.Width - 240, ClientSize.Height - 52);
            btnSave.DialogResult = DialogResult.OK;
            btnSave.Click += delegate { ApplyAndSave(); };

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Size = new Size(100, 34);
            btnCancel.Location = new Point(ClientSize.Width - 120, ClientSize.Height - 52);
            btnCancel.DialogResult = DialogResult.Cancel;

            _tabs.Location = new Point(0, 0);
            _tabs.Size = new Size(ClientSize.Width, ClientSize.Height - 60);

            Controls.Add(_tabs);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            AcceptButton = btnSave;
            CancelButton = btnCancel;
            FormClosed += delegate { if (_micTimer != null) _micTimer.Stop(); };

            BuildBaseTab();
            BuildSlotTab();
            BuildChartTab();
            BuildDataTab();
            BuildSecurityTab();
            BuildGuardTab();
        }

        // ---------- 基础 ----------
        private void BuildBaseTab()
        {
            int y = 18;
            _udStartDb = AddNum(_tpBase, "自动开始录音阈值(dB)", 10, 199, _cfg.RecordStartDb, ref y);
            y += 6;
            _udStopDb = AddNum(_tpBase, "低于该值停止录音(dB)", 5, 199, _cfg.RecordStopDb, ref y);
            y += 6;
            _udConfirm = AddNum(_tpBase, "持续超过阈值(毫秒)后开始录音", 100, 30000, _cfg.RecordConfirmMs, ref y);
            y += 6;
            _udStopDelay = AddNum(_tpBase, "持续低于停止值(毫秒)后结束录音", 100, 60000, _cfg.RecordStopDelayMs, ref y);
            y += 6;
            _udPreroll = AddNum(_tpBase, "预录时长(秒，保留触发前的音频)", 0, 30, _cfg.PrerollSeconds, ref y);
            y += 6;
            _udInterval = AddNum(_tpBase, "折线图数据点间隔(秒)", 1, 3600, _cfg.SampleIntervalSeconds, ref y);
            y += 6;
            _udMin = AddNum(_tpBase, "最短录音时长(秒，更短则丢弃)", 1, 600, _cfg.MinRecordSeconds, ref y);
            y += 6;
            _udMaxMin = AddNum(_tpBase, "单段录音最长(分钟，自动分段)", 1, 240, _cfg.MaxRecordSeconds / 60, ref y);
            y += 6;

            Label lr = new Label();
            lr.Text = "采样率(Hz)：";
            lr.Location = new Point(18, y + 3);
            lr.AutoSize = true;
            _cbSampleRate = new ComboBox();
            _cbSampleRate.DropDownStyle = ComboBoxStyle.DropDownList;
            _cbSampleRate.Items.AddRange(new object[] { "8000", "16000", "22050", "44100" });
            _cbSampleRate.SelectedItem = _cfg.SampleRate.ToString();
            _cbSampleRate.Location = new Point(230, y);
            _cbSampleRate.Size = new Size(120, 24);
            _tpBase.Controls.Add(lr);
            _tpBase.Controls.Add(_cbSampleRate);

            Label lr2 = new Label();
            lr2.Text = "录音设备：";
            lr2.Location = new Point(18, y + 3);
            lr2.AutoSize = true;
            _cbMic = new ComboBox();
            _cbMic.DropDownStyle = ComboBoxStyle.DropDownList;
            _cbMic.Location = new Point(230, y);
            _cbMic.Size = new Size(300, 24);
            RefreshMicList();
            _tpBase.Controls.Add(lr2);
            _tpBase.Controls.Add(_cbMic);
            y += 34;

            Label ltest = new Label();
            ltest.Text = "实时分贝(麦克风测试)：";
            ltest.Location = new Point(18, y + 3);
            ltest.AutoSize = true;
            _lblMicTest = new Label();
            _lblMicTest.Text = "—";
            _lblMicTest.Location = new Point(230, y);
            _lblMicTest.AutoSize = true;
            _lblMicTest.ForeColor = Color.FromArgb(90, 200, 120);
            _lblMicTest.Font = ChartPainter.GetFont(13f, true);
            _tpBase.Controls.Add(ltest);
            _tpBase.Controls.Add(_lblMicTest);

            Button btnSound = new Button();
            btnSound.Text = "打开系统声音设置";
            btnSound.Location = new Point(400, y - 2);
            btnSound.Size = new Size(150, 30);
            btnSound.Click += delegate
            {
                try { System.Diagnostics.Process.Start("ms-settings:sound"); }
                catch { }
            };
            _tpBase.Controls.Add(btnSound);
            y += 36;

            Label hint = new Label();
            hint.Text = "提示：\n· 采样率越高音质越好、文件越大、占用略高。默认16000足够听清对话。\n· 阈值带迟滞：超过“开始阈值”持续一段时间才录音，低于“停止阈值”持续一段时间才停止，避免频繁开关。\n· 若分贝一直为0或很低：请到“打开系统声音设置”把麦克风音量调高、取消静音，再回来观察实时分贝。";
            hint.Location = new Point(18, y + 4);
            hint.AutoSize = false;
            hint.Size = new Size(680, 80);
            hint.ForeColor = Color.FromArgb(120, 130, 155);
            _tpBase.Controls.Add(hint);

            _micTimer = new Timer();
            _micTimer.Interval = 400;
            _micTimer.Tick += delegate
            {
                if (_currentDbProvider != null)
                {
                    double v = _currentDbProvider();
                    _lblMicTest.Text = v.ToString("0.0") + " dB";
                    _lblMicTest.ForeColor = v < 10
                        ? Color.FromArgb(240, 170, 60)
                        : Color.FromArgb(90, 200, 120);
                }
            };
            _micTimer.Start();
        }

        private ComboBox _cbMic;
        private Label _lblMicTest;
        private Timer _micTimer;

        private void RefreshMicList()
        {
            if (_cbMic == null) return;
            _cbMic.Items.Clear();
            _cbMic.Items.Add("系统默认 (自动选择)");
            string[] names = MicCapture.DeviceNames();
            for (int i = 0; i < names.Length; i++)
                _cbMic.Items.Add("设备" + i + ": " + names[i]);
            int sel = _cfg.MicDeviceIndex + 1;
            if (sel < 0) sel = 0;
            if (sel >= _cbMic.Items.Count) sel = 0;
            _cbMic.SelectedIndex = sel;
        }

        private NumericUpDown AddNum(TabPage tab, string label, decimal min, decimal max, int value, ref int y)
        {
            Label l = new Label();
            l.Text = label + "：";
            l.Location = new Point(18, y + 3);
            l.AutoSize = true;
            NumericUpDown ud = new NumericUpDown();
            ud.Minimum = min;
            ud.Maximum = max;
            ud.Value = value;
            ud.Location = new Point(430, y);
            ud.Size = new Size(110, 24);
            tab.Controls.Add(l);
            tab.Controls.Add(ud);
            y += 34;
            return ud;
        }

        // ---------- 时段 ----------
        private void BuildSlotTab()
        {
            Label l = new Label();
            l.Text = "检测时段（可多条，满足任意一条即检测）：";
            l.Location = new Point(18, 14);
            l.AutoSize = true;
            _tpSlot.Controls.Add(l);

            _lbSlots = new ListBox();
            _lbSlots.Location = new Point(18, 42);
            _lbSlots.Size = new Size(640, 300);
            RefreshSlotList();
            _tpSlot.Controls.Add(_lbSlots);

            Button btnAdd = new Button();
            btnAdd.Text = "新增";
            btnAdd.Location = new Point(18, 360);
            btnAdd.Size = new Size(90, 32);
            btnAdd.Click += delegate { EditSlot(null); };
            _tpSlot.Controls.Add(btnAdd);

            Button btnEdit = new Button();
            btnEdit.Text = "编辑";
            btnEdit.Location = new Point(116, 360);
            btnEdit.Size = new Size(90, 32);
            btnEdit.Click += delegate { EditSlot(SelectedSlot()); };
            _tpSlot.Controls.Add(btnEdit);

            Button btnDel = new Button();
            btnDel.Text = "删除";
            btnDel.Location = new Point(214, 360);
            btnDel.Size = new Size(90, 32);
            btnDel.Click += delegate
            {
                int i = _lbSlots.SelectedIndex;
                if (i >= 0 && i < _cfg.Slots.Count)
                {
                    _cfg.Slots.RemoveAt(i);
                    RefreshSlotList();
                }
            };
            _tpSlot.Controls.Add(btnDel);

            Button btnUp = new Button();
            btnUp.Text = "上移";
            btnUp.Location = new Point(312, 360);
            btnUp.Size = new Size(70, 32);
            btnUp.Click += delegate { MoveSlot(-1); };
            _tpSlot.Controls.Add(btnUp);

            Button btnDown = new Button();
            btnDown.Text = "下移";
            btnDown.Location = new Point(390, 360);
            btnDown.Size = new Size(70, 32);
            btnDown.Click += delegate { MoveSlot(1); };
            _tpSlot.Controls.Add(btnDown);

            Button btnTest = new Button();
            btnTest.Text = "测试：现在是否在时段内？";
            btnTest.Location = new Point(470, 360);
            btnTest.Size = new Size(190, 32);
            btnTest.Click += delegate
            {
                DateTime now = DateTime.Now;
                bool inSlot = TimeUtil.InAnySlot(_cfg.Slots, now);
                DateTime next = TimeUtil.NextSlotStart(_cfg.Slots, now);
                string[] week = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                string msg = "当前时间: " + now.ToString("HH:mm") + " " + week[(int)now.DayOfWeek] + "\n" +
                    (inSlot ? "✅ 当前处于检测时段（会开始检测）" : "❌ 当前不在检测时段（待机）") +
                    "\n最近一次检测开始: " + next.ToString("MM月dd日 HH:mm") +
                    "\n\n共 " + _cfg.Slots.Count + " 条时段配置";
                MessageBox.Show(msg, "时段测试", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            _tpSlot.Controls.Add(btnTest);

            Label hint = new Label();
            hint.Text = "示例：周一至周六 18:30-22:20。支持跨天时段（如 22:00-01:00）。\n修改后请点左下角“保存设置”才会写入配置文件。";
            hint.Location = new Point(18, 410);
            hint.AutoSize = true;
            hint.ForeColor = Color.FromArgb(120, 130, 155);
            _tpSlot.Controls.Add(hint);
        }

        private TimeSlot SelectedSlot()
        {
            int i = _lbSlots.SelectedIndex;
            if (i >= 0 && i < _cfg.Slots.Count) return _cfg.Slots[i];
            return null;
        }

        private void EditSlot(TimeSlot slot)
        {
            bool isNew = slot == null;
            if (isNew)
            {
                slot = new TimeSlot();
                for (int d = 1; d <= 6; d++) slot.Days[d] = true;
                slot.StartMinutes = 18 * 60 + 30;
                slot.EndMinutes = 22 * 60 + 20;
            }
            using (SlotEditDialog dlg = new SlotEditDialog(slot, isNew ? "新增时段" : "编辑时段"))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (isNew) _cfg.Slots.Add(slot);
                    RefreshSlotList();
                }
            }
        }

        private void MoveSlot(int dir)
        {
            int i = _lbSlots.SelectedIndex;
            int j = i + dir;
            if (i < 0 || j < 0 || j >= _cfg.Slots.Count) return;
            TimeSlot t = _cfg.Slots[i];
            _cfg.Slots[i] = _cfg.Slots[j];
            _cfg.Slots[j] = t;
            RefreshSlotList();
            _lbSlots.SelectedIndex = j;
        }

        private void RefreshSlotList()
        {
            if (_lbSlots == null) return;
            _lbSlots.Items.Clear();
            string[] week = new string[] { "", "一", "二", "三", "四", "五", "六", "日" };
            foreach (TimeSlot s in _cfg.Slots)
            {
                List<string> ds = new List<string>();
                for (int i = 1; i <= 7; i++) if (s.Days[i]) ds.Add("周" + week[i]);
                string days = ds.Count == 0 ? "(未选星期)" : string.Join("、", ds.ToArray());
                string line = (s.Enabled ? "" : "[停用] ") + days + "  " +
                    TimeSlot.MinutesToStr(s.StartMinutes) + " - " + TimeSlot.MinutesToStr(s.EndMinutes);
                _lbSlots.Items.Add(line);
            }
        }

        // ---------- 图表 ----------
        private void BuildChartTab()
        {
            _pic = new PictureBox();
            _pic.Dock = DockStyle.Fill;
            _pic.SizeMode = PictureBoxSizeMode.Zoom;
            _pic.BackColor = Color.FromArgb(16, 18, 26);
            _tpChart.Controls.Add(_pic);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 48;

            Button prev = new Button();
            prev.Text = "前一天";
            prev.Location = new Point(12, 9);
            prev.Size = new Size(80, 30);
            prev.Click += delegate { _dpDate.Value = _dpDate.Value.AddDays(-1); RenderChart(); };

            Button next = new Button();
            next.Text = "后一天";
            next.Location = new Point(98, 9);
            next.Size = new Size(80, 30);
            next.Click += delegate { _dpDate.Value = _dpDate.Value.AddDays(1); RenderChart(); };

            Button today = new Button();
            today.Text = "今天";
            today.Location = new Point(184, 9);
            today.Size = new Size(70, 30);
            today.Click += delegate { _dpDate.Value = DateTime.Today; RenderChart(); };

            _dpDate = new DateTimePicker();
            _dpDate.Format = DateTimePickerFormat.Custom;
            _dpDate.CustomFormat = "yyyy-MM-dd";
            _dpDate.Value = DateTime.Today;
            _dpDate.Location = new Point(266, 11);
            _dpDate.Size = new Size(120, 24);
            _dpDate.ValueChanged += delegate { RenderChart(); };

            Button btnPng = new Button();
            btnPng.Text = "导出PNG";
            btnPng.Location = new Point(400, 9);
            btnPng.Size = new Size(90, 30);
            btnPng.Click += delegate { ExportChartPng(); };

            Button btnCsv = new Button();
            btnCsv.Text = "导出CSV";
            btnCsv.Location = new Point(496, 9);
            btnCsv.Size = new Size(90, 30);
            btnCsv.Click += delegate { ExportChartCsv(); };

            bar.Controls.Add(prev);
            bar.Controls.Add(next);
            bar.Controls.Add(today);
            bar.Controls.Add(_dpDate);
            bar.Controls.Add(btnPng);
            bar.Controls.Add(btnCsv);
            _tpChart.Controls.Add(bar);
            bar.BringToFront();
        }

        private void RenderChart()
        {
            try
            {
                DateTime day = _dpDate.Value.Date;
                _chartPts = DataLogger.LoadDay(_cfg, day);
                int w = _pic.Width > 100 ? _pic.Width : 1000;
                int h = _pic.Height > 100 ? _pic.Height : 480;
                Bitmap old = _pic.Image as Bitmap;
                _pic.Image = ChartPainter.Render(_chartPts, w, h, _cfg.RecordStartDb);
                if (old != null) old.Dispose();
            }
            catch (Exception ex)
            {
                MessageBox.Show("图表渲染失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExportChartPng()
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Filter = "PNG 图片|*.png";
            sfd.FileName = "噪声统计_" + _dpDate.Value.ToString("yyyyMMdd") + ".png";
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                using (Bitmap bmp = ChartPainter.Render(_chartPts, 1400, 560, _cfg.RecordStartDb))
                    bmp.Save(sfd.FileName, ImageFormat.Png);
                MessageBox.Show("已导出: " + sfd.FileName, "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ExportChartCsv()
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Filter = "CSV 文件|*.csv";
            sfd.FileName = "噪声数据_" + _dpDate.Value.ToString("yyyyMMdd") + ".csv";
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                DataLogger.ExportCsv(_cfg, _dpDate.Value.Date, sfd.FileName);
                MessageBox.Show("已导出: " + sfd.FileName, "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ---------- 数据 ----------
        private void BuildDataTab()
        {
            Label l1 = new Label();
            l1.Text = "数据保存目录（建议放在非还原盘，如 D 盘）：";
            l1.Location = new Point(18, 20);
            l1.AutoSize = true;
            _tpData.Controls.Add(l1);

            _txtDataDir = new TextBox();
            _txtDataDir.Text = _cfg.DataDir;
            _txtDataDir.Location = new Point(18, 46);
            _txtDataDir.Size = new Size(520, 24);
            _txtDataDir.ReadOnly = true;
            _tpData.Controls.Add(_txtDataDir);

            Button btnBrowse = new Button();
            btnBrowse.Text = "浏览…";
            btnBrowse.Location = new Point(548, 44);
            btnBrowse.Size = new Size(90, 28);
            btnBrowse.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "选择数据保存目录（录音 + 折线数据 + 日志）";
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtDataDir.Text = fbd.SelectedPath;
                    }
                }
            };
            _tpData.Controls.Add(btnBrowse);

            Label l2 = new Label();
            l2.Text = "录音保留天数：";
            l2.Location = new Point(18, 90);
            l2.AutoSize = true;
            _udKeepDays = new NumericUpDown();
            _udKeepDays.Minimum = 1;
            _udKeepDays.Maximum = 365;
            _udKeepDays.Value = _cfg.KeepRecordDays;
            _udKeepDays.Location = new Point(140, 86);
            _udKeepDays.Size = new Size(90, 24);
            _tpData.Controls.Add(l2);
            _tpData.Controls.Add(_udKeepDays);

            Button btnOpen = new Button();
            btnOpen.Text = "打开数据目录";
            btnOpen.Location = new Point(18, 130);
            btnOpen.Size = new Size(130, 32);
            btnOpen.Click += delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", _cfg.DataDirectory()); }
                catch { }
            };
            _tpData.Controls.Add(btnOpen);

            Label hint = new Label();
            hint.Text = "数据目录结构：\ndata\\yyyyMMdd.csv   —— 折线数据点\nrecordings\\yyyyMMdd\\*.wav —— 录音片段\nclips.csv —— 录音清单（起止时间/分贝/文件）\nlog\\log.txt —— 运行日志（含被终止记录，可作证据）";
            hint.Location = new Point(18, 180);
            hint.AutoSize = true;
            hint.ForeColor = Color.FromArgb(120, 130, 155);
            _tpData.Controls.Add(hint);
        }

        // ---------- 安全 ----------
        private void BuildSecurityTab()
        {
            Label l0 = new Label();
            l0.Text = "修改密码（用于解锁设置/退出/导出）：";
            l0.Location = new Point(18, 16);
            l0.AutoSize = true;
            _tpSecurity.Controls.Add(l0);

            Label l1 = new Label();
            l1.Text = "当前密码：";
            l1.Location = new Point(18, 46);
            l1.AutoSize = true;
            _txtOldPwd = new TextBox();
            _txtOldPwd.UseSystemPasswordChar = true;
            _txtOldPwd.Location = new Point(140, 42);
            _txtOldPwd.Size = new Size(200, 24);
            _tpSecurity.Controls.Add(l1);
            _tpSecurity.Controls.Add(_txtOldPwd);

            Label l2 = new Label();
            l2.Text = "新密码：";
            l2.Location = new Point(18, 78);
            l2.AutoSize = true;
            _txtNewPwd = new TextBox();
            _txtNewPwd.UseSystemPasswordChar = true;
            _txtNewPwd.Location = new Point(140, 74);
            _txtNewPwd.Size = new Size(200, 24);
            _tpSecurity.Controls.Add(l2);
            _tpSecurity.Controls.Add(_txtNewPwd);

            Label l3 = new Label();
            l3.Text = "确认新密码：";
            l3.Location = new Point(18, 110);
            l3.AutoSize = true;
            _txtNewPwd2 = new TextBox();
            _txtNewPwd2.UseSystemPasswordChar = true;
            _txtNewPwd2.Location = new Point(140, 106);
            _txtNewPwd2.Size = new Size(200, 24);
            _tpSecurity.Controls.Add(l3);
            _tpSecurity.Controls.Add(_txtNewPwd2);

            Button btnPwd = new Button();
            btnPwd.Text = "修改密码";
            btnPwd.Location = new Point(140, 140);
            btnPwd.Size = new Size(120, 32);
            btnPwd.Click += delegate
            {
                if (Hash.Sha256Hex(_txtOldPwd.Text) != _cfg.PasswordHash)
                {
                    MessageBox.Show("当前密码错误", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (_txtNewPwd.Text.Length < 4)
                {
                    MessageBox.Show("新密码至少4位", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (_txtNewPwd.Text != _txtNewPwd2.Text)
                {
                    MessageBox.Show("两次输入的新密码不一致", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _cfg.PasswordHash = Hash.Sha256Hex(_txtNewPwd.Text);
                _cfg.Save();
                MessageBox.Show("密码已修改", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            _tpSecurity.Controls.Add(btnPwd);

            Label l4 = new Label();
            l4.Text = "分贝校准（显示值受麦克风灵敏度和距离影响，校准后更接近真实）：";
            l4.Location = new Point(18, 190);
            l4.AutoSize = true;
            _tpSecurity.Controls.Add(l4);

            Button btnCalQ = new Button();
            btnCalQ.Text = "标定：当前环境为 45dB（安静）";
            btnCalQ.Location = new Point(18, 220);
            btnCalQ.Size = new Size(230, 34);
            btnCalQ.Click += delegate { Calibrate(45); };
            _tpSecurity.Controls.Add(btnCalQ);

            Button btnCalL = new Button();
            btnCalL.Text = "标定：当前环境为 70dB（吵闹）";
            btnCalL.Location = new Point(258, 220);
            btnCalL.Size = new Size(230, 34);
            btnCalL.Click += delegate { Calibrate(70); };
            _tpSecurity.Controls.Add(btnCalL);

            Label hint = new Label();
            hint.Text = "方法：在安静晚自习时点左侧按钮，或让学生在远处正常说话时点右侧按钮，\n程序会据此调整偏移量。默认密码为 123456，请尽快修改！";
            hint.Location = new Point(18, 268);
            hint.AutoSize = true;
            hint.ForeColor = Color.FromArgb(120, 130, 155);
            _tpSecurity.Controls.Add(hint);
        }

        private void Calibrate(int target)
        {
            if (_currentDbProvider == null)
            {
                MessageBox.Show("当前无法读取分贝值（检测未运行）", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            double cur = _currentDbProvider();
            _cfg.CalibrationOffsetDb = target - (int)Math.Round(cur) + _cfg.CalibrationOffsetDb;
            _cfg.Save();
            MessageBox.Show("校准完成\n当前显示 " + cur.ToString("0.0") + "dB → 将调整为 " + target + "dB\n校准偏移 = " + _cfg.CalibrationOffsetDb,
                "校准", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- 守护 ----------
        private void BuildGuardTab()
        {
            int y = 20;
            Label l0 = new Label();
            l0.Text = "守护状态（监督进程防止学生关闭程序）：";
            l0.Location = new Point(18, y);
            l0.AutoSize = true;
            _tpGuard.Controls.Add(l0);
            y += 30;

            _lblSvc = new Label();
            _lblSvc.Location = new Point(18, y);
            _lblSvc.AutoSize = true;
            _tpGuard.Controls.Add(_lblSvc);
            y += 24;

            _lblTask = new Label();
            _lblTask.Location = new Point(18, y);
            _lblTask.AutoSize = true;
            _tpGuard.Controls.Add(_lblTask);
            y += 24;

            _lblWd = new Label();
            _lblWd.Location = new Point(18, y);
            _lblWd.AutoSize = true;
            _tpGuard.Controls.Add(_lblWd);
            y += 36;

            Button btnRefresh = new Button();
            btnRefresh.Text = "刷新状态";
            btnRefresh.Location = new Point(18, y);
            btnRefresh.Size = new Size(110, 32);
            btnRefresh.Click += delegate { RefreshGuardStatus(); };
            _tpGuard.Controls.Add(btnRefresh);

            Button btnRepair = new Button();
            btnRepair.Text = "修复并安装守护（需管理员）";
            btnRepair.Location = new Point(140, y);
            btnRepair.Size = new Size(220, 32);
            btnRepair.Click += delegate { RepairGuard(); };
            _tpGuard.Controls.Add(btnRepair);
            y += 48;

            Label hint = new Label();
            hint.Text = "三层保护说明：\n1. 守护服务（SYSTEM 权限）：开机自动运行，监视主程序被杀立即拉起，学生无法终止服务。\n2. 看门狗进程：与服务互备，服务异常时兜底。\n3. 开机自启计划任务：登录后自动显示悬浮窗。\n\n若学校电脑有还原卡：系统重启后请重新运行 install.cmd（或点上方“修复”按钮）。\n若被杀毒软件拦截：请把程序目录加入白名单。";
            hint.Location = new Point(18, y);
            hint.AutoSize = false;
            hint.Size = new Size(660, 210);
            hint.ForeColor = Color.FromArgb(120, 130, 155);
            _tpGuard.Controls.Add(hint);

            RefreshGuardStatus();
        }

        private void RefreshGuardStatus()
        {
            string svc = QuerySc("query " + AppInfo.ServiceName);
            _lblSvc.Text = "守护服务: " + svc;
            _lblSvc.ForeColor = svc.Contains("运行中") ? Color.LimeGreen : Color.OrangeRed;

            string task = "未安装";
            string o;
            ProcessUtil.RunHidden("schtasks", "/Query /TN \"" + AppInfo.TaskName + "\"", out o);
            if (o.IndexOf("ERROR", StringComparison.OrdinalIgnoreCase) < 0 && o.Length > 0) task = "已安装";
            _lblTask.Text = "开机自启任务: " + task;
            _lblTask.ForeColor = task == "已安装" ? Color.LimeGreen : Color.OrangeRed;

            bool wd = ProcessUtil.IsWatchdogRunning();
            _lblWd.Text = "看门狗进程: " + (wd ? "运行中" : "未运行");
            _lblWd.ForeColor = wd ? Color.LimeGreen : Color.OrangeRed;
        }

        private string QuerySc(string args)
        {
            string o;
            ProcessUtil.RunHidden("sc", args, out o);
            if (o.IndexOf("1060", StringComparison.Ordinal) >= 0 ||
                o.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0) return "未安装";
            if (o.Contains("RUNNING")) return "运行中";
            if (o.Contains("STOPPED")) return "已停止";
            return "未知";
        }

        private void RepairGuard()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = AppInfo.ExePath;
                psi.Arguments = "--guard-install";
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                System.Diagnostics.Process.Start(psi);
            }
            catch
            {
                MessageBox.Show("无法获取管理员权限（可能被策略阻止）", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------- 保存 ----------
        private void ApplyAndSave()
        {
            _cfg.RecordStartDb = (int)_udStartDb.Value;
            _cfg.RecordStopDb = (int)_udStopDb.Value;
            _cfg.RecordConfirmMs = (int)_udConfirm.Value;
            _cfg.RecordStopDelayMs = (int)_udStopDelay.Value;
            _cfg.PrerollSeconds = (int)_udPreroll.Value;
            _cfg.SampleIntervalSeconds = (int)_udInterval.Value;
            _cfg.MinRecordSeconds = (int)_udMin.Value;
            _cfg.MaxRecordSeconds = (int)_udMaxMin.Value * 60;
            int sr;
            if (int.TryParse((string)_cbSampleRate.SelectedItem, out sr)) _cfg.SampleRate = sr;
            _cfg.MicDeviceIndex = _cbMic.SelectedIndex - 1; // 0=系统默认
            _cfg.DataDir = _txtDataDir.Text;
            _cfg.KeepRecordDays = (int)_udKeepDays.Value;
            _cfg.Save();
            Log.Info("设置已保存 数据目录=" + _cfg.DataDir + " 时段=" + _cfg.SlotsRaw());
        }
    }
}
