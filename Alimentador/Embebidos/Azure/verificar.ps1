# Revisa que todo lo de Azure esté funcionando. Uso, desde esta carpeta:
#   .\verificar.ps1
#   .\verificar.ps1 -Correo 'up230580@alumnos.upa.edu.mx' -Password 'tu-clave'   # además prueba el login de administrador
param([string] $Correo, [string] $Password)
# Es un revisor: cada chequeo reporta [OK]/[FALLA] por su cuenta. Con 'Stop' (heredado de aprovisionar.ps1),
# un simple WARNING de az en stderr ("communication email is in preview") detendría todo el script.
$ErrorActionPreference = 'Continue'
$env:AZURE_CORE_ONLY_SHOW_ERRORS = 'true'   # sin avisos de "preview" de la CLI
. "$PSScriptRoot\cargar-variables.ps1"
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
foreach ($c in 'fotos-dudosas', 'ota', 'identificaciones') {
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
    Write-Check 'Static Web App del panel' $false "no existe '$SWA' (sección 9)"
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

# 7. Servicios de la sección 5: correo, mapas, cola de alertas e identificación por foto.
#    Se comparan nombres y endpoints; nunca se imprime el valor de una llave ni de una contraseña.
$valores = @{}
$lista = az webapp config appsettings list -g $RG -n $API --query '[].{n:name, v:value}' -o json | ConvertFrom-Json
foreach ($s in $lista) { $valores[$s.n] = $s.v }

$acsHost = az communication show -g $RG -n $ACS --query hostName -o tsv 2>$null
$remitente = az communication email domain show -g $RG --email-service-name $ACS_EMAIL `
  -n $ACS_DOMINIO --query fromSenderDomain -o tsv 2>$null
Write-Check 'Communication Services con Email__Endpoint' ([bool]$acsHost -and [bool]$valores['Email__Endpoint'])
Write-Check 'Dominio administrado por Azure con Email__Remitente' ([bool]$remitente -and ($valores['Email__Remitente'] -eq "DoNotReply@$remitente"))
$acsId = az communication show -g $RG -n $ACS --query id -o tsv 2>$null
$rolCorreo = if ($principal -and $acsId) { az role assignment list --assignee $principal --scope $acsId --query '[].roleDefinitionName' -o tsv } else { @() }
Write-Check 'Communication and Email Service Owner para la identidad de la API (enviar correo)' ($rolCorreo -contains 'Communication and Email Service Owner')

$mapsId = az maps account show -g $RG -n $MAPS --query id -o tsv 2>$null
Write-Check "Azure Maps $MAPS (Gen2) con AzureMaps__ClientId" ([bool]$mapsId -and [bool]$valores['AzureMaps__ClientId'])
$rolMapas = if ($principal -and $mapsId) { az role assignment list --assignee $principal --scope $mapsId --query '[].roleDefinitionName' -o tsv } else { @() }
Write-Check 'Azure Maps Data Reader para la identidad de la API' ($rolMapas -contains 'Azure Maps Data Reader')

$sbId = az servicebus namespace show -g $RG -n $SB --query id -o tsv 2>$null
$colaReintentos = az servicebus queue show -g $RG --namespace-name $SB -n $SB_COLA --query maxDeliveryCount -o tsv 2>$null
Write-Check "Service Bus con la cola $SB_COLA (10 reintentos)" ($colaReintentos -eq '10')
Write-Check 'Service Bus en los app settings (namespace y cola)' (($valores['ServiceBus__FullyQualifiedNamespace'] -eq "$SB.servicebus.windows.net") -and ($valores['ServiceBus__Cola'] -eq $SB_COLA))
$rolBus = if ($principal -and $sbId) { az role assignment list --assignee $principal --scope $sbId --query '[].roleDefinitionName' -o tsv } else { @() }
Write-Check 'Service Bus Data Sender y Receiver para la identidad de la API' (($rolBus -contains 'Azure Service Bus Data Sender') -and ($rolBus -contains 'Azure Service Bus Data Receiver'))

$aoaiId = az cognitiveservices account show -g $RG -n $AOAI --query id -o tsv 2>$null
$deployment = az cognitiveservices account deployment show -g $RG -n $AOAI --deployment-name $AOAI_MODELO --query name -o tsv 2>$null
Write-Check "Azure OpenAI con el deployment $AOAI_MODELO" ($deployment -eq $AOAI_MODELO)
Write-Check 'Azure OpenAI en los app settings (endpoint y deployment)' ([bool]$valores['AzureOpenAI__Endpoint'] -and ($valores['AzureOpenAI__Deployment'] -eq $AOAI_MODELO))
$rolIa = if ($principal -and $aoaiId) { az role assignment list --assignee $principal --scope $aoaiId --query '[].roleDefinitionName' -o tsv } else { @() }
Write-Check 'Cognitive Services OpenAI User para la identidad de la API' ($rolIa -contains 'Cognitive Services OpenAI User')

Write-Host ''
if ($fallas -eq 0) { Write-Host 'Todo bien.' -ForegroundColor Green } else { Write-Host "$fallas revisiones fallaron." -ForegroundColor Red }
