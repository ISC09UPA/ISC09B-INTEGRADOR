# Lleva una suscripción de Azure (vacía o a medias) hasta Spencer funcionando: infraestructura,
# servicios, permisos, configuración, migraciones, despliegue y verificación.
#
# Es idempotente: cada paso revisa qué existe y solo crea lo que falta, así que se puede correr
# las veces que haga falta (por ejemplo, después de que un paso falle).
#
# Uso, desde esta carpeta (PowerShell 7 o Windows PowerShell 5.1):
#   .\aprovisionar.ps1 -SoloValidar                 # no crea nada: revisa y muestra qué falta
#   .\aprovisionar.ps1                              # todo
#   .\aprovisionar.ps1 -Admin 'correo@upa.edu.mx'   # además da admin a ese correo
#   .\aprovisionar.ps1 -SinDeploy                   # solo infraestructura, sin publicar API ni panel
#   .\aprovisionar.ps1 -Omitir Panel,DeployPanel    # salta pasos por nombre (ver la lista abajo)
#
# Pasos: Prerequisitos, GrupoRecursos, PostgreSQL, Storage, AppService, Panel, Servicios,
#        Migraciones, DeployApi, DeployPanel, Verificar
param(
    [switch]   $SoloValidar,
    [string[]] $Omitir = @(),
    [string[]] $Admin = @(),
    [switch]   $SinDeploy
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$PASOS = 'Prerequisitos', 'GrupoRecursos', 'PostgreSQL', 'Storage', 'AppService', 'Panel', 'Servicios',
         'Migraciones', 'DeployApi', 'DeployPanel', 'Verificar'
foreach ($o in $Omitir) {
    if ($PASOS -notcontains $o) { throw "Paso desconocido en -Omitir: '$o'. Válidos: $($PASOS -join ', ')" }
}
if ($SinDeploy) { $Omitir += 'Migraciones', 'DeployApi', 'DeployPanel' }

$RAIZ    = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$BACKEND = Join-Path $RAIZ 'Backend'
$PANEL   = Join-Path $RAIZ 'Frontend\admin'

# --- Registro (sin secretos: nunca se imprimen contraseñas, llaves ni la cadena de PostgreSQL) ---
$logs = Join-Path $PSScriptRoot 'logs'
New-Item -ItemType Directory -Force $logs | Out-Null
$log = Join-Path $logs ("aprovisionar-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
Start-Transcript -Path $log | Out-Null

# --- Utilidades ---
function Assert-Az([string] $paso) { if ($LASTEXITCODE -ne 0) { throw "Falló: $paso" } }

# true si el comando az termina bien. Evita que el stderr de az se vuelva excepción en PowerShell 5.1.
# 2>&1 manda el stderr al mismo flujo y se descarta: con 2>$null, PowerShell 5.1 igual pinta en rojo
# el "ERROR: ... not found" esperado cuando un recurso todavía no existe.
function Test-Az {
    $ErrorActionPreference = 'Continue'
    $null = & az @args 2>&1
    return ($LASTEXITCODE -eq 0)
}

# Salida de az (sin las líneas de stderr), o $null si falla
function Get-Az {
    $ErrorActionPreference = 'Continue'
    $salida = & az @args 2>&1 | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }
    if ($LASTEXITCODE -ne 0) { return $null }
    return $salida
}

function Write-Estado([string] $marca, [string] $texto, [string] $color = 'Gray') {
    Write-Host ("  {0} {1}" -f $marca, $texto) -ForegroundColor $color
}

# En -SoloValidar solo informa; si no, crea lo que falta.
function New-SiFalta([string] $nombre, [scriptblock] $existe, [scriptblock] $crear) {
    if (& $existe) { Write-Estado '[=]' "ya existe: $nombre" 'DarkGray'; return }
    if ($SoloValidar) { Write-Estado '[ ]' "falta:     $nombre" 'Yellow'; $script:faltantes++; return }
    # Se captura el stderr de az para que el mensaje de error diga la causa real (y quede en el log)
    $ErrorActionPreference = 'Continue'
    $salida = & $crear 2>&1
    $codigo = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($codigo -ne 0) {
        $detalle = ($salida | ForEach-Object { "$_" } | Where-Object { $_ -match '\S' } | Select-Object -Last 6) -join "`n    "
        throw "Falló: crear $nombre`n    $detalle"
    }
    Write-Estado '[+]' "creado:    $nombre" 'Green'
}

# Reintenta un bloque con espera creciente (permisos recién asignados tardan en propagarse)
function Invoke-ConReintentos([string] $nombre, [scriptblock] $accion, [int] $intentos = 6) {
    for ($i = 1; $i -le $intentos; $i++) {
        $ErrorActionPreference = 'Continue'
        & $accion
        $ok = $LASTEXITCODE -eq 0
        $ErrorActionPreference = 'Stop'
        if ($ok) { return }
        if ($i -eq $intentos) { throw "Falló: $nombre (tras $intentos intentos)" }
        Write-Estado '...' "$nombre aún no se puede, reintento en $($i * 15) s" 'DarkYellow'
        Start-Sleep -Seconds ($i * 15)
    }
}

function Grant-RolSiFalta([string] $principal, [string] $tipo, [string] $rol, [string] $scope) {
    $hay = Get-Az role assignment list --assignee $principal --scope $scope `
        --query "[?roleDefinitionName=='$rol'] | length(@)" -o tsv
    if ($hay -and [int]$hay -gt 0) { Write-Estado '[=]' "rol ya asignado: $rol" 'DarkGray'; return }
    if ($SoloValidar) { Write-Estado '[ ]' "falta rol: $rol" 'Yellow'; $script:faltantes++; return }
    Invoke-ConReintentos "asignar $rol" {
        az role assignment create --assignee-object-id $principal --assignee-principal-type $tipo `
            --role $rol --scope $scope -o none 2>$null
    }
    Write-Estado '[+]' "rol asignado: $rol" 'Green'
}

