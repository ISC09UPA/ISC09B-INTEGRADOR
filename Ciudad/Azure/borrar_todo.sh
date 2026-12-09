#!/usr/bin/env bash
# Borra TODOS los recursos que creó crear_todo.sh (el grupo completo). No se puede deshacer.
#   bash Azure/borrar_todo.sh
set -euo pipefail
GRUPO="${GRUPO:-rg-crucesmart}"
ESTADO="$HOME/crucesmart-azure.env"
read -r -p "Se borrará el grupo '$GRUPO' con TODO lo que contiene (base de datos incluida). Escribe BORRAR para confirmar: " r
[ "$r" = "BORRAR" ] || { echo "Cancelado"; exit 0; }
az group delete -n "$GRUPO" --yes
# Computer Vision queda "eliminado temporalmente" 48 h y ocupa el cupo gratis F0: se purga
for cuenta in $(az cognitiveservices account list-deleted --query "[?contains(name,'ciudad-inteligente-vision')].{n:name,l:location}" -o tsv | tr '\t' ':'); do
  az cognitiveservices account purge -n "${cuenta%%:*}" -l "${cuenta##*:}" -g "$GRUPO" || true
done
mv "$ESTADO" "$ESTADO.borrado.$(date +%s)" 2>/dev/null || true
echo "Listo. Puedes volver a crear todo con: bash Azure/crear_todo.sh"
