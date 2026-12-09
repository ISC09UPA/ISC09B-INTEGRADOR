#!/usr/bin/env python3
"""
PRUEBA FINAL DEL CRUCE INTELIGENTE: revisa TODO de punta a punta y dice qué falla y cómo arreglarlo.

  1. Configuración   config.toml, pines y a dónde se conecta (Azure o el backend de la laptop)
  2. Raspberry       alimentación, temperatura, librerías y que el cruce no esté ocupando los GPIO
  3. Cámara          la detecta, toma fotos, revisa brillo, mide la densidad por carril y guarda la foto
  4. Nube            internet, API (/salud), base de datos, hora, clave del dispositivo, foto a la app,
                     telemetría por HTTP e IoT Hub
  5. Maqueta         LEDs de los 2 semáforos y del peatón, buzzer, 4 sensores IR y los 2 botones
  6. App             (con la cuenta de administrador) telemetría -> nube -> base de datos -> app,
                     la foto en la app, un comando de la app -> Raspberry -> confirmado y el servicio de alertas
  7. Resumen         qué falló y qué hacer (también queda en datos/prueba_final.txt, sin claves)

Lo normal es correrlo con 6_PRUEBA_FINAL.bat desde la laptop (le da internet a la Raspberry por el
cable, ajusta la hora y detiene el cruce). A mano, en la carpeta Raspberry:

    python3 prueba_final.py                         # todo
    python3 prueba_final.py --rapido                # sin preguntas (no pide autitos ni botones)
    python3 prueba_final.py --sin-maqueta           # sin LEDs, sensores ni botones
    python3 prueba_final.py --sin-camara | --sin-nube | --sin-app
    python3 prueba_final.py --destino azure         # pone config.toml con los datos de Azure (se pegan 1 vez)
    python3 prueba_final.py --destino azure --cambiar-datos   # volver a pegar los datos de Azure
    python3 prueba_final.py --destino local         # pone config.toml con el backend de la laptop
    python3 prueba_final.py --hora-servidor         # imprime la hora UTC del servidor (para sudo date -u -s)

Ctrl+C salta la parte que se está probando y sigue con la siguiente.
"""
import argparse
import getpass
import http.client
import json
import os
import queue
import re
import shutil
import socket
import ssl
import struct
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
import uuid
import zlib
from datetime import datetime, timezone
from email.utils import parsedate_to_datetime
from urllib.parse import urljoin, urlsplit

CARPETA = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, CARPETA)

from comun import CARRILES, DATOS, carriles_activos, cargar_config, tomllib  # noqa: E402

LOCAL_API = "http://127.0.0.1:5116"
LOCAL_CLAVE = "dev-device-key-cambiar"
AZURE_GUARDADO = os.path.join(DATOS, "nube_azure.toml")
CONFIG = os.path.join(CARPETA, "config.toml")
COLORES = ("rojo", "amarillo", "verde")

# GPIO (BCM) -> pin físico del conector de 40 pines
FISICO = {0: 27, 1: 28, 2: 3, 3: 5, 4: 7, 5: 29, 6: 31, 7: 26, 8: 24, 9: 21, 10: 19, 11: 23, 12: 32, 13: 33,
          14: 8, 15: 10, 16: 36, 17: 11, 18: 12, 19: 35, 20: 38, 21: 40, 22: 15, 23: 16, 24: 18, 25: 22,
          26: 37, 27: 13}
# GPIO -> (agujero de la PCB, color del cable)   igual que Docs y diagnostico.py
PCB = {5: ("J4-6", "naranja"), 6: ("J4-7", "café"), 13: ("J4-8", "verde"), 19: ("J4-9", "naranja"),
       26: ("J4-10", "café"), 20: ("J4-11", "verde"), 8: ("J5-12", "negro"), 18: ("J5-13", "morado"),
       17: ("J4-1", "azul"), 27: ("J4-2", "azul"), 24: ("J4-3", "azul"), 25: ("J4-4", "azul"),
       4: ("J4-5", "gris"), 21: ("J5-14", "amarillo")}
CAMARAS = {"imx219": "Camera Module 2", "imx708": "Camera Module 3", "ov5647": "Camera Module 1",
           "imx477": "HQ Camera", "imx296": "Global Shutter Camera", "imx500": "AI Camera"}

COLOR = sys.stdout.isatty() and os.environ.get("TERM") != "dumb"
VERDE, ROJO, AMARILLO, GRIS, NEGRITA, FIN = (
    ("\033[32m", "\033[31m", "\033[33m", "\033[90m", "\033[1m", "\033[0m") if COLOR else ("",) * 6)
INTERACTIVO = sys.stdin.isatty()


class Saltar(Exception):
    """El usuario presionó Ctrl+C: se salta lo que se estaba probando."""


# =============================================================================
#  Informe: imprime y guarda cada resultado
# =============================================================================
class Informe:
    def __init__(self):
        self.lineas = []
        self.fallas = []
        self.avisos = []
        self.bien = 0
        self.seccion = ""

    def _decir(self, texto, color="", guardar=True):
        print(f"{color}{texto}{FIN if color else ''}", flush=True)
        if guardar:
            self.lineas.append(texto)

    def titulo(self, numero, texto):
        self.seccion = texto.split(":")[0].split(" (")[0]
        self._decir("")
        self._decir(f"{'=' * 70}\n {numero}. {texto.upper()}\n{'=' * 70}", NEGRITA)

    def ok(self, texto):
        self.bien += 1
        self._decir(f" ✔ {texto}", VERDE)

    def mal(self, texto, ayuda=None):
        self.fallas.append((self.seccion, texto, _lista(ayuda)))
        self._decir(f" ✘ {texto}", ROJO)
        self._ayuda(ayuda)

    def aviso(self, texto, ayuda=None):
        self.avisos.append((self.seccion, texto, _lista(ayuda)))
        self._decir(f" ⚠ {texto}", AMARILLO)
        self._ayuda(ayuda)

    def info(self, texto):
        self._decir(f"   {texto}", GRIS)

    def saltar(self, texto):
        self._decir(f" · {texto}", GRIS)

    def _ayuda(self, ayuda):
        for linea in _lista(ayuda):
            self._decir(f"     → {linea}")


def _lista(ayuda):
    if not ayuda:
        return []
    return [ayuda] if isinstance(ayuda, str) else list(ayuda)


def preguntar(texto, opciones="sn"):
    """Pregunta hasta recibir una de las opciones. Sin terminal (o con --rapido) regresa None."""
    if not INTERACTIVO:
        return None
    while True:
        try:
            r = input(f"   {NEGRITA}{texto}{FIN} ({'/'.join(opciones)}): ").strip().lower()[:1]
        except EOFError:
            return None
        if r in opciones:
            return r


def esperar_enter(texto):
    if not INTERACTIVO:
        return True
    try:
        r = input(f"   {NEGRITA}{texto}{FIN} [Enter = listo, s = saltar]: ").strip().lower()
    except EOFError:
        return False
    return not r.startswith("s")


def campo(datos, nombre, omision=None):
    """Lee un campo del JSON sin importar mayúsculas (la API responde en camelCase)."""
    if not isinstance(datos, dict):
        return omision
    for k, v in datos.items():
        if k.lower() == nombre.lower():
            return v
    return omision


def duracion(segundos):
    segundos = abs(int(segundos))
    if segundos < 120:
        return f"{segundos} s"
    if segundos < 7200:
        return f"{segundos // 60} min"
    if segundos < 172800:
        return f"{segundos // 3600} h"
    return f"{segundos // 86400} días"


def donde(gpio):
    pcb, cable = PCB.get(gpio, ("?", "?"))
    return f"GPIO{gpio} · pin físico {FISICO.get(gpio, '?')} · {pcb} · cable {cable}"


# =============================================================================
#  Destino: Azure o el backend de la laptop
# =============================================================================
def tipo_destino(api):
    api = (api or "").strip().lower()
    if not api or "xxxxxx" in api:
        return None
    host = urlsplit(api).hostname or ""
    if host in ("127.0.0.1", "localhost") or host.startswith(("192.168.", "10.", "172.")):
        return "local"
    return "azure"


def partes_iothub(cadena):
    return dict(p.split("=", 1) for p in (cadena or "").split(";") if "=" in p)


def _toml(valor):
    return '"' + str(valor).replace("\\", "\\\\").replace('"', '\\"') + '"'


def leer_nube_actual():
    try:
        with open(CONFIG, "rb") as f:
            return tomllib.load(f).get("nube", {})
    except (OSError, tomllib.TOMLDecodeError):
        return {}


def escribir_nube(api, clave, iothub):
    """Cambia solo las 3 líneas de [nube] en config.toml (con respaldo y validación)."""
    if not os.path.exists(CONFIG):
        shutil.copy(os.path.join(CARPETA, "config.ejemplo.toml"), CONFIG)
    respaldo = CONFIG + ".respaldo"
    if not os.path.exists(respaldo):
        shutil.copy(CONFIG, respaldo)
    with open(CONFIG, encoding="utf-8") as f:
        original = texto = f.read()
    for clave_toml, valor in (("api", api), ("clave_dispositivo", clave), ("iothub_conexion", iothub)):
        linea = f"{clave_toml} = {_toml(valor)}"
        patron = re.compile(rf"^{clave_toml}\s*=.*$", re.M)
        if patron.search(texto):
            texto = patron.sub(lambda _m: linea, texto, count=1)
        elif re.search(r"^\[nube\]\s*$", texto, re.M):
            texto = re.sub(r"^\[nube\]\s*$", lambda m: m.group(0) + "\n" + linea, texto, count=1, flags=re.M)
        else:
            texto += f"\n[nube]\n{linea}\n"
    with open(CONFIG, "w", encoding="utf-8") as f:
        f.write(texto)
    try:
        cargar_config(CONFIG)
    except Exception as e:
        with open(CONFIG, "w", encoding="utf-8") as f:
            f.write(original)
        raise RuntimeError(f"config.toml quedó inválido y se regresó como estaba: {e}")


