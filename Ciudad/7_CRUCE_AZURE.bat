@echo off
title CruceSmart - Cruce con Azure (NO CERRAR: es el internet de la Raspberry)
cd /d "%~dp0"
echo.
echo  ======================================================================
echo    CRUCE INTELIGENTE CON AZURE
echo  ======================================================================
echo    Copia el programa a la Raspberry, le da internet por el cable y
echo    arranca el cruce conectado a Azure. Dejen esta ventana ABIERTA.
echo    La contrasena de la Raspberry se escribe cuando la pida (no se ve).
echo  ======================================================================
echo.
echo    N = normal: los autos los cuenta la CAMARA (los sensores IR de respaldo)
echo    S = sensores: los autos los cuentan los sensores IR (para probar los IR)
echo    D = demostracion: LEDs reales con autos simulados
choice /c NSD /n /m "  Cruce [N]ormal, [S]ensores IR o [D]emostracion? (N/S/D): "
set "MODO=cruce"
if errorlevel 2 set "MODO=sensores"
if errorlevel 3 set "MODO=demo"
echo.
rem Si la ventana de 4_CONECTAR sigue abierta, ocupa los GPIO, la camara y el tunel 5116: se cierra su conexion.
powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='ssh.exe'\" | Where-Object { $_.CommandLine -match '-R 5116' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force; Write-Host '  Se cerro la conexion anterior (4_CONECTAR) para liberar la Raspberry.' }" 2>nul
rem Sin probar con ssh repetido: la Raspberry bloquea un rato a quien se conecta y desconecta muchas veces.
set "HOST=ciudad.local"
set "SCPHOST=ciudad.local"
powershell -NoProfile -Command "try{[void][System.Net.Dns]::GetHostAddresses('ciudad.local');exit 0}catch{exit 1}" >nul 2>nul
if %errorlevel%==0 goto copiar
rem Si Windows no resuelve ciudad.local, se usa la direccion directa de la Raspberry por el cable
set "HOST=fe80::f1fa:5382:7dd1:173b%%18"
set "SCPHOST=[fe80::f1fa:5382:7dd1:173b%%18]"
:copiar
echo  Raspberry: %HOST%
echo  [1/2] Copiando el programa a la Raspberry (pide la contrasena)...
set INTENTOS=0
:copiar_otra
scp -r -q -o ConnectTimeout=15 Raspberry ciudad@%SCPHOST%:
if not errorlevel 1 goto probar
set /a INTENTOS+=1
if %INTENTOS% GEQ 3 goto errorcopia
echo  No se pudo copiar. Reintentando en 10 segundos (%INTENTOS% de 3)...
timeout /t 10 /nobreak >nul
goto copiar_otra
:probar
echo  [2/2] Entrando a la Raspberry y arrancando el cruce (pide la contrasena)...
echo        -R 5116 = backend de esta laptop     -R 1080 = internet de esta laptop para la Raspberry
set INTENTOS=0
:probar_otra
chcp 65001 >nul
ssh -t -o ConnectTimeout=15 -o ServerAliveInterval=15 -R 5116:127.0.0.1:5116 -R 1080 ciudad@%HOST% "cd ~/Raspberry && sed -i 's/\r$//' prueba_remota.sh && bash prueba_remota.sh azure %MODO%"
if %errorlevel%==75 goto reconectar
if not %errorlevel%==255 goto fin
set /a INTENTOS+=1
if %INTENTOS% GEQ 6 goto fin
echo  La Raspberry no contesto. Reintentando en 10 segundos (%INTENTOS% de 6)...
timeout /t 10 /nobreak >nul
goto probar_otra
:reconectar
set /a INTENTOS+=1
if %INTENTOS% GEQ 6 goto fin
echo  Se cerro una conexion vieja que ocupaba el tunel. Reconectando (pide la contrasena otra vez)...
timeout /t 3 /nobreak >nul
goto probar_otra
:fin
echo.
echo  El cruce se detuvo o se cerro la conexion con la Raspberry.
pause
exit /b
:errorcopia
echo.
echo  No se pudo copiar el programa a la Raspberry.
echo  - Esta prendida y con el cable de red conectado a esta laptop?
echo  - Si dice "Connection closed", esperen 1 minuto (la Raspberry bloquea un rato
echo    despues de muchos intentos) y vuelvan a abrir este archivo.
pause
