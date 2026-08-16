using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NoiseMonitor
{
    // 麦克风诊断：结果写入 %TEMP%\nm_mictest\mictest_result.txt（逐步落盘）
    public static class MicTest
    {
        private static readonly object _lock = new object();
        private static List<string> _lines = new List<string>();
        private static string _outFile;
        private static int _cbCount;
        private static int _dataOk;

        private static void Log(string s)
        {
            lock (_lock)
            {
                _lines.Add(s);
                try { File.AppendAllText(_outFile, s + Environment.NewLine, Encoding.UTF8); }
                catch { }
            }
        }

        public static int Run()
        {
            string outDir = Path.Combine(Path.GetTempPath(), "nm_mictest");
            try { Directory.CreateDirectory(outDir); } catch { }
            _outFile = Path.Combine(outDir, "mictest_result.txt");
            try { if (File.Exists(_outFile)) File.Delete(_outFile); } catch { }

            Log("mic-test start " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                int devs = MicCapture.DeviceCount;
                Log("录音设备总数: " + devs + "  进程位数: " + (IntPtr.Size * 8) + "bit");
                for (uint i = 0; i < (uint)devs; i++)
                {
                    Log("--- 设备[" + i + "] " + MicCapture.DeviceName(i) + " ---");
                    TestRaw(i, 16000, 3000);
                    TestMicCapture(i, 16000, 3000);
                }
                if (devs > 0)
                {
                    Log("--- WAVE_MAPPER(默认) 对比 ---");
                    TestMicCapture(Native.WAVEIN_MAPPER, 16000, 3000);
                    Log("--- 10秒逐秒采样(设备0) ---");
                    TestPerSecond(0, 16000);
                    Log("--- 10秒逐秒采样(WAVE_MAPPER) ---");
                    TestPerSecond(Native.WAVEIN_MAPPER, 16000);
                }
                Log("RESULT: done");
            }
            catch (Exception ex)
            {
                Log("EXCEPTION: " + ex);
            }
            return 0;
        }

        private static void TestRaw(uint dev, int rate, int ms)
        {
            IntPtr hwi = IntPtr.Zero;
            IntPtr[] headers = new IntPtr[4];
            int blocks = 3200;
            try
            {
                Native.WAVEFORMATEX wfx = new Native.WAVEFORMATEX();
                wfx.wFormatTag = 1;
                wfx.nChannels = 1;
                wfx.nSamplesPerSec = (uint)rate;
                wfx.wBitsPerSample = 16;
                wfx.nBlockAlign = 2;
                wfx.nAvgBytesPerSec = (uint)(rate * 2);

                _cbCount = 0;
                _dataOk = 0;
                uint hdrSize = (uint)Marshal.SizeOf(typeof(Native.WAVEHDR));
                Native.WaveInCallback cb = delegate(IntPtr h, uint msg, IntPtr inst, IntPtr p1, IntPtr p2)
                {
                    if (msg == Native.MM_WIM_DATA)
                    {
                        _cbCount++;
                        try
                        {
                            Native.WAVEHDR hdr = (Native.WAVEHDR)Marshal.PtrToStructure(p1, typeof(Native.WAVEHDR));
                            int idx = (int)hdr.dwUser;
                            int len = (int)hdr.dwBytesRecorded;
                            if (len > 0 && idx >= 0 && idx < 4) _dataOk++;
                            if (_cbCount <= 5)
                            {
                                Log("    回调#" + _cbCount + " idx=" + idx + " len=" + len + " flags=" + hdr.dwFlags.ToString("X"));
                            }
                        }
                        catch (Exception ex)
                        {
                            if (_cbCount <= 5) Log("    回调解析异常: " + ex.Message);
                        }
                    }
                };

                uint openRes = Native.waveInOpen(out hwi, dev, ref wfx, cb, IntPtr.Zero, Native.CALLBACK_FUNCTION);
                Log("  open(" + rate + "Hz)=" + openRes + " hwi=" + hwi);
                if (openRes != 0) return;

                for (int i = 0; i < 4; i++)
                {
                    headers[i] = Marshal.AllocHGlobal((int)hdrSize);
                    Native.WAVEHDR hdr = new Native.WAVEHDR();
                    hdr.lpData = Marshal.AllocHGlobal(blocks);
                    hdr.dwBufferLength = (uint)blocks;
                    hdr.dwUser = (IntPtr)i;
                    Marshal.StructureToPtr(hdr, headers[i], false);
                    Native.waveInPrepareHeader(hwi, headers[i], hdrSize);
                    Native.waveInAddBuffer(hwi, headers[i], hdrSize);
                }
                uint startRes = Native.waveInStart(hwi);
                Log("  start=" + startRes);

                Thread.Sleep(ms);
                Log("  sleep完成，开始 stop/reset/close");
                uint stopRes = Native.waveInStop(hwi);
                Log("  stop=" + stopRes);
                uint resetRes = Native.waveInReset(hwi);
                Log("  reset=" + resetRes);
                for (int i = 0; i < 4; i++)
                {
                    uint ur = Native.waveInUnprepareHeader(hwi, headers[i], hdrSize);
                    if (ur != 0) Log("  unprepare[" + i + "]=" + ur);
                    Native.WAVEHDR hdr = (Native.WAVEHDR)Marshal.PtrToStructure(headers[i], typeof(Native.WAVEHDR));
                    if (hdr.lpData != IntPtr.Zero) Marshal.FreeHGlobal(hdr.lpData);
                    Marshal.FreeHGlobal(headers[i]);
                    headers[i] = IntPtr.Zero;
                }
                uint closeRes = Native.waveInClose(hwi);
                Log("  close=" + closeRes + "  回调总数=" + _cbCount + " 有效数据=" + _dataOk);
            }
            catch (Exception ex)
            {
                Log("  异常: " + ex.Message);
            }
        }

        // 实验：回调内重加缓冲区，看回调频率与 stop/reset 行为
        private static void TestReadd(uint dev, int rate, int ms)
        {
            IntPtr hwi = IntPtr.Zero;
            IntPtr[] headers = new IntPtr[6];
            int blocks = rate * 2 / 10; // 100ms
            try
            {
                Native.WAVEFORMATEX wfx = new Native.WAVEFORMATEX();
                wfx.wFormatTag = 1;
                wfx.nChannels = 1;
                wfx.nSamplesPerSec = (uint)rate;
                wfx.wBitsPerSample = 16;
                wfx.nBlockAlign = 2;
                wfx.nAvgBytesPerSec = (uint)(rate * 2);

                int cb = 0;
                long nonZero = 0;
                int maxAbs = 0;
                uint hdrSize = (uint)Marshal.SizeOf(typeof(Native.WAVEHDR));
                Native.WaveInCallback cbk = delegate(IntPtr h, uint msg, IntPtr inst, IntPtr p1, IntPtr p2)
                {
                    if (msg != Native.MM_WIM_DATA) return;
                    cb++;
                    try
                    {
                        Native.WAVEHDR hdr = (Native.WAVEHDR)Marshal.PtrToStructure(p1, typeof(Native.WAVEHDR));
                        int len = (int)hdr.dwBytesRecorded;
                        byte[] tmp = new byte[len];
                        Marshal.Copy(hdr.lpData, tmp, 0, len);
                        for (int i = 0; i < len - 1; i += 2)
                        {
                            short s = (short)(tmp[i] | (tmp[i + 1] << 8));
                            int a = Math.Abs((int)s);
                            if (a > maxAbs) maxAbs = a;
                            if (a > 0) nonZero++;
                        }
                    }
                    catch { }
                    try { Native.waveInAddBuffer(h, p1, hdrSize); } catch { }
                };

                uint openRes = Native.waveInOpen(out hwi, dev, ref wfx, cbk, IntPtr.Zero, Native.CALLBACK_FUNCTION);
                Log("  [Readd实验] open=" + openRes);
                if (openRes != 0) return;

                for (int i = 0; i < 6; i++)
                {
                    headers[i] = Marshal.AllocHGlobal((int)hdrSize);
                    Native.WAVEHDR hdr = new Native.WAVEHDR();
                    hdr.lpData = Marshal.AllocHGlobal(blocks);
                    hdr.dwBufferLength = (uint)blocks;
                    hdr.dwUser = (IntPtr)i;
                    Marshal.StructureToPtr(hdr, headers[i], false);
                    Native.waveInPrepareHeader(hwi, headers[i], hdrSize);
                    Native.waveInAddBuffer(hwi, headers[i], hdrSize);
                }
                Native.waveInStart(hwi);
                Thread.Sleep(ms);
                Log("  [Readd实验] 采样" + ms + "ms 回调=" + cb + "次 非零=" + nonZero + " 最大幅值=" + maxAbs + " (正常应约" + (ms / 100) + "次)");
                Log("  [Readd实验] 先调 reset...");
                uint reset1 = Native.waveInReset(hwi);
                Log("  [Readd实验] reset=" + reset1 + " (返回说明排队缓冲区不阻塞reset)");
                uint stopRes = Native.waveInStop(hwi);
                Log("  [Readd实验] stop=" + stopRes);
                for (int i = 0; i < 6; i++)
                {
                    if (headers[i] != IntPtr.Zero)
                    {
                        Native.waveInUnprepareHeader(hwi, headers[i], hdrSize);
                        Native.WAVEHDR hdr = (Native.WAVEHDR)Marshal.PtrToStructure(headers[i], typeof(Native.WAVEHDR));
                        if (hdr.lpData != IntPtr.Zero) Marshal.FreeHGlobal(hdr.lpData);
                        Marshal.FreeHGlobal(headers[i]);
                        headers[i] = IntPtr.Zero;
                    }
                }
                uint closeRes = Native.waveInClose(hwi);
                Log("  [Readd实验] close=" + closeRes);
            }
            catch (Exception ex)
            {
                Log("  [Readd实验] 异常: " + ex.Message);
            }
        }

        // 10秒逐秒采样，观察信号是否间歇
        private static void TestPerSecond(uint dev, int rate)
        {
            try
            {
                using (MicCapture mic = new MicCapture())
                {
                    int sec = 0;
                    double secSum = 0;
                    int secCount = 0;
                    int cb = 0;
                    mic.DataAvailable += delegate(byte[] buf, int len)
                    {
                        cb++;
                        secSum += MicCapture.ComputeDb(buf, len, 100, 0);
                        secCount++;
                    };
                    mic.Open(rate, rate * 2 / 10, dev);
                    mic.Start();
                    for (int s = 0; s < 10; s++)
                    {
                        secSum = 0; secCount = 0; cb = 0;
                        System.Threading.Thread.Sleep(1000);
                        double avg = secCount > 0 ? secSum / secCount : 0;
                        Log("   第" + (s + 1) + "秒: 回调=" + cb + " 平均dB=" + avg.ToString("0.0"));
                    }
                    mic.Stop();
                }
            }
            catch (Exception ex)
            {
                Log("  [逐秒] 异常: " + ex.Message);
            }
        }

        // 直接测试生产用的 MicCapture 类（含回调内重加缓冲区）
        private static void TestMicCapture(uint dev, int rate, int ms)
        {
            string step = "启动";
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (MicCapture mic = new MicCapture())
                    {
                        int cb = 0;
                        long nonZero = 0;
                        long total = 0;
                        long sumSq = 0;
                        int maxAbs = 0;
                        double lastDb = 0;
                        mic.DataAvailable += delegate(byte[] buf, int len)
                        {
                            cb++;
                            for (int i = 0; i < len - 1; i += 2)
                            {
                                short s = (short)(buf[i] | (buf[i + 1] << 8));
                                int a = Math.Abs((int)s);
                                if (a > maxAbs) maxAbs = a;
                                if (a > 0) nonZero++;
                                sumSq += (long)s * (long)s;
                                total++;
                            }
                            lastDb = MicCapture.ComputeDb(buf, len, 100, 0);
                        };
                        step = "Open";
                        mic.Open(rate, rate * 2 / 10, dev);
                        step = "Start";
                        mic.Start();
                        step = "Sleep";
                        Thread.Sleep(ms);
                        step = "Stop";
                        mic.Stop();
                        step = "报告";
                        double rms = total > 0 ? Math.Sqrt((double)sumSq / total) : 0;
                        double db = rms > 0 ? 20 * Math.Log10(rms / 32768.0) + 100 : 0;
                        Log("  [MicCapture] 回调=" + cb + "次 非零采样=" + nonZero + "/" + total +
                            " 最大幅值=" + maxAbs + " rms=" + rms.ToString("0.0") + " dB=" + db.ToString("0.0") +
                            " LastDb=" + lastDb.ToString("0.0"));
                    }
                    step = "完成";
                }
                catch (Exception ex)
                {
                    Log("  [MicCapture] 异常(" + step + "): " + ex.Message);
                }
            });
            t.IsBackground = true;
            t.Start();
            bool done = t.Join(ms + 6000);
            if (!done)
            {
                Log("  [MicCapture] 超时! 卡在: " + step);
            }
        }
    }
}
