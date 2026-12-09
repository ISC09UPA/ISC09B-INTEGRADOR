#!/usr/bin/env bash
# =============================================================================
#  Lo corre 6_PRUEBA_FINAL.bat dentro de la Raspberry (por ssh).   Uso: bash prueba_remota.sh azure|local
#  1. Internet por el cable de la laptop (si ssh abrió el SOCKS en el puerto 1080)
#  2. Detiene el cruce (servicio o ventana de 4_CONECTAR) para liberar GPIO y cámara
#  3. Pone config.toml con el destino (Azure o el backend de la laptop)
#  4. Ajusta la hora con la del servidor (la Raspberry no tiene reloj con pila)
#  5. Corre prueba_final.py y al final ofrece arrancar el cruce
# =============================================================================
DESTINO="${1:-azure}"
MODO="${2:-prueba}"          # prueba = prueba final completa · cruce = arrancar el cruce · demo = cruce con autos simulados
                             # sensores = cruce con los autos contados por los IR (no por la cámara)
cd "$(dirname "$0")" || exit 1
mkdir -p datos

hay_puerto() { (exec 3<>"/dev/tcp/127.0.0.1/$1") 2>/dev/null; }

# Si el cable o la corriente cortan la conexión, la sesión vieja de ssh se queda "pegada" en la Raspberry
# con los puertos 1080 y 5116, y la nueva ya no puede abrir su túnel. Se cierra la vieja y se sale con 75:
# 6_PRUEBA_FINAL.bat reconecta solo.
mis_procesos() {
  local p=$$
  while [ -n "$p" ] && [ "$p" -gt 1 ] 2>/dev/null; do
    echo "$p"
    p=$(ps -o ppid= -p "$p" 2>/dev/null | tr -d ' ')
  done
}
cerrar_tuneles_viejos() {
  local mios viejos="" pid
  mios=" $(mis_procesos | tr '\n' ' ') "
  for pid in $(ss -Hltnp 2>/dev/null | grep -E '(127\.0\.0\.1|\[::1\]):(1080|5116)[[:space:]]' \
               | grep -o 'pid=[0-9]*' | cut -d= -f2 | sort -u); do
    case "$mios" in *" $pid "*) ;; *) viejos="$viejos $pid" ;; esac
  done
  [ -z "$viejos" ] && return 1
  echo "Había una conexión vieja (de cuando se cortó el cable) ocupando el túnel. Se cierra y se reconecta."
  kill $viejos 2>/dev/null
  sleep 1
  return 0
}
if cerrar_tuneles_viejos; then
  exit 75
fi

# Si el cable se cortó con una sesión abierta, la Raspberry no se entera y esa sesión vieja se queda con
# el puerto 1080: la nueva no puede abrir su túnel ("remote port forwarding failed") y el cruce queda
# SIN INTERNET. Se prueba el túnel (el SOCKS de la laptop contesta aunque la laptop no tenga internet);
# si no contesta, se cierran las sesiones viejas de ssh de este usuario y se sale con 75 para reconectar.
tunel_vivo() {
  python3 - <<'PYEOF' 2>/dev/null
import socket, sys
try:
    s = socket.create_connection(("127.0.0.1", 1080), timeout=3)
    s.settimeout(5)
    s.sendall(b"\x05\x01\x00")
    sys.exit(0 if s.recv(2) == b"\x05\x00" else 1)
except Exception:
    sys.exit(1)
PYEOF
}
cerrar_sesiones_viejas() {
  local mios viejos="" pid
  mios=" $(mis_procesos | tr '\n' ' ') "
  for pid in $(ps -u "$(id -u)" -o pid=,args= | awk '$2 ~ /^sshd(-session)?:$/ {print $1}'); do
    case "$mios" in *" $pid "*) ;; *) viejos="$viejos $pid" ;; esac
  done
  [ -z "$viejos" ] && return 1
  echo "Había una conexión vieja de ssh (de cuando se cortó el cable) con el internet de la Raspberry."
  echo "Se cierra y se reconecta (pedirá la contraseña otra vez)."
  kill $viejos 2>/dev/null
  sleep 1
  return 0
}
if hay_puerto 1080 && ! tunel_vivo && cerrar_sesiones_viejas; then
  exit 75
fi

