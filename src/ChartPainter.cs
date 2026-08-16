using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NoiseMonitor
{
    public static class ChartPainter
    {
        public static Font GetFont(float size, bool bold)
        {
            try
            {
                return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            }
            catch
            {
                return new Font(FontFamily.GenericSansSerif, size, bold ? FontStyle.Bold : FontStyle.Regular);
            }
        }

        // 自动量程渲染（0~200 自适应）
        public static Bitmap Render(List<SessionPoint> pts, int width, int height, double thresholdDb)
        {
            double min = 20, max = 100;
            if (pts != null && pts.Count > 0)
            {
                double dMin = pts[0].Db, dMax = pts[0].Db;
                for (int i = 1; i < pts.Count; i++)
                {
                    if (pts[i].Db < dMin) dMin = pts[i].Db;
                    if (pts[i].Db > dMax) dMax = pts[i].Db;
                }
                min = Math.Floor(dMin / 10.0) * 10.0;
                max = Math.Ceiling(dMax / 10.0) * 10.0;
                if (max - min < 40) max = min + 40;
                if (max > 200) max = 200;
                if (min < 0) min = 0;
            }
            return Render(pts, width, height, min, max, thresholdDb);
        }

        public static Bitmap Render(List<SessionPoint> pts, int width, int height, double dbMin, double dbMax)
        {
            return Render(pts, width, height, dbMin, dbMax, 65);
        }

        public static Bitmap Render(List<SessionPoint> pts, int width, int height, double dbMin, double dbMax, double thresholdDb)
        {
            Bitmap bmp = new Bitmap(width, height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Color.FromArgb(16, 18, 26));

                int mL = 54, mR = 14, mT = 16, mB = 30;
                Rectangle plot = new Rectangle(mL, mT, width - mL - mR, height - mT - mB);
                if (plot.Width < 20 || plot.Height < 20) return bmp;

                Color gridC = Color.FromArgb(60, 66, 84);
                Pen gridPen = new Pen(gridC, 1f);
                Pen gridPen2 = new Pen(Color.FromArgb(45, 50, 66), 1f);
                SolidBrush textBrush = new SolidBrush(Color.FromArgb(180, 190, 210));
                SolidBrush titleBrush = new SolidBrush(Color.White);
                Font axisFont = GetFont(8.5f, false);

                // Y 网格与刻度
                double dbStep = 10;
                for (double db = Math.Ceiling(dbMin / dbStep) * dbStep; db <= dbMax; db += dbStep)
                {
                    int y = plot.Bottom - (int)((db - dbMin) / (dbMax - dbMin) * plot.Height);
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    string label = db.ToString("0") + "dB";
                    SizeF sz = g.MeasureString(label, axisFont);
                    g.DrawString(label, axisFont, textBrush, plot.Left - sz.Width - 6, y - sz.Height / 2);
                }
                g.DrawLine(gridPen2, plot.Left, plot.Top, plot.Left, plot.Bottom);
                g.DrawLine(gridPen2, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

                // X 轴时间刻度
                if (pts.Count > 0)
                {
                    DateTime t0 = pts[0].Time;
                    DateTime t1 = pts[pts.Count - 1].Time;
                    if (t1 < t0) { DateTime tmp = t0; t0 = t1; t1 = tmp; }
                    double spanSec = (t1 - t0).TotalSeconds;
                    if (spanSec <= 0) spanSec = 1;
                    int tickStepMin = 30;
                    if (spanSec > 6 * 3600) tickStepMin = 60;
                    if (spanSec > 12 * 3600) tickStepMin = 120;
                    DateTime cursor = new DateTime(t0.Year, t0.Month, t0.Day, t0.Hour, 0, 0);
                    while (cursor <= t1)
                    {
                        double tx = (cursor - t0).TotalSeconds / spanSec;
                        int x = plot.Left + (int)(tx * plot.Width);
                        g.DrawLine(gridPen2, x, plot.Top, x, plot.Bottom);
                        string label = cursor.ToString("HH:mm");
                        SizeF sz = g.MeasureString(label, axisFont);
                        g.DrawString(label, axisFont, textBrush, x - sz.Width / 2, plot.Bottom + 6);
                        cursor = cursor.AddMinutes(tickStepMin);
                    }

                    // 录音时段阴影带
                    bool inRec = false;
                    DateTime runStart = DateTime.MinValue;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        SessionPoint p = pts[i];
                        if (p.Recording && !inRec) { inRec = true; runStart = p.Time; }
                        if ((!p.Recording || i == pts.Count - 1) && inRec)
                        {
                            inRec = false;
                            double x0 = (runStart - t0).TotalSeconds / spanSec;
                            double x1 = (p.Time - t0).TotalSeconds / spanSec;
                            int xl = plot.Left + (int)(x0 * plot.Width);
                            int xr = plot.Left + (int)(x1 * plot.Width);
                            if (xr > xl)
                            {
                                using (SolidBrush rb = new SolidBrush(Color.FromArgb(70, 220, 60, 60)))
                                    g.FillRectangle(rb, xl, plot.Top, xr - xl, plot.Height);
                            }
                        }
                    }
                    // 图例
                    using (SolidBrush leg = new SolidBrush(Color.FromArgb(160, 220, 60, 60)))
                        g.FillRectangle(leg, plot.Right - 90, plot.Top + 2, 10, 10);
                    g.DrawString("录音中", axisFont, textBrush, plot.Right - 74, plot.Top);

                    // 阈值虚线
                    Pen dash1 = new Pen(Color.FromArgb(150, 255, 180, 60), 1f);
                    dash1.DashStyle = DashStyle.Dash;
                    Pen dash2 = new Pen(Color.FromArgb(150, 90, 160, 255), 1f);
                    dash2.DashStyle = DashStyle.Dash;
                    int startDbY = plot.Bottom - (int)((thresholdDb - dbMin) / (dbMax - dbMin) * plot.Height);
                    if (startDbY >= plot.Top && startDbY <= plot.Bottom)
                    {
                        g.DrawLine(dash1, plot.Left, startDbY, plot.Right, startDbY);
                        g.DrawString("录音阈值 " + thresholdDb.ToString("0"), axisFont, textBrush, plot.Left + 4, startDbY - 14);
                    }

                    // 折线
                    PointF[] line = new PointF[pts.Count];
                    for (int i = 0; i < pts.Count; i++)
                    {
                        SessionPoint p = pts[i];
                        double tx = (p.Time - t0).TotalSeconds / spanSec;
                        int x = plot.Left + (int)(tx * plot.Width);
                        double db = p.Db;
                        if (db < dbMin) db = dbMin;
                        if (db > dbMax) db = dbMax;
                        int y = plot.Bottom - (int)((db - dbMin) / (dbMax - dbMin) * plot.Height);
                        line[i] = new PointF(x, y);
                    }
                    using (Pen linePen = new Pen(Color.FromArgb(255, 90, 200, 120), 1.6f))
                        g.DrawLines(linePen, line);

                    // 峰值标注
                    double peak = -1;
                    int peakIdx = -1;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        if (pts[i].Db > peak) { peak = pts[i].Db; peakIdx = i; }
                    }
                    if (peakIdx >= 0)
                    {
                        PointF pp = line[peakIdx];
                        g.FillEllipse(Brushes.OrangeRed, pp.X - 3, pp.Y - 3, 6, 6);
                        string pl = "峰值 " + peak.ToString("0.0") + "dB";
                        SizeF pz = g.MeasureString(pl, axisFont);
                        float lx = pp.X - pz.Width / 2;
                        if (lx < plot.Left) lx = plot.Left;
                        if (lx + pz.Width > plot.Right) lx = plot.Right - pz.Width;
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(180, 20, 20, 30)))
                            g.FillRectangle(bg, lx - 3, pp.Y - 22, pz.Width + 6, 16);
                        g.DrawString(pl, axisFont, Brushes.OrangeRed, lx, pp.Y - 21);
                    }
                }

                // 标题
                string title = pts.Count > 0
                    ? "噪声折线统计  " + pts[0].Time.ToString("yyyy-MM-dd") + "  (" + pts.Count + " 个数据点)"
                    : "噪声折线统计（当日无数据）";
                g.DrawString(title, GetFont(11f, true), titleBrush, mL, 2);

                gridPen.Dispose();
                gridPen2.Dispose();
                textBrush.Dispose();
                titleBrush.Dispose();
                axisFont.Dispose();
            }
            return bmp;
        }
    }
}
