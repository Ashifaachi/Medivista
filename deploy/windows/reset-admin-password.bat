@echo off
title MediVista Server - reset admin password
cd /d "%~dp0"
echo.
echo  This sets the MediVista login 'admin' back to:  Admin@123
echo  (and unlocks it). Other users and all data are not changed.
echo  Close any other MediVista server window first.
echo.
pause
if not exist "%~dp0start-server.ps1" goto notextracted
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-server.ps1" -ResetAdmin
echo.
pause
exit /b

:notextracted
echo  Please EXTRACT the zip file first, then run this from the MediVista-Server folder.
pause
