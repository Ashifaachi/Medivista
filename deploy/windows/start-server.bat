@echo off
title MediVista Server
cd /d "%~dp0"
if not exist "%~dp0start-server.ps1" goto notextracted
if not exist "%~dp0MediVista.Api.exe" goto notextracted
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-server.ps1"
if errorlevel 1 (
  echo.
  echo  The launcher could not run. Please send a photo of this window.
)
echo.
pause
exit /b

:notextracted
echo.
echo  ===============================================================
echo   Please EXTRACT the zip file first.
echo   Right-click MediVista-Local-Trial.zip ^> "Extract All..." ^> Extract
echo   Then open the extracted MediVista-Server folder and run
echo   start-server.bat from there.
echo  ===============================================================
echo.
pause
