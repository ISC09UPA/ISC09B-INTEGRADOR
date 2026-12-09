@echo off
title CruceSmart - Camara EN VIVO (cerrar esta ventana para terminar)
cd /d "%~dp0"
echo.
echo  ======================================================================
echo    CAMARA EN VIVO (para apuntar y enfocar la camara)
echo  ======================================================================
echo    El cruce debe estar corriendo (7_CRUCE_AZURE o 4_CONECTAR abiertos).
echo    El video va directo de la Raspberry a esta laptop por el cable,
echo    no pasa por Azure. Pide la contrasena de la Raspberry (no se ve).
echo  ======================================================================
echo.
set "HOST=ciudad.local"
set "SCPHOST=ciudad.local"
powershell -NoProfile -Command "try{[void][System.Net.Dns]::GetHostAddresses('ciudad.local');exit 0}catch{exit 1}" >nul 2>nul
if %errorlevel%==0 goto copiar
rem Si Windows no resuelve ciudad.local, se usa la direccion directa de la Raspberry por el cable
set "HOST=fe80::f1fa:5382:7dd1:173b%%18"
set "SCPHOST=[fe80::f1fa:5382:7dd1:173b%%18]"
:copiar
echo  Raspberry: %HOST%
echo  Cuando se conecte se abre el navegador en  http://localhost:8081
echo  (si no se abre solo, escriban esa direccion en el navegador).
echo.
ssh -N -o ConnectTimeout=15 -o ServerAliveInterval=15 -o ExitOnForwardFailure=yes -L 8081:127.0.0.1:8081 -o PermitLocalCommand=yes -o "LocalCommand=explorer http://localhost:8081" ciudad@%HOST%
echo.
echo  Se cerro la conexion de la camara en vivo.
echo  Si el video no aparecia: revisen que el cruce este corriendo (7_CRUCE_AZURE).
pause