# Variables de cargar-variables.ps1 visibles para los pasos
$faltantes = 0
$resultados = New-Object System.Collections.Generic.List[object]

# ============================================================================ Pasos

function Paso-Prerequisitos {
    $az = Get-Command az -ErrorAction SilentlyContinue
    if (-not $az) { throw 'No está la Azure CLI. Instálala:  winget install -e --id Microsoft.AzureCLI  y abre otra terminal.' }
    $version = (az version -o json | ConvertFrom-Json).'azure-cli'
    Write-Estado '[=]' "Azure CLI $version"
    if (-not (Test-Az account show)) { throw 'No hay sesión en Azure. Corre:  az login' }
    $cuenta = Get-Az account show --query name -o tsv
    Write-Estado '[=]' "suscripción: $cuenta"

    # Extensión de Communication Services (las demás vienen en la CLI)
    if (-not (Test-Az extension show -n communication)) {
        if ($SoloValidar) { Write-Estado '[ ]' 'falta la extensión communication' 'Yellow'; $script:faltantes++ }
        else { az extension add -n communication --upgrade --only-show-errors; Assert-Az 'instalar extensión communication'; Write-Estado '[+]' 'extensión communication' 'Green' }
    } else { Write-Estado '[=]' 'extensión communication' 'DarkGray' }

    foreach ($p in 'Microsoft.Web', 'Microsoft.DBforPostgreSQL', 'Microsoft.Storage', 'Microsoft.Communication',
                   'Microsoft.Maps', 'Microsoft.ServiceBus', 'Microsoft.CognitiveServices') {
        $estado = Get-Az provider show -n $p --query registrationState -o tsv
        if ($estado -eq 'Registered') { Write-Estado '[=]' "proveedor $p" 'DarkGray'; continue }
        if ($SoloValidar) { Write-Estado '[ ]' "proveedor sin registrar: $p" 'Yellow'; $script:faltantes++; continue }
        Write-Estado '...' "registrando $p (puede tardar unos minutos)" 'DarkYellow'
        az provider register -n $p --wait -o none
        Assert-Az "registrar $p"
        Write-Estado '[+]' "proveedor $p" 'Green'
    }

    if ($Omitir -notcontains 'Migraciones' -or $Omitir -notcontains 'DeployApi') {
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Falta el SDK de .NET 10 (winget install Microsoft.DotNet.SDK.10).' }
        Write-Estado '[=]' "dotnet $(dotnet --version)"
    }
    if ($Omitir -notcontains 'DeployPanel') {
        if (-not (Get-Command npm -ErrorAction SilentlyContinue)) { throw 'Falta Node.js 20.19+ (winget install OpenJS.NodeJS.LTS).' }
        Write-Estado '[=]' "node $(node --version)"
    }
}

