#!/usr/bin/env bash
# Prende los 3 microservicios y despierta la base de datos.   Uso:  bash Azure/prender.sh
# (No necesita ~/crucesmart-azure.env: busca todo en el grupo de recursos.)
set -uo pipefail
G="${GRUPO:-rg-crucesmart}"
echo "Prendiendo los servicios de $G ..."
for id in $(az resource list -g "$G" --resource-type Microsoft.Web/sites --query "[].id" -o tsv); do
  az resource invoke-action --action start --ids "$id" -o none && echo "   ✔ ${id##*/}"
done
U="$(az webapp list -g "$G" --query "[?contains(name,'usuarios')].defaultHostName | [0]" -o tsv)"
echo "Despertando la base de datos (tarda ~1 minuto)..."
for i in $(seq 1 10); do
  if curl -s -m 60 "https://$U/salud" | grep -Eq '"baseDatos" *: *"ok"'; then
    echo "PRENDIDO ✅  (app y Raspberry ya pueden conectarse)"; exit 0
  fi
  sleep 15
done
echo "Todavía no responde. Espera un minuto y revisa con:  bash Azure/estado.sh"
echo "Si la base dice 'Paused' y no despierta, se acabó su cupo gratis del mes (ver Azure/LEEME.md)."
