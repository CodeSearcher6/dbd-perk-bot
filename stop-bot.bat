@echo off
rem Stops Ada Bong started by start-bot.bat or start-bot-hidden.vbs
cd /d "%~dp0"
if not exist logs mkdir logs
rem Every running start-bot.bat sees that it no longer owns the bot and exits instead of restarting it
>logs\run.id echo stopped
taskkill /im DBDPerkBot.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul
tasklist /fi "imagename eq DBDPerkBot.exe" 2>nul | find /i "DBDPerkBot.exe" >nul
if errorlevel 1 (
  echo Ada Bong stopped.
) else (
  echo Cannot stop DBDPerkBot.exe. Close it in Task Manager.
)
timeout /t 3 >nul
