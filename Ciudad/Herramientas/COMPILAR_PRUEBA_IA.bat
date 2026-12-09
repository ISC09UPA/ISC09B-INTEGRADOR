@echo off
rem Compila el backend para revisar que el clasificador de Custom Vision no tenga errores.
cd /d "%~dp0.."
echo Compilando el backend (1-2 min)...
dotnet build Backend\CiudadInteligente.Alertas.API\CiudadInteligente.Alertas.API.csproj -c Release --nologo -v q > Herramientas\compilacion_ia.log 2>&1
echo CODIGO_SALIDA=%ERRORLEVEL%>> Herramientas\compilacion_ia.log
echo Listo. Resultado en Herramientas\compilacion_ia.log
timeout /t 3 >nul
