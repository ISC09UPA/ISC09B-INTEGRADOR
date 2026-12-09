#!/usr/bin/env bash
# Apaga los 3 microservicios. Sin nadie que la use, la base de datos se duerme sola en ~1 hora
# y deja de gastar su cupo gratis.   Uso:  bash Azure/apagar.sh
set -uo pipefail
G="${GRUPO:-rg-crucesmart}"
echo "Apagando los servicios de $G ..."
for id in $(az resource list -g "$G" --resource-type Microsoft.Web/sites --query "[].id" -o tsv); do
  az resource invoke-action --action stop --ids "$id" -o none && echo "   ✔ ${id##*/}"
done
echo "APAGADO ✅  Recuerden detener también la Raspberry o el simulador (sus datos esperan en la cola)."
