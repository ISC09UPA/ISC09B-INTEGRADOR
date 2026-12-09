#!/usr/bin/env bash
# Muestra si los servicios están prendidos y si la base está despierta.   Uso:  bash Azure/estado.sh
set -uo pipefail
G="${GRUPO:-rg-crucesmart}"
echo "Servicios:"
for id in $(az resource list -g "$G" --resource-type Microsoft.Web/sites --query "[].id" -o tsv); do
  printf "   %-45s %s\n" "${id##*/}" "$(az resource show --ids "$id" --query properties.state -o tsv)"
done
S="$(az sql server list -g "$G" --query "[0].name" -o tsv)"
echo "Bases de datos (Online = despierta, Paused = dormida):"
az sql db list -g "$G" -s "$S" --query "[?name!='master'].{base:name, estado:status}" -o table
U="$(az webapp list -g "$G" --query "[?contains(name,'usuarios')].defaultHostName | [0]" -o tsv)"
F="$(az functionapp list -g "$G" --query "[0].name" -o tsv)"
echo "Base que usa la app: $(az webapp config appsettings list -g "$G" -n "${U%%.*}" --query "[?name=='SQL_CONNECTION_STRING'].value | [0]" -o tsv | tr ';' '\n' | sed -n 's/^Initial Catalog=//p')"
D="$(az functionapp config appsettings list -g "$G" -n "$F" --query "[?name=='AzureWebJobs.RevisarConexionRaspberry.Disabled'].value | [0]" -o tsv)"
echo "Alerta 'Raspberry sin conexión': $([ "$D" = "true" ] && echo 'apagada (ahorra la base)' || echo 'prendida')"
