#!/usr/bin/env bash
# =============================================================================
#  CRUCE INTELIGENTE · Crea TODO en Azure desde cero y publica el código
# -----------------------------------------------------------------------------
#  Ejecutar en Azure Cloud Shell (Bash), desde la carpeta Ciudad:
#       bash Azure/crear_todo.sh
#
#  Se puede volver a ejecutar: lo que ya existe se reutiliza y solo se
#  actualizan la configuración y el código publicado.
#
#  Variables opcionales (antes del comando):
#       REGION=westus  GRUPO=rg-crucesmart  bash Azure/crear_todo.sh
#  Base de datos en otra región (si West US no acepta servidores SQL nuevos):
#       SQL_REGION=westus2 bash Azure/crear_todo.sh
#  Solo actualizar el código (no crear recursos):
#       SOLO_CODIGO=1 bash Azure/crear_todo.sh
#  Carriles de la maqueta (por defecto 1,3 = Norte y Este, 2 calles de un sentido):
#       CARRILES_ACTIVOS=1,2,3,4 SOLO_CODIGO=1 bash Azure/crear_todo.sh
# =============================================================================
set -euo pipefail

RAIZ="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$RAIZ"

REGION="${REGION:-westus}"
GRUPO="${GRUPO:-rg-crucesmart}"
ESTADO="$HOME/crucesmart-azure.env"        # nombres y secretos generados (NO subir a GitHub)
DEVICE_ID="raspberry-cruce-01"
SOLO_CODIGO="${SOLO_CODIGO:-0}"

azul()  { echo -e "\n\033[1;34m==> $*\033[0m"; }
ok()    { echo -e "   \033[32m✔\033[0m $*"; }
aviso() { echo -e "   \033[33m⚠\033[0m $*"; }
error() { echo -e "\n\033[1;31m✘ $*\033[0m"; exit 1; }
existe(){ "$@" >/dev/null 2>&1; }
aleatorio() { tr -dc "$1" </dev/urandom | head -c "$2" || true; }
guardar() { grep -v "^$1=" "$ESTADO" > "$ESTADO.tmp" || true; echo "$1='$2'" >> "$ESTADO.tmp"; mv "$ESTADO.tmp" "$ESTADO"; chmod 600 "$ESTADO"; }

# -----------------------------------------------------------------------------
azul "0. Revisando la cuenta de Azure"
existe az account show || error "Inicia sesión: az login"
az account show --query "{suscripcion:name, usuario:user.name}" -o table
[ -f Backend/CiudadInteligente.slnx ] || error "Ejecuta el script desde la carpeta Ciudad (donde está Backend/)"

# Nombres y secretos: se generan una vez y se guardan en ~/crucesmart-azure.env
touch "$ESTADO"; chmod 600 "$ESTADO"
# shellcheck disable=SC1090
source "$ESTADO"

# Cloud Shell temporal (sin almacenamiento) borra ~/crucesmart-azure.env al cerrarse.
# Si ya existe el proyecto en Azure, se recuperan los nombres y claves desde la configuración de las apps
# (si no, se generarían claves nuevas y se rompería la conexión con lo que ya existe).
if [ -z "${SUFIJO:-}" ] && existe az group show -n "$GRUPO"; then
  W="$(az webapp list -g "$GRUPO" --query "[?starts_with(name,'ciudad-inteligente-usuarios-')].name | [0]" -o tsv 2>/dev/null || true)"
  if [ -n "$W" ]; then
    aviso "No estaba ~/crucesmart-azure.env: se recuperan los datos desde $W"
    leer() { az webapp config appsettings list -g "$GRUPO" -n "$W" --query "[?name=='$1'].value | [0]" -o tsv; }
    campo() { echo "$1" | tr ';' '\n' | sed -n "s/^$2=//p" | head -1; }
    C="$(leer SQL_CONNECTION_STRING)"
    guardar SUFIJO "${W##*-}"
    guardar SQL_ADMIN "$(campo "$C" 'User ID')"
    guardar SQL_PASS "$(campo "$C" 'Password')"
    guardar SQL_SERVER_NOMBRE "$(campo "$C" 'Server' | sed 's#^tcp:##; s#\.database\.windows\.net.*##')"
    guardar SQL_DB_NOMBRE "$(campo "$C" 'Initial Catalog')"
    guardar JWT_KEY "$(leer JWT_KEY)"
    guardar DEVICE_API_KEY "$(leer DEVICE_API_KEY)"
    guardar ADMIN_PASS "$(leer Semilla__PasswordAdmin)"
    guardar PLAN_NOMBRE "$(az webapp show -g "$GRUPO" -n "$W" --query appServicePlanId -o tsv | sed 's#.*/##')"
    guardar ESQUEMA_APLICADO 1
    # shellcheck disable=SC1090
    source "$ESTADO"
    SQL_REGION="$(az sql server show -g "$GRUPO" -n "$SQL_SERVER_NOMBRE" --query location -o tsv 2>/dev/null || true)"
    [ -n "$SQL_REGION" ] && guardar SQL_REGION "$SQL_REGION"
    ok "Datos recuperados (sufijo $SUFIJO, base $SQL_DB_NOMBRE)"
  fi
