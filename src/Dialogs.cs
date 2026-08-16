using System;
using System.Drawing;
using System.Windows.Forms;

namespace NoiseMonitor
{
    public class PasswordDialog : Form
    {
        public string Password { get; private set; }
        private TextBox _txt;
        private Label _hint;

        public PasswordDialog(string title)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(300, 130);
            Font = ChartPainter.GetFont(9.5f, false);

            _hint = new Label();
            _hint.Text = "请输入密码：";
            _hint.Location = new Point(16, 14);
            _hint.AutoSize = true;

            _txt = new TextBox();
            _txt.Location = new Point(16, 42);
            _txt.Size = new Size(268, 24);
            _txt.UseSystemPasswordChar = true;

            Button ok = new Button();
            ok.Text = "确定";
            ok.Location = new Point(120, 82);
            ok.Size = new Size(80, 30);
            ok.DialogResult = DialogResult.OK;
            ok.Click += delegate { Password = _txt.Text; };

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Location = new Point(204, 82);
            cancel.Size = new Size(80, 30);
            cancel.DialogResult = DialogResult.Cancel;

            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(_hint);
            Controls.Add(_txt);
            Controls.Add(ok);
            Controls.Add(cancel);
        }
    }

    public class SlotEditDialog : Form
    {
        private TimeSlot _slot;
        private CheckBox _chkEnable;
        private TextBox _txtStart, _txtEnd;
        private CheckBox[] _days = new CheckBox[8];

        public TimeSlot ResultSlot { get { return _slot; } }

        public SlotEditDialog(TimeSlot slot, string title)
        {
            _slot = slot;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(360, 240);
            Font = ChartPainter.GetFont(9.5f, false);

            _chkEnable = new CheckBox();
            _chkEnable.Text = "启用该时段";
            _chkEnable.Checked = slot.Enabled;
            _chkEnable.Location = new Point(16, 12);
            _chkEnable.AutoSize = true;

            Label l1 = new Label();
            l1.Text = "开始";
            l1.Location = new Point(16, 44);
            l1.AutoSize = true;
            _txtStart = new TextBox();
            _txtStart.Location = new Point(64, 41);
            _txtStart.Size = new Size(70, 24);
            _txtStart.Text = TimeSlot.MinutesToStr(slot.StartMinutes);

            Label l2 = new Label();
            l2.Text = "结束";
            l2.Location = new Point(150, 44);
            l2.AutoSize = true;
            _txtEnd = new TextBox();
            _txtEnd.Location = new Point(196, 41);
            _txtEnd.Size = new Size(70, 24);
            _txtEnd.Text = TimeSlot.MinutesToStr(slot.EndMinutes);

            Label l3 = new Label();
            l3.Text = "适用星期（勾选）：";
            l3.Location = new Point(16, 78);
            l3.AutoSize = true;

            string[] names = new string[] { "", "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
            int x = 16;
            for (int i = 1; i <= 7; i++)
            {
                _days[i] = new CheckBox();
                _days[i].Text = names[i];
                _days[i].Checked = slot.Days[i];
                _days[i].AutoSize = true;
                _days[i].Location = new Point(x, 102);
                x += 48;
            }

            Button ok = new Button();
            ok.Text = "保存";
            ok.Location = new Point(150, 190);
            ok.Size = new Size(90, 32);
            ok.DialogResult = DialogResult.OK;
            ok.Click += delegate { Apply(); };

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Location = new Point(250, 190);
            cancel.Size = new Size(90, 32);
            cancel.DialogResult = DialogResult.Cancel;

            Controls.Add(_chkEnable);
            Controls.Add(l1); Controls.Add(_txtStart);
            Controls.Add(l2); Controls.Add(_txtEnd);
            Controls.Add(l3);
            for (int i = 1; i <= 7; i++) Controls.Add(_days[i]);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private void Apply()
        {
            _slot.Enabled = _chkEnable.Checked;
            _slot.StartMinutes = TimeSlot.ParseHM(_txtStart.Text, _slot.StartMinutes);
            _slot.EndMinutes = TimeSlot.ParseHM(_txtEnd.Text, _slot.EndMinutes);
            for (int i = 1; i <= 7; i++) _slot.Days[i] = _days[i].Checked;
            if (_slot.StartMinutes >= _slot.EndMinutes && _slot.EndMinutes > 0 && _slot.StartMinutes < 24 * 60)
            {
                // 跨天允许
            }
        }
    }
}
