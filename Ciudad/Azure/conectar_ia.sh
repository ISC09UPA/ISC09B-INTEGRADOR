#!/usr/bin/env bash
# =============================================================================
# Conecta el modelo PROPIO de Custom Vision ("Cruce IA": Carro, moto, chocado)
# al microservicio de alertas, para que Reportar clasifique con él.
#
#   bash Azure/conectar_ia.sh                 # todo: publica, configura, compila y despliega alertas
#   SOLO_CONFIG=1 bash Azure/conectar_ia.sh   # sin recompilar (si el código ya tiene ClasificadorCustomVision)
#   PROYECTO_CV="Cruce IA" PUBLICACION=cruce-v1 UMBRAL=0.45 bash Azure/conectar_ia.sh
#
# Las claves nunca se imprimen: van de az a variables y de ahí a la configuración de la web app.
# =============================================================================
set -euo pipefail
cd "$(dirname "$0")/.."

GRUPO="${GRUPO:-rg-crucesmart}"
PROYECTO_CV="${PROYECTO_CV:-Cruce IA}"
PUBLICACION="${PUBLICACION:-cruce-v1}"
UMBRAL="${UMBRAL:-0.45}"
API="customvision/v3.3/training"

azul()  { printf '\n\033[1;34m== %s\033[0m\n' "$*"; }
ok()    { printf '\033[32m   ✔ %s\033[0m\n' "$*"; }
aviso() { printf '\033[33m   ! %s\033[0m\n' "$*"; }
error() { printf '\033[31m   ✘ %s\033[0m\n' "$*"; exit 1; }

WEB_ALERTAS="$(az webapp list -g "$GRUPO" --query "[?contains(name,'alertas')].name | [0]" -o tsv)"
WEB_USUARIOS="$(az webapp list -g "$GRUPO" --query "[?contains(name,'usuarios')].name | [0]" -o tsv)"
[ -n "$WEB_ALERTAS" ] || error "No encontré la web app de alertas en $GRUPO"
URL_A="https://$WEB_ALERTAS.azurewebsites.net"
URL_U="https://$WEB_USUARIOS.azurewebsites.net"

# -----------------------------------------------------------------------------
azul "1. Proyecto de Custom Vision \"$PROYECTO_CV\""
TE=""; TK=""; PID=""
while IFS=$'\t' read -r n g; do
  [ -n "$n" ] || continue
  e="$(az cognitiveservices account show -n "$n" -g "$g" --query properties.endpoint -o tsv)"
  k="$(az cognitiveservices account keys list -n "$n" -g "$g" --query key1 -o tsv)"
  p="$(curl -fsS -H "Training-key: $k" "${e%/}/$API/projects" \
       | jq -r --arg nom "$PROYECTO_CV" '([.[] | select(.name == $nom)] + .)[0].id // empty')" || p=""
  if [ -n "$p" ]; then TE="${e%/}"; TK="$k"; PID="$p"; ok "Entrenamiento: $n"; break; fi
done < <(az cognitiveservices account list --query "[?kind=='CustomVision.Training' || kind=='CognitiveServices'].[name,resourceGroup]" -o tsv)
[ -n "$PID" ] || error "No encontré el proyecto \"$PROYECTO_CV\" en ningún recurso de Custom Vision"
ok "Proyecto: $PID"