# Con el cable directo a la laptop no hay router (DHCP). NetworkManager espera ~45 s, se rinde y reinicia la
# red del cable: eso corta ssh cada 1-2 minutos. Se le dice que siga esperando sin reiniciar la red
# (con un router sigue funcionando igual). También dice si hubo bajo voltaje o cortes del cable.
revisar_red() {
  local IF=eth0 CON T METODO ESPERA REINTENTOS CORTES_NM CORTES_CABLE
  echo "== Red y corriente de la Raspberry =="
  echo "   Prendida desde hace: $(uptime -p 2>/dev/null | sed 's/^up //')"
  T=$(vcgencmd get_throttled 2>/dev/null | cut -d= -f2)
  case "$T" in
    0x0) echo "   Corriente: bien" ;;
    "") ;;
    *) echo "   Corriente: PROBLEMA ($T): hubo bajo voltaje. Usen la fuente oficial y un cable USB-C corto." ;;
  esac
  CORTES_CABLE=$(journalctl -k -b --no-pager 2>/dev/null | grep -c "$IF: Link is Down")
  [ "$CORTES_CABLE" -gt 0 ] 2>/dev/null && echo "   El cable de red se desconectó físicamente $CORTES_CABLE vez/veces (revisen que entre firme)"
  command -v nmcli >/dev/null 2>&1 || return 0
  CON=$(nmcli -g GENERAL.CONNECTION dev show "$IF" 2>/dev/null)
  [ -z "$CON" ] && CON=$(nmcli -t -f NAME,TYPE con show 2>/dev/null | awk -F: '$2=="802-3-ethernet"{print $1; exit}')
  [ -z "$CON" ] && return 0
  METODO=$(nmcli -g ipv4.method con show "$CON" 2>/dev/null)
  ESPERA=$(nmcli -g ipv4.dhcp-timeout con show "$CON" 2>/dev/null)
  REINTENTOS=$(nmcli -g connection.autoconnect-retries con show "$CON" 2>/dev/null)
  CORTES_NM=$(journalctl -u NetworkManager -b --no-pager 2>/dev/null | grep -Eic "\($IF\).*(-> failed|ip-config-unavailable|dhcp4.*(timeout|timed out))")
  echo "   Red del cable: '$CON' (ipv4 $METODO, espera DHCP ${ESPERA:-?}, reintentos ${REINTENTOS:-?}) · cortes de NetworkManager: ${CORTES_NM:-?}"
  if [ "$METODO" = "auto" ] && [ "$ESPERA" != "2147483647" ]; then
    echo "   La red del cable se reinicia sola porque espera un router que no existe. Se arregla para que se quede fija."
    echo "   (Si pide contraseña, es la de la Raspberry.)"
    if sudo nmcli con mod "$CON" ipv4.dhcp-timeout 2147483647 ipv4.may-fail yes ipv6.may-fail yes \
         connection.autoconnect-retries 0; then
      echo "   Red del cable arreglada: ya no se va a reiniciar sola"
    fi
  fi
}
revisar_red 2>&1 | tee datos/red.txt

elegir_python() {
  PY=python3
  for c in "$PWD/venv/bin/python" \
           $(systemctl show -p ExecStart --value cruce 2>/dev/null | grep -o '/[^ ;]*/bin/python[0-9.]*' | head -1); do
    if [ -x "$c" ]; then PY="$c"; return; fi
  done
}
elegir_python

[ -f config.toml ] || cp config.ejemplo.toml config.toml
[ -f config.toml.respaldo ] || cp config.toml config.toml.respaldo
# la foto de la app ahora se sube cada 1 s y más grande, y los autos llegan a la app cada 5 s
# (antes: foto cada 2-5 s de 640 px y lote cada 15 s)
sed -i -E 's/^(intervalo_camara *= *)(2|5)([^0-9]|$)/\11\3/' config.toml
sed -i -E 's/^(intervalo_telemetria *= *)15([^0-9]|$)/\15\2/' config.toml
# En la maqueta los sensores IR quedaron cruzados: los de J4-3/4 (GPIO 24/25) están en la calle 1 y los de
# J4-1/2 (GPIO 17/27) en la calle 2. Se deja así SIEMPRE en [pines.sensores] de config.toml (si ya está, no cambia).
python3 - <<'PYEOF'
import re
ruta, queridos = "config.toml", {"norte": "[24, 25]", "este": "[17, 27]"}
lineas = open(ruta, encoding="utf-8").read().splitlines(keepends=True)
seccion, cambio = None, False
for i, linea in enumerate(lineas):
    m = re.match(r"\s*\[([^\]]+)\]", linea)
    if m:
        seccion = m.group(1).strip()
        continue
    m = re.match(r"^(\s*)(norte|este)(\s*=\s*)(\[[^\]]*\])(.*)$", linea.rstrip("\r\n"))
    if seccion == "pines.sensores" and m and m.group(4).replace(" ", "") != queridos[m.group(2)].replace(" ", ""):
        lineas[i] = m.group(1) + m.group(2) + m.group(3) + queridos[m.group(2)] + m.group(5) + "\n"
        cambio = True