fi
[ -n "${SUFIJO:-}" ]          || { SUFIJO="$(aleatorio 'a-z0-9' 6)"; guardar SUFIJO "$SUFIJO"; }
[ -n "${SQL_ADMIN:-}" ]       || { SQL_ADMIN="crucesmartadmin"; guardar SQL_ADMIN "$SQL_ADMIN"; }
[ -n "${SQL_PASS:-}" ]        || { SQL_PASS="Cs$(aleatorio 'A-Za-z0-9' 16)#7x"; guardar SQL_PASS "$SQL_PASS"; }
[ -n "${JWT_KEY:-}" ]         || { JWT_KEY="$(aleatorio 'A-Za-z0-9' 48)"; guardar JWT_KEY "$JWT_KEY"; }
[ -n "${DEVICE_API_KEY:-}" ]  || { DEVICE_API_KEY="$(aleatorio 'A-Za-z0-9' 32)"; guardar DEVICE_API_KEY "$DEVICE_API_KEY"; }
[ -n "${ADMIN_PASS:-}" ]      || { ADMIN_PASS="Cruce$(aleatorio '0-9' 4)Smart"; guardar ADMIN_PASS "$ADMIN_PASS"; }

WEB_USUARIOS="ciudad-inteligente-usuarios-$SUFIJO"
WEB_ALERTAS="ciudad-inteligente-alertas-$SUFIJO"
FUNC="ciudad-inteligente-telemetria-$SUFIJO"
PLAN="${PLAN_NOMBRE:-plan-crucesmart}"
SQL_SERVER="${SQL_SERVER_NOMBRE:-ciudad-inteligente-sql-$SUFIJO}"
SQL_DB="${SQL_DB_NOMBRE:-cruce_db}"
STORAGE="stcrucesmart$SUFIJO"
SB="ciudad-inteligente-bus-$SUFIJO"
IOTHUB="ciudad-inteligente-hub-$SUFIJO"
VISION="ciudad-inteligente-vision-$SUFIJO"
NH_NS="ciudad-inteligente-notif-$SUFIJO"
NH="alertas-cruce"
ok "Región $REGION · grupo $GRUPO · sufijo $SUFIJO"

az config set extension.use_dynamic_install=yes_without_prompt --only-show-errors >/dev/null 2>&1 || true

# -----------------------------------------------------------------------------
azul "1. Compilando el código con .NET 10 (si falla aquí, todavía no se crea nada en Azure)"
if ! (command -v dotnet >/dev/null && dotnet --list-sdks 2>/dev/null | grep -q '^10\.'); then
  if [ ! -x "$HOME/.dotnet10/dotnet" ]; then
    echo "   Instalando .NET SDK 10 en ~/.dotnet10 (solo la primera vez, ~2 min)..."
    curl -sSL --retry 5 --retry-delay 3 https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
    bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet10" >/dev/null
  fi
  export DOTNET_ROOT="$HOME/.dotnet10"; export PATH="$HOME/.dotnet10:$PATH"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
ok "dotnet $(dotnet --version)"

