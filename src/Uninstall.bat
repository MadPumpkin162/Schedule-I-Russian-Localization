@echo off
setlocal DisableDelayedExpansion
"%~dp0ScheduleI-RU.exe" uninstall %*
set "result=%errorlevel%"
if "%~1"=="" pause >nul
exit /b %result%
