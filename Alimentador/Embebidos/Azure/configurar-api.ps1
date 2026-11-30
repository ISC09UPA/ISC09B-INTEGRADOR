# Ajusta el App Service a los nombres que usa el backend AlimentadorInteligente.
# Se puede correr varias veces. Uso, desde esta carpeta:  .\configurar-api.ps1
# Opcional: .\configurar-api.ps1 -Admin 'correo@upa.edu.mx' -NuevaClaveJwt
param(
    [string[]] $Admin = @(),        # correos que se vuelven administradores al iniciar sesión
    [switch]   $NuevaClaveJwt       # genera otra Jwt:Key (cierra la sesión de todos)
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\variables.ps1"

function Assert-Az([string] $paso) { if ($LASTEXITCODE -ne 0) { throw "Falló: $paso" } }

# 1. Contenedor "ota": el backend guarda firmware y modelos ahí (Constantes.ContenedorOta)
az storage container create --account-name $ST -n ota --auth-mode login -o none
Assert-Az 'crear contenedor ota'

# 2. Quitar los nombres de la guía genérica que el backend no lee
$sobran = 'ConnectionStrings__Default', 'Storage__BlobEndpoint', 'Feeder__TimeZone',
          'Jwt__Issuer', 'Jwt__Audience', 'Cors__Origins__0'
$actuales = az webapp config appsettings list -g $RG -n $API --query '[].name' -o tsv
Assert-Az 'leer app settings'
$borrar = $sobran | Where-Object { $actuales -contains $_ }
if ($borrar) {
    az webapp config appsettings delete -g $RG -n $API --setting-names @borrar -o none
    Assert-Az 'borrar app settings viejos'
}

# 3. Valores que sí usa el backend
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

az webapp config appsettings set -g $RG -n $API --settings @settings -o none
Assert-Az 'guardar app settings'

# 4. Health check del App Service (sin BD, para que no reinicie la API si PostgreSQL está detenido)
az webapp config set -g $RG -n $API --generic-configurations healthCheckPath=/health -o none
Assert-Az 'healthCheckPath'

az webapp config appsettings list -g $RG -n $API `
  --query "[?name!='Jwt__Key' && name!='ConnectionStrings__Postgres'].{nombre:name, valor:value}" -o table
Write-Host "`nListo. Conexión a BD termina en: ...$($PG_CONN.Substring($PG_CONN.Length - 16))"
