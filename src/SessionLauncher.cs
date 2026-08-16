using System;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace NoiseMonitor
{
    public static class SessionLauncher
    {
        // 由 SYSTEM 服务在活动用户会话中启动进程（这样悬浮窗对老师可见）
        public static bool LaunchInActiveSession(string exe, string args)
        {
            try
            {
                uint sid = Native.WTSGetActiveConsoleSessionId();
                if (sid == 0xFFFFFFFF) return false;
                IntPtr token;
                if (!Native.WTSQueryUserToken(sid, out token)) return false;
                try
                {
                    IntPtr dup;
                    // MAXIMUM_ALLOWED
                    if (!Native.DuplicateTokenEx(token, 0x02000000, IntPtr.Zero, 2 /*SecurityImpersonation*/,
                        1 /*TokenPrimary*/, out dup)) return false;
                    try
                    {
                        IntPtr env;
                        if (!Native.CreateEnvironmentBlock(out env, dup, false)) env = IntPtr.Zero;
                        Native.STARTUPINFO si = new Native.STARTUPINFO();
                        si.cb = Marshal.SizeOf(typeof(Native.STARTUPINFO));
                        Native.PROCESS_INFORMATION pi;
                        string cmd = "\"" + exe + "\"" + (string.IsNullOrEmpty(args) ? "" : " " + args);
                        bool ok = Native.CreateProcessAsUser(dup, null, cmd, IntPtr.Zero, IntPtr.Zero, false,
                            0x00000400 /*CREATE_UNICODE_ENVIRONMENT*/, env, null, ref si, out pi);
                        if (env != IntPtr.Zero) Native.DestroyEnvironmentBlock(env);
                        if (ok)
                        {
                            Native.CloseHandle(pi.hProcess);
                            Native.CloseHandle(pi.hThread);
                            return true;
                        }
                        return false;
                    }
                    finally { Native.CloseHandle(dup); }
                }
                finally { Native.CloseHandle(token); }
            }
            catch (Exception ex)
            {
                Log.Error("LaunchInActiveSession: " + ex.Message);
                return false;
            }
        }
    }

    public class NoiseService : ServiceBase
    {
        private System.Threading.Timer _timer;

        public NoiseService()
        {
            ServiceName = AppInfo.ServiceName;
            CanStop = true;
            CanShutdown = true;
        }

        protected override void OnStart(string[] args)
        {
            try
            {
                Config cfg = Config.Load(Path.Combine(AppInfo.ExeDir, "config.ini"));
                Log.Init(cfg.LogDir());
                Log.Info("守护服务启动 (SYSTEM, PID=" + System.Diagnostics.Process.GetCurrentProcess().Id + ")");
                _timer = new System.Threading.Timer(Tick, null, 3000, 3000);
            }
            catch (Exception ex)
            {
                Log.Error("NoiseService.OnStart: " + ex.Message);
            }
        }

        private void Tick(object state)
        {
            try
            {
                if (!ProcessUtil.IsMainRunning())
                {
                    Log.Warn("检测到主程序不在运行，尝试在活动会话中拉起");
                    SessionLauncher.LaunchInActiveSession(AppInfo.ExePath, "");
                }
                if (!ProcessUtil.IsWatchdogRunning())
                {
                    Log.Warn("检测到看门狗不在运行，尝试拉起");
                    SessionLauncher.LaunchInActiveSession(AppInfo.ExePath, "--watchdog");
                }
            }
            catch (Exception ex)
            {
                Log.Error("service tick: " + ex.Message);
            }
        }

        protected override void OnStop()
        {
            try
            {
                if (_timer != null) _timer.Dispose();
                Log.Info("守护服务停止");
            }
            catch { }
        }

        protected override void OnShutdown()
        {
            try
            {
                if (_timer != null) _timer.Dispose();
            }
            catch { }
            base.OnShutdown();
        }
    }
}
