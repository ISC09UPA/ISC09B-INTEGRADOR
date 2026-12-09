# =============================================================================
#  PRUEBA FINAL - parte de la LAPTOP (la llama 6_PRUEBA_FINAL.bat)
#  Revisa: internet de la laptop, ssh, Azure (Usuarios y Alertas) o el backend local, y a dónde
#  apunta la app (Frontend/mobile/.env). No necesita Python.
#     powershell -ExecutionPolicy Bypass -File Herramientas\prueba_azure.ps1 -Destino azure|local
# =============================================================================
param([ValidateSet("azure", "local")][string]$Destino = "azure")

$ErrorActionPreference = "Continue"
try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}
$raiz = Split-Path -Parent $PSScriptRoot
$script:fallas = 0

function Ok([string]$t) { Write-Host " [OK] $t" -ForegroundColor Green }
function Info([string]$t) { Write-Host "      $t" -ForegroundColor DarkGray }
function Mal([string]$t, [string[]]$ayuda = @()) {
    $script:fallas++
    Write-Host " [X]  $t" -ForegroundColor Red
    foreach ($l in $ayuda) { Write-Host "      -> $l" }
}
function Aviso([string]$t, [string[]]$ayuda = @()) {
    Write-Host " [!]  $t" -ForegroundColor Yellow
    foreach ($l in $ayuda) { Write-Host "      -> $l" }
}
function Pedir([string]$url, [int]$segundos) {
    $inicio = Get-Date
    try {
        $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec $segundos
        return @{ ok = $true; estado = [int]$r.StatusCode; cuerpo = $r.Content; seg = ((Get-Date) - $inicio).TotalSeconds }
    } catch {
        $estado = 0
        if ($_.Exception.Response) { try { $estado = [int]$_.Exception.Response.StatusCode } catch {} }
        $msg = $_.Exception.Message
        if ($_.Exception.InnerException) { $msg = $_.Exception.InnerException.Message }
        return @{ ok = $false; estado = $estado; error = $msg; seg = ((Get-Date) - $inicio).TotalSeconds }
    }
}
function Preguntar([string]$texto) {
    $r = Read-Host "      $texto (s/n)"
    return ($r -match '^\s*[sS]')
}
function Revisar-Salud([string]$nombre, [string]$url, [int]$segundos) {
    Write-Host "      Consultando $nombre ($url/salud)..." -ForegroundColor DarkGray
    $r = Pedir "$url/salud" $segundos
    if (-not $r.ok) {
        $ayuda = @()
        if ($r.estado -eq 403) { $ayuda = @("El App Service está detenido. En Cloud Shell:  bash Azure/prender.sh") }
        elseif ($r.estado -eq 503 -or $r.error -match "tiempo|timed out|time") {
            $ayuda = @("Azure está apagado o arrancando. En Cloud Shell:  bash Azure/prender.sh  y esperen 1-2 min")
        }
        Mal "$nombre no responde: $($r.error)" $ayuda
        return $null
    }
    try { $s = $r.cuerpo | ConvertFrom-Json } catch { Mal "$nombre respondió algo que no es JSON"; return $null }
    Ok ("{0} en línea: {1} v{2} ({3:N1} s)" -f $nombre, $s.servicio, $s.version, $r.seg)
    if ($s.baseDatos -eq "ok") { Ok "$nombre -> base de datos conectada" }
    else {
        Mal "$nombre -> la base de datos no responde ($($s.baseDatos))" @(
            "Azure SQL gratis se duerme: esperen 1 min y repitan",
            "En Cloud Shell:  bash Azure/estado.sh   /   bash Azure/prender.sh")
    }
    if ($s.conexiones) {
        foreach ($p in $s.conexiones.PSObject.Properties) { Info ("{0,-15}{1}" -f $p.Name, $p.Value) }
    }
    if ($s.iotHubUltimoError) { Aviso "Último error al mandar a IoT Hub: $($s.iotHubUltimoError)" }
    return $s
}
function Cambiar-Env([string]$ruta, [string]$valor) {
    $texto = ""
    if (Test-Path $ruta) { $texto = [IO.File]::ReadAllText($ruta) }
    if ($texto -match '(?m)^\s*EXPO_PUBLIC_SERVIDOR\s*=.*$') {
        $texto = [regex]::Replace($texto, '(?m)^\s*EXPO_PUBLIC_SERVIDOR\s*=.*?(\r?)$', "EXPO_PUBLIC_SERVIDOR=$valor`$1")
    } else {
        $texto = "EXPO_PUBLIC_SERVIDOR=$valor`r`n" + $texto
    }
    [IO.File]::WriteAllText($ruta, $texto, (New-Object System.Text.UTF8Encoding($false)))
}

Write-Host ""
Write-Host " ---------------- Parte 1: esta laptop ($Destino) ----------------" -ForegroundColor Cyan