def guardar_azure(api, clave, iothub):
    os.makedirs(DATOS, exist_ok=True)
    with open(AZURE_GUARDADO, "w", encoding="utf-8") as f:
        f.write("# Datos de Azure de esta Raspberry (de bash Azure/datos_raspberry.sh). Son claves: no subir.\n")
        f.write(f"[nube]\napi = {_toml(api)}\nclave_dispositivo = {_toml(clave)}\niothub_conexion = {_toml(iothub)}\n")
    os.chmod(AZURE_GUARDADO, 0o600)


def leer_azure_guardado():
    try:
        with open(AZURE_GUARDADO, "rb") as f:
            n = tomllib.load(f).get("nube", {})
        if tipo_destino(n.get("api")) == "azure" and n.get("clave_dispositivo"):
            return n
    except (OSError, tomllib.TOMLDecodeError):
        pass
    return None


def pegar_datos_azure():
    print(f"""
{NEGRITA}Falta conectar esta Raspberry con Azure (se hace 1 sola vez).{FIN}
  1. En el portal de Azure abran Cloud Shell (Bash) y corran:   {NEGRITA}bash Azure/datos_raspberry.sh{FIN}
  2. Copien las 3 líneas que imprime (api = ..., clave_dispositivo = ..., iothub_conexion = ...)
  3. Péguenlas aquí (clic derecho pega en la terminal de Windows) y presionen Enter otra vez.
     Enter sin pegar nada = cancelar.
""")
    datos = {}
    patron = re.compile(r'^\s*(api|clave_dispositivo|iothub_conexion)\s*=\s*"?([^"]*)"?\s*$')
    while True:
        try:
            linea = input("   > ")
        except EOFError:
            break
        m = patron.match(linea)
        if m:
            datos[m.group(1)] = m.group(2).strip()
        elif not linea.strip() and (not datos or ("api" in datos and "clave_dispositivo" in datos)):
            break
        elif linea.strip():
            print("     (esa línea no es api, clave_dispositivo ni iothub_conexion; se ignora)")
        if len(datos) == 3:
            break
    if tipo_destino(datos.get("api")) != "azure" or not datos.get("clave_dispositivo"):
        print("   Cancelado: faltan api o clave_dispositivo.")
        return None
    if datos.get("iothub_conexion") and "HostName=" not in datos["iothub_conexion"]:
        print("   ⚠ iothub_conexion no parece válida (debe empezar con HostName=...); se deja vacía.")
        datos["iothub_conexion"] = ""
    datos.setdefault("iothub_conexion", "")
    datos["api"] = datos["api"].rstrip("/")
    return datos


def configurar_destino(destino, cambiar_datos=False):
    """Deja config.toml apuntando a Azure o a la laptop. Regresa True si quedó listo."""
    actual = leer_nube_actual()
    # si alguien pegó los datos de Azure a mano en config.toml, se guardan para no perderlos al cambiar a local
    if tipo_destino(actual.get("api")) == "azure" and actual.get("clave_dispositivo") \
            and "PEGAR" not in actual.get("clave_dispositivo", "") and not leer_azure_guardado():
        guardar_azure(actual["api"], actual["clave_dispositivo"], actual.get("iothub_conexion", ""))
    if destino == "local":
        escribir_nube(LOCAL_API, LOCAL_CLAVE, "")
        print(f"config.toml -> backend de la laptop ({LOCAL_API}, por el túnel de ssh)")
        return True
    datos = None if cambiar_datos else leer_azure_guardado()
    if not datos:
        if not INTERACTIVO:
            print("✘ Faltan los datos de Azure: corran  python3 prueba_final.py --destino azure  en la terminal")
            return False
        datos = pegar_datos_azure()
        if not datos:
            return False
        guardar_azure(datos["api"], datos["clave_dispositivo"], datos["iothub_conexion"])
    escribir_nube(datos["api"], datos["clave_dispositivo"], datos.get("iothub_conexion", ""))
    print(f"config.toml -> Azure ({datos['api']})" + (" + IoT Hub" if datos.get("iothub_conexion") else ""))
    return True


# =============================================================================
#  HTTP (usa el proxy de la variable https_proxy si existe: internet por la laptop)
# =============================================================================
class Respuesta:
    def __init__(self, estado, datos, encabezados, segundos):
        self.estado, self.datos, self.encabezados, self.segundos = estado, datos, encabezados, segundos

    @property
    def mensaje(self):
        return campo(self.datos, "mensaje") or campo(self.datos, "title") or \
            (self.datos[:160] if isinstance(self.datos, str) else "")


class Api:
    def __init__(self, base, clave, device_id):
        self.base = base.rstrip("/")
        self.clave = clave
        self.device_id = device_id
        self.token = None

    def pedir(self, metodo, ruta, cuerpo=None, clave=True, token=False, contenido="application/json", timeout=30):
        datos = cuerpo if isinstance(cuerpo, (bytes, type(None))) else json.dumps(cuerpo).encode("utf-8")
        encabezados = {"Content-Type": contenido, "Accept": "application/json", "User-Agent": "CruceSmart-prueba"}
        if clave:
            encabezados["X-Device-Key"] = self.clave
        if token and self.token:
            encabezados["Authorization"] = "Bearer " + self.token
        url = ruta if ruta.startswith("http") else self.base + ruta
        req = urllib.request.Request(url, data=datos, method=metodo, headers=encabezados)
        inicio = time.time()
        try:
            with urllib.request.urlopen(req, timeout=timeout) as r:
                estado, cuerpo_r, enc = r.status, r.read(), r.headers
        except urllib.error.HTTPError as e:
            estado, cuerpo_r, enc = e.code, e.read(), e.headers
        texto = cuerpo_r.decode("utf-8", "replace")
        try:
            valor = json.loads(texto) if texto.strip() else None
        except ValueError:
            valor = texto
        return Respuesta(estado, valor, enc, time.time() - inicio)

    def subir_captura(self, imagen):
        limite = "----crucesmart" + uuid.uuid4().hex
        tipo = "image/png" if imagen[:4] == b"\x89PNG" else "image/jpeg"
        nombre = "prueba.png" if tipo == "image/png" else "captura.jpg"
        cuerpo = (f"--{limite}\r\nContent-Disposition: form-data; name=\"foto\"; filename=\"{nombre}\"\r\n"
                  f"Content-Type: {tipo}\r\n\r\n").encode() + imagen + f"\r\n--{limite}--\r\n".encode()
        return self.pedir("POST", f"/Dispositivos/{self.device_id}/captura", cuerpo,
                          contenido=f"multipart/form-data; boundary={limite}", timeout=60)


def explicar_error(e, destino):
    """Convierte un error de red en (texto, ayuda) entendibles."""
    razon = getattr(e, "reason", e)
    texto = str(razon)
    if isinstance(razon, ssl.SSLCertVerificationError) or "CERTIFICATE_VERIFY_FAILED" in texto:
        if "not yet valid" in texto or "expired" in texto:
            return ("El certificado de Azure parece inválido porque la HORA de la Raspberry está mal",
                    ["6_PRUEBA_FINAL.bat ajusta la hora solo (pide la contraseña de la Raspberry)",
                     'o a mano:  sudo date -u -s "AAAA-MM-DD HH:MM:SS"  (hora UTC)'])
        return f"Error de certificado: {texto}", None
    if isinstance(razon, socket.gaierror) or "Name or service not known" in texto or "Temporary failure" in texto:
        return ("La Raspberry no tiene internet (no puede resolver el nombre del servidor)",
                ["Conéctenla con 6_PRUEBA_FINAL.bat: le da internet por el cable de la laptop",
                 "o conéctenla a un Wi-Fi / hotspot del celular:  sudo nmtui"])
    if isinstance(razon, ConnectionRefusedError) or "Connection refused" in texto:
        if destino == "local":
            return ("El backend de la laptop no responde",
                    ["En la laptop abran 1_INICIAR_BACKEND.bat y esperen a que diga 'Now listening'",
                     "La ventana de ssh debe abrirse con 6_PRUEBA_FINAL.bat o 4_CONECTAR (crean el túnel al puerto 5116)"])
        return ("Conexión rechazada (¿se cerró la ventana de ssh que da internet por la laptop?)",
                "Vuelvan a abrir 6_PRUEBA_FINAL.bat")
    if isinstance(razon, (socket.timeout, TimeoutError)) or "timed out" in texto:
        if destino == "azure":
            return ("Azure no respondió a tiempo",
                    ["¿Prendieron Azure? En Cloud Shell:  bash Azure/prender.sh  (y esperen 1-2 min)",
                     "Revisen el estado con:  bash Azure/estado.sh"])
        return "El servidor no respondió a tiempo", "Revisen que el backend de la laptop esté corriendo"
    if "Tunnel connection failed" in texto or "502" in texto:
        return ("La laptop no pudo llegar al servidor por internet",
                ["¿La laptop tiene internet? Abran cualquier página en el navegador",
                 "Si la red de la escuela bloquea Azure, usen el hotspot del celular en la laptop"])
    return f"Error de conexión: {texto}", None


