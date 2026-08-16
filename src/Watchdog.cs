using System;
using System.Management;
using System.Threading;
using System.Windows.Forms;

namespace NoiseMonitor
{
    public static class Watchdog
    {
        public static void Run(Config cfg)
        {
            Log.Init(cfg.LogDir());
            Log.Info("看门狗进程启动 PID=" + System.Diagnostics.Process.GetCurrentProcess().Id);
            DateTime lastSvcAttempt = DateTime.MinValue;
            while (true)
            {
                try
                {
                    if (!ProcessUtil.IsMainRunning())
                    {
                        Log.Warn("主程序不在运行，看门狗自动重启");
                        ProcessUtil.LaunchMain();
                    }
                    if (!ProcessUtil.IsServiceRunning() &&
                        (DateTime.Now - lastSvcAttempt).TotalSeconds > 30)
                    {
                        lastSvcAttempt = DateTime.Now;
                        Log.Warn("守护服务未运行，尝试启动");
                        ProcessUtil.TryStartService();
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("watchdog: " + ex.Message);
                }
                Thread.Sleep(3000);
            }
        }
    }

    // 以管理员权限运行的守护安装/修复（由 GUI 通过 runas 拉起）
    public static class GuardInstall
    {
        public static void Run(Config cfg)
        {
            System.Collections.Generic.List<string> msgs = new System.Collections.Generic.List<string>();
            Log.Init(cfg.LogDir());

            // 1. 守护服务（WMI 创建，避免命令行引号问题）
            try
            {
                ProcessUtil.RunHidden("sc", "stop " + AppInfo.ServiceName);
                Thread.Sleep(800);
                ProcessUtil.RunHidden("sc", "delete " + AppInfo.ServiceName);

                string pathName = "\"" + AppInfo.ExePath + "\" --service";
                uint rc = 999;
                using (ManagementClass mc = new ManagementClass("Win32_Service"))
                {
                    ManagementBaseObject inParams = mc.GetMethodParameters("Create");
                    inParams["Name"] = AppInfo.ServiceName;
                    inParams["DisplayName"] = "Noise Monitor Supervisor";
                    inParams["PathName"] = pathName;
                    inParams["ServiceType"] = "Own Process";
                    inParams["StartMode"] = "Automatic";
                    ManagementBaseObject outP = mc.InvokeMethod("Create", inParams, null);
                    rc = (uint)outP["ReturnValue"];
                }
                if (rc == 0)
                {
                    // 失败自动重启（SCM 兜底）
                    ProcessUtil.RunHidden("sc", "failure " + AppInfo.ServiceName + " reset= 0 actions= restart/5000/restart/10000/restart/30000");
                    ProcessUtil.RunHidden("sc", "start " + AppInfo.ServiceName);
                    msgs.Add("✓ 守护服务已安装并启动 (SYSTEM)");
                }
                else
                {
                    msgs.Add("✗ 守护服务创建失败(代码 " + rc + ")，可能被安全软件拦截");
                }
            }
            catch (Exception ex)
            {
                msgs.Add("✗ 守护服务创建异常: " + ex.Message);
            }

            // 2. 开机自启计划任务
            try
            {
                string tr = AppInfo.ExePath;
                if (tr.Contains(" ")) tr = "\"" + tr + "\"";
                string args = "/Create /TN \"" + AppInfo.TaskName + "\" /TR \"" + tr + "\" /SC ONLOGON /RL HIGHEST /F";
                string o;
                ProcessUtil.RunHidden("schtasks", args, out o);
                bool ok = o.IndexOf("SUCCESS", StringComparison.OrdinalIgnoreCase) >= 0
                    || o.IndexOf("成功", StringComparison.OrdinalIgnoreCase) >= 0;
                msgs.Add(ok ? "✓ 开机自启任务已安装" : "✗ 计划任务创建可能失败: " + (o.Length > 80 ? o.Substring(0, 80) : o));
            }
            catch (Exception ex)
            {
                msgs.Add("✗ 计划任务创建异常: " + ex.Message);
            }

            Log.Info("GuardInstall 完成: " + string.Join(" | ", msgs.ToArray()));
            MessageBox.Show(string.Join("\n", msgs.ToArray()), "守护安装结果",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
