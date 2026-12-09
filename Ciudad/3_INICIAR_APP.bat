@echo off
title CruceSmart - App (Expo)
cd /d "%~dp0Frontend\mobile"
if not exist node_modules (
  echo Instalando dependencias de la app, tarda unos minutos...
  call npm install
)
echo La app se abre sola en el navegador: http://localhost:19006
echo Para el celular: escaneen el QR con Expo Go.
call npx expo start --web --port 19006 -c
pause
