@echo off
title CruceSmart - Backend local (puerto 5116)
cd /d "%~dp0Backend\CiudadInteligente.API"
echo ============================================================
echo  CruceSmart - backend local "todo en uno" (sin Azure)
echo  Salud:   http://localhost:5116/salud
echo  Swagger: http://localhost:5116/swagger
echo  Dejen esta ventana abierta mientras prueban. Ctrl+C para detener.
echo ============================================================
dotnet run --launch-profile http
echo.
echo El backend se detuvo.
pause
