# Revisa que todo lo de Azure esté funcionando. Uso, desde esta carpeta:
#   .\verificar.ps1
#   .\verificar.ps1 -Correo 'up230580@alumnos.upa.edu.mx' -Password 'tu-clave'   # además prueba el login de administrador
param([string] $Correo, [string] $Password)
. "$PSScriptRoot\variables.ps1"
$url = "https://$API.azurewebsites.net"
$fallas = 0

function Write-Check([string] $nombre, [bool] $ok, [string] $detalle = '') {
    if ($ok) { Write-Host "[OK]    $nombre" -ForegroundColor Green }
    else     { Write-Host "[FALLA] $nombre  $detalle" -ForegroundColor Red; $script:fallas++ }
}

function Get-Texto([string] $ruta) {
    try { (Invoke-WebRequest "$url$ruta" -UseBasicParsing -TimeoutSec 60).Content } catch { "$($_.Exception.Message)" }
}

# 1. API y base de datos
$h = Get-Texto '/health'
Write-Check 'API responde (/health)' ($h -eq 'Healthy') $h
$db = Get-Texto '/health/db'
Write-Check 'API llega a PostgreSQL (/health/db)' ($db -eq 'Healthy') $db

# 2. Configuración del App Service
$nombres = az webapp config appsettings list -g $RG -n $API --query '[].name' -o tsv
foreach ($n in 'ConnectionStrings__Postgres', 'Jwt__Key', 'BlobStorage__ServiceUri', 'Admin__CorreosIniciales__0') {
    Write-Check "App setting $n" ($nombres -contains $n)
}
$cfg = az webapp config show -g $RG -n $API --query '{ws:webSocketsEnabled, on:alwaysOn, hc:healthCheckPath}' -o json | ConvertFrom-Json
Write-Check 'WebSockets (SignalR)' ($cfg.ws -eq $true)
Write-Check 'Always On (tareas nocturnas)' ($cfg.on -eq $true)
Write-Check 'Health check en /health' ($cfg.hc -eq '/health') "$($cfg.hc)"

# 3. Blob Storage: contenedores y permiso de la identidad administrada
foreach ($c in 'fotos-dudosas', 'ota') {
    $existe = az storage container exists --account-name $ST -n $c --auth-mode login --query exists -o tsv
    Write-Check "Contenedor $c" ($existe -eq 'true')
}
$principal = az webapp identity show -g $RG -n $API --query principalId -o tsv
$stId = az storage account show -g $RG -n $ST --query id -o tsv
$roles = if ($principal) { az role assignment list --assignee $principal --scope $stId --query '[].roleDefinitionName' -o tsv } else { @() }
Write-Check 'Identidad de la API con Storage Blob Data Contributor' ($roles -contains 'Storage Blob Data Contributor')

# 4. Panel y CORS
$swaHost = az staticwebapp list -g $RG --query "[?name=='$SWA'].defaultHostname | [0]" -o tsv
if ($swaHost) {
    try { $p = Invoke-WebRequest "https://$swaHost/usuarios" -UseBasicParsing -TimeoutSec 60; $okPanel = $p.StatusCode -eq 200 } catch { $okPanel = $false }
    Write-Check "Panel en https://$swaHost (también al recargar una ruta)" $okPanel
    try {
        $r = Invoke-WebRequest "$url/api/auth/login" -Method Options -UseBasicParsing -TimeoutSec 60 -Headers @{
            Origin = "https://$swaHost"; 'Access-Control-Request-Method' = 'POST'; 'Access-Control-Request-Headers' = 'content-type' }
        $okCors = $r.Headers['Access-Control-Allow-Origin'] -eq "https://$swaHost"
    } catch { $okCors = $false }
    Write-Check 'CORS permite al panel llamar a la API' $okCors
} else {
    Write-Check 'Static Web App del panel' $false "no existe '$SWA' (sección 7)"
}

# 5. Login de administrador (opcional)
if ($Correo -and $Password) {
    try {
        $cuerpo = @{ email = $Correo; password = $Password } | ConvertTo-Json
        $login = Invoke-RestMethod "$url/api/auth/login" -Method Post -ContentType 'application/json' -Body $cuerpo
        Write-Check "Login de $Correo" $true
        Write-Check 'La cuenta es administradora' ($login.esAdministrador -eq $true)
    } catch { Write-Check "Login de $Correo" $false $_.Exception.Message }
}

# 6. Secretos fuera de Git
Push-Location $PSScriptRoot
git check-ignore -q variables.ps1; Write-Check 'variables.ps1 ignorado por Git' ($LASTEXITCODE -eq 0)
$ejemplo = Get-Content .\variables.example.ps1 -Raw
Write-Check 'variables.example.ps1 sin la contraseña real' (-not $ejemplo.Contains($PG_PASS)) 'tiene la contraseña real: cámbiala por un texto de ejemplo'
Pop-Location

Write-Host ''
if ($fallas -eq 0) { Write-Host 'Todo bien.' -ForegroundColor Green } else { Write-Host "$fallas revisiones fallaron." -ForegroundColor Red }
