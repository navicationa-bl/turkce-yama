@echo off
chcp 65001 >nul
rem Oyun klasorunu bu dosyanin uzerine surukleyip birakin.
if "%~1"=="" (
  set /p OYUN=Oyun klasorunun yolunu yapistirin: 
) else (
  set OYUN=%~1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Kur.ps1" -Oyun "%OYUN%"
pause