PUB="$HOME/crucesmart-publicacion"; rm -rf "$PUB"; mkdir -p "$PUB"
publicar() {  # proyecto  nombre
  echo "   Publicando $1 ..."
  dotnet publish "Backend/$1/$1.csproj" -c Release -o "$PUB/$2" --nologo -v q \
    || error "No compiló $1. Copia el error de arriba y compártelo para corregirlo."
  (cd "$PUB/$2" && zip -qr "../$2.zip" .)
}
publicar CiudadInteligente.Usuarios.API usuarios
publicar CiudadInteligente.Alertas.API alertas
publicar CiudadInteligente.Telemetria.Functions telemetria
ok "Código compilado"

if [ "$SOLO_CODIGO" != "1" ]; then
# -----------------------------------------------------------------------------
azul "2. Grupo de recursos"
az group create -n "$GRUPO" -l "$REGION" -o none
ok "$GRUPO"

# -----------------------------------------------------------------------------
azul "3. Almacenamiento (fotos de incidentes y cámara + almacenamiento de la Function)"
existe az storage account show -g "$GRUPO" -n "$STORAGE" || \
  az storage account create -g "$GRUPO" -n "$STORAGE" -l "$REGION" --sku Standard_LRS --kind StorageV2 \
    --min-tls-version TLS1_2 --allow-blob-public-access false -o none
BLOB_CONN="$(az storage account show-connection-string -g "$GRUPO" -n "$STORAGE" --query connectionString -o tsv)"
az storage container create -n incidentes --connection-string "$BLOB_CONN" --public-access off -o none
ok "$STORAGE / contenedor privado 'incidentes'"

# -----------------------------------------------------------------------------
azul "4. Service Bus (colas telemetria y alertas)"
existe az servicebus namespace show -g "$GRUPO" -n "$SB" || \
  az servicebus namespace create -g "$GRUPO" -n "$SB" -l "$REGION" --sku Basic -o none
for COLA in telemetria alertas; do
  existe az servicebus queue show -g "$GRUPO" --namespace-name "$SB" -n "$COLA" || \
    az servicebus queue create -g "$GRUPO" --namespace-name "$SB" -n "$COLA" \
      --max-delivery-count 10 --default-message-time-to-live P14D --lock-duration PT1M -o none
done
existe az servicebus namespace authorization-rule show -g "$GRUPO" --namespace-name "$SB" -n backend || \
  az servicebus namespace authorization-rule create -g "$GRUPO" --namespace-name "$SB" -n backend --rights Send Listen -o none
SB_CONN="$(az servicebus namespace authorization-rule keys list -g "$GRUPO" --namespace-name "$SB" -n backend --query primaryConnectionString -o tsv)"
# directiva de la cola solo para que IoT Hub envíe
existe az servicebus queue authorization-rule show -g "$GRUPO" --namespace-name "$SB" --queue-name telemetria -n iothub-envio || \
  az servicebus queue authorization-rule create -g "$GRUPO" --namespace-name "$SB" --queue-name telemetria -n iothub-envio --rights Send -o none
SB_IOT_CONN="$(az servicebus queue authorization-rule keys list -g "$GRUPO" --namespace-name "$SB" --queue-name telemetria -n iothub-envio --query primaryConnectionString -o tsv)"
ok "$SB · colas telemetria, alertas · directiva 'backend' (Enviar/Escuchar)"

# -----------------------------------------------------------------------------
azul "5. IoT Hub (F1 gratis), dispositivo y ruta a la cola telemetria  (tarda 2-5 min)"
az extension add --name azure-iot --upgrade --only-show-errors >/dev/null 2>&1 || true
if ! existe az iot hub show -g "$GRUPO" -n "$IOTHUB"; then
  az iot hub create -g "$GRUPO" -n "$IOTHUB" -l "$REGION" --sku F1 --partition-count 2 -o none \
    || error "No se pudo crear el IoT Hub F1. Solo se permite UN IoT Hub gratis por suscripción: borra el anterior (ver Azure/LEEME.md)."
