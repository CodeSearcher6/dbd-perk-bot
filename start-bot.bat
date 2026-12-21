@echo off
rem Starts Ada Bong and restarts it if it stops. For autostart put a shortcut to this file into shell:startup
chcp 65001 >nul
cd /d "%~dp0"
title Ada Bong
:loop
echo [%date% %time%] Starting Ada Bong...
dotnet run
echo [%date% %time%] Bot stopped (code %errorlevel%). Restarting in 15 s... Close this window to stop.
timeout /t 15 /nobreak >nul
goto loop