def fallo_http(inf, que, r, destino):
    """Explica un código HTTP inesperado."""
    ayuda = []
    if r.estado in (401, 403) and isinstance(r.datos, str) and ("stopped" in r.datos.lower() or "disabled" in r.datos.lower()):
        ayuda = ["El App Service está detenido. En Cloud Shell:  bash Azure/prender.sh"]
    elif r.estado == 401:
        ayuda = ["La clave del dispositivo no coincide con la del servidor",
                 "Local: debe ser dev-device-key-cambiar.  Azure: python3 prueba_final.py --destino azure --cambiar-datos"]
    elif r.estado == 503:
        ayuda = ["El servicio está apagado o arrancando. En Cloud Shell:  bash Azure/prender.sh  y esperen 1-2 min"] \
            if destino == "azure" else ["Reinicien 1_INICIAR_BACKEND.bat"]
    elif r.estado >= 500:
        ayuda = ["Error dentro del servidor: revisen la ventana del backend (local) o  bash Azure/estado.sh  (Azure)"]
    inf.mal(f"{que}: el servidor respondió {r.estado} {r.mensaje}".strip(), ayuda)


def hora_de(encabezados):
    try:
        return parsedate_to_datetime(encabezados.get("Date"))
    except Exception:
        return None


def hora_servidor(cfg):
    """Fecha UTC (encabezado Date) del backend local por el túnel, o de Azure por el puerto 80.
    No usa HTTPS a propósito: con la hora mal, el certificado de Azure no pasaría."""
    try:
        con = http.client.HTTPConnection("127.0.0.1", 5116, timeout=4)
        con.request("HEAD", "/salud")
        fecha = con.getresponse().getheader("Date")
        con.close()
        if fecha:
            return fecha
    except OSError:
        pass
    api = (cfg or {}).get("nube", {}).get("api", "") if cfg else ""
    host = urlsplit(api).hostname if tipo_destino(api) == "azure" else None
    for candidato in [h for h in (host, "www.microsoft.com") if h]:
        try:
            proxy = os.environ.get("http_proxy") or os.environ.get("https_proxy")
            if proxy:
                p = urlsplit(proxy)
                con = http.client.HTTPConnection(p.hostname, p.port or 8888, timeout=20)
                con.set_tunnel(candidato, 80)
            else:
                con = http.client.HTTPConnection(candidato, 80, timeout=10)
            con.request("HEAD", "/")
            fecha = con.getresponse().getheader("Date")
            con.close()
            if fecha:
                return fecha
        except OSError:
            continue
    return None


def imagen_de_prueba():
    """Imagen para probar la subida cuando la cámara no se pudo usar (PNG sin librerías)."""
    try:
        from PIL import Image, ImageDraw
        import io
        img = Image.new("RGB", (640, 480), (40, 60, 90))
        d = ImageDraw.Draw(img)
        d.rectangle([0, 200, 640, 280], fill=(70, 70, 70))
        d.rectangle([280, 0, 360, 480], fill=(70, 70, 70))
        d.text((20, 20), "CruceSmart - IMAGEN DE PRUEBA", fill=(255, 255, 255))
        d.text((20, 40), "La camara no se pudo usar en la prueba final", fill=(255, 220, 120))
        d.text((20, 455), datetime.now().strftime("%Y-%m-%d %H:%M:%S"), fill=(255, 255, 255))
        salida = io.BytesIO()
        img.save(salida, "JPEG", quality=80)
        return salida.getvalue()
    except Exception:
        ancho, alto = 160, 120
        filas = b"".join(b"\x00" + bytes((40, 60, 90)) * ancho for _ in range(alto))

        def bloque(tipo, datos):
            return struct.pack(">I", len(datos)) + tipo + datos + struct.pack(">I", zlib.crc32(tipo + datos) & 0xFFFFFFFF)
        return (b"\x89PNG\r\n\x1a\n" + bloque(b"IHDR", struct.pack(">IIBBBBB", ancho, alto, 8, 2, 0, 0, 0))
                + bloque(b"IDAT", zlib.compress(filas, 9)) + bloque(b"IEND", b""))


# =============================================================================
#  1. Configuración
# =============================================================================
def seccion_config(inf):
    inf.titulo(1, "Configuración")
    if not os.path.exists(CONFIG):
        inf.aviso("No existe config.toml: se usan los valores de fábrica",
                  "cp config.ejemplo.toml config.toml   (6_PRUEBA_FINAL.bat lo crea solo)")
    try:
        cfg = cargar_config(CONFIG)
    except tomllib.TOMLDecodeError as e:
        inf.mal(f"config.toml tiene un error de escritura: {e}",
                ["Ábranlo con  nano config.toml  y revisen comillas y corchetes en esa línea",
                 "o regresen al respaldo:  cp config.toml.respaldo config.toml"])
        return None, None
    except ValueError as e:
        inf.mal(f"Pines mal configurados: {e}", "Corrijan [pines] en config.toml (ver Docs/RASPBERRY.md)")
        return None, None
    activos = carriles_activos(cfg)
    inf.ok(f"config.toml leído · dispositivo {cfg['dispositivo']['id']} · calles: "
           + ", ".join(f"{i} = {CARRILES[c]}" for i, c in enumerate(activos, 1)))
    inf.ok("Pines sin choques (cada GPIO tiene un solo uso y existe en la Raspberry)")

    n = cfg["nube"]
    destino = tipo_destino(n.get("api"))
    if destino is None:
        inf.mal("[nube] api está vacía: la Raspberry no sabe a qué servidor mandar los datos",
                ["Para Azure:  python3 prueba_final.py --destino azure",
                 "Para el backend de la laptop:  python3 prueba_final.py --destino local"])
    else:
        inf.ok(f"Destino: {'AZURE' if destino == 'azure' else 'BACKEND DE LA LAPTOP (túnel ssh)'} · {n['api']}")
    clave = n.get("clave_dispositivo") or ""
    if not clave or "PEGAR" in clave:
        inf.mal("Falta clave_dispositivo en [nube]", "python3 prueba_final.py --destino azure   (o --destino local)")
    iot = n.get("iothub_conexion") or ""
    if iot:
        partes = partes_iothub(iot)
        if not partes.get("HostName") or not partes.get("SharedAccessKey"):
            inf.mal("iothub_conexion no es válida (debe traer HostName, DeviceId y SharedAccessKey)",
                    "python3 prueba_final.py --destino azure --cambiar-datos")
        elif partes.get("DeviceId") != cfg["dispositivo"]["id"]:
            inf.mal(f"iothub_conexion es del dispositivo '{partes.get('DeviceId')}' pero [dispositivo] id = "
                    f"'{cfg['dispositivo']['id']}'", "Deben ser iguales: raspberry-cruce-01")
        else:
            inf.ok(f"IoT Hub configurado: {partes['HostName']} · "
                   f"{'websockets (puerto 443)' if n.get('iothub_websockets', True) else 'MQTT (puerto 8883)'}")
        if destino == "local":
            inf.aviso("Con el backend de la laptop, IoT Hub mandaría la telemetría a Azure y no a la laptop",
                      "python3 prueba_final.py --destino local   (deja iothub_conexion vacía)")
    elif destino == "azure":
        inf.aviso("Sin iothub_conexion: todo irá por HTTP (funciona, pero la arquitectura pide IoT Hub)",
                  "python3 prueba_final.py --destino azure --cambiar-datos   (peguen también iothub_conexion)")
    return cfg, destino


# =============================================================================
#  2. Raspberry
# =============================================================================
def _correr(comando, timeout=10):
    try:
        r = subprocess.run(comando, capture_output=True, text=True, timeout=timeout)
        return r.returncode, (r.stdout or "") + (r.stderr or "")
    except (OSError, subprocess.TimeoutExpired) as e:
        return None, str(e)


def cruce_corriendo():
    """Texto con lo que está ocupando GPIO/cámara (servicio o ventana de 4_CONECTAR), o ''."""
    quien = []
    codigo, salida = _correr(["systemctl", "is-active", "cruce"], 5)
    if codigo == 0 and salida.strip() == "active":
        quien.append("servicio 'cruce'")
    codigo, salida = _correr(["pgrep", "-af", r"cruce(_simple)?\.py"], 5)
    for linea in (salida or "").splitlines():
        partes = linea.split(None, 1)
        if len(partes) == 2 and partes[0].isdigit() and int(partes[0]) != os.getpid() and "python" in partes[1] \
                and "prueba_final" not in partes[1]:
            quien.append(f"proceso {partes[0]} ({partes[1][:60]})")
    return ", ".join(quien)


def estado_alimentacion():
    codigo, salida = _correr(["vcgencmd", "get_throttled"], 5)
    m = re.search(r"0x([0-9a-fA-F]+)", salida or "")
    if codigo == 0 and m:
        return int(m.group(1), 16)
    try:
        with open("/sys/devices/platform/soc/soc:firmware/get_throttled") as f:
            return int(f.read().strip(), 16)
    except (OSError, ValueError):
        return None


