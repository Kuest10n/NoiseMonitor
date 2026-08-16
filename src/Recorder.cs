using System;
using System.IO;
using System.Text;

namespace NoiseMonitor
{
    public class Recorder
    {
        public enum RecState { Idle, Recording }

        private readonly object _lock = new object();
        private Config _cfg;
        private RecState _state = RecState.Idle;
        private DateTime _lastAboveStart = DateTime.MinValue;
        private DateTime _lastAboveStop = DateTime.MinValue;
        private DateTime _startedAt;
        private double _peakDb;
        private double _sumDb;
        private int _sumCount;
        private FileStream _fs;
        private long _dataLen;
        private string _currentFile;
        private PreRollBuffer _preRoll;
        private int _sampleRate;

        public Recorder(Config cfg)
        {
            _cfg = cfg;
            _sampleRate = cfg.SampleRate;
        }

        public RecState State { get { lock (_lock) return _state; } }
        public bool Recording { get { return State == RecState.Recording; } }

        public void SetPreRoll(PreRollBuffer ring) { _preRoll = ring; }

        public void SetSampleRate(int sr) { _sampleRate = sr; }

        // 由麦克风回调线程调用
        public void FeedAudio(byte[] buf, int len)
        {
            lock (_lock)
            {
                if (_state == RecState.Recording)
                {
                    if (_fs != null)
                    {
                        try { _fs.Write(buf, 0, len); _dataLen += len; }
                        catch { }
                    }
                }
                else if (_preRoll != null)
                {
                    _preRoll.Push(buf, len);
                }
            }
        }

        // 由引擎每秒调用一次，喂当前分贝
        public void FeedDb(double db, DateTime now)
        {
            lock (_lock)
            {
                int startDb = _cfg.RecordStartDb;
                int stopDb = _cfg.RecordStopDb;
                if (_state == RecState.Idle)
                {
                    if (db >= startDb)
                    {
                        if (_lastAboveStart == DateTime.MinValue) _lastAboveStart = now;
                        if ((now - _lastAboveStart).TotalMilliseconds >= _cfg.RecordConfirmMs)
                        {
                            StartRecording(now, db);
                        }
                    }
                    else
                    {
                        _lastAboveStart = DateTime.MinValue;
                    }
                }
                else if (_state == RecState.Recording)
                {
                    _sumDb += db;
                    _sumCount++;
                    if (db > _peakDb) _peakDb = db;

                    if (db <= stopDb)
                    {
                        if (_lastAboveStop == DateTime.MinValue) _lastAboveStop = now;
                        if ((now - _lastAboveStop).TotalMilliseconds >= _cfg.RecordStopDelayMs)
                            StopRecording(now, true);
                    }
                    else
                    {
                        _lastAboveStop = DateTime.MinValue;
                    }

                    if (_state == RecState.Recording &&
                        (now - _startedAt).TotalSeconds >= _cfg.MaxRecordSeconds)
                    {
                        StopRecording(now, true); // 超长自动分段
                    }
                }
            }
        }

        public void ForceStop(DateTime now)
        {
            lock (_lock)
            {
                if (_state == RecState.Recording) StopRecording(now, true);
                _lastAboveStart = DateTime.MinValue;
                _lastAboveStop = DateTime.MinValue;
            }
        }

        private void StartRecording(DateTime now, double db)
        {
            try
            {
                string dir = Path.Combine(_cfg.RecordingsDir(), now.ToString("yyyyMMdd"));
                Directory.CreateDirectory(dir);
                _currentFile = Path.Combine(dir, now.ToString("HHmmss") + ".wav");
                _fs = new FileStream(_currentFile, FileMode.Create, FileAccess.Write);
                WriteHeader(_fs, _sampleRate);
                _dataLen = 0;
                if (_preRoll != null)
                {
                    byte[] pre = _preRoll.Dump();
                    if (pre.Length > 0) { _fs.Write(pre, 0, pre.Length); _dataLen += pre.Length; }
                    _preRoll.Reset();
                }
                _startedAt = now;
                _peakDb = db;
                _sumDb = db;
                _sumCount = 1;
                _state = RecState.Recording;
                Log.Info("开始录音: " + _currentFile + " @" + db.ToString("0.0") + "dB");
            }
            catch (Exception ex)
            {
                Log.Error("StartRecording: " + ex.Message);
                try { if (_fs != null) { _fs.Close(); _fs = null; } } catch { }
                _state = RecState.Idle;
            }
        }

