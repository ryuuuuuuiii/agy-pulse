@echo off
setlocal
set "PROJ=%~dp0"
if "%PROJ:~-1%"=="\" set "PROJ=%PROJ:~0,-1%"

if not exist "%PROJ%\AGYPulse.exe" (
    echo AGYPulse.exe belum ada, menjalankan build.bat dulu...
    call "%PROJ%\build.bat"
    if errorlevel 1 exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$ws = New-Object -ComObject WScript.Shell; $lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AGY Pulse.lnk'; $sc = $ws.CreateShortcut($lnk); $sc.TargetPath = '%PROJ%\AGYPulse.exe'; $sc.WorkingDirectory = '%PROJ%'; $sc.IconLocation = '%PROJ%\AGYPulse.exe,0'; $sc.Description = 'AGY Pulse - Glassmorphism AI Telemetry Overlay (Win+J)'; $sc.Save(); Write-Host '[OK] Shortcut berhasil dibuat di Desktop:' $lnk"
pause