fi
# Los IoT Hub nuevos vienen con la autenticación por clave (SAS) desactivada; la Raspberry y el backend la usan
if [ "$(az iot hub show -g "$GRUPO" -n "$IOTHUB" --query properties.disableLocalAuth -o tsv)" = "true" ]; then
  az iot hub update -g "$GRUPO" -n "$IOTHUB" --set properties.disableLocalAuth=false -o none
  echo "   Autenticación por clave activada; esperando 60 s a que se aplique..."; sleep 60
fi
existe az iot hub device-identity show -n "$IOTHUB" -g "$GRUPO" -d "$DEVICE_ID" || \
  az iot hub device-identity create -n "$IOTHUB" -g "$GRUPO" -d "$DEVICE_ID" -o none
DEVICE_CONN="$(az iot hub device-identity connection-string show -n "$IOTHUB" -g "$GRUPO" -d "$DEVICE_ID" --query connectionString -o tsv)"
IOT_SERVICE_CONN="$(az iot hub connection-string show -n "$IOTHUB" -g "$GRUPO" --policy-name service --key-type primary --query connectionString -o tsv)"
existe az iot hub message-endpoint show -n "$IOTHUB" -g "$GRUPO" --en sb-telemetria || \
  az iot hub message-endpoint create servicebus-queue -n "$IOTHUB" -g "$GRUPO" --en sb-telemetria -c "$SB_IOT_CONN" -o none
existe az iot hub message-route show -n "$IOTHUB" -g "$GRUPO" --rn telemetria || \
  az iot hub message-route create -n "$IOTHUB" -g "$GRUPO" --rn telemetria --en sb-telemetria \
    --source devicemessages --condition true --enabled true -o none
ok "$IOTHUB · dispositivo $DEVICE_ID · ruta telemetria → Service Bus"

# -----------------------------------------------------------------------------
azul "6. Azure SQL (servidor + $SQL_DB)"
# Algunas regiones (West US, West US 2...) a veces no aceptan servidores SQL nuevos:
# se prueban varias y se guarda la que funcione.
if ! existe az sql server show -g "$GRUPO" -n "$SQL_SERVER"; then
  creado=0
  for R in "${SQL_REGION:-$REGION}" westus3 centralus southcentralus northcentralus eastus2 eastus canadacentral mexicocentral; do
    N="$SQL_SERVER"; [ "$R" != "${SQL_REGION:-$REGION}" ] && N="crucesmart-sql-$R-$SUFIJO"
    echo "   Probando servidor SQL en $R ..."
    if az sql server create -g "$GRUPO" -n "$N" -l "$R" -u "$SQL_ADMIN" -p "$SQL_PASS" -o none 2>/tmp/sql_err.txt; then
      SQL_SERVER="$N"; guardar SQL_SERVER_NOMBRE "$N"; guardar SQL_REGION "$R"; creado=1; break
    fi
    grep -qiE "RegionDoesNotAllowProvisioning|InvalidResourceLocation|disallowed|not allowed" /tmp/sql_err.txt \
      || { cat /tmp/sql_err.txt; error "No se pudo crear el servidor SQL"; }
    aviso "$R no acepta servidores SQL ahora; probando otra región"
  done
  [ "$creado" = "1" ] || error "Ninguna región aceptó el servidor SQL. Revisa las regiones permitidas de tu suscripción."
fi
existe az sql server firewall-rule show -g "$GRUPO" -s "$SQL_SERVER" -n PermitirServiciosAzure || \
  az sql server firewall-rule create -g "$GRUPO" -s "$SQL_SERVER" -n PermitirServiciosAzure \
    --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none
MI_IP="$(curl -s https://api.ipify.org || true)"
[ -n "$MI_IP" ] && az sql server firewall-rule create -g "$GRUPO" -s "$SQL_SERVER" -n CloudShell \
    --start-ip-address "$MI_IP" --end-ip-address "$MI_IP" -o none 2>/dev/null || true
if ! existe az sql db show -g "$GRUPO" -s "$SQL_SERVER" -n "$SQL_DB"; then
  echo "   Creando la base con la oferta gratuita (serverless)..."
  if ! az sql db create -g "$GRUPO" -s "$SQL_SERVER" -n "$SQL_DB" --edition GeneralPurpose --compute-model Serverless \
        --family Gen5 --capacity 2 --use-free-limit --free-limit-exhaustion-behavior AutoPause -o none; then
    aviso "La oferta gratuita no está disponible aquí; se crea en nivel Basic (~5 USD/mes)"
    az sql db create -g "$GRUPO" -s "$SQL_SERVER" -n "$SQL_DB" --edition Basic -o none
  fi
