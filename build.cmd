@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
echo ============================================
echo  晚自习噪声监控 - 编译脚本（零依赖）
echo ============================================
if not exist dist mkdir dist
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [错误] 未找到系统自带的 csc.exe，请确认安装了 .NET Framework 4.x
  pause
  exit /b 1
)
echo 使用编译器: %CSC%
"%CSC%" /nologo /target:winexe /optimize+ /out:dist\NoiseMonitor.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.ServiceProcess.dll /r:System.Management.dll src\*.cs
if errorlevel 1 (
  echo.
  echo [错误] 编译失败，请检查上方错误信息
  pause
  exit /b 1
)
echo.
echo [成功] 已生成: %~dp0dist\NoiseMonitor.exe
echo 无需安装任何依赖，可直接拷贝运行。
echo 建议运行 install.cmd 安装开机自启与守护服务。
pause
