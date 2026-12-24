@echo off
setlocal
where pwsh.exe >nul 2>&1
if errorlevel 1 (
    echo Lifestone needs PowerShell 7. Open Windows Terminal and run
    echo   winget install --id Microsoft.PowerShell --source winget
    echo Then reopen Start.cmd.
    if "%~1"=="" pause
    exit /b 1
)
pwsh.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\start.ps1" %*
set "result=%errorlevel%"
if "%~1"=="" pause
exit /b %result%