fi
SQL_CONN="Server=tcp:$SQL_SERVER.database.windows.net,1433;Initial Catalog=$SQL_DB;Persist Security Info=False;User ID=$SQL_ADMIN;Password=$SQL_PASS;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;"

# Tablas: solo la primera vez (el script borra y recrea las tablas)
if [ "${ESQUEMA_APLICADO:-0}" != "1" ]; then
  if command -v sqlcmd >/dev/null; then
    for intento in 1 2 3 4 5; do
      if sqlcmd -S "tcp:$SQL_SERVER.database.windows.net,1433" -d "$SQL_DB" -U "$SQL_ADMIN" -P "$SQL_PASS" \
           -i Database/cruce_db.sql -b >/dev/null; then
        guardar ESQUEMA_APLICADO 1; ok "Tablas creadas con Database/cruce_db.sql"; break
      fi
      aviso "La base está despertando, reintento $intento/5 en 20 s..."; sleep 20
    done
  else
    aviso "No hay sqlcmd: las tablas las creará el microservicio de usuarios al arrancar (EnsureCreated)"
  fi
fi
ok "$SQL_SERVER / $SQL_DB"

# -----------------------------------------------------------------------------
azul "7. Computer Vision (clasificación de vehículos)"
if ! existe az cognitiveservices account show -g "$GRUPO" -n "$VISION"; then
  az cognitiveservices account create -g "$GRUPO" -n "$VISION" -l "$REGION" --kind ComputerVision --sku F0 \
      --custom-domain "$VISION" --yes -o none 2>/dev/null \
  || { aviso "F0 gratis no disponible (solo 1 por suscripción); se usa S1 (pago por imagen)";
       az cognitiveservices account create -g "$GRUPO" -n "$VISION" -l "$REGION" --kind ComputerVision --sku S1 \
         --custom-domain "$VISION" --yes -o none; }
fi
VISION_KEY="$(az cognitiveservices account keys list -g "$GRUPO" -n "$VISION" --query key1 -o tsv)"
VISION_ENDPOINT="$(az cognitiveservices account show -g "$GRUPO" -n "$VISION" --query properties.endpoint -o tsv)"
ok "$VISION"

# -----------------------------------------------------------------------------
azul "8. Notification Hubs (push al administrador)"
NOTIF_CONN=""
az extension add --name notification-hub --upgrade --only-show-errors >/dev/null 2>&1 || true
if (existe az notification-hub namespace show -g "$GRUPO" -n "$NH_NS" || \
    az notification-hub namespace create -g "$GRUPO" -n "$NH_NS" -l "$REGION" --sku Free -o none) && \
   (existe az notification-hub show -g "$GRUPO" --namespace-name "$NH_NS" -n "$NH" || \
    az notification-hub create -g "$GRUPO" --namespace-name "$NH_NS" -n "$NH" -l "$REGION" -o none); then
  NOTIF_CONN="$(az notification-hub authorization-rule list-keys -g "$GRUPO" --namespace-name "$NH_NS" \
      --notification-hub-name "$NH" -n DefaultFullSharedAccessSignature --query primaryConnectionString -o tsv 2>/dev/null || true)"
  ok "$NH_NS / $NH  (falta configurar Firebase para push con la app cerrada: Docs/GUIA_AZURE.md 3.8)"
else
  aviso "No se pudo crear Notification Hubs; las alertas funcionan igual dentro de la app"
fi

# -----------------------------------------------------------------------------
azul "9. App Service: plan F1 Linux y 2 Web Apps .NET 10"
az webapp list-runtimes --os linux -o tsv 2>/dev/null | grep -qiE "DOTNETCORE[:|]10" \
  || aviso "No aparece DOTNETCORE:10.0 en la lista de runtimes; si falla el siguiente paso avísame"
