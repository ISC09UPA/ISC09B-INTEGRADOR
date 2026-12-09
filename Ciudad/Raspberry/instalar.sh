#!/usr/bin/env bash
# =============================================================================
#  INSTALA EL PROGRAMA DEL CRUCE EN LA RASPBERRY PI (Raspberry Pi OS Bookworm o más nuevo)
#  Uso, dentro de la carpeta Raspberry:   bash instalar.sh
#  Se puede correr varias veces (no borra config.toml ni los datos).
# =============================================================================
set -euo pipefail
cd "$(dirname "$0")"
CARPETA="$(pwd)"
USUARIO="$(id -un)"

echo "==> 1/5 Paquetes del sistema (GPIO, cámara, OpenCV)"
sudo apt-get update -y
sudo apt-get install -y python3-venv python3-pip python3-gpiozero python3-lgpio python3-numpy python3-opencv
sudo apt-get install -y python3-picamera2 || echo "   (python3-picamera2 no disponible: solo servirá una cámara USB)"

echo "==> 2/5 Entorno de Python (venv) con la librería de Azure IoT"
[ -d venv ] || python3 -m venv --system-site-packages venv
venv/bin/pip install --upgrade -q pip
venv/bin/pip install -q -r requirements.txt

echo "==> 3/5 Permisos del usuario $USUARIO (gpio y video)"
sudo usermod -aG gpio,video "$USUARIO" || true

echo "==> 4/5 Configuración"
mkdir -p datos
if [ ! -f config.toml ]; then
  cp config.ejemplo.toml config.toml
  echo "   Se creó config.toml: llenen la sección [nube] (en Cloud Shell: bash Azure/datos_raspberry.sh)"
else
  echo "   config.toml ya existe (no se tocó)"
fi

echo "==> 5/5 Servicio para que arranque solo al prender la Raspberry"
sudo tee /etc/systemd/system/cruce.service >/dev/null <<SERVICIO
[Unit]
Description=Cruce Inteligente (semaforos, sensores, camara y Azure)
After=network-online.target
Wants=network-online.target

[Service]
User=$USUARIO
WorkingDirectory=$CARPETA
ExecStart=$CARPETA/venv/bin/python -u $CARPETA/cruce.py
Restart=always
RestartSec=3

[Install]
WantedBy=multi-user.target
SERVICIO
sudo systemctl daemon-reload
sudo systemctl enable cruce >/dev/null

cat <<FIN

LISTO. Siguientes pasos:
  1. nano config.toml                                  (pegar los datos de [nube] y revisar los pines)
  2. venv/bin/python probar_hardware.py leds           (y luego: sensores, camara, calibrar, nube)
  3. sudo systemctl start cruce                        (arranca el cruce; también arranca solo al prender)
  4. journalctl -u cruce -f                            (ver lo que está haciendo; Ctrl+C para salir)

Para probar a mano sin el servicio:  sudo systemctl stop cruce && venv/bin/python cruce.py
FIN
