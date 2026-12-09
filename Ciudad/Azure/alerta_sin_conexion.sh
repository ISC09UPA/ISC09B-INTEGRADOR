#!/usr/bin/env bash
# Prende o apaga la revisión automática "Raspberry sin conexión" (corre cada 2 minutos).
#   bash Azure/alerta_sin_conexion.sh prender    # para la presentación final
#   bash Azure/alerta_sin_conexion.sh apagar     # para el día a día (si no, la base nunca se duerme)
set -euo pipefail
G="${GRUPO:-rg-crucesmart}"
F="$(az functionapp list -g "$G" --query "[0].name" -o tsv)"
case "${1:-}" in
  prender) az functionapp config appsettings delete -g "$G" -n "$F" --setting-names "AzureWebJobs.RevisarConexionRaspberry.Disabled" -o none
           echo "Alerta 'Raspberry sin conexión' PRENDIDA. Apaguen todo con Azure/apagar.sh al terminar." ;;
  apagar)  az functionapp config appsettings set -g "$G" -n "$F" --settings "AzureWebJobs.RevisarConexionRaspberry.Disabled=true" -o none
           echo "Alerta 'Raspberry sin conexión' APAGADA." ;;
  *) echo "Uso: bash Azure/alerta_sin_conexion.sh prender|apagar"; exit 1 ;;
esac
