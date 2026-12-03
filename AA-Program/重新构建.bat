@echo off
rem SPDX-License-Identifier: MPL-2.0
setlocal
chcp 65001 >nul
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\AC-Original Code\scripts\Rebuild.ps1"
set "BUILD_EXIT=%ERRORLEVEL%"
echo.
if not "%BUILD_EXIT%"=="0" echo [FAILED] Rebuild exited with code %BUILD_EXIT%. See the details above.
pause
exit /b %BUILD_EXIT%