if cambio:
    open(ruta, "w", encoding="utf-8").writelines(lineas)
    print("Sensores IR: calle 1 = GPIO 24/25 (J4-3/4) y calle 2 = GPIO 17/27 (J4-1/2) en config.toml")
PYEOF
# vista COMPLETA de la Camera Module 3 (16:9): con 4:3 la cámara recorta los lados y se ve "con zoom"
sed -i -E 's/^(resolucion *= *)\[ *(640 *, *480|960 *, *720) *\]/\1[960, 540]/' config.toml
sed -i -E 's/^(ajustar_aspecto *= *)false/\1true/' config.toml
mkdir -p datos

export no_proxy="127.0.0.1,localhost" NO_PROXY="127.0.0.1,localhost"
if hay_puerto 1080; then
  export CRUCE_SOCKS="127.0.0.1:1080"
  if ! hay_puerto 8888; then
    nohup "$PY" puente_internet.py --silencioso >/dev/null 2>&1 &
    for _ in 1 2 3 4 5 6 7 8 9 10; do hay_puerto 8888 && break; sleep 0.3; done
  fi
  export https_proxy="http://127.0.0.1:8888" HTTPS_PROXY="http://127.0.0.1:8888"
  export http_proxy="http://127.0.0.1:8888" HTTP_PROXY="http://127.0.0.1:8888"
  echo "Internet para la Raspberry: por el cable de la laptop (puente activo)"
else
  echo "Aviso: no llegó el túnel de internet (ssh -R 1080). Se usará el internet propio de la Raspberry si tiene."
fi

if systemctl is-active --quiet cruce 2>/dev/null; then
  echo "Deteniendo el servicio del cruce (si pide contraseña, es la de la Raspberry):"
  sudo systemctl stop cruce
fi
if pgrep -f 'python.*cruce(_simple)?\.py' >/dev/null 2>&1; then
  echo "Cerrando el cruce que estaba corriendo en otra ventana (4_CONECTAR)..."
  pkill -f 'python.*cruce(_simple)?\.py'
  sleep 1.5
fi

"$PY" prueba_final.py --destino "$DESTINO" --solo-configurar || {
  echo "No se configuró el destino. La prueba sigue con lo que tenga config.toml."
}

HORA="$("$PY" prueba_final.py --hora-servidor 2>/dev/null)"
if [ -n "$HORA" ]; then
  SERVIDOR=$(date -u -d "$HORA" +%s 2>/dev/null || echo 0)
  if [ "$SERVIDOR" -gt 0 ]; then
    DIF=$(( $(date -u +%s) - SERVIDOR )); DIF=${DIF#-}
    if [ "$DIF" -gt 30 ]; then
      echo "La hora de la Raspberry está mal por ${DIF} s. Ajustándola (si pide contraseña, es la de la Raspberry):"
      if sudo date -u -s "$HORA" >/dev/null; then echo "Hora ajustada: $(date)"; fi
    fi
  fi
else
  echo "Aviso: no se pudo leer la hora del servidor (la prueba revisará la hora más adelante)."
fi

if [ "$MODO" = "cruce" ] || [ "$MODO" = "demo" ] || [ "$MODO" = "sensores" ]; then
  elegir_python
  echo
  if [ "$MODO" = "demo" ]; then
    echo "Arrancando el cruce en MODO DEMOSTRACIÓN: LEDs reales + autos simulados (calle 1 con mucho tráfico)."
    echo "En 1-2 minutos Azure debe darle más verde a la calle 1. Ctrl+C para detenerlo."
    "$PY" cruce.py --demo
  elif [ "$MODO" = "sensores" ]; then
    echo "Arrancando el cruce con los autos contados por los SENSORES IR (la cámara solo da la foto y el %)."
    echo "Cada vez que algo pasa por el IR de llegada suma un auto; el IR de paso lo saca. Ctrl+C para detenerlo."
    "$PY" cruce.py --fuente sensores
  else
    echo "Arrancando el cruce (Ctrl+C para detenerlo). La app debe mostrar la Raspberry EN LÍNEA."
    "$PY" cruce.py
  fi
  exit 0
fi

"$PY" prueba_final.py
RESULTADO=$?

echo
elegir_python
read -r -p "¿Arrancar el cruce ahora con esta configuración? (s/n): " R
if [ "${R,,}" = "s" ]; then
  echo "Arrancando el cruce (Ctrl+C para detenerlo). La app debe mostrar la Raspberry EN LÍNEA."
  "$PY" cruce.py
fi
exit $RESULTADO