def version_de(modulo):
    try:
        m = __import__(modulo, fromlist=["x"])
        return str(getattr(m, "__version__", "") or getattr(m, "VERSION", "") or "instalada")
    except Exception:
        return None


def seccion_raspberry(inf, cfg):
    inf.titulo(2, "Raspberry")
    try:
        with open("/proc/device-tree/model") as f:
            modelo = f.read().strip("\x00\n ")
    except OSError:
        modelo = "equipo que no es Raspberry"
    venv = "venv" if sys.prefix != getattr(sys, "base_prefix", sys.prefix) else "Python del sistema"
    inf.info(f"{modelo} · Python {sys.version.split()[0]} ({venv}) · {socket.gethostname()}")

    ocupado = cruce_corriendo()
    if ocupado:
        inf.mal(f"El programa del cruce está corriendo ({ocupado}) y ocupa los GPIO y la cámara",
                ["Cierren la ventana 'Raspberry conectada' (4_CONECTAR) en la laptop",
                 "y si es el servicio:  sudo systemctl stop cruce   (6_PRUEBA_FINAL.bat lo hace solo)"])
    else:
        inf.ok("El cruce no está corriendo: GPIO y cámara libres para la prueba")

    t = estado_alimentacion()
    ayuda_fuente = ["Usen la fuente oficial (Pi 4: 5 V 3 A · Pi 5: 5 V 5 A) y un cable USB-C corto y grueso",
                    "No alimenten motores ni muchos LEDs desde la Raspberry; con bajo voltaje se reinicia sola "
                    "y se cae la conexión por ssh"]
    if t is None:
        inf.saltar("No se pudo leer el estado de la alimentación (vcgencmd)")
    elif t & 0x1:
        inf.mal("BAJO VOLTAJE en este momento: la fuente no da suficiente corriente", ayuda_fuente)
    elif t & 0x10000:
        inf.aviso("Hubo bajo voltaje desde que se prendió (ahora está bien)", ayuda_fuente)
    else:
        inf.ok("Alimentación estable (nunca bajó el voltaje desde que se prendió)")
    if t and (t & 0x4 or t & 0x8):
        inf.aviso("La Raspberry se está calentando y bajó su velocidad", "Revisen que el ventilador gire")

    try:
        with open("/sys/class/thermal/thermal_zone0/temp") as f:
            temp = int(f.read()) / 1000
        (inf.aviso if temp >= 80 else inf.ok)(f"Temperatura {temp:.0f} °C" + (" (muy alta)" if temp >= 80 else ""))
    except (OSError, ValueError):
        pass

    usa_camara = cfg["camara"]["tipo"] != "ninguna"
    librerias = [("gpiozero", "GPIO", True, "sudo apt install python3-gpiozero"),
                 ("numpy", "cálculo de la cámara", usa_camara, "sudo apt install python3-numpy"),
                 ("PIL", "fotos sin OpenCV", usa_camara, "sudo apt install python3-pil"),
                 ("picamera2", "cámara oficial", cfg["camara"]["tipo"] == "picamera", "sudo apt install python3-picamera2"),
                 ("cv2", "OpenCV, opcional: la cámara oficial ya no lo necesita", False, ""),
                 ("azure.iot.device", "IoT Hub", bool(cfg["nube"].get("iothub_conexion")), "")]
    faltan_obligatorias = False
    for modulo, para, obligatoria, como in librerias:
        version = version_de(modulo)
        if version:
            inf.ok(f"{modulo} {version if version != 'instalada' else ''}".strip() + f"  ({para})")
        elif obligatoria:
            faltan_obligatorias = True
            if modulo == "azure.iot.device":
                inf.mal("Falta la librería de IoT Hub (azure-iot-device)",
                        "Se instala sola en el paso de la nube si hay internet (o:  bash instalar.sh)")
            else:
                inf.mal(f"Falta {modulo} ({para})", como + "   (necesita internet)")
        else:
            inf.saltar(f"{modulo} no está instalada ({para})")

    try:
        import grp
        grupos = {grp.getgrgid(g).gr_name for g in os.getgroups()}
        for grupo, para in (("gpio", "los GPIO pueden fallar"), ("video", "la cámara puede fallar")):
            if grupo not in grupos:
                inf.aviso(f"El usuario no está en el grupo '{grupo}': {para}",
                          f"sudo usermod -aG {grupo} $USER   y vuelvan a entrar por ssh")
    except Exception:
        pass
    libre = shutil.disk_usage(CARPETA).free / 1e9
    if libre < 0.5:
        inf.aviso(f"Queda poco espacio en la memoria: {libre:.1f} GB", "Borren fotos o archivos viejos")
    return ocupado, faltan_obligatorias


# =============================================================================
#  3. Cámara
# =============================================================================
def seccion_camara(inf, cfg, ocupado):
    inf.titulo(3, "Cámara")
    resultado = {"jpg": None, "densidades": {}}
    tipo = cfg["camara"]["tipo"]
    if tipo == "ninguna":
        inf.saltar('[camara] tipo = "ninguna": no se prueba')
        return resultado
    if ocupado:
        inf.saltar("Se salta: el cruce está usando la cámara")
        return resultado

    if tipo == "picamera":
        herramienta = shutil.which("rpicam-hello") or shutil.which("libcamera-hello")
        if herramienta:
            _, salida = _correr([herramienta, "--list-cameras"], 25)
            sensores = re.findall(r"^\s*\d+\s*:\s*(\w+)", salida or "", re.M)
            if sensores:
                nombre = CAMARAS.get(sensores[0].lower(), "cámara")
                inf.ok(f"La Raspberry detecta la cámara: {sensores[0]} ({nombre})")
            else:
                inf.mal("La Raspberry NO detecta la cámara",
                        ["Apaguen la Raspberry antes de conectar o quitar la cámara",
                         "Cable plano bien metido y con el seguro cerrado; los contactos dorados hacia el lado "
                         "correcto (Pi 4: hacia el conector HDMI · Pi 5: cable de 22 a 15 pines, contactos hacia el centro)",
                         "Prueben en la Raspberry:  rpicam-hello --list-cameras"])
                return resultado

    import vision
    motor = vision.motor()
    if not motor:
        inf.mal("No se puede procesar la cámara: " + vision.que_falta())
        return resultado
    inf.ok("Procesamiento de imagen: " + ("OpenCV" if motor == "opencv" else "numpy + PIL (no necesita OpenCV)"))

    try:
        cam = vision.Camara(cfg)
    except Exception as e:
        texto = str(e)
        ayuda = ["Otro programa está usando la cámara: cierren el cruce (4_CONECTAR) o  sudo systemctl stop cruce"] \
            if "busy" in texto.lower() or "acquire" in texto.lower() else \
            ["Revisen el cable plano y prueben:  rpicam-hello --list-cameras"]
        inf.mal(f"No se pudo abrir la cámara: {texto[:160]}", ayuda)
        return resultado

    try:
        fotos = []
        for _ in range(6):
            img = cam.leer()
            if img is not None:
                fotos.append(img)
            time.sleep(0.25)
        if not fotos:
            inf.mal("La cámara abre pero no entrega imágenes", "Reinicien la Raspberry y prueben otra vez")
            return resultado
        img = fotos[-1]
        alto, ancho = img.shape[:2]
        brillo, contraste = float(img.mean()), float(img.std())
        inf.ok(f"{len(fotos)} fotos de {ancho}x{alto} · brillo {brillo:.0f}/255 · contraste {contraste:.0f}")
        if brillo < 25:
            inf.aviso("La imagen sale casi NEGRA", ["¿Quitaron la tapa o la película protectora del lente?",
                                                     "¿Hay luz sobre la maqueta?"])
        elif brillo > 235:
            inf.aviso("La imagen sale casi BLANCA (sobreexpuesta)", "Eviten una lámpara apuntando directo a la cámara")
        if contraste < 6:
            inf.aviso("La imagen casi no tiene detalle", "Lente tapado o muy desenfocado")

        est = vision.EstimadorDensidad(cfg)
        preparada = est._preparar(img)
        tiene_ref = est.referencia is not None and est.referencia.shape == preparada.shape
        if tiene_ref:
            inf.ok("Hay foto de referencia del cruce vacío (calibración)")
        else:
            inf.info("Falta la foto de referencia del cruce VACÍO (sin ella la densidad no es confiable)")
            if preguntar("¿El cruce está VACÍO ahora (sin autitos ni manos) para tomar la referencia?") == "s":
                est.guardar_referencia(cam.leer())
                inf.ok(f"Referencia del cruce vacío guardada en datos/{os.path.basename(vision.REFERENCIA)}")
                tiene_ref = True
            else:
                inf.aviso("Sin foto de referencia del cruce vacío: la densidad de la cámara no es confiable",
                          "Con el cruce vacío corran:  python3 probar_hardware.py calibrar")

        if tiene_ref:
            img = cam.leer()
            base = est.calcular(img)
            inf.info("Densidad ahora: " + "   ".join(f"{CARRILES[c]} {d}%" for c, d in sorted(base.items())))
            final = dict(base)
            for numero, carril in enumerate(sorted(est.zonas), 1):
                nombre = CARRILES[carril]
                if not esperar_enter(f"Pongan 2 o 3 autitos en la fila de la calle {numero} ({nombre}) frente a la cámara"):
                    inf.saltar(f"Densidad de la calle {numero} ({nombre}): saltada")
                    continue
                time.sleep(0.5)
                img = cam.leer()
                ahora = est.calcular(img)
                final = ahora
                cambio = ahora[carril] - base[carril]
                if cambio >= 15:
                    inf.ok(f"La cámara ve los autos de la calle {numero} ({nombre}): {base[carril]}% → {ahora[carril]}%")
                else:
                    inf.aviso(f"La densidad de la calle {numero} ({nombre}) casi no cambió: "
                              f"{base[carril]}% → {ahora[carril]}%",
                              ["Abran datos/prueba_camara.jpg: el rectángulo de esa calle debe cubrir donde "
                               "pusieron los autos; si no, ajusten [camara.zonas] en config.toml",
                               "Si el rectángulo sí los cubre, suban 'escala' o bajen 'umbral_diferencia'"])
                otros = [c for c in ahora if c != carril and ahora[c] - base[c] >= 25]
                if otros:
                    inf.aviso(f"Al poner autos en la calle {numero} también subió "
                              + ", ".join(CARRILES[c] for c in otros), "Las zonas se enciman: ajusten [camara.zonas]")
                esperar_enter("Quiten los autitos")
            resultado["densidades"] = final
        jpg = est.anotar(img, resultado["densidades"], "PRUEBA FINAL")
        if jpg:
            os.makedirs(DATOS, exist_ok=True)
            with open(os.path.join(DATOS, "prueba_camara.jpg"), "wb") as f:
                f.write(jpg)
            resultado["jpg"] = jpg
            inf.ok(f"Foto con las zonas dibujadas guardada en datos/prueba_camara.jpg ({len(jpg) // 1024} KB)")
    finally:
        cam.cerrar()
    return resultado


