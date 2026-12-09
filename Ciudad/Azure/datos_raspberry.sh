#!/usr/bin/env bash
# Imprime la sección [nube] lista para pegar en Raspberry/config.toml.   Uso:  bash Azure/datos_raspberry.sh
set -euo pipefail
G="${GRUPO:-rg-crucesmart}"
az config set extension.use_dynamic_install=yes_without_prompt --only-show-errors >/dev/null 2>&1 || true
W="$(az webapp list -g "$G" --query "[?contains(name,'usuarios')].name | [0]" -o tsv)"
HOST="$(az webapp show -g "$G" -n "$W" --query defaultHostName -o tsv)"
CLAVE="$(az webapp config appsettings list -g "$G" -n "$W" --query "[?name=='DEVICE_API_KEY'].value | [0]" -o tsv)"
HUB="$(az iot hub list -g "$G" --query "[0].name" -o tsv)"
IOT="$(az iot hub device-identity connection-string show -n "$HUB" -g "$G" -d raspberry-cruce-01 --query connectionString -o tsv)"
cat <<FIN

Copien estas 3 líneas en la sección [nube] de Raspberry/config.toml (reemplazando las que están):
------------------------------------------------------------------------------
api = "https://$HOST"
clave_dispositivo = "$CLAVE"
iothub_conexion = "$IOT"
------------------------------------------------------------------------------
Son claves: no las suban a GitHub ni las pongan en el reporte.
FIN