# -----------------------------------------------------------------------------
azul "2. Iteración publicada"
ITER_JSON="$(curl -fsS -H "Training-key: $TK" "$TE/$API/projects/$PID/iterations")"
echo "$ITER_JSON" | jq -r '.[] | "   - \(.name)  estado=\(.status)  publicada=\(.publishName // "no")  entrenada=\(.trainedAt // "-")"'
PUBLICADA="$(echo "$ITER_JSON" | jq -r '[.[] | select(.publishName != null)] | sort_by(.trainedAt) | last | .publishName // empty')"
# recurso de predicción: el que ya tiene la publicación, o el primero que exista
PR_ID="$(echo "$ITER_JSON" | jq -r '[.[] | select(.publishName != null)] | sort_by(.trainedAt) | last | .originalPublishResourceId // empty')"
CUENTAS="$(az cognitiveservices account list -o json)"
read -r PR_N PR_G PR_ID < <(echo "$CUENTAS" | jq -r --arg id "${PR_ID,,}" '
  ([.[] | select(.kind == "CustomVision.Prediction" and (.id | ascii_downcase) == $id)]
   + [.[] | select(.kind == "CustomVision.Prediction")])[0] // empty | "\(.name)\t\(.resourceGroup)\t\(.id)"') || true
[ -n "${PR_N:-}" ] || error "No encontré el recurso de predicción (CustomVision.Prediction)"
PE="$(az cognitiveservices account show -n "$PR_N" -g "$PR_G" --query properties.endpoint -o tsv)"; PE="${PE%/}"
PK="$(az cognitiveservices account keys list -n "$PR_N" -g "$PR_G" --query key1 -o tsv)"
ok "Predicción: $PR_N"

if [ -n "$PUBLICADA" ]; then
  PUBLICACION="$PUBLICADA"
  ok "Ya estaba publicada como \"$PUBLICACION\""
else
  IID="$(echo "$ITER_JSON" | jq -r '[.[] | select(.status == "Completed")] | sort_by(.trainedAt) | last | .id // empty')"
  [ -n "$IID" ] || error "No hay ninguna iteración entrenada (estado Completed)"
  PRED_ID_URI="$(jq -rn --arg v "$PR_ID" '$v|@uri')"
  curl -fsS -X POST -H "Training-key: $TK" -H "Content-Length: 0" \
    "$TE/$API/projects/$PID/iterations/$IID/publish?publishName=$PUBLICACION&predictionId=$PRED_ID_URI" >/dev/null
  ok "Publicada la última iteración como \"$PUBLICACION\""
fi

# -----------------------------------------------------------------------------
azul "3. Prueba directa del modelo con una foto del entrenamiento"
FOTO=/tmp/cruce_ia_prueba.jpg
for TAG in chocado moto Carro; do
  TID="$(curl -fsS -H "Training-key: $TK" "$TE/$API/projects/$PID/tags" | jq -r --arg t "$TAG" '.[] | select(.name == $t) | .id' | head -1)" || TID=""
  [ -n "$TID" ] || continue
  URI="$(curl -fsS -H "Training-key: $TK" "$TE/$API/projects/$PID/images/tagged?tagIds=$TID&take=1" | jq -r '.[0].originalImageUri // empty')" || URI=""
  [ -n "$URI" ] && curl -fsS "$URI" -o "$FOTO" && { ok "Foto de prueba: una etiquetada \"$TAG\""; break; }
done
if [ -s "$FOTO" ]; then
  for i in 1 2 3 4 5 6; do
    if R="$(curl -fsS -H "Prediction-Key: $PK" -H "Content-Type: application/octet-stream" --data-binary @"$FOTO" \
          "$PE/customvision/v3.0/Prediction/$PID/detect/iterations/$PUBLICACION/image")"; then
      echo "$R" | jq -r '[.predictions[] | select(.probability >= 0.3)] | .[:6][] | "   → \(.tagName)  \((.probability*100|round))%"'
      ok "El modelo responde"; break
    fi
    aviso "La publicación tarda unos segundos en estar lista; reintento..."; sleep 10
  done
fi

# -----------------------------------------------------------------------------
if [ "${SOLO_CONFIG:-0}" != "1" ]; then
  azul "4. Compilando el microservicio de alertas con el clasificador de Custom Vision"
  [ -f Backend/CiudadInteligente.Infrastructure/Servicios/Azure/ClasificadorCustomVision.cs ] \
    || error "Falta Backend/.../Servicios/Azure/ClasificadorCustomVision.cs en esta copia del proyecto"
  python3 Azure/parche_ia.py .
  if ! (command -v dotnet >/dev/null && dotnet --list-sdks 2>/dev/null | grep -q '^10\.'); then
    if [ ! -x "$HOME/.dotnet10/dotnet" ]; then
      echo "   Instalando .NET SDK 10 en ~/.dotnet10 (~2 min)..."
      curl -sSL --retry 5 https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
      bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet10" >/dev/null
    fi
    export DOTNET_ROOT="$HOME/.dotnet10"; export PATH="$HOME/.dotnet10:$PATH"
  fi
  export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
  PUB="$HOME/crucesmart-publicacion-ia"; rm -rf "$PUB"; mkdir -p "$PUB"
  dotnet publish Backend/CiudadInteligente.Alertas.API/CiudadInteligente.Alertas.API.csproj -c Release -o "$PUB/alertas" --nologo -v q \
    || error "No compiló. Copia el error de arriba."
  (cd "$PUB/alertas" && zip -qr ../alertas.zip .)
  ok "Compilado ($(du -h "$PUB/alertas.zip" | cut -f1))"
fi

# -----------------------------------------------------------------------------
azul "5. Configurando $WEB_ALERTAS"
AJUSTES=( "CUSTOMVISION_ENDPOINT=$PE" "CUSTOMVISION_KEY=$PK" "CUSTOMVISION_PROJECT_ID=$PID"
          "CUSTOMVISION_ITERATION=$PUBLICACION" "CUSTOMVISION_UMBRAL=$UMBRAL" )
# Computer Vision general como respaldo, si existe y aún no está configurado
VN="$(az cognitiveservices account list -g "$GRUPO" --query "[?kind=='ComputerVision'] | [0].name" -o tsv)"
TIENE_VISION="$(az webapp config appsettings list -g "$GRUPO" -n "$WEB_ALERTAS" --query "[?name=='VISION_KEY'] | length(@)" -o tsv)"
if [ -n "$VN" ] && [ "$TIENE_VISION" = "0" ]; then
  AJUSTES+=( "VISION_KEY=$(az cognitiveservices account keys list -g "$GRUPO" -n "$VN" --query key1 -o tsv)"
             "VISION_ENDPOINT=$(az cognitiveservices account show -g "$GRUPO" -n "$VN" --query properties.endpoint -o tsv)" )
  ok "Computer Vision $VN de respaldo"
fi
az webapp config appsettings set -g "$GRUPO" -n "$WEB_ALERTAS" -o none --settings "${AJUSTES[@]}"
ok "Variables CUSTOMVISION_* guardadas (sin mostrarlas)"

if [ "${SOLO_CONFIG:-0}" != "1" ]; then
  azul "6. Desplegando alertas"
  az webapp deploy -g "$GRUPO" -n "$WEB_ALERTAS" --src-path "$PUB/alertas.zip" --type zip -o none
  ok "Desplegado"
fi

# -----------------------------------------------------------------------------
azul "7. Verificando"
for i in $(seq 1 18); do
  if S="$(curl -fsS "$URL_A/salud" 2>/dev/null)" && echo "$S" | grep -q "Custom Vision"; then
    ok "$(echo "$S" | jq -r '.. | .vision? // empty' | head -1)"; break
  fi
  [ "$i" = 18 ] && aviso "/salud todavía no muestra Custom Vision: $(echo "${S:-sin respuesta}" | head -c 300)"
  sleep 10
done

if [ -s "$FOTO" ]; then
  TOKEN="$(curl -fsS -H 'Content-Type: application/json' \
    -d '{"correo":"ana@email.com","password":"12345678","rol":"ciudadano"}' "$URL_U/Auth/login" | jq -r '.token // empty')" || TOKEN=""
  if [ -n "$TOKEN" ]; then
    echo "   Reportar (como la app) con la foto de prueba:"
    curl -fsS -H "Authorization: Bearer $TOKEN" -F "foto=@$FOTO;type=image/jpeg" "$URL_A/Reportes/clasificar" \
      | jq '{tipo, confianza, esVehiculo, etiquetas, motor}' || aviso "No respondió /Reportes/clasificar"
  else
    aviso "No pude entrar como ana@email.com para la prueba final (no afecta la configuración)"
  fi
fi

cat <<EOF

=============================================================================
 ✅ IA conectada: Reportar usa el modelo "$PROYECTO_CV" publicado como "$PUBLICACION"
    Carro → Automóvil · moto → Motocicleta · chocado → Vehículo chocado (posible accidente)
    Umbral de probabilidad: $UMBRAL  (cámbialo con UMBRAL=0.6 SOLO_CONFIG=1 bash Azure/conectar_ia.sh)
=============================================================================
EOF
