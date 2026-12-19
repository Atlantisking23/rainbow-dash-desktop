@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0package-release.ps1" %*
if errorlevel 1 (
    echo.
    echo Packaging failed. Press any key to exit...
    pause >nul
    exit /b 1
)
echo.
echo Packaging complete! Press any key to close...
pause >nul