# =============================================================================
#  4. Nube
# =============================================================================
def instalar_iot(inf):
    """Instala azure-iot-device en un venv (con internet propio o el de la laptop)."""
    if preguntar("¿Instalar ahora la librería de IoT Hub (unos 10 MB, tarda 1-2 min)?") != "s":
        return False
    venv = os.path.join(CARPETA, "venv")
    python_venv = os.path.join(venv, "bin", "python")
    if not os.path.exists(python_venv):
        print("   Creando el entorno venv (con las librerías del sistema)...", flush=True)
        r = subprocess.run([sys.executable, "-m", "venv", "--system-site-packages", venv])
        if r.returncode != 0:
            inf.mal("No se pudo crear el venv", "sudo apt install python3-venv")
            return False
    print("   Instalando azure-iot-device...", flush=True)
    r = subprocess.run([python_venv, "-m", "pip", "install", "-q", "--disable-pip-version-check",
                        "-r", os.path.join(CARPETA, "requirements.txt")])
    if r.returncode != 0:
        inf.mal("No se pudo instalar azure-iot-device", "Revisen el internet y prueben:  bash instalar.sh")
        return False
    # que esta misma prueba pueda usarla sin reiniciar
    import glob
    import site
    for carpeta in glob.glob(os.path.join(venv, "lib", "python3*", "site-packages")):
        site.addsitedir(carpeta)
    inf.ok("azure-iot-device instalada en venv/ (cruce.py la usará desde ahí)")
    return True


def conectar_iot(cadena, websockets, al_mensaje, timeout=45):
    from nube import ClienteIoTHub
    cliente = ClienteIoTHub(cadena, websockets, al_mensaje)
    error = []
    hilo = threading.Thread(target=lambda: _intentar(cliente.conectar, error), daemon=True)
    hilo.start()
    hilo.join(timeout)
    if hilo.is_alive():
        raise TimeoutError(f"IoT Hub no respondió en {timeout} s")
    if error:
        raise error[0]
    return cliente


def _intentar(funcion, errores):
    try:
        funcion()
    except Exception as e:
        errores.append(e)


def seccion_nube(inf, cfg, destino, foto):
    inf.titulo(4, "Nube (" + ("Azure" if destino == "azure" else "backend de la laptop") + ")")
    ctx = {"ok": False, "api": None, "iot": None, "c2d": queue.Queue(), "salud": None}
    n = cfg["nube"]
    if not destino or not n.get("clave_dispositivo"):
        inf.mal("No se puede probar la nube: falta [nube] en config.toml (ver la sección 1)")
        return ctx
    api = Api(n["api"], n["clave_dispositivo"], cfg["dispositivo"]["id"])
    ctx["api"] = api

    if destino == "azure":
        if os.environ.get("https_proxy"):
            import puente_internet
            ok, detalle = puente_internet.probar(urlsplit(api.base).hostname, 443, proxy=os.environ["https_proxy"])
            if ok:
                inf.ok(f"Internet por el cable de la laptop ({detalle})")
            else:
                inf.mal(f"No hay internet por la laptop: {detalle}",
                        ["¿La laptop tiene internet? Abran cualquier página en su navegador",
                         "Abran la prueba con 6_PRUEBA_FINAL.bat (crea el túnel ssh -R 1080)"])
                return ctx
        else:
            try:
                socket.getaddrinfo(urlsplit(api.base).hostname, 443)
                inf.ok("La Raspberry tiene internet propio (Wi-Fi o red)")
            except socket.gaierror:
                inf.mal("La Raspberry no tiene internet",
                        ["Corran la prueba con 6_PRUEBA_FINAL.bat: le da internet por el cable de la laptop",
                         "o conéctenla a un Wi-Fi / hotspot del celular:  sudo nmtui"])
                return ctx

    print(f"   Consultando {api.base}/salud" + (" (si Azure estaba dormido tarda hasta 1 min)..." if destino == "azure" else "..."),
          flush=True)
    try:
        r = api.pedir("GET", "/salud", clave=False, timeout=110)
    except Exception as e:
        texto, ayuda = explicar_error(e, destino)
        inf.mal(texto, ayuda)
        return ctx
    if r.estado != 200 or not isinstance(r.datos, dict):
        fallo_http(inf, "La API no responde bien en /salud", r, destino)
        return ctx
    salud = ctx["salud"] = r.datos
    inf.ok(f"API en línea: {campo(salud, 'servicio', '?')} v{campo(salud, 'version', '?')} "
           f"(respondió en {r.segundos:.1f} s)")
    base_datos = campo(salud, "baseDatos")
    if base_datos == "ok":
        inf.ok("Base de datos conectada")
    else:
        inf.mal(f"La base de datos no responde ({base_datos})",
                ["Azure SQL gratis se duerme: esperen 1 min y repitan la prueba",
                 "Revisen que esté prendida:  bash Azure/estado.sh  /  bash Azure/prender.sh"]
                if destino == "azure" else "Revisen la ventana del backend (1_INICIAR_BACKEND.bat)")
    conexiones = campo(salud, "conexiones") or {}
    for nombre in ("colas", "comandos", "fotos", "vision", "notificaciones"):
        if campo(conexiones, nombre):
            inf.info(f"{nombre:<15}{campo(conexiones, nombre)}")
    if destino == "azure" and "memoria" in str(campo(conexiones, "colas", "")):
        inf.aviso("En Azure las colas están 'en memoria': falta conectar Service Bus",
                  "Vuelvan a publicar con:  SOLO_CODIGO=1 bash Azure/crear_todo.sh")
    if campo(salud, "iotHubUltimoError"):
        inf.aviso(f"El último envío a IoT Hub del servidor falló: {str(campo(salud, 'iotHubUltimoError'))[:150]}")

    servidor = hora_de(r.encabezados)
    if servidor:
        diferencia = (datetime.now(timezone.utc) - servidor).total_seconds()
        if abs(diferencia) > 120:
            inf.mal(f"La hora de la Raspberry está mal por {duracion(diferencia)} "
                    f"({'adelantada' if diferencia > 0 else 'atrasada'}): el servidor ignora sus datos",
                    ["6_PRUEBA_FINAL.bat la ajusta sola (pide la contraseña de la Raspberry)",
                     f'o a mano:  sudo date -u -s "{r.encabezados.get("Date")}"'])
        elif abs(diferencia) > 15:
            inf.aviso(f"La hora de la Raspberry difiere {duracion(diferencia)} del servidor")
        else:
            inf.ok(f"Hora correcta (diferencia de {abs(diferencia):.0f} s con el servidor)")

    r = api.pedir("POST", f"/Dispositivos/{api.device_id}/comandos/0/confirmar", {"exito": True})
    if r.estado == 404:
        inf.ok("Clave del dispositivo aceptada por el servidor")
    elif r.estado == 401:
        fallo_http(inf, "Clave del dispositivo RECHAZADA", r, destino)
        return ctx
    elif r.estado == 503:
        inf.mal("El servidor tiene apagada la entrada de dispositivos (falta DEVICE_API_KEY en Azure)",
                "Vuelvan a publicar con:  SOLO_CODIGO=1 bash Azure/crear_todo.sh")
        return ctx
    else:
        fallo_http(inf, "Prueba de la clave del dispositivo", r, destino)

    r = api.subir_captura(foto or imagen_de_prueba())
    if r.estado == 200:
        inf.ok(("Foto de la cámara subida: ya se ve en la app (Cámara del cruce)" if foto else
                "Dispositivo registrado (se subió una imagen de prueba porque la cámara no se pudo usar)")
               + f" · {r.segundos:.1f} s")
    elif r.estado == 404:
        inf.mal(f"El servidor no conoce el dispositivo '{api.device_id}'",
                "En config.toml:  [dispositivo] id = \"raspberry-cruce-01\"  (el mismo del cruce en la base de datos)")
    else:
        fallo_http(inf, "Subir la foto", r, destino)

    r = api.pedir("POST", "/Telemetria/eventos", {"deviceId": api.device_id, "eventos": []})
    if r.estado in (200, 202):
        inf.ok("La API acepta telemetría por HTTP (respaldo de IoT Hub)")
    else:
        fallo_http(inf, "Telemetría por HTTP", r, destino)
    ctx["ok"] = True

    cadena = n.get("iothub_conexion")
    if not cadena:
        if destino != "azure":
            inf.saltar("IoT Hub no se usa con el backend de la laptop (todo va por HTTP)")
        return ctx
    if not version_de("azure.iot.device") and not instalar_iot(inf):
        inf.mal("No se puede probar IoT Hub: falta azure-iot-device", "bash instalar.sh   (con internet)")
        return ctx
    host = partes_iothub(cadena).get("HostName", "IoT Hub")
    ws = n.get("iothub_websockets", True)
    print(f"   Conectando a {host}...", flush=True)
    try:
        cliente = conectar_iot(cadena, ws, lambda texto: ctx["c2d"].put((time.time(), texto)))
        cliente.enviar({"deviceId": api.device_id, "eventos": []})
        ctx["iot"] = cliente
        por = " por la laptop" if os.environ.get("CRUCE_SOCKS") else ""
        inf.ok(f"IoT Hub: conectado ({'websockets, puerto 443' if ws else 'MQTT, puerto 8883'}{por}) y mensaje enviado")
    except Exception as e:
        texto = str(e) or e.__class__.__name__
        ayuda = ["Revisen iothub_conexion:  python3 prueba_final.py --destino azure --cambiar-datos",
                 "Si la hora de la Raspberry está mal, IoT Hub rechaza la conexión (la clave lleva la hora)"]
        if not ws:
            ayuda.append("Pongan iothub_websockets = true (puerto 443; muchas redes bloquean el 8883)")
        inf.mal(f"IoT Hub no conectó: {texto[:160]}", ayuda)
    return ctx


