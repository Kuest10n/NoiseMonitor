using System;
using System.IO;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;

namespace NoiseMonitor
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string arg0 = args.Length > 0 ? args[0].ToLowerInvariant() : "";

            if (arg0 == "--service")
            {
                ServiceBase.Run(new NoiseService());
                return 0;
            }

            Config cfg = Config.Load(Path.Combine(AppInfo.ExeDir, "config.ini"));

            if (arg0 == "--watchdog")
            {
                Watchdog.Run(cfg);
                return 0;
            }

            if (arg0 == "--selftest")
            {
                return SelfTest.Run();
            }

            if (arg0 == "--mic-test")
            {
                return MicTest.Run();
            }

            if (arg0 == "--recorder-test")
            {
                return RecorderTest.Run();
            }

            if (arg0 == "--guard-install")
            {
                GuardInstall.Run(cfg);
                return 0;
            }

            // 主程序：单实例
            bool createdNew;
            Mutex mutex = new Mutex(true, AppInfo.MutexName, out createdNew);
            if (!createdNew)
            {
                try { mutex.Close(); } catch { }
                return 0;
            }

            try
            {
                Log.Init(cfg.LogDir());
                Log.Info("主程序启动 " + AppInfo.Version + " PID=" + System.Diagnostics.Process.GetCurrentProcess().Id + " 路径=" + AppInfo.ExePath);
                Log.Info("配置文件: " + cfg.ConfigPath);
                Log.Info("数据目录: " + cfg.DataDirectory());
                Log.Info("检测时段: " + cfg.SlotsRaw());
                DataLogger.CleanupOld(cfg);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                MainForm form = new MainForm(cfg);
                Application.Run(form);
            }
            catch (Exception ex)
            {
                Log.Error("主程序异常: " + ex);
                MessageBox.Show("程序异常: " + ex.Message + "\n详情见日志", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                try { mutex.ReleaseMutex(); mutex.Close(); } catch { }
            }
            return 0;
        }
    }
}
