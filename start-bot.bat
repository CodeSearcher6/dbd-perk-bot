@echo off
rem Starts Ada Bong and restarts it if it stops. For autostart put a shortcut to start-bot-hidden.vbs (no window) or this file into shell:startup
rem Argument "log": write output to logs\bot.log instead of the window (used by start-bot-hidden.vbs)
chcp 65001 >nul
cd /d "%~dp0"
title Ada Bong
if exist stop.flag del stop.flag
if not exist logs mkdir logs
:loop
echo [%date% %time%] Starting Ada Bong...
if /i "%~1"=="log" (
  echo [%date% %time%] Starting Ada Bong...>> logs\bot.log
  dotnet run >> logs\bot.log 2>&1
) else (
  dotnet run
)
if exist stop.flag (
  del stop.flag
  echo [%date% %time%] Stopped by stop-bot.bat>> logs\bot.log
  exit /b
)
echo [%date% %time%] Bot stopped. Restarting in 15 s... Close this window or run stop-bot.bat to stop.
timeout /t 15 /nobreak >nul
goto loop