# =============================================================================
#  5. Maqueta (LEDs, buzzer, sensores IR y botones)
# =============================================================================
def seccion_maqueta(inf, cfg, ocupado):
    inf.titulo(5, "Maqueta: LEDs, buzzer, sensores y botones")
    if ocupado:
        inf.saltar("Se salta: el cruce está usando los GPIO (ver la sección 2)")
        return
    try:
        from gpiozero import LED, Buzzer, Button, DigitalInputDevice, Device
    except ImportError:
        inf.mal("Falta gpiozero", "sudo apt install python3-gpiozero")
        return
    p = cfg["pines"]
    alto = bool(p["leds_activo_en_alto"])
    activos = carriles_activos(cfg)
    abiertos = []

    def abrir(clase, pin, **kw):
        try:
            d = clase(pin, **kw)
        except Exception as e:
            texto = str(e)
            raise RuntimeError(f"GPIO{pin} ocupado por otro programa" if "busy" in texto.lower() else
                               f"GPIO{pin}: {texto}")
        abiertos.append(d)
        return d

    try:
        try:
            abrir(DigitalInputDevice, int(p["sensores"][CARRILES[activos[0]]][0] or 2), pull_up=True).close()
            abiertos.clear()
            inf.ok(f"GPIO listos ({Device.pin_factory.__class__.__name__.replace('Factory', '')})")
        except Exception as e:
            inf.mal(f"No se pueden usar los GPIO: {e}",
                    ["Cierren el cruce (4_CONECTAR) o  sudo systemctl stop cruce",
                     "sudo usermod -aG gpio $USER   y vuelvan a entrar"])
            return

        # ---------------- LEDs ----------------
        for numero, carril in enumerate(activos, 1):
            nombre = CARRILES[carril]
            pines = p["semaforos"].get(nombre, [0, 0, 0])
            leds = [(color, pin, abrir(LED, pin, active_high=alto)) for color, pin in zip(COLORES, pines) if pin]
            if not leds:
                inf.mal(f"El semáforo {numero} ({nombre}) no tiene pines en [pines.semaforos]")
                continue
            try:
                while True:
                    print(f"\n   Semáforo {numero} (calle {numero}, {nombre}): se prende cada luz 1 segundo...", flush=True)
                    for color, pin, led in leds:
                        led.on()
                        time.sleep(1)
                        led.off()
                    r = preguntar(f"¿Prendieron ROJO, AMARILLO y VERDE del semáforo {numero}, uno por uno? "
                                  f"(r = repetir)", "snr")
                    if r != "r":
                        break
                if r in ("s", None):
                    (inf.ok if r else inf.saltar)(f"Semáforo {numero}: rojo, amarillo y verde"
                                                  + ("" if r else " encendidos (sin confirmar: modo --rapido)"))
                    continue
                for color, pin, led in leds:
                    led.on()
                    bien = preguntar(f"Ahora debe estar prendido SOLO el {color.upper()} del semáforo {numero}. ¿Está?")
                    led.off()
                    if bien == "s":
                        inf.ok(f"Semáforo {numero} {color}")
                    else:
                        inf.mal(f"Semáforo {numero} {color} no prende ({donde(pin)})",
                                [f"Cable {PCB.get(pin, ('', 'de señal'))[1]} bien metido en el pin físico {FISICO.get(pin)} "
                                 "(fila de adentro = impares, fila de la orilla = pares)",
                                 "LED al revés: la pata LARGA va al + (lado de la resistencia)",
                                 "Resistencia de 220-330 Ω y soldaduras sin falso contacto",
                                 "Si NINGUNA luz de ese semáforo prende: revisen la tierra común (cable blanco, pin 9)"])
            finally:
                for _, _, led in leds:
                    led.off()

        peaton = p.get("peaton") or [0, 0]
        for color, pin in zip(("rojo", "verde"), peaton):
            if not pin:
                continue
            led = abrir(LED, pin, active_high=alto)
            led.on()
            bien = preguntar(f"¿Está prendido el LED {color.upper()} del PEATÓN?")
            led.off()
            if bien == "s":
                inf.ok(f"LED {color} del peatón")
            elif bien == "n":
                inf.mal(f"LED {color} del peatón no prende ({donde(pin)})",
                        ["LED al revés (pata larga al +) o cable en otra fila del conector"])
            else:
                inf.saltar(f"LED {color} del peatón encendido (sin confirmar)")

        if p.get("buzzer"):
            bz = abrir(Buzzer, p["buzzer"])
            bz.beep(0.15, 0.2, n=3, background=False)
            bien = preguntar("¿Sonó el buzzer 3 veces?")
            if bien == "s":
                inf.ok("Buzzer")
            elif bien == "n":
                inf.mal(f"El buzzer no suena ({donde(p['buzzer'])})",
                        ["Pata S (señal) al cable morado, pata − a tierra (blanco); la de en medio a 3.3 V si es módulo de 3 patas",
                         "Si es un buzzer PASIVO (sin sello negro abajo) solo hace clic: necesita uno ACTIVO"])
            else:
                inf.saltar("Buzzer sonó (sin confirmar)")
        else:
            bz = None

        # ---------------- entradas ----------------
        bajo = bool(p["sensores_activo_en_bajo"])
        entradas = []                                    # (etiqueta, gpio, dispositivo, es_boton)
        for i, carril in enumerate(activos):
            nombre = CARRILES[carril]
            llegada, paso = p["sensores"].get(nombre, [0, 0])
            for j, (tipo, pin) in enumerate((("llegada", llegada), ("paso", paso))):
                if pin:
                    etiqueta = f"IR {2 * i + j + 1} ({tipo}, calle {i + 1} {nombre})"
                    entradas.append((etiqueta, pin, abrir(DigitalInputDevice, pin, pull_up=bajo), False))
        for etiqueta, clave in (("botón peatonal", "boton_peatonal"), ("botón de modo", "boton_modo")):
            if p.get(clave):
                entradas.append((etiqueta, p[clave], abrir(Button, p[clave], pull_up=bool(p["boton_activo_en_bajo"])), True))
        if not entradas:
            inf.saltar("No hay sensores ni botones en [pines]")
            return

        def activo(d):
            return bool(d.is_active)

        esperar_enter("Quiten manos y autitos de TODOS los sensores y no toquen los botones")
        lecturas = {g: 0 for _, g, _, _ in entradas}
        for _ in range(25):
            for _, g, d, _ in entradas:
                lecturas[g] += activo(d)
            time.sleep(0.04)
        atorados = [(e, g, b) for e, g, _, b in entradas if lecturas[g] > 12]
        sensores = [x for x in entradas if not x[3]]
        sensores_atorados = [a for a in atorados if not a[2]]
        todos = len(sensores) > 1 and len(sensores_atorados) == len(sensores)
        if todos:
            inf.mal(f"Los {len(sensores)} sensores IR marcan DETECTA sin nada enfrente",
                    ["Si sus LEDs de detección están APAGADOS: la lógica está al revés, pongan "
                     "sensores_activo_en_bajo = false en config.toml",
                     "Si sus LEDs de detección están PRENDIDOS: giren el tornillito (potenciómetro) de cada sensor "
                     "hasta que se apague sin nada enfrente"])
        for etiqueta, gpio, es_boton in atorados:
            if todos and not es_boton:
                continue
            inf.mal(f"{etiqueta} marca ACTIVO sin tocarlo ({donde(gpio)})",
                    ["Botón de 4 patas: usen 2 patas en DIAGONAL; la otra pata va a tierra (blanco)",
                     "o el cable de señal está tocando tierra"] if es_boton else
                    ["Giren el tornillito (potenciómetro) del sensor hasta que su LED se apague sin nada enfrente",
                     "Si mira hacia el piso o a una superficie blanca cercana, la detecta: inclínenlo o cúbranla",
                     "TCRT5000 / HW-511: usen la salida digital (DO / S), no la analógica (AO)"])
        if not atorados:
            inf.ok(f"Los {len(sensores)} sensores IR y los botones están en reposo (nada se activa solo)")

        if not INTERACTIVO:
            inf.saltar("Detección de cada sensor y botón: se salta en modo --rapido")
            return
        print("\n   Ahora uno por uno (20 s cada uno; Ctrl+C = saltar ese):", flush=True)
        atorado = {g for _, g, _ in atorados}
        for etiqueta, gpio, dispositivo, es_boton in entradas:
            if gpio in atorado:
                continue
            accion = "Presionen el" if es_boton else "Pasen un autito (o la mano) frente al"
            print(f"   → {accion} {etiqueta} · GPIO{gpio}", flush=True)
            otros_vistos = set()
            previo = {g: activo(d) for _, g, d, _ in entradas}
            fin = time.time() + 20
            detectado = False
            try:
                while time.time() < fin:
                    for e2, g2, d2, _ in entradas:
                        valor = activo(d2)
                        if valor and not previo[g2] and g2 != gpio and g2 not in atorado:
                            otros_vistos.add(e2)
                        previo[g2] = valor
                    if previo[gpio]:
                        detectado = True
                        break
                    time.sleep(0.02)
            except KeyboardInterrupt:
                inf.saltar(f"{etiqueta}: saltado")
                continue
            if detectado:
                inf.ok(f"{etiqueta} funciona")
                if bz:
                    bz.beep(0.06, 0.1, n=1)
                limite = time.time() + 5
                while activo(dispositivo) and time.time() < limite:
                    time.sleep(0.05)
            else:
                ayuda = [f"Cable {PCB.get(gpio, ('', 'de señal'))[1]} al pin físico {FISICO.get(gpio)} "
                         f"({'fila de adentro' if FISICO.get(gpio, 0) % 2 else 'fila de la orilla'})"]
                if es_boton:
                    ayuda.append("La otra pata del botón va a TIERRA (blanco), no a 3.3 V")
                else:
                    ayuda += ["Rojo a VCC / V+, blanco a GND / G, azul a OUT / DO / S (sigan las letras impresas: "
                              "FC-51 OUT·GND·VCC · TCRT5000 VCC·GND·DO·AO · HW-511 G·V+·S)",
                              "Con corriente, el LED de encendido del sensor debe estar prendido",
                              "Si su LED de detección SÍ prende pero aquí no se ve: el cable azul está en otro pin"]
                inf.mal(f"{etiqueta} nunca se activó ({donde(gpio)})", ayuda)
            if otros_vistos:
                inf.aviso(f"Mientras se probaba {etiqueta} se activó: {', '.join(sorted(otros_vistos))}",
                          "Si fue sin querer, ignórenlo; si no, esos cables azules están cruzados")
    except RuntimeError as e:
        inf.mal(str(e), "Cierren el cruce (4_CONECTAR) o  sudo systemctl stop cruce")
    finally:
        for d in abiertos:
            try:
                d.close()
            except Exception:
                pass