# 1. Internet de la laptop (Azure y el internet de la Raspberry salen por aquí)
$r = Pedir "https://www.google.com/generate_204" 15
if (-not $r.ok) { $r = Pedir "http://www.msftconnecttest.com/connecttest.txt" 15 }
if ($r.ok) { Ok ("La laptop tiene internet ({0:N1} s)" -f $r.seg) }
elseif ($Destino -eq "azure") {
    Mal "La laptop no tiene internet (Azure y la Raspberry lo necesitan)" @("Conéctenla al Wi-Fi o al hotspot del celular")
} else { Aviso "La laptop no tiene internet (para la prueba local no hace falta)" }

# 2. ssh: debe ser 7.6 o más nuevo para darle internet a la Raspberry (ssh -R 1080)
$ver = (& ssh -V 2>&1 | Out-String)
if ($ver -match 'OpenSSH[_A-Za-z]*_(\d+)\.(\d+)') {
    $mayor = [int]$matches[1]; $menor = [int]$matches[2]
    if ($mayor -gt 7 -or ($mayor -eq 7 -and $menor -ge 6)) { Ok "ssh $mayor.$menor (puede darle internet a la Raspberry por el cable)" }
    else { Aviso "ssh $mayor.$menor es muy viejo: la Raspberry no tendrá internet por el cable" @("Actualicen Windows o conecten la Raspberry a un Wi-Fi") }
} else {
    Mal "No se encontró ssh en esta laptop" @("Configuración > Sistema > Características opcionales > Cliente OpenSSH")
}

# 3. App: a dónde apunta
$envRuta = Join-Path $raiz "Frontend\mobile\.env"
$vars = @{}
if (Test-Path $envRuta) {
    foreach ($linea in Get-Content $envRuta) {
        if ($linea -match '^\s*([A-Z_]+)\s*=\s*(.*?)\s*$') { $vars[$matches[1]] = $matches[2] }
    }
}
$modoApp = if ($vars["EXPO_PUBLIC_SERVIDOR"]) { $vars["EXPO_PUBLIC_SERVIDOR"].ToLower() } else { "local" }
$usuarios = if ($vars["EXPO_PUBLIC_API_USUARIOS_URL"]) { $vars["EXPO_PUBLIC_API_USUARIOS_URL"].TrimEnd("/") } else { "https://ciudad-inteligente-usuarios-7nl5ra.azurewebsites.net" }
$alertas = if ($vars["EXPO_PUBLIC_API_ALERTAS_URL"]) { $vars["EXPO_PUBLIC_API_ALERTAS_URL"].TrimEnd("/") } else { $usuarios -replace "-usuarios-", "-alertas-" }

if ($Destino -eq "azure") {
    $su = Revisar-Salud "Azure Usuarios" $usuarios 100
    $sa = Revisar-Salud "Azure Alertas" $alertas 100
    if ($su -and $su.conexiones -and ("$($su.conexiones.colas)" -match "memoria")) {
        Aviso "Azure Usuarios tiene las colas 'en memoria' (falta Service Bus)" @("Cloud Shell:  SOLO_CODIGO=1 bash Azure/crear_todo.sh")
    }
    Info "La Function App de telemetría no tiene página de salud: la prueba de la Raspberry la revisa de punta a punta."
} else {
    $r = Pedir "http://localhost:5116/salud" 5
    if ($r.ok) { Ok "Backend local en línea (puerto 5116)" }
    else {
        Mal "El backend local (puerto 5116) no está corriendo"
        if (Preguntar "¿Abrir 1_INICIAR_BACKEND.bat ahora?") {
            Start-Process -FilePath (Join-Path $raiz "1_INICIAR_BACKEND.bat") -WorkingDirectory $raiz
            Write-Host "      Esperando a que arranque (hasta 2 min)..." -ForegroundColor DarkGray
            $listo = $false
            for ($i = 0; $i -lt 40 -and -not $listo; $i++) {
                Start-Sleep -Seconds 3
                $listo = (Pedir "http://localhost:5116/salud" 3).ok
            }
            if ($listo) { $script:fallas--; Ok "Backend local en línea (puerto 5116)" }
            else { Mal "El backend no arrancó: revisen su ventana" }
        }
    }
}

if ($modoApp -eq $Destino) {
    Ok "La app (Frontend/mobile/.env) apunta a $($Destino.ToUpper())"
} else {
    Aviso "La app apunta a $($modoApp.ToUpper()) pero van a probar con $($Destino.ToUpper()): no verían los datos de la Raspberry"
    if (Preguntar "¿Cambiar la app a $($Destino.ToUpper())?") {
        Cambiar-Env $envRuta $Destino
        Ok "Listo: .env -> EXPO_PUBLIC_SERVIDOR=$Destino"
        Write-Host "      IMPORTANTE: cierren la ventana 'CruceSmart - App (Expo)' y abran otra vez 3_INICIAR_APP.bat" -ForegroundColor Yellow
    }
}

Write-Host ""
if ($script:fallas -gt 0) {
    Write-Host " Hay $script:fallas problema(s) en la laptop. La prueba de la Raspberry sigue de todos modos." -ForegroundColor Yellow
} else {
    Write-Host " Laptop lista." -ForegroundColor Green
}
exit 0