        private void StopRecording(DateTime now, bool logClip)
        {
            try
            {
                if (_fs == null) { _state = RecState.Idle; return; }
                PatchHeader(_fs, _dataLen);
                _fs.Flush();
                _fs.Close();
                _fs = null;

                double durSec = (now - _startedAt).TotalSeconds;
                double avg = _sumCount > 0 ? _sumDb / _sumCount : 0;
                string file = _currentFile;
                _state = RecState.Idle;

                if (durSec < _cfg.MinRecordSeconds)
                {
                    try { if (File.Exists(file)) File.Delete(file); }
                    catch { }
                    Log.Info("丢弃过短录音 (" + durSec.ToString("0.0") + "s): " + file);
                }
                else if (logClip)
                {
                    AppendClip(_startedAt, now, avg, _peakDb, file);
                    Log.Info("录音结束: " + file + " 时长" + durSec.ToString("0.0") + "s 平均" + avg.ToString("0.0") + "dB 峰值" + _peakDb.ToString("0.0") + "dB");
                }
            }
            catch (Exception ex)
            {
                Log.Error("StopRecording: " + ex.Message);
                try { if (_fs != null) { _fs.Close(); _fs = null; } } catch { }
                _state = RecState.Idle;
            }
        }

        private void AppendClip(DateTime start, DateTime end, double avg, double peak, string file)
        {
            try
            {
                string p = Path.Combine(_cfg.DataDirectory(), "clips.csv");
                bool exists = File.Exists(p);
                using (StreamWriter w = new StreamWriter(p, true, Encoding.UTF8))
                {
                    if (!exists) w.WriteLine("开始时间,结束时间,时长(秒),平均分贝,峰值分贝,文件");
                    w.WriteLine(start.ToString("yyyy-MM-dd HH:mm:ss") + "," +
                        end.ToString("yyyy-MM-dd HH:mm:ss") + "," +
                        (end - start).TotalSeconds.ToString("0.0") + "," +
                        avg.ToString("0.0") + "," +
                        peak.ToString("0.0") + "," +
                        file);
                }
            }
            catch { }
        }

        private static void WriteHeader(FileStream fs, int sampleRate)
        {
            byte[] h = new byte[44];
            h[0] = 0x52; h[1] = 0x49; h[2] = 0x46; h[3] = 0x46; // RIFF
            h[8] = 0x57; h[9] = 0x41; h[10] = 0x56; h[11] = 0x45; // WAVE
            h[12] = 0x66; h[13] = 0x6D; h[14] = 0x74; h[15] = 0x20; // fmt 
            h[16] = 16; h[17] = 0; h[18] = 0; h[19] = 0; // fmt chunk size=16
            h[20] = 1; h[21] = 0; // PCM
            h[22] = 1; h[23] = 0; // mono
            h[24] = (byte)(sampleRate & 0xFF);
            h[25] = (byte)((sampleRate >> 8) & 0xFF);
            h[26] = (byte)((sampleRate >> 16) & 0xFF);
            h[27] = (byte)((sampleRate >> 24) & 0xFF);
            int byteRate = sampleRate * 2;
            h[28] = (byte)(byteRate & 0xFF);
            h[29] = (byte)((byteRate >> 8) & 0xFF);
            h[30] = (byte)((byteRate >> 16) & 0xFF);
            h[31] = (byte)((byteRate >> 24) & 0xFF);
            h[32] = 2; h[33] = 0; // block align
            h[34] = 16; h[35] = 0; // bits per sample
            h[36] = 0x64; h[37] = 0x61; h[38] = 0x74; h[39] = 0x61; // data
            fs.Write(h, 0, 44);
        }

        private static void PatchHeader(FileStream fs, long dataLen)
        {
            fs.Seek(4, SeekOrigin.Begin);
            WriteUInt32(fs, (uint)(36 + dataLen));
            fs.Seek(40, SeekOrigin.Begin);
            WriteUInt32(fs, (uint)dataLen);
            fs.Seek(0, SeekOrigin.End);
        }

        private static void WriteUInt32(FileStream fs, uint v)
        {
            fs.WriteByte((byte)(v & 0xFF));
            fs.WriteByte((byte)((v >> 8) & 0xFF));
            fs.WriteByte((byte)((v >> 16) & 0xFF));
            fs.WriteByte((byte)((v >> 24) & 0xFF));
        }
    }
}
