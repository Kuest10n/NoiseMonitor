using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace NoiseMonitor
{
    // 无界面自测：验证配置、时段解析、麦克风、图表渲染
    public static class SelfTest
    {
        public static int Run()
        {
            List<string> lines = new List<string>();
            lines.Add("selftest start " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            string outDir = Path.Combine(Path.GetTempPath(), "nm_selftest");
            int rc = 0;
            try
            {
                Directory.CreateDirectory(outDir);

                // 1. 配置读写
                string cfgPath = Path.Combine(outDir, "config.ini");
                Config c = Config.Load(cfgPath);
                c.RecordStartDb = 66;
                c.SampleIntervalSeconds = 10;
                c.DataDir = Path.Combine(outDir, "mydata");
                TimeSlot extra = new TimeSlot();
                for (int d = 1; d <= 7; d++) extra.Days[d] = true;
                extra.StartMinutes = 12 * 60;
                extra.EndMinutes = 13 * 60;
                c.Slots.Add(extra);
                c.Save();
                Config c2 = Config.Load(cfgPath);
                bool cfgOk = c2.RecordStartDb == 66 && c2.SampleIntervalSeconds == 10
                    && c2.DataDir == Path.Combine(outDir, "mydata")
                    && c2.Slots.Count == 2
                    && c2.Slots[1].Contains(new DateTime(2025, 1, 1, 12, 30, 0)); // 周三12:30应命中
                lines.Add("配置读写(含数据目录/时段): " + (cfgOk ? "OK" : "FAIL"));
                if (!cfgOk) rc = 1;

                // 2. 时段解析
                TimeSlot s = TimeSlot.ParseRaw("1,2,3,4,5,6|18:30-22:20");
                bool slotOk = s.Contains(new DateTime(2025, 1, 6, 19, 0, 0))  // 周一 19:00
                    && !s.Contains(new DateTime(2025, 1, 5, 19, 0, 0))       // 周日 19:00
                    && !s.Contains(new DateTime(2025, 1, 6, 23, 0, 0));      // 周一 23:00
                lines.Add("时段解析: " + (slotOk ? "OK" : "FAIL") + " (默认时段周一至周六18:30-22:20)");
                if (!slotOk) rc = 1;

                // 3. 分贝计算
                byte[] buf = new byte[3200];
                Random rnd = new Random(42);
                for (int i = 0; i < buf.Length; i++) buf[i] = (byte)rnd.Next(256);
                double db = MicCapture.ComputeDb(buf, buf.Length, 100, 0);
                bool dbOk = db > 40 && db < 100;
                lines.Add("分贝计算: " + (dbOk ? "OK" : "FAIL") + " db=" + db.ToString("0.0"));
                if (!dbOk) rc = 1;

                // 4. 麦克风
                int devs = MicCapture.DeviceCount;
                lines.Add("麦克风设备数: " + devs);
                if (devs > 0)
                {
                    try
                    {
                        using (MicCapture mic = new MicCapture())
                        {
                            mic.Open(16000, 3200);
                            mic.Start();
                            System.Threading.Thread.Sleep(800);
                            double lastDb = mic.LastDb;
                            mic.Stop();
                            lines.Add("麦克风采集: OK, 采样分贝=" + lastDb.ToString("0.0"));
                        }
                    }
                    catch (Exception ex)
                    {
                        lines.Add("麦克风采集: FAIL - " + ex.Message);
                    }
                }
                else
                {
                    lines.Add("麦克风采集: 跳过（无设备）");
                }

                // 5. 图表渲染
                List<SessionPoint> pts = new List<SessionPoint>();
                DateTime t0 = DateTime.Today.AddHours(18).AddMinutes(30);
                for (int i = 0; i < 300; i++)
                {
                    SessionPoint p = new SessionPoint();
                    p.Time = t0.AddSeconds(i * 10);
                    p.Db = 45 + rnd.NextDouble() * 30;
                    p.Recording = i % 17 == 0;
                    pts.Add(p);
                }
                string png = Path.Combine(outDir, "chart_test.png");
                using (Bitmap b = ChartPainter.Render(pts, 1200, 480, 20, 100))
                    b.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                bool chartOk = File.Exists(png) && new FileInfo(png).Length > 1000;
                lines.Add("图表渲染: " + (chartOk ? "OK" : "FAIL") + " -> " + png);
                if (!chartOk) rc = 1;

                // 6. CSV 读写
                Config c3 = Config.Load(cfgPath);
                c3.DataDir = outDir;
                string dataDir = c3.DataCsvDir();
                Directory.CreateDirectory(dataDir);
                string csvPath = Path.Combine(dataDir, DateTime.Today.ToString("yyyyMMdd") + ".csv");
                using (StreamWriter w = new StreamWriter(csvPath, false, Encoding.UTF8))
                {
                    for (int i = 0; i < 5; i++)
                        w.WriteLine(t0.AddSeconds(i * 10).ToString("HH:mm:ss") + "," + (50 + i).ToString("0.0") + ",0");
                }
                var loaded = DataLogger.LoadDay(c3, DateTime.Today);
                lines.Add("CSV读写: " + (loaded.Count == 5 ? "OK" : "FAIL") + " 点数=" + loaded.Count);
                if (loaded.Count != 5) rc = 1;

                lines.Add("RESULT: " + (rc == 0 ? "PASS" : "FAIL"));
            }
            catch (Exception ex)
            {
                lines.Add("EXCEPTION: " + ex);
                rc = 1;
            }
            finally
            {
                try
                {
                    File.WriteAllLines(Path.Combine(outDir, "selftest_result.txt"), lines.ToArray(), Encoding.UTF8);
                }
                catch { }
            }
            return rc;
        }
    }
}
