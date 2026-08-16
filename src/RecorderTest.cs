using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace NoiseMonitor
{
    // 录音管线单元测试（合成数据，不依赖真实麦克风）
    // 结果写入 %TEMP%\nm_rectest\rectest_result.txt
    public static class RecorderTest
    {
        private static readonly object _lock = new object();
        private static List<string> _lines = new List<string>();
        private static string _outFile;
        private static int _failCount;

        private static void Log(string s)
        {
            lock (_lock)
            {
                _lines.Add(s);
                try { File.AppendAllText(_outFile, s + Environment.NewLine, Encoding.UTF8); }
                catch { }
            }
        }

        private static void Check(bool ok, string name)
        {
            Log((ok ? "  [OK] " : "  [FAIL] ") + name);
            if (!ok) _failCount++;
        }

        public static int Run()
        {
            string outDir = Path.Combine(Path.GetTempPath(), "nm_rectest");
            try { Directory.CreateDirectory(outDir); } catch { }
            _outFile = Path.Combine(outDir, "rectest_result.txt");
            try { if (File.Exists(_outFile)) File.Delete(_outFile); } catch { }
            _failCount = 0;

            Log("recorder-test start " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                // 清理旧测试数据
                string recDir = Path.Combine(outDir, "recordings");
                try { if (Directory.Exists(recDir)) Directory.Delete(recDir, true); } catch { }
                try { if (File.Exists(Path.Combine(outDir, "clips.csv"))) File.Delete(Path.Combine(outDir, "clips.csv")); } catch { }

                Config cfg = Config.Load(Path.Combine(outDir, "config.ini"));
                cfg.DataDir = outDir;
                cfg.SampleRate = 16000;
                cfg.RecordStartDb = 65;
                cfg.RecordStopDb = 55;
                cfg.RecordConfirmMs = 2000;
                cfg.RecordStopDelayMs = 5000;
                cfg.MinRecordSeconds = 5;
                cfg.MaxRecordSeconds = 3600;
                cfg.PrerollSeconds = 3;

                Recorder rec = new Recorder(cfg);
                PreRollBuffer pre = new PreRollBuffer(16000 * 2 * 3);
                rec.SetPreRoll(pre);
                rec.SetSampleRate(16000);

                DateTime t0 = DateTime.Now;
                byte[] silence = new byte[3200];
                byte[] loud = MakeTone(3200, 300, 0.4); // 约72dB的音频

                // ---- 场景1: 正常录制(噪音持续 -> 开始录音 -> 安静 -> 结束) ----
                Log("场景1: 正常录制流程");
                // 预滚3秒静音
                for (int i = 0; i < 30; i++) rec.FeedAudio(silence, silence.Length);

                // 高分贝持续(0.2s/次, 确认需2s)
                bool started1 = false;
                for (int i = 1; i <= 15; i++)
                {
                    rec.FeedDb(80, t0.AddSeconds(i * 0.2));
                    rec.FeedAudio(loud, loud.Length);
                    if (rec.Recording) { started1 = true; Log("  第" + i + "个0.2s周期进入录音 (共" + (i * 0.2) + "s)"); break; }
                }
                Check(started1, "场景1: 高噪音后自动开始录音");
                if (started1)
                {
                    // 再录2秒
                    for (int i = 0; i < 20; i++) rec.FeedAudio(loud, loud.Length);
                    // 安静6秒(0.2s/次, 停止延迟5s)
                    bool stopped1 = false;
                    for (int i = 1; i <= 40; i++)
                    {
                        rec.FeedDb(40, t0.AddSeconds(20 + i * 0.2));
                        if (!rec.Recording) { stopped1 = true; Log("  第" + i + "个0.2s周期停止录音"); break; }
                    }
                    Check(stopped1, "场景1: 安静后自动停止录音");
                }

                // 验证文件
                string todayDir = Path.Combine(recDir, DateTime.Today.ToString("yyyyMMdd"));
                string[] wavs = Directory.Exists(todayDir) ? Directory.GetFiles(todayDir, "*.wav") : new string[0];
                Check(wavs.Length >= 1, "场景1: 生成了录音文件 (找到" + wavs.Length + "个)");
                if (wavs.Length >= 1)
                {
                    string wav = wavs[0];
                    long size = new FileInfo(wav).Length;
                    Check(size > 44 + 16000 * 2, "场景1: 录音文件有实际内容 (" + size + "字节)");
                    // 校验WAV头
                    byte[] hdr = new byte[44];
                    using (FileStream fs = new FileStream(wav, FileMode.Open, FileAccess.Read))
                        fs.Read(hdr, 0, 44);
                    bool riffOk = hdr[0] == 0x52 && hdr[1] == 0x49 && hdr[2] == 0x46 && hdr[3] == 0x46;
                    bool waveOk = hdr[8] == 0x57 && hdr[9] == 0x41 && hdr[10] == 0x56 && hdr[11] == 0x45;
                    uint riffSize = (uint)(hdr[4] | hdr[5] << 8 | hdr[6] << 16 | hdr[7] << 24);
                    uint dataSize = (uint)(hdr[40] | hdr[41] << 8 | hdr[42] << 16 | hdr[43] << 24);
                    Check(riffOk && waveOk, "场景1: WAV头格式正确 (RIFF=" + riffOk + " WAVE=" + waveOk + ")");
                    Check(dataSize > 0 && riffSize == dataSize + 36, "场景1: WAV头大小已正确回填 (data=" + dataSize + " riff=" + riffSize + ")");
                }
                // 剪辑清单
                string clips = Path.Combine(outDir, "clips.csv");
                bool clipLogged = File.Exists(clips);
                Check(clipLogged, "场景1: clips.csv 已生成");
                if (clipLogged)
                {
                    string[] clipLines = File.ReadAllLines(clips);
                    Check(clipLines.Length >= 2, "场景1: 剪辑清单有记录 (" + (clipLines.Length - 1) + "条)");
                }

                // ---- 场景2: 过短片段丢弃(<最短时长5秒) ----
                Log("场景2: 过短录音自动丢弃");
                bool started2 = false;
                for (int i = 1; i <= 15; i++)
                {
                    rec.FeedDb(80, t0.AddSeconds(100 + i * 0.2));
                    rec.FeedAudio(loud, loud.Length);
                    if (rec.Recording) { started2 = true; break; }
                }
                Check(started2, "场景2: 再次开始录音");
                if (started2)
                {
                    // 只录了约2.2秒就强制结束(< 5秒最短时长) -> 应被丢弃
                    rec.ForceStop(t0.AddSeconds(105));
                    Thread.Sleep(300);
                    Check(!rec.Recording, "场景2: ForceStop 后停止录音");
                    string[] wavs2 = Directory.Exists(todayDir) ? Directory.GetFiles(todayDir, "*.wav") : new string[0];
                    Check(wavs2.Length == wavs.Length, "场景2: 过短片段已被丢弃 (之前" + wavs.Length + "个, 现在" + wavs2.Length + "个)");
                }

                // ---- 场景3: 时段结束强制结束录音(时长足够, 应保留) ----
                Log("场景3: 时段结束强制结束录音(时长足够)");
                bool started3 = false;
                for (int i = 1; i <= 15; i++)
                {
                    rec.FeedDb(80, t0.AddSeconds(200 + i * 0.2));
                    rec.FeedAudio(loud, loud.Length);
                    if (rec.Recording) { started3 = true; break; }
                }
                Check(started3, "场景3: 第三次开始录音");
                if (started3)
                {
                    // 继续录8秒(时长足够 > 5秒)
                    for (int i = 0; i < 80; i++) rec.FeedAudio(loud, loud.Length);
                    rec.ForceStop(t0.AddSeconds(210));
                    Check(!rec.Recording, "场景3: ForceStop 后停止录音");
                    Thread.Sleep(300);
                    string[] wavs3 = Directory.Exists(todayDir) ? Directory.GetFiles(todayDir, "*.wav") : new string[0];
                    Check(wavs3.Length == wavs.Length + 1, "场景3: 强制结束时文件已保留落盘 (现在" + wavs3.Length + "个)");
                    if (wavs3.Length == wavs.Length + 1)
                    {
                        string wav = wavs3[wavs3.Length - 1];
                        byte[] hdr = new byte[44];
                        using (FileStream fs = new FileStream(wav, FileMode.Open, FileAccess.Read))
                            fs.Read(hdr, 0, 44);
                        bool riffOk = hdr[0] == 0x52 && hdr[3] == 0x46;
                        uint dataSize = (uint)(hdr[40] | hdr[41] << 8 | hdr[42] << 16 | hdr[43] << 24);
                        Check(riffOk && dataSize > 0, "场景3: 保留的录音WAV头有效 (data=" + dataSize + ")");
                    }
                }

                Log("RESULT: " + (_failCount == 0 ? "PASS" : "FAIL (" + _failCount + "项失败)"));
            }
            catch (Exception ex)
            {
                Log("EXCEPTION: " + ex);
                _failCount++;
            }
            return _failCount == 0 ? 0 : 1;
        }

        // 生成16bit单声道正弦波
        private static byte[] MakeTone(int len, int freq, double amplitude)
        {
            byte[] buf = new byte[len];
            for (int i = 0; i < len / 2; i++)
            {
                double v = Math.Sin(2 * Math.PI * freq * i / 16000.0) * amplitude * 32767;
                short s = (short)v;
                buf[i * 2] = (byte)(s & 0xFF);
                buf[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
            }
            return buf;
        }
    }
}
