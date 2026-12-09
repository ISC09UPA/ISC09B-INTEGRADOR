@echo off
title CruceSmart - Prueba del LED rojo del semaforo 1
cd /d "%~dp0"
echo.
echo  ======================================================================
echo    PRUEBA DEL LED ROJO DEL SEMAFORO 1
echo  ======================================================================
echo    Revisa paso por paso por que no prende y dice como arreglarlo.
echo    Si el cruce esta corriendo (7_CRUCE_AZURE) se detiene solo.
echo    Tengan el semaforo 1 a la vista. Contestan s o n en cada paso.
echo    La contrasena de la Raspberry se escribe cuando la pida (no se ve).
echo  ======================================================================
echo.
set "HOST=ciudad.local"
set "SCPHOST=ciudad.local"
powershell -NoProfile -Command "try{[void][System.Net.Dns]::GetHostAddresses('ciudad.local');exit 0}catch{exit 1}" >nul 2>nul
if %errorlevel%==0 goto copiar
set "HOST=fe80::f1fa:5382:7dd1:173b%%18"
set "SCPHOST=[fe80::f1fa:5382:7dd1:173b%%18]"
:copiar
echo  [1/2] Copiando la prueba a la Raspberry (pide la contrasena)...
scp -r -q -o ConnectTimeout=15 Raspberry ciudad@%SCPHOST%:
if errorlevel 1 (
  echo  No se pudo copiar. Revisen el cable y que la Raspberry este prendida.
  pause
  exit /b 1
)
echo  [2/2] Probando el LED (pide la contrasena)...
chcp 65001 >nul
ssh -t -o ConnectTimeout=15 ciudad@%HOST% "cd ~/Raspberry && P=python3 && { [ -x venv/bin/python ] && P=venv/bin/python; true; } && $P probar_led.py semaforo1 rojo"
echo.
pause