# =============================================================================
#  6. App de punta a punta
# =============================================================================
def esperar(condicion, segundos, cada=2.0, aviso_cada=15, texto="esperando"):
    """Llama a condicion() hasta que regrese algo verdadero o se acabe el tiempo."""
    inicio = time.time()
    siguiente_aviso = inicio + aviso_cada
    while time.time() - inicio < segundos:
        valor = condicion()
        if valor:
            return valor
        if time.time() >= siguiente_aviso:
            print(f"   ...{texto} ({time.time() - inicio:.0f} s)", flush=True)
            siguiente_aviso += aviso_cada
        time.sleep(cada)
    return None


def seccion_app(inf, cfg, destino, ctx, densidades):
    inf.titulo(6, "App de punta a punta")
    api = ctx.get("api")
    if not ctx.get("ok") or not api:
        inf.saltar("Se salta: la nube no respondió (ver la sección 4)")
        return
    if not INTERACTIVO:
        inf.saltar("Se salta en modo --rapido (pide la cuenta de administrador)")
        return
    print("   Para comprobar que lo que manda la Raspberry LLEGA A LA APP, entren con la cuenta de")
    print("   ADMINISTRADOR de la app (la contraseña no se guarda ni se muestra).")
    try:
        correo = input(f"   {NEGRITA}Correo del administrador{FIN} [Enter = saltar esta parte]: ").strip()
    except EOFError:
        correo = ""
    if not correo:
        inf.saltar("Prueba de punta a punta saltada (sin cuenta de administrador)")
        return
    for intento in range(2):
        try:
            clave = getpass.getpass("   Contraseña (no se ve mientras escriben): ")
        except EOFError:
            clave = ""
        try:
            r = api.pedir("POST", "/Auth/login", {"Correo": correo, "Password": clave, "Rol": "admin"},
                          clave=False, timeout=90)
        except Exception as e:
            texto, ayuda = explicar_error(e, destino)
            inf.mal(texto, ayuda)
            return
        finally:
            clave = None
        if r.estado == 200 and campo(r.datos, "token"):
            api.token = campo(r.datos, "token")
            break
        print(f"   ✘ No entró: {r.mensaje or r.estado}", flush=True)
    if not api.token:
        inf.mal("No se pudo entrar como administrador",
                "Usen el mismo correo y contraseña con que entran a la app eligiendo 'Administrador'")
        return
    inf.ok("Sesión de administrador iniciada (igual que en la app)")

    def estado_cruce():
        r = api.pedir("GET", "/Cruce", clave=False, token=True, timeout=30)
        return r.datos if r.estado == 200 and isinstance(r.datos, dict) else None

    inicial = estado_cruce()
    if not inicial:
        inf.mal("No se pudo leer el estado del cruce (GET /Cruce)")
        return
    inf.info(f"Cruce antes de la prueba: modo {'adaptativo' if campo(inicial, 'adaptativo') else 'fijo'}, "
             f"fase {campo(inicial, 'fase')}, Raspberry {'en línea' if campo(inicial, 'dispositivoEnLinea') else 'fuera de línea'}")

    # ---- telemetría Raspberry -> nube -> base de datos -> app ----
    eventos = []
    for c in carriles_activos(cfg):
        ev = {"tipo": "lectura", "carril": c}
        if c in densidades:
            ev["densidad"] = int(densidades[c])
        eventos.append(ev)
    mensaje = {"deviceId": api.device_id, "eventos": eventos}
    via = "IoT Hub" if ctx.get("iot") else "HTTP"
    inicio = time.time()
    try:
        if ctx.get("iot"):
            ctx["iot"].enviar(mensaje)
        else:
            api.pedir("POST", "/Telemetria/eventos", mensaje)
    except Exception as e:
        inf.aviso(f"No se pudo mandar por {via} ({e}); se manda por HTTP")
        via = "HTTP"
        api.pedir("POST", "/Telemetria/eventos", mensaje)
    if destino == "azure":
        ruta = ("IoT Hub → Service Bus → Function" if via == "IoT Hub" else "API → Service Bus → Function") + " → Azure SQL"
    else:
        ruta = "backend de la laptop → base de datos"

    def llego():
        e = estado_cruce()
        hace = campo(e, "ultimaTelemetriaHaceSegundos")
        transcurrido = time.time() - inicio
        if hace is not None and hace <= transcurrido + 2:
            return e, max(0.0, transcurrido - hace)
        return None

    resultado = esperar(llego, 150 if destino == "azure" else 40, cada=2,
                        texto="esperando que la telemetría llegue a la base de datos")
    if resultado:
        e, demora = resultado
        inf.ok(f"Telemetría de punta a punta en {demora:.0f} s: Raspberry → {ruta} → app "
               f"(Raspberry {'EN LÍNEA' if campo(e, 'dispositivoEnLinea') else 'fuera de línea'} en la app)")
    else:
        ayuda = (["La Function App 'telemetria' es la que mete los datos a la base: revísenla con  bash Azure/estado.sh",
                  "Si acaban de prender Azure, esperen 2 min y repitan" ]
                 if destino == "azure" else ["Revisen errores en la ventana del backend de la laptop"])
        if via == "IoT Hub":
            ayuda.append("Revisen la ruta de IoT Hub a Service Bus (la crea Azure/crear_todo.sh)")
        inf.mal(f"La telemetría ({via}) no llegó a la base de datos en {150 if destino == 'azure' else 40} s", ayuda)

    # ---- foto en la app ----
    r = api.pedir("GET", "/Dispositivos/camara", clave=False, token=True, timeout=30)
    if r.estado == 200 and campo(r.datos, "disponible"):
        hace = campo(r.datos, "haceSegundos")
        inf.ok(f"La app tiene la foto de la cámara (subida hace {duracion(hace or 0)})")
        url = campo(r.datos, "url") or ""
        try:
            completa = url if url.startswith("http") else urljoin(api.base + "/", url.lstrip("/"))
            with urllib.request.urlopen(completa, timeout=30) as f:
                tamano = len(f.read())
            origen = "Blob Storage" if "blob.core" in completa else "el servidor"
            inf.ok(f"La foto se descarga desde {origen} ({tamano // 1024} KB), igual que en la app")
        except Exception as e:
            inf.aviso(f"La foto está registrada pero no se pudo descargar ({str(getattr(e, 'reason', e))[:100]})",
                      "En Azure revisen el contenedor de Blob Storage (bash Azure/estado.sh)")
    else:
        inf.aviso("La app todavía no tiene foto de la cámara", "Se sube sola cuando el cruce está corriendo")

    # ---- comando app -> Raspberry -> confirmado ----
    adaptativo = bool(campo(inicial, "adaptativo"))
    comandos_por_iot = "IoT Hub" in str(campo(campo(ctx.get("salud"), "conexiones"), "comandos", ""))
    while not ctx["c2d"].empty():
        ctx["c2d"].get_nowait()
    inicio = time.time()
    r = api.pedir("PUT", "/Cruce/modo", {"Adaptativo": adaptativo}, clave=False, token=True, timeout=60)
    if r.estado != 200:
        fallo_http(inf, "Mandar un comando desde la app (PUT /Cruce/modo)", r, destino)
        return
    viejos = []

    def recibir():
        if ctx.get("iot"):
            try:
                _, texto = ctx["c2d"].get(timeout=1)
                cmd = json.loads(texto)
                if campo(cmd, "tipo") == "cambio_modo":
                    return cmd, "IoT Hub"
                viejos.append(cmd)
            except (queue.Empty, ValueError):
                pass
        if not ctx.get("iot") or not comandos_por_iot:
            r2 = api.pedir("GET", f"/Dispositivos/{api.device_id}/comandos", timeout=20)
            if r2.estado == 200 and isinstance(r2.datos, list):
                for cmd in r2.datos:
                    if campo(cmd, "tipo") == "cambio_modo":
                        return cmd, "HTTP"
                    viejos.append(cmd)
        return None

    recibido = esperar(recibir, 40, cada=1, texto="esperando el comando de la app")
    if recibido:
        cmd, por = recibido
        demora = time.time() - inicio
        r = api.pedir("POST", f"/Dispositivos/{api.device_id}/comandos/{campo(cmd, 'id')}/confirmar", {"exito": True})
        if r.estado in (200, 204):
            inf.ok(f"Comando de la app → Raspberry por {por} en {demora:.1f} s y CONFIRMADO "
                   f"(modo {'adaptativo' if adaptativo else 'fijo'}, sin cambiar nada)")
        else:
            fallo_http(inf, "Confirmar el comando", r, destino)
    else:
        ayuda = []
        if comandos_por_iot and not ctx.get("iot"):
            ayuda.append("El servidor manda los comandos por IoT Hub y esta Raspberry no está conectada a IoT Hub: "
                         "python3 prueba_final.py --destino azure --cambiar-datos  (peguen iothub_conexion)")
        ayuda.append("Revisen que el App Service tenga la conexión a IoT Hub (bash Azure/estado.sh)"
                     if destino == "azure" else "Revisen la ventana del backend")
        inf.mal("El comando de la app no llegó a la Raspberry en 40 s", ayuda)
    if viejos:
        inf.info(f"Llegaron también {len(viejos)} comando(s) viejos pendientes (se ignoran; el cruce se sincroniza al arrancar)")

    # ---- servicio de alertas (lo usa la pantalla de Alertas de la app) ----
    base_alertas = api.base.replace("-usuarios-", "-alertas-") if destino == "azure" else api.base
    try:
        if base_alertas != api.base:
            r = api.pedir("GET", base_alertas + "/salud", clave=False, timeout=110)
            if r.estado != 200:
                fallo_http(inf, "Servicio de alertas (/salud)", r, destino)
                return
        r = api.pedir("GET", base_alertas + "/Alertas/resumen", clave=False, token=True, timeout=60)
        if r.estado == 200:
            inf.ok("Servicio de alertas responde (pantalla de Alertas de la app)")
        else:
            fallo_http(inf, "Servicio de alertas", r, destino)
    except Exception as e:
        texto, ayuda = explicar_error(e, destino)
        inf.mal(f"Servicio de alertas: {texto}", ayuda)


