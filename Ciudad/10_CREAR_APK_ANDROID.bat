@echo off
title CruceSmart - Crear la app de Android (APK)
cd /d "%~dp0Frontend\mobile"
echo.
echo  ======================================================================
echo    CREAR LA APP DE ANDROID (APK) CON EXPO - GRATIS
echo  ======================================================================
echo    La app queda conectada a Azure y funciona sin la laptop.
echo.
echo    1. Te va a pedir tu cuenta de Expo: escribe tu correo o usuario y
echo       Enter, luego la contrasena y Enter (la contrasena no se ve).
echo       Si no tienes cuenta, creala gratis en expo.dev/signup
echo    2. Se compila en la nube de Expo: de 10 a 40 minutos, a veces mas.
echo    3. Al final sale un enlace y un codigo QR para instalarla.
echo.
echo    Si te pregunta algo, contesta Y y Enter. Por ejemplo:
echo      Would you like to automatically create an EAS project ...   Y
echo      Generate a new Android Keystore?                             Y
echo  ======================================================================
echo.
where node >nul 2>nul
if errorlevel 1 goto sin_node
if not exist node_modules (
  echo  Instalando dependencias de la app...
  call npm install
)
set EAS_NO_VCS=1
echo  Preparando la herramienta de Expo. La primera vez tarda 1 o 2 minutos
echo  en descargarse: espera a que aparezca la pregunta de tu cuenta...
echo.
call npx --yes eas-cli@latest build -p android --profile apk
echo.
echo  ======================================================================
echo    Si termino bien, arriba aparece un enlace https://expo.dev/... y un QR.
echo    Abrelo en el celular Android, toca Install, descarga el APK e instalalo.
echo    Tambien esta en expo.dev: proyecto cruce-smart, seccion Builds.
echo  ======================================================================
pause
exit /b 0
:sin_node
echo  No se encontro Node.js. Instalalo desde nodejs.org y vuelve a intentar.
pause
exit /b 1
