@echo off
rem Starts Ada Bong and restarts it if it stops. For autostart put a shortcut to start-bot-hidden.vbs (no window) or this file into shell:startup
rem Only one copy runs at a time: a new start stops the previous one and takes over, so it is safe to run this again after an update.
rem Argument "log": write output to logs\bot.log instead of the window (used by start-bot-hidden.vbs)
chcp 65001 >nul
cd /d "%~dp0"
title Ada Bong
if not exist logs mkdir logs
rem logs\run.id names the start that owns the bot. Every other start-bot.bat sees a different id and exits.
set "RUNID=run-%random%%random%-%time: =0%"
>logs\run.id echo %RUNID%
:loop
call :check_owner
if errorlevel 1 goto replaced
rem A running bot locks its own files in bin, and the build fails
call :stop_running
if errorlevel 1 (
  echo [%date% %time%] Cannot stop the running DBDPerkBot.exe. Close it in Task Manager, then run this file again.
  echo [%date% %time%] Cannot stop the running DBDPerkBot.exe.>> logs\bot.log
  goto wait
)
echo [%date% %time%] Starting Ada Bong...
if /i "%~1"=="log" (
  echo [%date% %time%] Starting Ada Bong...>> logs\bot.log
  dotnet run >> logs\bot.log 2>&1
) else (
  dotnet run
)
call :check_owner
if errorlevel 1 goto replaced
echo [%date% %time%] Bot stopped. Restarting in 15 s... Close this window or run stop-bot.bat to stop.
:wait
timeout /t 15 /nobreak >nul
goto loop

:replaced
echo [%date% %time%] Stopped by stop-bot.bat or by a newer start.
exit /b 0

rem errorlevel 0 if this start still owns the bot
:check_owner
set "OWNER="
if exist logs\run.id set /p OWNER=<logs\run.id
if "%OWNER%"=="%RUNID%" exit /b 0
exit /b 1

rem errorlevel 0 when no DBDPerkBot.exe is left
:stop_running
for /l %%i in (1,1,5) do (
  tasklist /fi "imagename eq DBDPerkBot.exe" 2>nul | find /i "DBDPerkBot.exe" >nul || exit /b 0
  taskkill /im DBDPerkBot.exe /f >nul 2>&1
  ping -n 2 127.0.0.1 >nul
)
exit /b 1
