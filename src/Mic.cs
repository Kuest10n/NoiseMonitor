using System;
using System.Runtime.InteropServices;

namespace NoiseMonitor
{
    public class MicException : Exception
    {
        public MicException(string m) : base(m) { }
    }

    public class MicCapture : IDisposable
    {
        public event Action<byte[], int> DataAvailable;

        private IntPtr _hwi = IntPtr.Zero;
        private IntPtr[] _headers;
        private byte[][] _buffers;
        private Native.WaveInCallback _proc;
        private bool _opened = false;
        private volatile bool _stopRequested = false;
        private int _blockCount = 6;

        public int SampleRate { get; private set; }
        public int BlockBytes { get; private set; }
        public double LastDb { get; private set; }
        public bool Opened { get { return _opened; } }

        public static int DeviceCount
        {
            get { return (int)Native.waveInGetNumDevs(); }
        }

        public uint DeviceId { get; private set; }

        public static string DeviceName(uint id)
        {
            try
            {
                Native.WAVEINCAPS caps = new Native.WAVEINCAPS();
                if (Native.waveInGetDevCaps(id, ref caps, (uint)Marshal.SizeOf(typeof(Native.WAVEINCAPS))) == 0)
                    return caps.szPname;
            }
            catch { }
            return "(未知设备 " + id + ")";
        }

        public static string[] DeviceNames()
        {
            int n = DeviceCount;
            string[] names = new string[n];
            for (uint i = 0; i < (uint)n; i++) names[i] = DeviceName(i);
            return names;
        }

        public void Open(int sampleRate, int blockBytes)
        {
            Open(sampleRate, blockBytes, Native.WAVEIN_MAPPER);
        }

        public void Open(int sampleRate, int blockBytes, uint deviceId)
        {
            Close();
            if (DeviceCount == 0) throw new MicException("未找到麦克风设备");
            SampleRate = sampleRate;
            BlockBytes = blockBytes;
            DeviceId = deviceId;

            Native.WAVEFORMATEX wfx = new Native.WAVEFORMATEX();
            wfx.wFormatTag = 1;                 // PCM
            wfx.nChannels = 1;                  // 单声道
            wfx.nSamplesPerSec = (uint)sampleRate;
            wfx.wBitsPerSample = 16;
            wfx.nBlockAlign = 2;
            wfx.nAvgBytesPerSec = (uint)(sampleRate * 2);

            _proc = new Native.WaveInCallback(OnWaveIn);
            uint res = Native.waveInOpen(out _hwi, deviceId, ref wfx, _proc, IntPtr.Zero, Native.CALLBACK_FUNCTION);
            if (res != 0)
            {
                _hwi = IntPtr.Zero;
                throw new MicException("打开麦克风失败，错误码 " + res);
            }

            _buffers = new byte[_blockCount][];
            _headers = new IntPtr[_blockCount];
            uint hdrSize = (uint)Marshal.SizeOf(typeof(Native.WAVEHDR));
            for (int i = 0; i < _blockCount; i++)
            {
                _buffers[i] = new byte[blockBytes];
                _headers[i] = Marshal.AllocHGlobal((int)hdrSize);
                Native.WAVEHDR hdr = new Native.WAVEHDR();
                hdr.lpData = Marshal.AllocHGlobal(blockBytes);
                hdr.dwBufferLength = (uint)blockBytes;
                hdr.dwBytesRecorded = 0;
                hdr.dwUser = (IntPtr)i;
                hdr.dwFlags = 0;
                hdr.dwLoops = 0;
                hdr.lpNext = IntPtr.Zero;
                hdr.reserved = IntPtr.Zero;
                Marshal.StructureToPtr(hdr, _headers[i], false);
                Native.waveInPrepareHeader(_hwi, _headers[i], hdrSize);
            }
            _opened = true;
        }

        public void Start()
        {
            if (!_opened) return;
            uint hdrSize = (uint)Marshal.SizeOf(typeof(Native.WAVEHDR));
            for (int i = 0; i < _blockCount; i++)
                Native.waveInAddBuffer(_hwi, _headers[i], hdrSize);
            Native.waveInStart(_hwi);
        }

        public void Stop()
        {
            if (!_opened) return;
            // 关键：先置停止标志，等回调停止重加、缓冲区排空，再 reset。
            // （在回调线程重加缓冲区的同时调用 waveInReset 会导致驱动死锁）
            _stopRequested = true;
            System.Threading.Thread.Sleep(350);
            Native.waveInReset(_hwi);
            Native.waveInStop(_hwi);
            _stopRequested = false;
        }

        private void OnWaveIn(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
        {
            if (uMsg != Native.MM_WIM_DATA) return;
            try
            {
                Native.WAVEHDR hdr = (Native.WAVEHDR)Marshal.PtrToStructure(dwParam1, typeof(Native.WAVEHDR));
                int idx = (int)hdr.dwUser;
                if (idx < 0 || idx >= _blockCount) return;
                int len = (int)hdr.dwBytesRecorded;
                if (len > 0 && len <= _buffers[idx].Length)
                {
                    Marshal.Copy(hdr.lpData, _buffers[idx], 0, len);
                    double db = ComputeDb(_buffers[idx], len);
                    LastDb = db;
                    if (DataAvailable != null)
                    {
                        try { DataAvailable(_buffers[idx], len); }
                        catch { }
                    }
                }
            }
            catch { }
            finally
            {
                try
                {
                    if (!_stopRequested)
                        Native.waveInAddBuffer(hwi, dwParam1, (uint)Marshal.SizeOf(typeof(Native.WAVEHDR)));
                }
                catch { }
            }
        }

        // 16bit 单声道 RMS -> dB（映射 +100，可加校准偏移）
        public static double ComputeDb(byte[] buf, int len)
        {
            return ComputeDb(buf, len, 100, 0);
        }

        public static double ComputeDb(byte[] buf, int len, int dbBase, int calib)
        {
            long sum = 0;
            int n = len / 2;
            int end = len - 1;
            for (int i = 0; i < end; i += 2)
            {
                short s = (short)(buf[i] | (buf[i + 1] << 8));
                sum += (long)s * s;
            }
            if (n <= 0) return 0;
            double rms = Math.Sqrt((double)sum / n);
            if (rms <= 0) return 0;
            double db = 20.0 * Math.Log10(rms / 32768.0) + dbBase + calib;
            if (db < 0) db = 0;
            if (db > 200) db = 200; // 上限保护（可按需调整）
            return db;
        }

        public void Close()
        {
            if (_opened)
            {
                try
                {
                    _stopRequested = true;
                    System.Threading.Thread.Sleep(350);
                    Native.waveInReset(_hwi);
                    Native.waveInStop(_hwi);
                    _stopRequested = false;
                    uint hdrSize = (uint)Marshal.SizeOf(typeof(Native.WAVEHDR));
                    for (int i = 0; i < _blockCount; i++)
                    {
                        if (_headers[i] != IntPtr.Zero)
                        {
                            Native.waveInUnprepareHeader(_hwi, _headers[i], hdrSize);
                            Native.WAVEHDR hdr = (Native.WAVEHDR)Marshal.PtrToStructure(_headers[i], typeof(Native.WAVEHDR));
                            if (hdr.lpData != IntPtr.Zero) Marshal.FreeHGlobal(hdr.lpData);
                            Marshal.FreeHGlobal(_headers[i]);
                            _headers[i] = IntPtr.Zero;
                        }
                    }
                    Native.waveInClose(_hwi);
                }
                catch { }
                _hwi = IntPtr.Zero;
                _opened = false;
            }
        }

        public void Dispose()
        {
            Close();
        }
    }
}