# =============================================================================
#  7. Resumen
# =============================================================================
def resumen(inf, destino):
    inf.titulo(7, "Resumen")
    if not inf.fallas:
        inf._decir(f" ✔ TODO FUNCIONA ({inf.bien} pruebas bien"
                   + (f", {len(inf.avisos)} aviso(s)" if inf.avisos else "") + ")", VERDE + NEGRITA)
        inf._decir(f"   Ya pueden arrancar el cruce: python3 cruce.py "
                   f"({'Azure' if destino == 'azure' else 'backend de la laptop'})")
    else:
        inf._decir(f" ✘ Faltan {len(inf.fallas)} cosa(s) por arreglar ({inf.bien} pruebas bien):", ROJO + NEGRITA)
        for seccion, texto, ayuda in inf.fallas:
            inf._decir(f"\n   [{seccion}] {texto}", ROJO)
            for linea in ayuda:
                inf._decir(f"      → {linea}")
    if inf.avisos:
        inf._decir("\n   Avisos (no impiden que funcione):", AMARILLO)
        for seccion, texto, _ in inf.avisos:
            inf._decir(f"   ⚠ [{seccion}] {texto}", AMARILLO)
    ruta = os.path.join(DATOS, "prueba_final.txt")
    try:
        os.makedirs(DATOS, exist_ok=True)
        with open(ruta, "w", encoding="utf-8") as f:
            f.write(f"Prueba final del Cruce Inteligente · {datetime.now():%Y-%m-%d %H:%M:%S}\n")
            f.write("\n".join(inf.lineas) + "\n")
        print("\n   Informe guardado en datos/prueba_final.txt", flush=True)
    except OSError:
        pass


# =============================================================================
def main():
    global INTERACTIVO
    p = argparse.ArgumentParser(description="Prueba final del Cruce Inteligente (nube, cámara y maqueta)")
    p.add_argument("--destino", choices=("azure", "local"), help="cambia config.toml antes de probar")
    p.add_argument("--cambiar-datos", action="store_true", help="con --destino azure: volver a pegar los datos")
    p.add_argument("--solo-configurar", action="store_true", help="solo cambia el destino y termina")
    p.add_argument("--hora-servidor", action="store_true", help="imprime la hora UTC del servidor y termina")
    p.add_argument("--rapido", action="store_true", help="sin preguntas")
    p.add_argument("--sin-maqueta", action="store_true")
    p.add_argument("--sin-camara", action="store_true")
    p.add_argument("--sin-nube", action="store_true")
    p.add_argument("--sin-app", action="store_true")
    a = p.parse_args()
    if a.rapido:
        INTERACTIVO = False
    os.environ.setdefault("no_proxy", "127.0.0.1,localhost")
    os.environ.setdefault("NO_PROXY", os.environ["no_proxy"])

    if a.hora_servidor:
        try:
            cfg = cargar_config(CONFIG)
        except Exception:
            cfg = None
        fecha = hora_servidor(cfg)
        if fecha:
            print(fecha)
        sys.exit(0 if fecha else 1)

    if a.destino:
        try:
            listo = configurar_destino(a.destino, a.cambiar_datos)
        except RuntimeError as e:
            print(f"✘ {e}")
            listo = False
        if a.solo_configurar:
            sys.exit(0 if listo else 1)

    print(f"{NEGRITA}PRUEBA FINAL DEL CRUCE INTELIGENTE{FIN} · {datetime.now():%Y-%m-%d %H:%M:%S} "
          f"(Ctrl+C salta la parte actual)")
    inf = Informe()
    destino = None

    def seccion(funcion, *args, omision=None):
        try:
            return funcion(inf, *args)
        except KeyboardInterrupt:
            inf.saltar("Saltado con Ctrl+C")
        except Exception as e:
            inf.mal(f"Error inesperado en la prueba: {e.__class__.__name__}: {e}",
                    "Manden esta pantalla al equipo de software")
        return omision

    cfg, destino = seccion(seccion_config, omision=(None, None))
    if not cfg:
        resumen(inf, destino)
        sys.exit(1)
    ocupado, _ = seccion(seccion_raspberry, cfg, omision=("", False))
    camara = {"jpg": None, "densidades": {}}
    if not a.sin_camara:
        camara = seccion(seccion_camara, cfg, ocupado, omision=camara) or camara
    ctx = {"ok": False}
    if not a.sin_nube:
        ctx = seccion(seccion_nube, cfg, destino, camara["jpg"], omision=ctx) or ctx
    if not a.sin_maqueta:
        seccion(seccion_maqueta, cfg, ocupado)
    if not a.sin_app and not a.sin_nube:
        seccion(seccion_app, cfg, destino, ctx, camara["densidades"])
    if ctx.get("iot"):
        ctx["iot"].cerrar()
    resumen(inf, destino)
    sys.exit(1 if inf.fallas else 0)


if __name__ == "__main__":
    main()
