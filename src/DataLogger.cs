using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NoiseMonitor
{
    public class SessionPoint
    {
        public DateTime Time;
        public double Db;
        public bool Recording;
    }

    public class DataLogger
    {
        private Config _cfg;
        private List<SessionPoint> _session = new List<SessionPoint>();
        private DateTime _lastPoint = DateTime.MinValue;
        private int _tickCount = 0;

        public DataLogger(Config cfg) { _cfg = cfg; }

        public IList<SessionPoint> SessionPoints { get { return _session; } }

        public void Tick(DateTime now, double db, bool recording)
        {
            if (_lastPoint == DateTime.MinValue) _lastPoint = now;
            if ((now - _lastPoint).TotalSeconds >= _cfg.SampleIntervalSeconds)
            {
                _lastPoint = now;
                SessionPoint p = new SessionPoint();
                p.Time = now;
                p.Db = db;
                p.Recording = recording;
                _session.Add(p);
                if (_session.Count > 20000) _session.RemoveAt(0);
                AppendCsv(now, db, recording);
            }
            _tickCount++;
            if (_tickCount >= 600) // 约每10分钟心跳
            {
                _tickCount = 0;
                Log.Info("心跳: 检测中 db=" + db.ToString("0.0") + " 录音=" + (recording ? "开" : "关"));
            }
        }

        private void AppendCsv(DateTime t, double db, bool rec)
        {
            try
            {
                string dir = _cfg.DataCsvDir();
                Directory.CreateDirectory(dir);
                string p = Path.Combine(dir, t.ToString("yyyyMMdd") + ".csv");
                using (StreamWriter w = new StreamWriter(p, true, Encoding.UTF8))
                    w.WriteLine(t.ToString("HH:mm:ss") + "," + db.ToString("0.0", CultureInfo.InvariantCulture) + "," + (rec ? "1" : "0"));
            }
            catch { }
        }

        public static List<SessionPoint> LoadDay(Config cfg, DateTime day)
        {
            List<SessionPoint> list = new List<SessionPoint>();
            try
            {
                string p = Path.Combine(cfg.DataCsvDir(), day.ToString("yyyyMMdd") + ".csv");
                if (!File.Exists(p)) return list;
                foreach (string line in File.ReadAllLines(p))
                {
                    if (line.Length == 0) continue;
                    string[] parts = line.Split(',');
                    if (parts.Length < 2) continue;
                    try
                    {
                        SessionPoint sp = new SessionPoint();
                        string[] hm = parts[0].Split(':');
                        int sec = hm.Length >= 3 ? int.Parse(hm[2]) : 0;
                        sp.Time = day.Date.AddHours(int.Parse(hm[0])).AddMinutes(int.Parse(hm[1])).AddSeconds(sec);
                        sp.Db = double.Parse(parts[1], CultureInfo.InvariantCulture);
                        sp.Recording = parts.Length >= 3 && parts[2] == "1";
                        list.Add(sp);
                    }
                    catch { }
                }
            }
            catch { }
            return list;
        }

        public static void ExportCsv(Config cfg, DateTime day, string outPath)
        {
            try
            {
                string src = Path.Combine(cfg.DataCsvDir(), day.ToString("yyyyMMdd") + ".csv");
                if (File.Exists(src))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                    File.Copy(src, outPath, true);
                }
                else
                {
                    File.WriteAllText(outPath, "# 无数据", Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void CleanupOld(Config cfg)
        {
            try
            {
                string root = cfg.RecordingsDir();
                if (!Directory.Exists(root)) return;
                DateTime cutoff = DateTime.Now.AddDays(-cfg.KeepRecordDays);
                foreach (string dir in Directory.GetDirectories(root))
                {
                    DateTime d;
                    if (DateTime.TryParseExact(Path.GetFileName(dir), "yyyyMMdd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out d))
                    {
                        if (d < cutoff.Date)
                        {
                            try { Directory.Delete(dir, true); Log.Info("清理过期录音: " + dir); }
                            catch { }
                        }
                    }
                }
            }
            catch { }
        }
    }
}
