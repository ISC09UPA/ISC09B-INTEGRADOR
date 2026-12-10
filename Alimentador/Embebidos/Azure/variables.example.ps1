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

# --- Servicios nuevos: correo de alertas, mapa de tiendas, cola de alertas e identificación por foto ---
# Los crea configurar-api.ps1 (o aprovisionar.ps1), que también copia sus datos al App Service.
# Si tu variables.ps1 no las tiene, cargar-variables.ps1 usa estos mismos valores por defecto.
$ACS            = "acs-alimentador-$SUFIJO"     # Azure Communication Services (el "sobre" del correo)
$ACS_EMAIL      = "email-alimentador-$SUFIJO"   # Email Communication Service
$ACS_DOMINIO    = 'AzureManagedDomain'          # dominio administrado por Azure: no se compra ni se verifica nada
$ACS_DATOS      = 'United States'               # dónde se procesa el correo; valores válidos en `az communication email create --help`
$MAPS           = "maps-alimentador-$SUFIJO"    # Azure Maps Gen2, SKU G2
$LOC_MAPS       = 'global'                      # Azure for Students bloquea Maps en las demás regiones; el servicio es global igual
$SB             = "sb-alimentador-$SUFIJO"      # Service Bus: solo letras, números y guiones
$SB_COLA        = 'alertas'
$AOAI           = "aoai-alimentador-$SUFIJO"    # Azure OpenAI; el nombre queda dentro del endpoint
$AOAI_LOC       = $LOC                          # cámbiala solo si el modelo no existe en $LOC
$AOAI_MODELO    = 'gpt-5.4-mini'                # modelo con visión; gpt-4o-mini no está permitido en Azure for Students
$AOAI_VERSION   = '2026-03-17'                  # versión exacta (la imprime `az cognitiveservices model list -l $AOAI_LOC`)
$AOAI_SKU       = 'GlobalStandard'              # o 'DataZoneStandard' si los datos no pueden salir de la región
$AOAI_CAPACIDAD = 10                            # miles de tokens por minuto del deployment
