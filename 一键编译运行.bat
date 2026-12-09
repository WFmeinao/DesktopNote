@echo off
setlocal
cd /d "%~dp0"
title Build DesktopNote

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" goto nocsc

echo.
echo   Stopping the running note (content is auto-saved) ...
taskkill /IM DesktopNote.exe /F >nul 2>&1
ping -n 5 127.0.0.1 >nul

if exist "DesktopNote.exe" del /f /q "DesktopNote.exe" >nul 2>&1
if exist "DesktopNote.exe" goto locked

echo.
echo   Building DesktopNote.exe ...
echo.

"%CSC%" -nologo -target:winexe -out:DesktopNote.exe -codepage:65001 -optimize+ NoteApp.cs
if errorlevel 1 goto failed
if not exist "DesktopNote.exe" goto failed

echo.
echo   Build OK. Launching...
echo.
start "" "DesktopNote.exe"
ping -n 3 127.0.0.1 >nul
exit

:locked
echo.
echo   [ERROR] DesktopNote.exe is still running and locked.
echo   Please right-click the yellow tray icon then choose Exit, run this again.
echo.
pause
exit

:nocsc
echo.
echo   [ERROR] .NET Framework 4.x is not installed.
echo   Install .NET Framework 4.8 and run this file again.
echo.
pause
exit

:failed
echo.
echo   [ERROR] Build failed. Please send the messages above back to the assistant.
echo.
pause
exit
