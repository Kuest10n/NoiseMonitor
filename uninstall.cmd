@echo off
setlocal
chcp 65001 >nul
net session >nul 2>&1
if errorlevel 1 (
  echo [错误] 请右键本文件，选择"以管理员身份运行"
  pause
  exit /b 1
)
echo 正在卸载守护服务...
sc stop NoiseMonitorSvc >nul 2>&1
sc delete NoiseMonitorSvc >nul 2>&1
echo 正在删除开机自启任务...
schtasks /Delete /TN "NoiseMonitorAutostart" /F >nul 2>&1
echo 正在结束运行中的程序...
taskkill /IM NoiseMonitor.exe /F >nul 2>&1
echo.
echo 卸载完成（数据文件保留在原目录，如需删除请手动删除）。
echo 提示: 如果之前装过其他目录（如 D:\NoiseMonitor），可手动删除该文件夹。
pause
