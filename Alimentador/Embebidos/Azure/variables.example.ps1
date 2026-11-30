# Copia este archivo como variables.ps1 (ignorado por Git) y llena la contraseña.
# Cargar con:  . .\variables.ps1   (punto, espacio, ruta)
$RG       = 'rg-alimentador'
$LOC      = 'canadacentral'
$SUFIJO   = 'up230580'                         # no lo cambies: de él salen los nombres de los recursos
$PG       = "pg-alimentador-$SUFIJO"
$PG_ADMIN = 'feederadmin'
$PG_PASS  = 'xxxx'
$PLAN     = 'plan-alimentador'
$API      = "api-alimentador-$SUFIJO"
$ST       = 'stalimentador' + $SUFIJO.Replace('-', '')
$SWA      = 'admin-alimentador'
$SWA_LOC  = 'eastus2'
# El backend lee ConnectionStrings:Postgres y la base se llama feeder
$PG_CONN  = "Host=$PG.postgres.database.azure.com;Port=5432;Database=feeder;Username=$PG_ADMIN;Password=$PG_PASS;Ssl Mode=Require"