# Algunas suscripciones tienen cupo 0 de planes F1 en ciertas regiones: se prueban varias
if ! existe az appservice plan show -g "$GRUPO" -n "$PLAN"; then
  creado=0
  for R in "${SQL_REGION:-$REGION}" "$REGION" westus3 westus2 centralus southcentralus northcentralus eastus2 eastus canadacentral; do
    P="plan-crucesmart-$R"
    echo "   Probando plan F1 en $R ..."
    if az appservice plan create -g "$GRUPO" -n "$P" -l "$R" --is-linux --sku "${PLAN_SKU:-F1}" -o none 2>/tmp/plan_err.txt; then
      PLAN="$P"; guardar PLAN_NOMBRE "$P"; creado=1; break
    fi
    aviso "$R: $(head -c 120 /tmp/plan_err.txt | tr '\n' ' ')"
  done
  [ "$creado" = "1" ] || error "Sin cupo F1 en ninguna región. Usa PLAN_SKU=B1 bash Azure/crear_todo.sh (~13 USD/mes) o pide cupo en Portal > Cuotas > App Service."
fi
for APP in "$WEB_USUARIOS" "$WEB_ALERTAS"; do
  existe az webapp show -g "$GRUPO" -n "$APP" || \
    az webapp create -g "$GRUPO" -p "$PLAN" -n "$APP" --runtime "DOTNETCORE|10.0" -o none
  az webapp update -g "$GRUPO" -n "$APP" --https-only true -o none
  az webapp config set -g "$GRUPO" -n "$APP" --min-tls-version 1.2 -o none
  az webapp config set -g "$GRUPO" -n "$APP" --generic-configurations '{"healthCheckPath": "/salud"}' -o none 2>/dev/null || true
done

COMUNES=( "ASPNETCORE_ENVIRONMENT=Production" "JWT_KEY=$JWT_KEY" "SQL_CONNECTION_STRING=$SQL_CONN"
          "SERVICEBUS_CONNECTION_STRING=$SB_CONN" "BLOB_CONNECTION_STRING=$BLOB_CONN"
          "Ciudad__ZonaHoraria=America/Mexico_City" "Swagger__Habilitado=true" )
az webapp config appsettings set -g "$GRUPO" -n "$WEB_USUARIOS" -o none --settings "${COMUNES[@]}" \
  "DEVICE_API_KEY=$DEVICE_API_KEY" "IOTHUB_SERVICE_CONNECTION_STRING=$IOT_SERVICE_CONN" \
  "Semilla__PasswordAdmin=$ADMIN_PASS" "Semilla__DatosDemo=true"
az webapp config appsettings set -g "$GRUPO" -n "$WEB_ALERTAS" -o none --settings "${COMUNES[@]}" \
  "VISION_KEY=$VISION_KEY" "VISION_ENDPOINT=$VISION_ENDPOINT" ${NOTIF_CONN:+"NOTIFHUB_FULL=$NOTIF_CONN"}
ok "$WEB_USUARIOS y $WEB_ALERTAS configuradas"

# -----------------------------------------------------------------------------
azul "10. Function App de telemetría (.NET 10 isolated, Consumo en Windows)"
if ! existe az functionapp show -g "$GRUPO" -n "$FUNC"; then
  az functionapp create -g "$GRUPO" -n "$FUNC" --storage-account "$STORAGE" --consumption-plan-location "$REGION" \
      --os-type Windows --runtime dotnet-isolated --runtime-version 10 --functions-version 4 -o none 2>/dev/null \
  || az functionapp create -g "$GRUPO" -n "$FUNC" --storage-account "$STORAGE" --consumption-plan-location "$REGION" \
      --os-type Windows --runtime dotnet-isolated --runtime-version 10.0 --functions-version 4 -o none
fi
az functionapp config appsettings set -g "$GRUPO" -n "$FUNC" -o none --settings \
  "SERVICEBUS_CONNECTION_STRING=$SB_CONN" "SERVICEBUS_QUEUE_TELEMETRIA=telemetria" "SERVICEBUS_QUEUE_ALERTAS=alertas" \
  "SQL_CONNECTION_STRING=$SQL_CONN" "IOTHUB_SERVICE_CONNECTION_STRING=$IOT_SERVICE_CONN" \
  "BaseDatos__CrearTablas=false" "BaseDatos__Sembrar=false" "Ciudad__ZonaHoraria=America/Mexico_City" \
  "AzureWebJobs.RevisarConexionRaspberry.Disabled=${ALERTA_SIN_CONEXION_APAGADA:-true}"