function Paso-GrupoRecursos {
    New-SiFalta "grupo $RG" { Test-Az group show -n $RG } { az group create -n $RG -l $LOC -o none }
}

function Paso-PostgreSQL {
    New-SiFalta "PostgreSQL $PG" { Test-Az postgres flexible-server show -g $RG -n $PG } {
        az postgres flexible-server create -g $RG -n $PG -l $LOC `
          --tier Burstable --sku-name Standard_B1ms --storage-size 32 --version 17 `
          --admin-user $PG_ADMIN --admin-password $PG_PASS `
          --public-access None --backup-retention 7 --yes -o none
    }
    New-SiFalta 'regla de firewall PermitirAzure' { Test-Az postgres flexible-server firewall-rule show -g $RG --server-name $PG --name PermitirAzure } {
        az postgres flexible-server firewall-rule create -g $RG --server-name $PG --name PermitirAzure `
          --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none
    }
    # Tu IP cambia: la regla se actualiza en cada corrida para poder aplicar las migraciones
    if (-not $SoloValidar -and $Omitir -notcontains 'Migraciones') {
        $ip = (Invoke-RestMethod https://api.ipify.org).ToString().Trim()
        if (Test-Az postgres flexible-server firewall-rule show -g $RG --server-name $PG --name PermitirMiIP) {
            az postgres flexible-server firewall-rule update -g $RG --server-name $PG --name PermitirMiIP `
              --start-ip-address $ip --end-ip-address $ip -o none
        } else {
            az postgres flexible-server firewall-rule create -g $RG --server-name $PG --name PermitirMiIP `
              --start-ip-address $ip --end-ip-address $ip -o none
        }
        Assert-Az 'regla de firewall para tu IP'
        Write-Estado '[+]' "firewall permite tu IP actual ($ip)" 'Green'
    }
    New-SiFalta 'base de datos feeder' { Test-Az postgres flexible-server db show -g $RG --server-name $PG --name feeder } {
        az postgres flexible-server db create -g $RG --server-name $PG --name feeder -o none
    }
}

function Paso-Storage {
    New-SiFalta "Storage $ST" { Test-Az storage account show -g $RG -n $ST } {
        az storage account create -g $RG -n $ST -l $LOC --sku Standard_LRS --kind StorageV2 `
          --min-tls-version TLS1_2 --allow-blob-public-access false -o none
    }
    $stId = Get-Az storage account show -g $RG -n $ST --query id -o tsv
    if (-not $stId) { return }   # solo pasa en -SoloValidar con la cuenta faltante

    # Permiso para que tú crees contenedores sin llaves
    $yo = Get-Az ad signed-in-user show --query id -o tsv
    if ($yo) { Grant-RolSiFalta $yo 'User' 'Storage Blob Data Contributor' $stId }

    # 'ota' e 'identificaciones' los crea configurar-api.ps1; aquí los del panel y el ML
    foreach ($c in 'fotos-dudosas', 'modelos', 'firmware') {
        New-SiFalta "contenedor $c" {
            (Get-Az storage container exists --account-name $ST -n $c --auth-mode login --query exists -o tsv) -eq 'true'
        } {
            Invoke-ConReintentos "crear el contenedor $c" {
                az storage container create --account-name $ST -n $c --auth-mode login -o none 2>$null
            }
        }
    }
}

function Paso-AppService {
    New-SiFalta "plan $PLAN (B1 Linux)" { Test-Az appservice plan show -g $RG -n $PLAN } {
        az appservice plan create -g $RG -n $PLAN -l $LOC --is-linux --sku B1 -o none
    }
    New-SiFalta "App Service $API" { Test-Az webapp show -g $RG -n $API } {
        az webapp create -g $RG -p $PLAN -n $API --runtime 'DOTNETCORE:10.0' -o none
    }
    if ($SoloValidar) {
        $cfg = Get-Az webapp config show -g $RG -n $API --query '{ws:webSocketsEnabled, on:alwaysOn}' -o json
        if ($cfg) { Write-Estado '[=]' "configuración actual: $(($cfg | Out-String).Trim() -replace '\s+', ' ')" 'DarkGray' }
        return
    }
    # Ajustes de la plataforma: se aplican siempre (aplicarlos otra vez no cambia nada)
    az webapp update -g $RG -n $API --https-only true -o none
    Assert-Az 'https-only'
    az webapp config set -g $RG -n $API --web-sockets-enabled true --always-on true `
      --http20-enabled true --min-tls-version 1.2 --ftps-state Disabled -o none
    Assert-Az 'ajustes de la plataforma'
    Write-Estado '[+]' 'WebSockets, Always On, HTTP/2, TLS 1.2, sin FTP' 'Green'

    $principal = Get-Az webapp identity show -g $RG -n $API --query principalId -o tsv
    if (-not $principal) {
        $principal = az webapp identity assign -g $RG -n $API --query principalId -o tsv
        Assert-Az 'identidad administrada'
        Write-Estado '[+]' 'identidad administrada' 'Green'
    } else { Write-Estado '[=]' 'identidad administrada' 'DarkGray' }

    $stId = Get-Az storage account show -g $RG -n $ST --query id -o tsv
    Grant-RolSiFalta $principal 'ServicePrincipal' 'Storage Blob Data Contributor' $stId
}

function Paso-Panel {
    # Static Web Apps no existe en Canada Central: va en $SWA_LOC
    New-SiFalta "Static Web App $SWA" { Test-Az staticwebapp show -g $RG -n $SWA } {
        az staticwebapp create -g $RG -n $SWA -l $SWA_LOC --sku Free -o none
    }
}

# Regiones donde Azure acepta ese tipo de recurso ("Canada Central" -> "canadacentral" para comparar)
# Pregunta a Azure, SIN crear nada, si Maps, Service Bus y OpenAI (con su modelo) se podrían desplegar
# como están configurados. La validación de ARM revisa región, políticas de la suscripción (Azure for
# Students restringe regiones) y cuota/permiso del modelo. Devuelve '' si todo bien o el motivo.
function Test-DespliegueServicios {
    $plantilla = @{
        '$schema'      = 'https://schema.management.azure.com/schemas/2019-04-01/deploymentTemplate.json#'
        contentVersion = '1.0.0.0'
        resources      = @(
            @{ type = 'Microsoft.Maps/accounts'; apiVersion = '2023-06-01'; name = $MAPS; location = $LOC_MAPS
               sku = @{ name = 'G2' }; kind = 'Gen2'; properties = @{} },
            @{ type = 'Microsoft.ServiceBus/namespaces'; apiVersion = '2022-10-01-preview'; name = $SB; location = $LOC_SB
               sku = @{ name = 'Basic'; tier = 'Basic' }; properties = @{} },
            @{ type = 'Microsoft.CognitiveServices/accounts'; apiVersion = '2024-10-01'; name = $AOAI; location = $AOAI_LOC
               kind = 'OpenAI'; sku = @{ name = 'S0' }; properties = @{ customSubDomainName = $AOAI } },
            @{ type = 'Microsoft.CognitiveServices/accounts/deployments'; apiVersion = '2024-10-01'
               name = "$AOAI/$AOAI_MODELO"
               dependsOn = @("[resourceId('Microsoft.CognitiveServices/accounts', '$AOAI')]")
               sku = @{ name = $AOAI_SKU; capacity = [int]$AOAI_CAPACIDAD }
               properties = @{ model = @{ format = 'OpenAI'; name = $AOAI_MODELO; version = $AOAI_VERSION } } }
        )
    }
    $archivo = Join-Path ([IO.Path]::GetTempPath()) ("validar-servicios-{0}.json" -f [guid]::NewGuid())
    [IO.File]::WriteAllText($archivo, ($plantilla | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding($false)))
    try {
        $ErrorActionPreference = 'Continue'
        $salida = az deployment group validate -g $RG --template-file $archivo --query properties.provisioningState -o tsv 2>&1
        $ok = $LASTEXITCODE -eq 0
        $ErrorActionPreference = 'Stop'
        if ($ok) { return '' }
        # El motivo útil viene en "message" de los errores internos
        $texto = ($salida | ForEach-Object { "$_" }) -join ' '
        $motivos = [regex]::Matches($texto, '"message":\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value } |
                   Where-Object { $_ -notmatch 'not valid according to the validation procedure' } | Select-Object -Unique
        if ($motivos) { return ($motivos -join "`n    ") }
        return $texto
    } finally { Remove-Item $archivo -ErrorAction SilentlyContinue }
}

function Paso-Servicios {
    # Correo, Maps, Service Bus, OpenAI, contenedores, roles y app settings (incluye CORS del panel)

    # Antes de crear nada: ¿Azure permitiría desplegarlos así? (región, política, cuota del modelo)
    $motivo = Test-DespliegueServicios
    if (-not $motivo) {
        Write-Estado '[=]' "Azure permite: Maps en $LOC_MAPS, Service Bus en $LOC_SB, OpenAI $AOAI_MODELO ($AOAI_SKU) en $AOAI_LOC" 'DarkGray'
    } else {
        Write-Estado '[!]' "Azure no permitiría desplegar los servicios así:`n    $motivo" 'Red'
        Write-Estado '   ' 'Ajusta $LOC_MAPS, $LOC_SB, $AOAI_LOC, $AOAI_MODELO o $AOAI_VERSION en variables.ps1.' 'Red'
        Write-Estado '   ' 'Modelos con cuota:  az cognitiveservices usage list -l <region> -o table' 'Red'
        if ($SoloValidar) { $script:faltantes++ } else { throw 'Los servicios no pasaron la validación de Azure (ver arriba)' }
    }

    if ($SoloValidar) {
        foreach ($r in @(
            @{ n = "Communication Services $ACS"; t = { Test-Az communication show -g $RG -n $ACS } },
            @{ n = "correo $ACS_EMAIL";           t = { Test-Az communication email show -g $RG -n $ACS_EMAIL } },
            @{ n = "Azure Maps $MAPS";            t = { Test-Az maps account show -g $RG -n $MAPS } },
            @{ n = "Service Bus $SB";             t = { Test-Az servicebus namespace show -g $RG -n $SB } },
            @{ n = "cola $SB_COLA";               t = { Test-Az servicebus queue show -g $RG --namespace-name $SB -n $SB_COLA } },
            @{ n = "Azure OpenAI $AOAI";          t = { Test-Az cognitiveservices account show -g $RG -n $AOAI } },
            @{ n = "deployment $AOAI_MODELO";     t = { Test-Az cognitiveservices account deployment show -g $RG -n $AOAI --deployment-name $AOAI_MODELO } }
        )) { New-SiFalta $r.n $r.t { } }
        $modelo = Get-Az cognitiveservices model list -l $AOAI_LOC --query "[?model.name=='$AOAI_MODELO' && model.version=='$AOAI_VERSION'] | length(@)" -o tsv
        if ($modelo -and [int]$modelo -gt 0) { Write-Estado '[=]' "$AOAI_MODELO $AOAI_VERSION disponible en $AOAI_LOC" 'DarkGray' }
        else { Write-Estado '[!]' "$AOAI_MODELO $AOAI_VERSION no aparece en ${AOAI_LOC}: cambia `$AOAI_LOC (p. ej. eastus2) en variables.ps1" 'Yellow' }
        return
    }
    & (Join-Path $PSScriptRoot 'configurar-api.ps1') -Admin $Admin
}

function Paso-Migraciones {
    if ($SoloValidar) { Write-Estado '[>]' 'se aplicarán las migraciones pendientes (dotnet ef database update)' 'Cyan'; return }
    if (-not (Get-Command dotnet-ef -ErrorAction SilentlyContinue)) {
        dotnet tool update --global dotnet-ef
        if ($LASTEXITCODE -ne 0) { throw 'Falló: instalar dotnet-ef' }
    }
    Push-Location $BACKEND
    try {
        # --connection evita guardar la cadena en archivos; dotnet-ef no la imprime
        dotnet ef database update --project AlimentadorInteligente.Infrastructure `
            --startup-project AlimentadorInteligente.API --connection $PG_CONN
        if ($LASTEXITCODE -ne 0) { throw 'Falló: aplicar migraciones (¿tu IP está en el firewall? corre otra vez el paso PostgreSQL)' }
        Write-Estado '[+]' 'migraciones aplicadas' 'Green'
    } finally { Pop-Location }
}

function Paso-DeployApi {
    if ($SoloValidar) { Write-Estado '[>]' 'se publicará la API (deploy.ps1: pruebas + zip deploy)' 'Cyan'; return }
    & (Join-Path $PSScriptRoot 'deploy.ps1')
}

function Paso-DeployPanel {
    if ($SoloValidar) { Write-Estado '[>]' 'se compilará y publicará el panel de administración' 'Cyan'; return }
    $token = Get-Az staticwebapp secrets list -g $RG -n $SWA --query properties.apiKey -o tsv
    if (-not $token) { throw "No existe el Static Web App '$SWA' (paso Panel)." }
    Push-Location $PANEL
    try {
        npm ci
        if ($LASTEXITCODE -ne 0) { throw 'Falló: npm ci del panel' }
        # Vite toma VITE_* del entorno con prioridad sobre .env
        $env:VITE_API_URL = "https://$API.azurewebsites.net"
        $env:VITE_DEMO = '0'
        npm run build
        if ($LASTEXITCODE -ne 0) { throw 'Falló: compilar el panel' }
        npx --yes '@azure/static-web-apps-cli' deploy .\dist --deployment-token $token --env production
        if ($LASTEXITCODE -ne 0) { throw 'Falló: publicar el panel' }
        Write-Estado '[+]' 'panel publicado' 'Green'
    } finally {
        Remove-Item Env:VITE_API_URL, Env:VITE_DEMO -ErrorAction SilentlyContinue
        Pop-Location
    }
}

function Paso-Verificar {
    if ($SoloValidar) { Write-Estado '[>]' 'se correrá verificar.ps1' 'Cyan'; return }
    $url = "https://$API.azurewebsites.net/health"
    for ($i = 1; $i -le 10; $i++) {
        try { if ((Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 60).Content -eq 'Healthy') { break } } catch { }
        if ($i -eq 10) { Write-Estado '[!]' 'la API no respondió Healthy en /health' 'Yellow'; break }
        Write-Estado '...' "esperando a que la API arranque ($i/10)" 'DarkYellow'
        Start-Sleep -Seconds 15
    }
    & (Join-Path $PSScriptRoot 'verificar.ps1')
}

# ============================================================================ Ejecución

$inicio = Get-Date
$fallo = $null
try {
    . (Join-Path $PSScriptRoot 'cargar-variables.ps1')
    if ($SoloValidar) { Write-Host "`nMODO VALIDACIÓN: no se crea ni se cambia nada.`n" -ForegroundColor Cyan }

    foreach ($paso in $PASOS) {
        if ($Omitir -contains $paso) {
            $resultados.Add([pscustomobject]@{ Paso = $paso; Estado = 'omitido'; Segundos = 0 })
            continue
        }
        Write-Host "`n== $paso" -ForegroundColor White
        $t = Get-Date
        try {
            & "Paso-$paso"
            $resultados.Add([pscustomobject]@{ Paso = $paso; Estado = 'ok'; Segundos = [int]((Get-Date) - $t).TotalSeconds })
        } catch {
            $resultados.Add([pscustomobject]@{ Paso = $paso; Estado = 'FALLÓ'; Segundos = [int]((Get-Date) - $t).TotalSeconds })
            $fallo = "$paso -> $($_.Exception.Message)"
            break
        }
    }
} finally {
    Write-Host "`n== Resumen ($([int]((Get-Date) - $inicio).TotalMinutes) min)" -ForegroundColor White
    $resultados | Format-Table -AutoSize | Out-String | Write-Host

    if ($fallo) {
        Write-Host "Falló el paso $fallo" -ForegroundColor Red
        Write-Host 'Corrige la causa y vuelve a correr .\aprovisionar.ps1: los pasos ya hechos se detectan y no se repiten.' -ForegroundColor Red
    } elseif ($SoloValidar) {
        if ($faltantes -eq 0) { Write-Host 'Todo lo revisado ya existe.' -ForegroundColor Green }
        else { Write-Host "$faltantes elementos por crear. Corre .\aprovisionar.ps1 para crearlos." -ForegroundColor Yellow }
    } else {
        Write-Host 'Listo.' -ForegroundColor Green
    }

    Write-Host "`nLo que no se puede automatizar desde aquí:" -ForegroundColor White
    Write-Host '  - Si Azure OpenAI pide cuota o acceso, solicítala en el portal (Azure AI Foundry > Quotas) y vuelve a correr el script.'
    Write-Host '  - APK nuevo de la app (módulos nativos nuevos):'
    Write-Host '      cd ..\..\Frontend\mobile; npx eas-cli@latest build -p android --profile preview'
    Write-Host '  - Raspberry Pi: Embebidos/gateway/deploy/instalar.sh  ·  ESP32: PlatformIO, entorno esp32s3cam'
    Write-Host "`nRegistro: $log"
    Stop-Transcript | Out-Null
}
if ($fallo) { exit 1 }
