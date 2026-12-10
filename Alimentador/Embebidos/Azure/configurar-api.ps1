# Ajusta el App Service a los nombres que usa el backend AlimentadorInteligente y crea los
# servicios de los que depende: contenedores, correo (ACS + Email), Azure Maps, cola de alertas
# (Service Bus) e identificación por foto (Azure OpenAI).
# Se puede correr varias veces. Uso, desde esta carpeta:  .\configurar-api.ps1
# Opcional: .\configurar-api.ps1 -Admin 'correo@upa.edu.mx' -NuevaClaveJwt
param(
    [string[]] $Admin = @(),        # correos que se vuelven administradores al iniciar sesión
    [switch]   $NuevaClaveJwt       # genera otra Jwt:Key (cierra la sesión de todos)
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\cargar-variables.ps1"

function Assert-Az([string] $paso) { if ($LASTEXITCODE -ne 0) { throw "Falló: $paso" } }

# true si el comando az termina bien (p. ej. un "show" de un recurso que existe). En Windows
# PowerShell 5.1, redirigir el stderr de un ejecutable con 'Stop' lanza excepción; aquí se evita.
function Test-Az {
    $ErrorActionPreference = 'Continue'
    $null = & az @args 2>&1
    return ($LASTEXITCODE -eq 0)
}

# Crea el recurso solo si el "show" falla. Así el script se puede correr N veces sin tocar lo que ya existe.
function New-SiFalta([string] $nombre, [scriptblock] $existe, [scriptblock] $crear) {
    if (& $existe) { Write-Host "  [=] ya existe: $nombre"; return }
    # Se captura el stderr de az para que el mensaje de error diga la causa real (y quede en el log)
    $ErrorActionPreference = 'Continue'
    $salida = & $crear 2>&1
    $codigo = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($codigo -ne 0) {
        $detalle = ($salida | ForEach-Object { "$_" } | Where-Object { $_ -match '\S' } | Select-Object -Last 6) -join "`n    "
        throw "Falló: crear $nombre`n    $detalle"
    }
    Write-Host "  [+] creado: $nombre"
}

# Crear un rol que ya existe devuelve error, así que primero se pregunta. Una identidad recién
# creada tarda en propagarse a Entra ID: se reintenta con espera creciente.
function Grant-Rol([string] $scope, [string] $rol) {
    $yaLo = az role assignment list --assignee $API_PRINCIPAL --scope $scope `
        --query "[?roleDefinitionName=='$rol'] | length(@)" -o tsv
    if ($yaLo -ne '1') {
        for ($intento = 1; $intento -le 5; $intento++) {
            $ErrorActionPreference = 'Continue'
            az role assignment create --assignee-object-id $API_PRINCIPAL --assignee-principal-type ServicePrincipal `
                --role $rol --scope $scope -o none 2>$null
            $ok = $LASTEXITCODE -eq 0
            $ErrorActionPreference = 'Stop'
            if ($ok) { break }
            if ($intento -eq 5) { throw "Falló: asignar el rol $rol (la identidad no se propagó a tiempo; vuelve a correr el script)" }
            Write-Host "  esperando a que la identidad se propague ($($intento * 15) s)..."
            Start-Sleep -Seconds ($intento * 15)
        }
    }
    Write-Host "  rol $rol"
}

# 1. Identidad administrada del App Service: es la que recibe los permisos (secciones 4 y 5 de la guía)
$API_PRINCIPAL = az webapp identity show -g $RG -n $API --query principalId -o tsv
if (-not $API_PRINCIPAL) {
    $API_PRINCIPAL = az webapp identity assign -g $RG -n $API --query principalId -o tsv
    Assert-Az 'asignar la identidad administrada al App Service'
}

# 2. Contenedores del backend: "ota" (firmware y modelos, Constantes.ContenedorOta) e
#    "identificaciones" (fotos que se mandan a Azure OpenAI desde /api/identificaciones)
foreach ($c in 'ota', 'identificaciones') {
    az storage container create --account-name $ST -n $c --auth-mode login -o none
    Assert-Az "crear contenedor $c"
}

# 3. Servicios que usa el backend nuevo (sección 5 de la guía). Si ya existen, la CLI no los cambia.
#    Correo de las alertas: Communication Services + Email Communication Service con dominio propio de Azure
Write-Host "`nCommunication Services y correo"
New-SiFalta "Communication Services $ACS" { Test-Az communication show -g $RG -n $ACS } {
    az communication create -g $RG -n $ACS -l global --data-location $ACS_DATOS -o none }

