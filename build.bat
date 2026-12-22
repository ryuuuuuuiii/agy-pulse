@echo off
setlocal
set "FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"

if not exist "%FX%\csc.exe" (
    echo [ERROR] .NET Framework 4.x compiler not found at %FX%\csc.exe
    pause
    exit /b 1
)

echo Compiling AGYPulse.exe from native_src...
"%FX%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ ^
  /win32icon:"%PROJ%\assets\agy_pulse.ico" ^
  /out:"%PROJ%\AGYPulse.exe" ^
  /r:"%FX%\WPF\PresentationFramework.dll" ^
  /r:"%FX%\WPF\PresentationCore.dll" ^
  /r:"%FX%\WPF\WindowsBase.dll" ^
  /r:"%FX%\System.Xaml.dll" ^
  /r:"%FX%\System.Windows.Forms.dll" ^
  /r:"%FX%\System.Drawing.dll" ^
  /r:"%FX%\System.Web.Extensions.dll" ^
  /r:"%FX%\System.Core.dll" ^
  "%PROJ%\native_src\ConfigStore.cs" ^
  "%PROJ%\native_src\WinGlass.cs" ^
  "%PROJ%\native_src\AgyTelemetry.cs" ^
  "%PROJ%\native_src\WritesTracker.cs" ^
  "%PROJ%\native_src\HudWindow.cs" ^
  "%PROJ%\native_src\Program.cs"

if errorlevel 1 (
    echo [ERROR] BUILD FAILED!
    exit /b 1
)

echo [OK] BUILD SUCCESS: %PROJ%\AGYPulse.exe
dir "%PROJ%\AGYPulse.exe"
