@echo off
title CruceSmart - Raspberry conectada (NO CERRAR)
cd /d "%~dp0"
echo ============================================================
echo  Conecta la Raspberry (ciudad@ciudad.local) con el backend
echo  de esta laptop. Antes abran 1_INICIAR_BACKEND.
echo  Pide la contrasena de la Raspberry DOS veces: copiar y conectar.
echo  Dejen esta ventana abierta mientras usan la app.
echo ============================================================
rem Sin probar con ssh repetido: la Raspberry bloquea un rato a quien se conecta y desconecta muchas veces.
set "HOST=ciudad.local"
set "SCPHOST=ciudad.local"
powershell -NoProfile -Command "try{[void][System.Net.Dns]::GetHostAddresses('ciudad.local');exit 0}catch{exit 1}" >nul 2>nul
if %errorlevel%==0 goto conectar
rem Si Windows no resuelve ciudad.local, se usa la direccion directa de la Raspberry por el cable
set "HOST=fe80::f1fa:5382:7dd1:173b%%18"
set "SCPHOST=[fe80::f1fa:5382:7dd1:173b%%18]"
:conectar
echo Conectando con la Raspberry en %HOST%
echo [1/2] Copiando la carpeta Raspberry del proyecto a la Raspberry...
scp -r -q -o ConnectTimeout=15 Raspberry ciudad@%SCPHOST%:
if errorlevel 1 goto errorcopia
set REINTENTOS=0
:conectar_ssh
echo [2/2] Conectando y arrancando el cruce...
ssh -t -o ConnectTimeout=15 -o ExitOnForwardFailure=yes -o ServerAliveInterval=15 -R 5116:127.0.0.1:5116 ciudad@%HOST% "echo IyEvYmluL2Jhc2gKZWNobyAiPT0gQ3J1Y2VTbWFydDogY29uZWN0YW5kbyBsYSBSYXNwYmVycnkgY29uIGVsIGJhY2tlbmQgZGUgbGEgbGFwdG9wID09IgppZiBbIC1mIH4vUmFzcGJlcnJ5L2NydWNlLnB5IF07IHRoZW4gY2Qgfi9SYXNwYmVycnk7IGVsc2UKICBBUkNIPSQoZmluZCB+IC1uYW1lIGNydWNlLnB5IC1ub3QgLXBhdGggJyovdmVudi8qJyAyPi9kZXYvbnVsbCB8IGhlYWQgLTEpCiAgaWYgWyAteiAiJEFSQ0giIF07IHRoZW4gZWNobyAiTm8gc2UgZW5jb250cm8gY3J1Y2UucHkgZW4gbGEgUmFzcGJlcnJ5LiI7IGV4aXQgMTsgZmkKICBjZCAiJChkaXJuYW1lICIkQVJDSCIpIiB8fCBleGl0IDEKZmkKZWNobyAiQ2FycGV0YSBkZWwgcHJvZ3JhbWE6ICQocHdkKSIKWyAtZiBjb25maWcudG9tbCBdIHx8IGNwIGNvbmZpZy5lamVtcGxvLnRvbWwgY29uZmlnLnRvbWwKWyAtZiBjb25maWcudG9tbC5yZXNwYWxkbyBdIHx8IGNwIGNvbmZpZy50b21sIGNvbmZpZy50b21sLnJlc3BhbGRvCnNlZCAtaSAncyNeYXBpID0gLiojYXBpID0gImh0dHA6Ly8xMjcuMC4wLjE6NTExNiIjOyBzI15jbGF2ZV9kaXNwb3NpdGl2byA9IC4qI2NsYXZlX2Rpc3Bvc2l0aXZvID0gImRldi1kZXZpY2Uta2V5LWNhbWJpYXIiIzsgcyNeaW90aHViX2NvbmV4aW9uID0gLiojaW90aHViX2NvbmV4aW9uID0gIiIjJyBjb25maWcudG9tbAplY2hvICJjb25maWcudG9tbCBsaXN0byAocmVzcGFsZG8gZW4gY29uZmlnLnRvbWwucmVzcGFsZG8pIgplY2hvICJQcm9iYW5kbyBsYSBjb25leGlvbiBjb24gbGEgbGFwdG9wLi4uIgppZiBweXRob24zIC1jICJpbXBvcnQgdXJsbGliLnJlcXVlc3Q7cHJpbnQodXJsbGliLnJlcXVlc3QudXJsb3BlbignaHR0cDovLzEyNy4wLjAuMTo1MTE2L3NhbHVkJyx0aW1lb3V0PTUpLnJlYWQoKS5kZWNvZGUoKVs6MTYwXSkiOyB0aGVuCiAgZWNobyAiQ09ORVhJT04gT0siCmVsc2UKICBlY2hvICJOTyBIQVkgQ09ORVhJT04gY29uIGVsIGJhY2tlbmQ6IHJldmlzZW4gcXVlIGVzdGUgYWJpZXJ0YSBsYSB2ZW50YW5hIDFfSU5JQ0lBUl9CQUNLRU5ELiI7IGV4aXQgMQpmaQojIC0tLSBMYSBSYXNwYmVycnkgbm8gdGllbmUgaW50ZXJuZXQ6IHRvbWEgbGEgaG9yYSBkZSBsYSBsYXB0b3AgKGVuY2FiZXphZG8gRGF0ZSBkZWwgYmFja2VuZCkgLS0tCkhPUkE9JChweXRob24zIC1jICJpbXBvcnQgdXJsbGliLnJlcXVlc3Q7cHJpbnQodXJsbGliLnJlcXVlc3QudXJsb3BlbignaHR0cDovLzEyNy4wLjAuMTo1MTE2L3NhbHVkJyx0aW1lb3V0PTUpLmhlYWRlcnNbJ0RhdGUnXSkiIDI+L2Rldi9udWxsKQppZiBbIC1uICIkSE9SQSIgXTsgdGhlbgogIERJRj0kKCggJChkYXRlIC11ICslcykgLSAkKGRhdGUgLXUgLWQgIiRIT1JBIiArJXMpICkpOyBESUY9JHtESUYjLX0KICBpZiBbICIkRElGIiAtZ3QgMzAgXTsgdGhlbgogICAgZWNobyAiTGEgaG9yYSBkZSBsYSBSYXNwYmVycnkgbm8gY29pbmNpZGUgY29uIGxhIGxhcHRvcCAoZGlmZXJlbmNpYSBkZSAkRElGIHMpLiBBanVzdGFuZG9sYSAocGlkZSBsYSBjb250cmFzZW5hKS4uLiIKICAgIHN1ZG8gLXYgJiYgSE9SQT0kKHB5dGhvbjMgLWMgImltcG9ydCB1cmxsaWIucmVxdWVzdDtwcmludCh1cmxsaWIucmVxdWVzdC51cmxvcGVuKCdodHRwOi8vMTI3LjAuMC4xOjUxMTYvc2FsdWQnLHRpbWVvdXQ9NSkuaGVhZGVyc1snRGF0ZSddKSIpICYmIHN1ZG8gZGF0ZSAtdSAtcyAiJEhPUkEiID4vZGV2L251bGwgJiYgZWNobyAiSG9yYSBhanVzdGFkYTogJChkYXRlKSIKICBmaQpmaQppZiBzeXN0ZW1jdGwgaXMtYWN0aXZlIC0tcXVpZXQgY3J1Y2UgMj4vZGV2L251bGw7IHRoZW4KICBlY2hvICJEZXRlbmllbmRvIGVsIHNlcnZpY2lvIGNydWNlIChwdWVkZSBwZWRpciBsYSBjb250cmFzZW5hIGRlIGxhIFJhc3BiZXJyeSkuLi4iCiAgc3VkbyBzeXN0ZW1jdGwgc3RvcCBjcnVjZQpmaQpQWT1weXRob24zOyBbIC14IHZlbnYvYmluL3B5dGhvbiBdICYmIFBZPXZlbnYvYmluL3B5dGhvbgplY2hvICJBcnJhbmNhbmRvIGVsIGNydWNlIGNvbiBsYSBQQ0IuIEN0cmwrQyBwYXJhIGRldGVuZXIuIgpleGVjICRQWSBjcnVjZS5weQo= | base64 -d > /tmp/cruce_conectar.sh && bash /tmp/cruce_conectar.sh"
if not %errorlevel%==255 goto fin
set /a REINTENTOS+=1
if %REINTENTOS% GEQ 20 goto fin
echo La Raspberry no contesto. Reintentando en 5 segundos (%REINTENTOS% de 20)...
timeout /t 5 /nobreak >nul
goto conectar_ssh
:fin
echo.
echo La conexion con la Raspberry se cerro.
pause
exit /b
:errorcopia
echo No se pudo copiar la carpeta Raspberry a la Raspberry.
pause
