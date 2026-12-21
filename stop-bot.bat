@echo off
rem Stops Ada Bong started by start-bot.bat or start-bot-hidden.vbs
cd /d "%~dp0"
echo stop> stop.flag
taskkill /im DBDPerkBot.exe /f >nul 2>&1
echo Ada Bong stopped.
timeout /t 3 >nul