New-SiFalta "servicio de correo $ACS_EMAIL" { Test-Az communication email show -g $RG -n $ACS_EMAIL } {
    az communication email create -g $RG -n $ACS_EMAIL -l global --data-location $ACS_DATOS -o none }

# El dominio administrado por Azure ya viene verificado: no hay que comprar dominio ni tocar DNS
New-SiFalta "dominio $ACS_DOMINIO" { Test-Az communication email domain show -g $RG --email-service-name $ACS_EMAIL -n $ACS_DOMINIO } {
    az communication email domain create -g $RG --email-service-name $ACS_EMAIL `
      -n $ACS_DOMINIO --domain-management AzureManaged -o none }

# Sin este vínculo el recurso de Communication Services no puede enviar nada
$DOMINIO_ID = az communication email domain show -g $RG --email-service-name $ACS_EMAIL `
  -n $ACS_DOMINIO --query id -o tsv
Assert-Az 'leer el dominio de correo'
az communication update -g $RG -n $ACS --linked-domains $DOMINIO_ID -o none
Assert-Az 'vincular el dominio al recurso de Communication Services'

# Sin este rol, el backend (que usa Email__Endpoint con identidad administrada, sin llaves) recibe 403
# al enviar y los correos de alerta nunca salen: solo queda un warning en el log.
$ACS_ID = az communication show -g $RG -n $ACS --query id -o tsv
Assert-Az 'leer el recurso de Communication Services'
Grant-Rol $ACS_ID 'Communication and Email Service Owner'

# Mapas de la pantalla "Tiendas cercanas": Gen2, que es la única generación que se vende hoy
Write-Host "`nAzure Maps"
New-SiFalta "Azure Maps $MAPS" { Test-Az maps account show -g $RG -n $MAPS } {
    az maps account create -g $RG -n $MAPS -l $LOC_MAPS --sku G2 --kind Gen2 --accept-tos -o none }
$MAPS_ID = az maps account show -g $RG -n $MAPS --query id -o tsv
Assert-Az 'leer la cuenta de Azure Maps'
Grant-Rol $MAPS_ID 'Azure Maps Data Reader'

# Cola de alertas: el push y el correo los manda un proceso en segundo plano que la lee
Write-Host "`nService Bus y la cola de alertas"
New-SiFalta "Service Bus $SB" { Test-Az servicebus namespace show -g $RG -n $SB } {
    az servicebus namespace create -g $RG -n $SB -l $LOC_SB --sku Basic -o none }

# Basic solo tiene colas; lo que agota los 10 intentos va solo a la cola de mensajes no entregados
New-SiFalta "cola $SB_COLA" { Test-Az servicebus queue show -g $RG --namespace-name $SB -n $SB_COLA } {
    az servicebus queue create -g $RG --namespace-name $SB -n $SB_COLA `
      --max-delivery-count 10 --lock-duration PT1M -o none }

$SB_ID = az servicebus namespace show -g $RG -n $SB --query id -o tsv
Assert-Az 'leer el namespace de Service Bus'
Grant-Rol $SB_ID 'Azure Service Bus Data Sender'
Grant-Rol $SB_ID 'Azure Service Bus Data Receiver'

# Identificación por foto: Azure OpenAI con un modelo que ve imágenes
Write-Host "`nAzure OpenAI"
New-SiFalta "Azure OpenAI $AOAI" { Test-Az cognitiveservices account show -g $RG -n $AOAI } {
    az cognitiveservices account create -g $RG -n $AOAI -l $AOAI_LOC `
      --kind OpenAI --sku S0 --custom-domain $AOAI --yes -o none }

# El nombre del deployment es el que va en AzureOpenAI__Deployment
New-SiFalta "deployment $AOAI_MODELO" { Test-Az cognitiveservices account deployment show -g $RG -n $AOAI --deployment-name $AOAI_MODELO } {
    az cognitiveservices account deployment create -g $RG -n $AOAI `
      --deployment-name $AOAI_MODELO --model-format OpenAI `
      --model-name $AOAI_MODELO --model-version $AOAI_VERSION `
      --sku-name $AOAI_SKU --sku-capacity $AOAI_CAPACIDAD -o none }

$AOAI_ID = az cognitiveservices account show -g $RG -n $AOAI --query id -o tsv
Assert-Az 'leer la cuenta de Azure OpenAI'
Grant-Rol $AOAI_ID 'Cognitive Services OpenAI User'

# 4. Quitar los nombres de la guía genérica que el backend no lee
$sobran = 'ConnectionStrings__Default', 'Storage__BlobEndpoint', 'Feeder__TimeZone',
          'Jwt__Issuer', 'Jwt__Audience', 'Cors__Origins__0'
$actuales = az webapp config appsettings list -g $RG -n $API --query '[].name' -o tsv
Assert-Az 'leer app settings'
$borrar = $sobran | Where-Object { $actuales -contains $_ }
if ($borrar) {
    az webapp config appsettings delete -g $RG -n $API --setting-names @borrar -o none
    Assert-Az 'borrar app settings viejos'
}

# 5. Valores que sí usa el backend
$settings = @(
    'ASPNETCORE_ENVIRONMENT=Production',
    "ConnectionStrings__Postgres=$PG_CONN",
    "BlobStorage__ServiceUri=https://$ST.blob.core.windows.net",
    'WEBSITE_TIME_ZONE=America/Mexico_City'
)

# Jwt__Key: se conserva la que ya existe salvo que pidas otra
if ($NuevaClaveJwt -or -not ($actuales -contains 'Jwt__Key')) {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $settings += "Jwt__Key=$([Convert]::ToBase64String($bytes))"
}

# CORS del panel, si ya existe el Static Web App
$swaHost = az staticwebapp list -g $RG --query "[?name=='$SWA'].defaultHostname | [0]" -o tsv
if ($swaHost) { $settings += "Cors__Origenes__0=https://$swaHost" }
else { Write-Host "Aún no existe el Static Web App '$SWA'; vuelve a correr este script después de crearlo." }

for ($i = 0; $i -lt $Admin.Count; $i++) { $settings += "Admin__CorreosIniciales__$i=$($Admin[$i])" }

# Endpoints de los servicios de la sección 5. Ninguno de estos valores es secreto.
Write-Host "`nCopiando endpoints al App Service"
$EMAIL_ENDPOINT = az communication show -g $RG -n $ACS --query hostName -o tsv
Assert-Az 'leer el endpoint de Communication Services'
$EMAIL_DOMINIO = az communication email domain show -g $RG --email-service-name $ACS_EMAIL `
  -n $ACS_DOMINIO --query fromSenderDomain -o tsv
Assert-Az 'leer el remitente del dominio'
if (-not $EMAIL_ENDPOINT -or -not $EMAIL_DOMINIO) { throw 'No se pudo leer el endpoint o el remitente del correo; revisa $ACS y $ACS_EMAIL' }
$settings += "Email__Endpoint=$EMAIL_ENDPOINT"
$settings += "Email__Remitente=DoNotReply@$EMAIL_DOMINIO"

# El uniqueId de la cuenta es el ClientId con el que el Web SDK pide token a Entra ID
$mapsClientId = az maps account show -g $RG -n $MAPS --query properties.uniqueId -o tsv
if (-not $mapsClientId) { $mapsClientId = az maps account show -g $RG -n $MAPS --query uniqueId -o tsv }
if (-not $mapsClientId) { throw 'No se pudo leer el uniqueId de Azure Maps' }
$settings += "AzureMaps__ClientId=$mapsClientId"

$settings += "ServiceBus__FullyQualifiedNamespace=$SB.servicebus.windows.net"
$settings += "ServiceBus__Cola=$SB_COLA"

$AOAI_ENDPOINT = az cognitiveservices account show -g $RG -n $AOAI --query properties.endpoint -o tsv
Assert-Az 'leer el endpoint de Azure OpenAI'
if (-not $AOAI_ENDPOINT) { throw 'No se pudo leer el endpoint de Azure OpenAI' }
$settings += "AzureOpenAI__Endpoint=$AOAI_ENDPOINT"
$settings += "AzureOpenAI__Deployment=$AOAI_MODELO"

az webapp config appsettings set -g $RG -n $API --settings @settings -o none
Assert-Az 'guardar app settings'

# 6. Health check del App Service (sin BD, para que no reinicie la API si PostgreSQL está detenido)
az webapp config set -g $RG -n $API --generic-configurations healthCheckPath=/health -o none
Assert-Az 'healthCheckPath'

az webapp config appsettings list -g $RG -n $API `
  --query "[?name!='Jwt__Key' && name!='ConnectionStrings__Postgres' && name!='Email__ConnectionString'].{nombre:name, valor:value}" -o table
Write-Host "`nListo. Conexión a BD termina en: ...$($PG_CONN.Substring($PG_CONN.Length - 16))"
