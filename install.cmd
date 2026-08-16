@echo off
setlocal EnableExtensions
chcp 65001 >nul
net session >nul 2>&1
if errorlevel 1 (
  echo [错误] 请右键本文件，选择"以管理员身份运行"
  pause
  exit /b 1
)

cd /d "%~dp0"
echo ============================================
echo  晚自习噪声监控 - 安装脚本（需管理员）
echo ============================================

set "EXE=dist\NoiseMonitor.exe"
if not exist "%EXE%" (
  echo [错误] 未找到 %EXE%，请先运行 build.cmd 编译
  pause
  exit /b 1
)

rem ---- 选择安装目录：可用 install.cmd D:\NoiseMonitor 指定；否则自动选第一个可写的非系统盘 ----
set "APP_DIR="
if not "%~1"=="" set "APP_DIR=%~1"
for %%D in (D E F G H I) do (
  if not defined APP_DIR (
    if exist "%%D:\" (
      set "TMPFILE=%%D:\__nm_test__"
      type nul > "%%D:\__nm_test__" 2>nul
      if not errorlevel 1 (
        del "%%D:\__nm_test__" >nul 2>&1
        set "APP_DIR=%%D:\NoiseMonitor"
      )
    )
  )
)
if not defined APP_DIR set "APP_DIR=%ProgramData%\NoiseMonitor"
echo 安装目录: %APP_DIR%
if not exist "%APP_DIR%" mkdir "%APP_DIR%"

rem ---- 0. 先停旧服务、杀旧进程（服务是SYSTEM权限，普通用户杀不掉，这里用管理员）----
echo [0/4] 结束旧程序进程...
sc stop NoiseMonitorSvc >nul 2>&1
timeout /t 2 /nobreak >nul
taskkill /F /IM NoiseMonitor.exe >nul 2>&1
timeout /t 2 /nobreak >nul

copy /y "%EXE%" "%APP_DIR%\NoiseMonitor.exe" >nul
if errorlevel 1 (
  echo [错误] 复制程序到 %APP_DIR% 失败
  pause
  exit /b 1
)

rem ---- 1. 守护服务（SYSTEM 权限，学生无法停止）----
echo.
echo [1/4] 安装守护服务...
sc delete NoiseMonitorSvc >nul 2>&1
sc create NoiseMonitorSvc binPath= "\"%APP_DIR%\NoiseMonitor.exe\" --service" start= auto DisplayName= "Noise Monitor Supervisor" >nul 2>&1
if errorlevel 1 (
  echo [警告] 创建服务失败（可能被安全软件拦截），将只使用看门狗进程守护
  goto :task
)
sc failure NoiseMonitorSvc reset= 0 actions= restart/5000/restart/10000/restart/30000 >nul 2>&1
sc start NoiseMonitorSvc >nul 2>&1
echo       守护服务已启动

rem ---- 2. 开机自启计划任务 ----
:task
echo [2/4] 安装开机自启...
schtasks /Create /TN "NoiseMonitorAutostart" /TR "\"%APP_DIR%\NoiseMonitor.exe\"" /SC ONLOGON /RL HIGHEST /F >nul 2>&1
if errorlevel 1 (
  echo [警告] 创建计划任务失败，请在软件"守护与自启"页重试
)

rem ---- 3. 启动主程序 ----
echo [3/4] 启动主程序...
start "" "%APP_DIR%\NoiseMonitor.exe"

echo.
echo 安装完成！
echo   - 守护服务: 开机自动运行，主程序被杀自动恢复
echo   - 开机自启: 登录后自动显示悬浮窗
echo   - 数据目录: 默认在 %APP_DIR%\data（可在软件内修改）
echo   - 录音文件: %APP_DIR%\data\recordings\日期\*.wav
echo   - 注意: 若学校电脑有还原卡，系统重启后请重新运行本脚本
echo          （建议把本文件夹放在非还原盘）
echo.
echo 版本更新方法：直接重新运行本脚本即可（先停旧服务、杀旧进程、再覆盖新版本）
pause