ok "$FUNC  (alerta 'sin conexión' apagada para ahorrar la base: Azure/alerta_sin_conexion.sh prender)"

# guardar datos de conexión para la Raspberry
guardar IOTHUB_DEVICE_CONNECTION_STRING "$DEVICE_CONN"
fi  # fin de creación de recursos

# -----------------------------------------------------------------------------
# Carriles que existen en la maqueta: 1 Norte (calle 1) y 3 Este (calle 2). Se aplica siempre,
# también con SOLO_CODIGO=1, para que la app muestre solo los 2 semáforos reales.
CARRILES_ACTIVOS="${CARRILES_ACTIVOS:-1,3}"
azul "Carriles de la maqueta: $CARRILES_ACTIVOS"
for APP in "$WEB_USUARIOS" "$WEB_ALERTAS"; do
  az webapp config appsettings set -g "$GRUPO" -n "$APP" -o none --settings "Ciudad__CarrilesActivos=$CARRILES_ACTIVOS"
done
az functionapp config appsettings set -g "$GRUPO" -n "$FUNC" -o none --settings "Ciudad__CarrilesActivos=$CARRILES_ACTIVOS"
ok "Ciudad__CarrilesActivos=$CARRILES_ACTIVOS en las 3 apps"

# -----------------------------------------------------------------------------
azul "11. Publicando el código"
az webapp deploy -g "$GRUPO" -n "$WEB_USUARIOS" --src-path "$PUB/usuarios.zip" --type zip -o none
ok "usuarios publicado; esperando que arranque y cree los datos iniciales..."
URL_U="https://$WEB_USUARIOS.azurewebsites.net"
URL_A="https://$WEB_ALERTAS.azurewebsites.net"
for i in $(seq 1 30); do
  if curl -fs "$URL_U/salud" -o /tmp/salud.json; then ok "usuarios en línea: $(cat /tmp/salud.json | head -c 300)"; break; fi
  sleep 10
done
az webapp deploy -g "$GRUPO" -n "$WEB_ALERTAS" --src-path "$PUB/alertas.zip" --type zip -o none
ok "alertas publicado"
az functionapp deployment source config-zip -g "$GRUPO" -n "$FUNC" --src "$PUB/telemetria.zip" -o none
ok "Function de telemetría publicada"

# -----------------------------------------------------------------------------
azul "12. App móvil apuntando a Azure"
cat > Frontend/mobile/.env <<EOF
EXPO_PUBLIC_API_USUARIOS_URL=$URL_U
EXPO_PUBLIC_API_ALERTAS_URL=$URL_A
EOF
ok "Frontend/mobile/.env creado"

source "$ESTADO"
cat <<EOF

=============================================================================
 ✅ LISTO
=============================================================================
 Microservicio usuarios : $URL_U        (Swagger: $URL_U/swagger)
 Microservicio alertas  : $URL_A
 Salud                  : $URL_U/salud  y  $URL_A/salud
 Function telemetría    : $FUNC

 App:   administrador  admin@crucesmart.mx  /  $ADMIN_PASS
        ciudadano      ana@email.com        /  12345678

 Simular la Raspberry por IoT Hub (aquí mismo en Cloud Shell):
   pip install --user azure-iot-device pillow
   source ~/crucesmart-azure.env && export IOTHUB_DEVICE_CONNECTION_STRING
   python3 Herramientas/simular_raspberry.py --iothub --api $URL_U --clave $DEVICE_API_KEY

 Todos los nombres, contraseñas y claves quedaron en:  ~/crucesmart-azure.env
 (no lo subas a GitHub; ahí está también la cadena de la Raspberry)

 Día a día:  bash Azure/prender.sh  ·  bash Azure/apagar.sh  ·  bash Azure/estado.sh
 Datos para la Raspberry real:  bash Azure/datos_raspberry.sh
=============================================================================
EOF
