# Publica el backend en el App Service. Uso, desde esta carpeta:  .\deploy.ps1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\variables.ps1"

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

    az webapp deploy -g $RG -n $API --src-path api.zip --type zip
    if ($LASTEXITCODE -ne 0) { throw 'Falló el despliegue' }
}
finally {
    Remove-Item -Recurse -Force publish, api.zip -ErrorAction SilentlyContinue
    Pop-Location
}

Invoke-RestMethod "https://$API.azurewebsites.net/health"
Invoke-RestMethod "https://$API.azurewebsites.net/health/db"
