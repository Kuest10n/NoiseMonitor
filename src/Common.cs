using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace NoiseMonitor
{
    public static class AppInfo
    {
        public const string MainWindowTitle = "晚自习噪声监控";
        public const string Version = "v1.1.0";
        public const string ServiceName = "NoiseMonitorSvc";
        public const string TaskName = "NoiseMonitorAutostart";
        public const string MutexName = "NoiseMonitor_Main_Mutex";

        public static string ExeDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }
        public static string ExePath
        {
            get { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        }
    }

    public static class Log
    {
        private static readonly object _lock = new object();
        private static string _dir = "";

        public static void Init(string dir)
        {
            _dir = dir;
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); }
            catch { }
        }
        public static void Info(string msg) { Write("INFO ", msg); }
        public static void Warn(string msg) { Write("WARN ", msg); }
        public static void Error(string msg) { Write("ERROR", msg); }
        public static void Write(string level, string msg)
        {
            try
            {
                lock (_lock)
                {
                    if (string.IsNullOrEmpty(_dir)) return;
                    string p = Path.Combine(_dir, "log.txt");
                    using (StreamWriter w = new StreamWriter(p, true, Encoding.UTF8))
                        w.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + level + "] " + msg);
                }
            }
            catch { }
        }
    }

    public static class Hash
    {
        public static string Sha256Hex(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes("NoiseMonitorSalt::" + input));
                StringBuilder sb = new StringBuilder();
                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }

    public static class TimeUtil
    {
        // DayOfWeek: Sun=0 ... Sat=6  ->  Mon=1 ... Sun=7
        public static int ToIdx(DayOfWeek d)
        {
            int v = (int)d;
            return v == 0 ? 7 : v;
        }

        public static bool InAnySlot(List<TimeSlot> slots, DateTime now)
        {
            if (slots == null) return false;
            foreach (TimeSlot s in slots)
            {
                if (s.Contains(now)) return true;
            }
            return false;
        }

        public static DateTime NextSlotStart(List<TimeSlot> slots, DateTime from)
        {
            DateTime probe = from;
            for (int i = 0; i < 24 * 7; i++)
            {
                probe = probe.AddMinutes(1);
                if (InAnySlot(slots, probe)) return probe;
            }
            return from.AddHours(1);
        }

        public static DateTime CurrentSlotEnd(List<TimeSlot> slots, DateTime now)
        {
            foreach (TimeSlot s in slots)
            {
                if (s.Contains(now)) return now.Date.AddMinutes(s.EndMinutes);
            }
            return now.AddMinutes(60);
        }
    }

    public class TimeSlot
    {
        public bool[] Days = new bool[8]; // 1=Mon ... 7=Sun
        public int StartMinutes = 18 * 60 + 30;
        public int EndMinutes = 22 * 60 + 20;
        public bool Enabled = true;

        public bool Contains(DateTime now)
        {
            if (!Enabled) return false;
            if (!Days[TimeUtil.ToIdx(now.DayOfWeek)]) return false;
            int m = now.Hour * 60 + now.Minute;
            if (StartMinutes <= EndMinutes) return m >= StartMinutes && m < EndMinutes;
            return m >= StartMinutes || m < EndMinutes; // 跨天时段
        }

        public string ToRaw()
        {
            List<string> ds = new List<string>();
            for (int i = 1; i <= 7; i++) if (Days[i]) ds.Add(i.ToString());
            string days = ds.Count == 0 ? "0" : string.Join(",", ds.ToArray());
            return (Enabled ? "" : "off|") + days + "|" + TimeSlot.MinutesToStr(StartMinutes) + "-" + TimeSlot.MinutesToStr(EndMinutes);
        }

        public static TimeSlot ParseRaw(string raw)
        {
            TimeSlot s = new TimeSlot();
            try
            {
                if (raw.StartsWith("off|")) { s.Enabled = false; raw = raw.Substring(4); }
                string[] parts = raw.Split('|');
                if (parts.Length >= 3)
                {
                    string[] ds = parts[0].Split(',');
                    foreach (string d in ds)
                    {
                        int v;
                        if (int.TryParse(d, out v) && v >= 1 && v <= 7) s.Days[v] = true;
                    }
                    string[] ts = parts[2].Split('-');
                    if (ts.Length >= 2)
                    {
                        s.StartMinutes = ParseHM(ts[0], s.StartMinutes);
                        s.EndMinutes = ParseHM(ts[1], s.EndMinutes);
                    }
                }
                else if (parts.Length == 2)
                {
                    string[] ds = parts[0].Split(',');
                    foreach (string d in ds)
                    {
                        int v;
                        if (int.TryParse(d, out v) && v >= 1 && v <= 7) s.Days[v] = true;
                    }
                    string[] ts = parts[1].Split('-');
                    if (ts.Length >= 2)
                    {
                        s.StartMinutes = ParseHM(ts[0], s.StartMinutes);
                        s.EndMinutes = ParseHM(ts[1], s.EndMinutes);
                    }
                }
            }
            catch { }
            return s;
        }

        public static int ParseHM(string s, int def)
        {
            try
            {
                string[] p = s.Split(':');
                if (p.Length >= 2) return int.Parse(p[0]) * 60 + int.Parse(p[1]);
            }
            catch { }
            return def;
        }

        public static string MinutesToStr(int m)
        {
            return (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }
    }

    public class Config
    {
        public int SampleRate = 16000;
        public int RecordStartDb = 65;
        public int RecordStopDb = 55;
        public int RecordConfirmMs = 2000;
        public int RecordStopDelayMs = 5000;
        public int PrerollSeconds = 3;
        public int SampleIntervalSeconds = 10;
        public int MinRecordSeconds = 5;
        public int MaxRecordSeconds = 3600;
        public int KeepRecordDays = 7;
        public int CalibrationOffsetDb = 0;
        public int DbBase = 100;
        public int MicDeviceIndex = -1; // -1=系统默认(WAVE_MAPPER)
        public bool AutostartEnabled = true;
        public string PasswordHash = "";
        public string DataDir = "";
        public int FloatX = 60;
        public int FloatY = 80;
        public List<TimeSlot> Slots = new List<TimeSlot>();
        private string _path;

        public Config(string path) { _path = path; }

        public static Config Load(string path)
        {
            Config c = new Config(path);
            c.Slots.Add(new TimeSlot()); // 默认：周一至周六 18:30-22:20
            for (int i = 1; i <= 6; i++) c.Slots[0].Days[i] = true;
            c.Slots[0].StartMinutes = 18 * 60 + 30;
            c.Slots[0].EndMinutes = 22 * 60 + 20;
            c.LoadFile();
            if (string.IsNullOrEmpty(c.PasswordHash))
            {
                c.PasswordHash = Hash.Sha256Hex("123456");
                c.Save();
            }
            return c;
        }

        public string DataDirectory()
        {
            if (!string.IsNullOrEmpty(DataDir))
            {
                try { Directory.CreateDirectory(DataDir); return DataDir; }
                catch { }
            }
            return Path.Combine(AppInfo.ExeDir, "data");
        }

        public string RecordingsDir() { return Path.Combine(DataDirectory(), "recordings"); }
        public string DataCsvDir() { return Path.Combine(DataDirectory(), "data"); }
        public string LogDir() { return Path.Combine(DataDirectory(), "log"); }
        public string ConfigPath { get { return _path; } }

        public string SlotsRaw()
        {
            List<string> list = new List<string>();
            foreach (TimeSlot s in Slots) list.Add(s.ToRaw());
            return string.Join(";", list.ToArray());
        }

        public static List<TimeSlot> ParseSlots(string raw)
        {
            List<TimeSlot> list = new List<TimeSlot>();
            if (string.IsNullOrEmpty(raw)) return list;
            foreach (string part in raw.Split(';'))
            {
                if (part.Length > 0) list.Add(TimeSlot.ParseRaw(part));
            }
            return list;
        }

        private void LoadFile()
        {
            try
            {
                if (!File.Exists(_path)) return;
                Dictionary<string, string> kv = new Dictionary<string, string>();
                foreach (string raw in File.ReadAllLines(_path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                SampleRate = GetInt(kv, "sample_rate", SampleRate);
                RecordStartDb = GetInt(kv, "record_start_db", RecordStartDb);
                RecordStopDb = GetInt(kv, "record_stop_db", RecordStopDb);
                RecordConfirmMs = GetInt(kv, "record_confirm_ms", RecordConfirmMs);
                RecordStopDelayMs = GetInt(kv, "record_stop_delay_ms", RecordStopDelayMs);
                PrerollSeconds = GetInt(kv, "preroll_seconds", PrerollSeconds);
                SampleIntervalSeconds = GetInt(kv, "sample_interval_seconds", SampleIntervalSeconds);
                MinRecordSeconds = GetInt(kv, "min_record_seconds", MinRecordSeconds);
                MaxRecordSeconds = GetInt(kv, "max_record_seconds", MaxRecordSeconds);
                KeepRecordDays = GetInt(kv, "keep_record_days", KeepRecordDays);
                CalibrationOffsetDb = GetInt(kv, "calibration_offset_db", CalibrationOffsetDb);
                MicDeviceIndex = GetInt(kv, "mic_device_index", MicDeviceIndex);
                AutostartEnabled = GetInt(kv, "autostart", AutostartEnabled ? 1 : 0) == 1;
                PasswordHash = GetStr(kv, "password_hash", PasswordHash);
                DataDir = GetStr(kv, "data_dir", DataDir);
                FloatX = GetInt(kv, "float_x", FloatX);
                FloatY = GetInt(kv, "float_y", FloatY);
                string sch = GetStr(kv, "schedule", "");
                if (sch.Length > 0)
                {
                    List<TimeSlot> parsed = ParseSlots(sch);
                    if (parsed.Count > 0) Slots = parsed;
                }
            }
            catch (Exception ex) { Log.Error("Config.LoadFile: " + ex.Message); }
        }

        public void Save()
        {
            try
            {
                string tmp = _path + ".tmp";
                using (StreamWriter w = new StreamWriter(tmp, false, Encoding.UTF8))
                {
                    w.WriteLine("# NoiseMonitor 配置文件");
                    w.WriteLine("sample_rate=" + SampleRate);
                    w.WriteLine("record_start_db=" + RecordStartDb);
                    w.WriteLine("record_stop_db=" + RecordStopDb);
                    w.WriteLine("record_confirm_ms=" + RecordConfirmMs);
                    w.WriteLine("record_stop_delay_ms=" + RecordStopDelayMs);
                    w.WriteLine("preroll_seconds=" + PrerollSeconds);
                    w.WriteLine("sample_interval_seconds=" + SampleIntervalSeconds);
                    w.WriteLine("min_record_seconds=" + MinRecordSeconds);
                    w.WriteLine("max_record_seconds=" + MaxRecordSeconds);
                    w.WriteLine("keep_record_days=" + KeepRecordDays);
                    w.WriteLine("calibration_offset_db=" + CalibrationOffsetDb);
                    w.WriteLine("mic_device_index=" + MicDeviceIndex);
                    w.WriteLine("autostart=" + (AutostartEnabled ? 1 : 0));
                    w.WriteLine("password_hash=" + PasswordHash);
                    w.WriteLine("data_dir=" + DataDir);
                    w.WriteLine("float_x=" + FloatX);
                    w.WriteLine("float_y=" + FloatY);
                    w.WriteLine("schedule=" + SlotsRaw());
                }
                if (File.Exists(_path)) File.Delete(_path);
                File.Move(tmp, _path);
            }
            catch (Exception ex) { Log.Error("Config.Save: " + ex.Message); }
        }

        private static int GetInt(Dictionary<string, string> kv, string key, int def)
        {
            string v;
            if (kv.TryGetValue(key, out v))
            {
                int r;
                if (int.TryParse(v, out r)) return r;
            }
            return def;
        }
        private static string GetStr(Dictionary<string, string> kv, string key, string def)
        {
            string v;
            if (kv.TryGetValue(key, out v)) return v;
            return def;
        }
    }

    // 预录音环形缓冲
    public class PreRollBuffer
    {
        private byte[] _buf;
        private int _pos = 0;
        private bool _full = false;
        public PreRollBuffer(int capacityBytes) { _buf = new byte[capacityBytes]; }
        public int Capacity { get { return _buf.Length; } }
        public void Push(byte[] data, int len)
        {
            for (int i = 0; i < len; i++)
            {
                _buf[_pos] = data[i];
                _pos++;
                if (_pos >= _buf.Length) { _pos = 0; _full = true; }
            }
        }
        public byte[] Dump()
        {
            int n = _full ? _buf.Length : _pos;
            byte[] outB = new byte[n];
            if (_full)
            {
                int tail = _buf.Length - _pos;
                Array.Copy(_buf, _pos, outB, 0, tail);
                Array.Copy(_buf, 0, outB, tail, _pos);
            }
            else
            {
                Array.Copy(_buf, 0, outB, 0, _pos);
            }
            return outB;
        }
        public void Reset() { _pos = 0; _full = false; }
    }

    public static class ProcessUtil
    {
        public static bool IsMainRunning()
        {
            // 主程序 = 没有 --watchdog/--service 等守卫参数的 NoiseMonitor.exe 进程
            // （不能用 MainWindowTitle：悬浮窗是工具窗口，MainWindowTitle 恒为空）
            try
            {
                using (System.Management.ManagementObjectSearcher searcher =
                    new System.Management.ManagementObjectSearcher(
                        "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'NoiseMonitor.exe'"))
                {
                    foreach (System.Management.ManagementObject mo in searcher.Get())
                    {
                        string cl = Convert.ToString(mo["CommandLine"]);
                        if (cl == null) return true;
                        if (cl.IndexOf("--watchdog", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (cl.IndexOf("--service", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (cl.IndexOf("--selftest", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (cl.IndexOf("--guard-install", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool IsWatchdogRunning()
        {
            return IsProcessWithArg("--watchdog");
        }

        public static bool IsServiceRunning()
        {
            try
            {
                using (System.ServiceProcess.ServiceController sc =
                    new System.ServiceProcess.ServiceController(AppInfo.ServiceName))
                {
                    System.ServiceProcess.ServiceControllerStatus st = sc.Status;
                    return st == System.ServiceProcess.ServiceControllerStatus.Running
                        || st == System.ServiceProcess.ServiceControllerStatus.StartPending;
                }
            }
            catch { return false; }
        }

        public static bool IsProcessWithArg(string arg)
        {
            try
            {
                using (System.Management.ManagementObjectSearcher searcher =
                    new System.Management.ManagementObjectSearcher(
                        "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'NoiseMonitor.exe'"))
                {
                    foreach (System.Management.ManagementObject mo in searcher.Get())
                    {
                        string cl = Convert.ToString(mo["CommandLine"]);
                        if (cl != null && cl.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void LaunchMain()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = AppInfo.ExePath;
                psi.WorkingDirectory = AppInfo.ExeDir;
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex) { Log.Error("LaunchMain: " + ex.Message); }
        }

        public static void LaunchWatchdog()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = AppInfo.ExePath;
                psi.Arguments = "--watchdog";
                psi.WorkingDirectory = AppInfo.ExeDir;
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex) { Log.Error("LaunchWatchdog: " + ex.Message); }
        }

        public static void TryStartService()
        {
            try
            {
                string outText;
                RunHidden("sc", "start " + AppInfo.ServiceName, out outText);
            }
            catch (Exception ex) { Log.Warn("TryStartService: " + ex.Message); }
        }

        public static void RunHidden(string file, string args)
        {
            string o;
            RunHidden(file, args, out o);
        }

        public static void RunHidden(string file, string args, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = file;
                psi.Arguments = args;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(15000);
                }
            }
            catch { }
        }
    }
}
