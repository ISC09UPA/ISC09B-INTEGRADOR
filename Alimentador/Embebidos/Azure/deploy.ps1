# Publica el backend en el App Service. Uso, desde esta carpeta:  .\deploy.ps1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\cargar-variables.ps1"

Push-Location (Join-Path $PSScriptRoot '..\..\Backend')
try {
    Remove-Item -Recurse -Force publish, api.zip -ErrorAction SilentlyContinue

    dotnet test
    if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas' }

    dotnet publish AlimentadorInteligente.API -c Release -o .\publish
    if ($LASTEXITCODE -ne 0) { throw 'Falló dotnet publish' }

    # tar en lugar de Compress-Archive: guarda las rutas con "/" como espera Linux
    tar -a -c -f api.zip -C publish .
    if ($LASTEXITCODE -ne 0) { throw 'Falló al crear el zip' }

    # Kudu (el servicio que recibe el zip) se reinicia cada vez que cambian los app settings, así que
    # justo después de configurar-api.ps1 puede responder 502. Se espera y se reintenta.
    $publicado = $false
    for ($intento = 1; $intento -le 4 -and -not $publicado; $intento++) {
        if ($intento -gt 1) {
            Write-Host "Reintento $intento de 4 en $($intento * 45) s (Kudu suele dar 502 mientras reinicia)..." -ForegroundColor Yellow
            Start-Sleep -Seconds ($intento * 45)
        }
        az webapp deploy -g $RG -n $API --src-path api.zip --type zip --restart true
        $publicado = $LASTEXITCODE -eq 0
    }
    if (-not $publicado) { throw 'Falló el despliegue tras 4 intentos (revisa: az webapp log deployment show -n $API -g $RG)' }
}
finally {
    Remove-Item -Recurse -Force publish, api.zip -ErrorAction SilentlyContinue
    Pop-Location
}

# /health responde igual con la versión anterior: se confirma que ya corre la nueva con un endpoint
# que solo existe en ella (sin token responde 401; con la versión vieja, 404).
$url = "https://$API.azurewebsites.net"
$nueva = $false
for ($i = 1; $i -le 12 -and -not $nueva; $i++) {
    try { Invoke-WebRequest "$url/api/auth/preferencias" -UseBasicParsing -TimeoutSec 60 | Out-Null; $nueva = $true }
    catch {
        $codigo = 0
        if ($_.Exception.Response) { $codigo = [int]$_.Exception.Response.StatusCode }
        if ($codigo -eq 401) { $nueva = $true } else { Write-Host "Esperando a que arranque la versión nueva ($i/12, respuesta $codigo)..."; Start-Sleep -Seconds 15 }
    }
}
if (-not $nueva) { throw 'El zip se subió pero sigue corriendo la versión anterior (revisa: az webapp log tail -n $API -g $RG)' }
Write-Host 'Versión nueva en línea.' -ForegroundColor Green

Invoke-RestMethod "$url/health"
Invoke-RestMethod "$url/health/db"
