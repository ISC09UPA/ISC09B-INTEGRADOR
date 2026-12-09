@echo off
title CruceSmart - Simulador de la Raspberry
cd /d "%~dp0"
echo Simulando la maqueta contra http://localhost:5116  (Ctrl+C para detener)
where python >nul 2>nul
if %errorlevel%==0 (
  python Herramientas\simular_raspberry.py %*
) else (
  py -3 Herramientas\simular_raspberry.py %*
)
pause
