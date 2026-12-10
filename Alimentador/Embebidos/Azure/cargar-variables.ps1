# Carga variables.ps1 y completa con valores por defecto las variables que agregaron los servicios
# nuevos, para que un variables.ps1 anterior siga funcionando sin editarlo.
# Se usa con dot-source desde los demás scripts:  . "$PSScriptRoot\cargar-variables.ps1"

$__variables = Join-Path $PSScriptRoot 'variables.ps1'
if (-not (Test-Path $__variables)) {
    throw "No existe $__variables. Cópialo desde variables.example.ps1 y llena la contraseña de PostgreSQL."
}
. $__variables

# Nombres derivados de $SUFIJO, iguales a los de variables.example.ps1
if (-not (Get-Variable ACS            -ErrorAction SilentlyContinue)) { $ACS            = "acs-alimentador-$SUFIJO" }
if (-not (Get-Variable ACS_EMAIL      -ErrorAction SilentlyContinue)) { $ACS_EMAIL      = "email-alimentador-$SUFIJO" }
if (-not (Get-Variable ACS_DOMINIO    -ErrorAction SilentlyContinue)) { $ACS_DOMINIO    = 'AzureManagedDomain' }
if (-not (Get-Variable ACS_DATOS      -ErrorAction SilentlyContinue)) { $ACS_DATOS      = 'United States' }
if (-not (Get-Variable MAPS           -ErrorAction SilentlyContinue)) { $MAPS           = "maps-alimentador-$SUFIJO" }
if (-not (Get-Variable SB             -ErrorAction SilentlyContinue)) { $SB             = "sb-alimentador-$SUFIJO" }
if (-not (Get-Variable SB_COLA        -ErrorAction SilentlyContinue)) { $SB_COLA        = 'alertas' }
if (-not (Get-Variable AOAI           -ErrorAction SilentlyContinue)) { $AOAI           = "aoai-alimentador-$SUFIJO" }
if (-not (Get-Variable AOAI_LOC       -ErrorAction SilentlyContinue)) { $AOAI_LOC       = $LOC }
if (-not (Get-Variable AOAI_MODELO    -ErrorAction SilentlyContinue)) { $AOAI_MODELO    = 'gpt-5.4-mini' }
if (-not (Get-Variable AOAI_VERSION   -ErrorAction SilentlyContinue)) { $AOAI_VERSION   = '2026-03-17' }
if (-not (Get-Variable AOAI_SKU       -ErrorAction SilentlyContinue)) { $AOAI_SKU       = 'GlobalStandard' }
if (-not (Get-Variable AOAI_CAPACIDAD -ErrorAction SilentlyContinue)) { $AOAI_CAPACIDAD = 10 }
if (-not (Get-Variable LOC_MAPS       -ErrorAction SilentlyContinue)) { $LOC_MAPS       = 'global' }   # Azure for Students solo permite Maps en 'global'
if (-not (Get-Variable LOC_SB         -ErrorAction SilentlyContinue)) { $LOC_SB         = $LOC }

foreach ($__n in 'RG', 'LOC', 'SUFIJO', 'PG', 'PG_ADMIN', 'PG_PASS', 'PLAN', 'API', 'ST', 'SWA', 'SWA_LOC', 'PG_CONN') {
    $__v = Get-Variable $__n -ValueOnly -ErrorAction SilentlyContinue
    if (-not $__v) { throw "Falta `$$__n en variables.ps1 (revisa variables.example.ps1)." }
}
if ($PG_PASS -eq 'xxxx') { throw 'variables.ps1 todavía tiene la contraseña de ejemplo (xxxx) en $PG_PASS.' }
Remove-Variable __variables, __n, __v -ErrorAction SilentlyContinue
