"""
SIMULADOR DE LA RASPBERRY PI DEL CRUCE (y código de referencia para la Raspberry real)
====================================================================================

Emula la maqueta completa:
  * 4 carriles (1 Norte, 2 Sur, 3 Este, 4 Oeste) con llegadas aleatorias de vehículos
  * semáforo con 2 fases (Norte-Sur / Este-Oeste) en modo FIJO o ADAPTATIVO
  * sensores IR (vehículos en cola, vehículos que pasan, tiempo de espera)
  * cámara: estima la densidad por carril y sube una imagen del cruce (requiere Pillow)
  * botón peatonal
  * recibe COMANDOS de la app: cambio de modo, control manual, emergencia, plan adaptativo
  * MODO OFFLINE: si no hay conexión guarda la telemetría en buffer_telemetria.jsonl,
    sigue operando con su temporizador local y sincroniza todo al reconectar

Transporte:
  * HTTP (por defecto, para desarrollo local): POST /Telemetria/eventos y GET /Dispositivos/{id}/comandos
  * IoT Hub (--iothub): manda la telemetría a Azure IoT Hub (que la deja en la cola "telemetria"
    de Service Bus) y recibe los comandos como mensajes nube->dispositivo.
    Requiere:  pip install azure-iot-device
    y la variable IOTHUB_DEVICE_CONNECTION_STRING (IoT Hub > Dispositivos > raspberry-cruce-01)

Uso:
    python simular_raspberry.py                                 # backend local en http://localhost:5116
    python simular_raspberry.py --api http://192.168.1.50:5116
    python simular_raspberry.py --api https://ciudad-inteligente-usuarios.azurewebsites.net --clave <DEVICE_API_KEY>
    python simular_raspberry.py --iothub --api https://ciudad-inteligente-usuarios.azurewebsites.net --clave <DEVICE_API_KEY>
    python simular_raspberry.py --hora-pico                     # más tráfico para provocar alertas

Opcional para la imagen de la cámara:  pip install pillow
"""
import argparse
import io
import json
import math
import os
import random
import signal
import sys
import threading
import time
import urllib.error
import urllib.request
import uuid
from collections import deque
from datetime import datetime, timezone

CARRILES = {1: "Norte", 2: "Sur", 3: "Este", 4: "Oeste"}
FASE_DE = {1: "NorteSur", 2: "NorteSur", 3: "EsteOeste", 4: "EsteOeste"}
CAPACIDAD_CARRIL = 20          # vehículos que llenan un carril de la maqueta
SEG_POR_VEHICULO = 2.0         # cada cuánto pasa un vehículo con luz verde
AMARILLO = 3                   # segundos de amarillo entre fases
BUFFER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "buffer_telemetria.jsonl")


def ahora_iso():
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%fZ")


def log(*partes):
    print(datetime.now().strftime("%H:%M:%S"), *partes, flush=True)


# ---------------------------------------------------------------------------
# Modelo de la maqueta
# ---------------------------------------------------------------------------
class Cruce:
    def __init__(self, hora_pico=False):
        self.modo = "adaptativo"
        self.fase = "NorteSur"
        self.amarillo = 0
        self.verde = {"NorteSur": 30, "EsteOeste": 30}
        self.restante = 30
        self.emergencia = False
        self.ultimo_plan = time.time()
        self.hora_pico = hora_pico
        self.colas = {c: deque() for c in CARRILES}         # instantes de llegada de cada vehículo
        self.credito_paso = {c: 0.0 for c in CARRILES}
        self.pasaron = {c: [] for c in CARRILES}            # esperas de los que pasaron desde el último envío
        self.eventos = []                                   # fase, botón peatonal, confirmaciones
        self.lock = threading.Lock()

    def tasa_llegada(self, carril):
        """vehículos por segundo; varía en el tiempo para que haya tendencia"""
        base = {1: 0.30, 2: 0.22, 3: 0.20, 4: 0.18}[carril]
        ola = 1 + 0.6 * math.sin(time.time() / 90 + carril)        # sube y baja cada ~10 min
        return base * ola * (1.8 if self.hora_pico else 1.0)

    def paso_segundo(self):
        with self.lock:
            t = time.time()
            # llegadas (Poisson)
            for c in CARRILES:
                if random.random() < self.tasa_llegada(c) and len(self.colas[c]) < 40:
                    self.colas[c].append(t)

            # amarillo entre fases
            if self.amarillo > 0:
                self.amarillo -= 1
                if self.amarillo == 0:
                    self.fase = "EsteOeste" if self.fase == "NorteSur" else "NorteSur"
                    self.restante = self.verde[self.fase]
                    self.eventos.append({"tipo": "fase", "fecha": ahora_iso(), "fase": self.fase, "modo": self.modo})
                return

            # salidas con luz verde
            for c in CARRILES:
                if FASE_DE[c] == self.fase:
                    self.credito_paso[c] += 1 / SEG_POR_VEHICULO
                    while self.credito_paso[c] >= 1 and self.colas[c]:
                        self.credito_paso[c] -= 1
                        llegada = self.colas[c].popleft()
                        self.pasaron[c].append(t - llegada)
                    if not self.colas[c]:
                        self.credito_paso[c] = 0

            # temporizador (en emergencia se mantiene la fase)
            if not self.emergencia:
                # respaldo local: si no llega un plan en 5 min, vuelve a tiempos fijos
                if self.modo == "adaptativo" and time.time() - self.ultimo_plan > 300:
                    self.verde = {"NorteSur": 30, "EsteOeste": 30}
                self.restante -= 1
                if self.restante <= 0:
                    self.amarillo = AMARILLO

    def boton_peatonal(self):
        with self.lock:
            self.eventos.append({"tipo": "boton_peatonal", "fecha": ahora_iso()})
            # el peatón acorta el verde actual (máximo 8 s más)
            self.restante = min(self.restante, 8)

    def densidad_camara(self, c):
        """lo que 've' la cámara: proporcional a la cola, con ruido (como un modelo de visión real)"""
        return max(0, min(100, int(len(self.colas[c]) * 100 / CAPACIDAD_CARRIL + random.randint(-8, 8))))

    def tomar_lecturas(self):
        """arma el lote de telemetría desde el último envío"""
        with self.lock:
            eventos = list(self.eventos)
            self.eventos.clear()
            ahora = time.time()
            for c, nombre in CARRILES.items():
                esperas = self.pasaron[c]
                en_cola = len(self.colas[c])
                # espera: promedio de los que pasaron o, si nadie pasó, lo que lleva el primero de la fila
                if esperas:
                    espera = sum(esperas) / len(esperas)
                elif self.colas[c]:
                    espera = ahora - self.colas[c][0]
                else:
                    espera = 0
                eventos.append({
                    "tipo": "lectura",
                    "fecha": ahora_iso(),
                    "carril": c,
                    "modo": self.modo,
                    "enCola": en_cola,
                    "vehiculos": len(esperas),
                    "esperaSeg": round(espera, 1),
                    "densidad": self.densidad_camara(c),
                })
                self.pasaron[c] = []
            return eventos

    # ---------- comandos de la app ----------
    def aplicar_comando(self, tipo, datos):
        with self.lock:
            if tipo == "cambio_modo":
                self.modo = datos.get("modo", self.modo)
                self.emergencia = False
                if "verdeNorteSur" in datos:
                    self.verde = {"NorteSur": int(datos["verdeNorteSur"]), "EsteOeste": int(datos["verdeEsteOeste"])}
                self.ultimo_plan = time.time()
                return f"modo {self.modo}"
            if tipo == "fase_manual":
                self.modo = "fijo"
                self.emergencia = False
                self.verde = {"NorteSur": 30, "EsteOeste": 30}
                return self._forzar(datos.get("fase", self.fase))
            if tipo == "emergencia":
                if datos.get("activa"):
                    self.emergencia = True
                    self.modo = "fijo"
                    return "EMERGENCIA · " + self._forzar(datos.get("fase", self.fase))
                self.emergencia = False
                self.restante = self.verde[self.fase]
                return "emergencia terminada"
            if tipo == "plan_adaptativo":
                self.verde = {"NorteSur": int(datos["verdeNorteSur"]), "EsteOeste": int(datos["verdeEsteOeste"])}
                self.ultimo_plan = time.time()
                return f"plan N-S {self.verde['NorteSur']} s / E-O {self.verde['EsteOeste']} s"
            return f"comando desconocido {tipo}"

    def _forzar(self, fase):
        self.amarillo = 0
        if fase != self.fase:
            self.fase = fase
            self.eventos.append({"tipo": "fase", "fecha": ahora_iso(), "fase": fase, "modo": self.modo})
        self.restante = self.verde[fase]
        return f"fase {fase}"


# ---------------------------------------------------------------------------
# Transporte
# ---------------------------------------------------------------------------
class ClienteHttp:
    def __init__(self, api, clave, device_id):
        self.api = api.rstrip("/")
        self.clave = clave
        self.device_id = device_id

    def _peticion(self, metodo, ruta, cuerpo=None, contenido="application/json", timeout=10):
        datos = cuerpo if isinstance(cuerpo, (bytes, type(None))) else json.dumps(cuerpo).encode("utf-8")
        req = urllib.request.Request(self.api + ruta, data=datos, method=metodo,
                                     headers={"Content-Type": contenido, "X-Device-Key": self.clave})
        with urllib.request.urlopen(req, timeout=timeout) as r:
            texto = r.read().decode("utf-8")
            return json.loads(texto) if texto else None

    def enviar_telemetria(self, mensaje):
        self._peticion("POST", "/Telemetria/eventos", mensaje)

    def comandos_pendientes(self):
        return self._peticion("GET", f"/Dispositivos/{self.device_id}/comandos") or []

    def confirmar(self, comando_id, exito=True):
        self._peticion("POST", f"/Dispositivos/{self.device_id}/comandos/{comando_id}/confirmar", {"exito": exito})

    def subir_captura(self, jpg):
        limite = "----crucesmart" + uuid.uuid4().hex
        cuerpo = (f"--{limite}\r\nContent-Disposition: form-data; name=\"foto\"; filename=\"captura.jpg\"\r\n"
                  f"Content-Type: image/jpeg\r\n\r\n").encode() + jpg + f"\r\n--{limite}--\r\n".encode()
        self._peticion("POST", f"/Dispositivos/{self.device_id}/captura", cuerpo,
                       contenido=f"multipart/form-data; boundary={limite}", timeout=20)


class ClienteIoTHub:
    """Telemetría por Azure IoT Hub (MQTT) y comandos nube->dispositivo"""

    def __init__(self, conexion, al_recibir):
        try:
            from azure.iot.device import IoTHubDeviceClient, Message  # noqa
        except ImportError:
            sys.exit("Falta el paquete: pip install azure-iot-device")
        self.Message = Message
        self.cliente = IoTHubDeviceClient.create_from_connection_string(conexion)
        self.cliente.on_message_received = lambda m: al_recibir(m.data.decode("utf-8"))
        self.cliente.connect()

    def enviar_telemetria(self, mensaje):
        m = self.Message(json.dumps(mensaje))
        m.content_type = "application/json"      # así IoT Hub puede enrutar por el cuerpo
        m.content_encoding = "utf-8"
        self.cliente.send_message(m)


# ---------------------------------------------------------------------------
# Imagen sintética de la cámara (solo si Pillow está instalado)
# ---------------------------------------------------------------------------
def dibujar_captura(cruce):
    try:
        from PIL import Image, ImageDraw
    except ImportError:
        return None
    w, h = 640, 400
    im = Image.new("RGB", (w, h), (27, 42, 65))
    d = ImageDraw.Draw(im)
    cx, cy, ancho = w // 2, h // 2, 90
    d.rectangle([cx - ancho // 2, 0, cx + ancho // 2, h], fill=(51, 65, 85))
    d.rectangle([0, cy - ancho // 2, w, cy + ancho // 2], fill=(51, 65, 85))
    for y in range(0, h, 30):
        d.line([cx, y, cx, y + 14], fill=(148, 163, 184), width=2)
    for x in range(0, w, 30):
        d.line([x, cy, x + 14, cy], fill=(148, 163, 184), width=2)
    colores_auto = [(239, 68, 68), (59, 130, 246), (250, 204, 21), (226, 232, 240), (34, 197, 94)]
    rnd = random.Random(7)
    with cruce.lock:
        colas = {c: len(q) for c, q in cruce.colas.items()}
        fase = cruce.fase
    for i in range(min(colas[1], 9)):   # Norte: bajan por la izquierda de la avenida
        d.rectangle([cx - 38, cy - 70 - i * 22, cx - 12, cy - 54 - i * 22], fill=rnd.choice(colores_auto))
    for i in range(min(colas[2], 9)):   # Sur
        d.rectangle([cx + 12, cy + 54 + i * 22, cx + 38, cy + 70 + i * 22], fill=rnd.choice(colores_auto))
    for i in range(min(colas[3], 13)):  # Este
        d.rectangle([cx + 70 + i * 24, cy - 38, cx + 90 + i * 24, cy - 14], fill=rnd.choice(colores_auto))
    for i in range(min(colas[4], 13)):  # Oeste
        d.rectangle([cx - 90 - i * 24, cy + 14, cx - 70 - i * 24, cy + 38], fill=rnd.choice(colores_auto))
    verde_ns = fase == "NorteSur"
    for (x, y), verde in [((cx - 80, cy - 80), verde_ns), ((cx + 60, cy + 60), verde_ns),
                          ((cx + 60, cy - 80), not verde_ns), ((cx - 80, cy + 60), not verde_ns)]:
        d.rectangle([x, y, x + 20, y + 20], fill=(11, 18, 32))
        d.ellipse([x + 4, y + 4, x + 16, y + 16], fill=(34, 197, 94) if verde else (239, 68, 68))
    d.text((10, 10), "CAM 01  " + datetime.now().strftime("%Y-%m-%d %H:%M:%S"), fill=(248, 250, 252))
    d.text((10, h - 22), f"N:{colas[1]}  S:{colas[2]}  E:{colas[3]}  O:{colas[4]}  fase {fase}", fill=(248, 250, 252))
    buf = io.BytesIO()
    im.save(buf, "JPEG", quality=70)
    return buf.getvalue()


# ---------------------------------------------------------------------------
# Buffer offline (conectividad offline del Proyecto Integrador)
# ---------------------------------------------------------------------------
def guardar_en_buffer(mensaje):
    with open(BUFFER, "a", encoding="utf-8") as f:
        f.write(json.dumps(mensaje) + "\n")


def sincronizar_buffer(enviar):
    if not os.path.exists(BUFFER):
        return 0
    with open(BUFFER, encoding="utf-8") as f:
        pendientes = [json.loads(l) for l in f if l.strip()]
    enviados = 0
    for m in pendientes:
        enviar(m)       # si falla lanza excepción y el buffer se conserva
        enviados += 1
    os.remove(BUFFER)
    return enviados


# ---------------------------------------------------------------------------
def main():
    p = argparse.ArgumentParser(description="Simulador de la Raspberry del Cruce Inteligente")
    p.add_argument("api", nargs="?", default=None, help="(compatibilidad) URL de la API")
    p.add_argument("--api", dest="api_opt", default="http://localhost:5116", help="URL del microservicio de usuarios/dispositivos")
    p.add_argument("--clave", default=os.environ.get("DEVICE_API_KEY", "dev-device-key-cambiar"), help="DEVICE_API_KEY")
    p.add_argument("--device", default="raspberry-cruce-01")
    p.add_argument("--iothub", action="store_true", help="mandar la telemetría por Azure IoT Hub")
    p.add_argument("--intervalo", type=float, default=None, help="segundos entre envíos (3 por HTTP, 15 por IoT Hub)")
    p.add_argument("--hora-pico", action="store_true", help="más tráfico (provoca alertas de congestión)")
    p.add_argument("--sin-camara", action="store_true", help="no subir capturas de la cámara")
    a = p.parse_args()

    api = a.api or a.api_opt
    # IoT Hub gratis (F1) permite 8,000 mensajes al día: con 15 s son ~5,800
    intervalo = a.intervalo or (15 if a.iothub else 3)
    cruce = Cruce(hora_pico=a.hora_pico)
    http = ClienteHttp(api, a.clave, a.device)
    confirmaciones = []

    def procesar_comando(cmd):
        tipo = cmd.get("tipo")
        datos = cmd.get("datos") or {}
        if isinstance(datos, str):
            datos = json.loads(datos or "{}")
        resultado = cruce.aplicar_comando(tipo, datos)
        log(f"⇦ comando #{cmd.get('id')} {tipo}: {resultado}")
        return cmd.get("id")

    iot = None
    if a.iothub:
        conexion = os.environ.get("IOTHUB_DEVICE_CONNECTION_STRING")
        if not conexion:
            sys.exit("Define IOTHUB_DEVICE_CONNECTION_STRING (IoT Hub > Dispositivos > raspberry-cruce-01 > Cadena de conexión principal)")

        def al_recibir(texto):
            cid = procesar_comando(json.loads(texto))
            with cruce.lock:
                cruce.eventos.append({"tipo": "comando_confirmado", "comandoId": cid, "fecha": ahora_iso()})

        iot = ClienteIoTHub(conexion, al_recibir)
        log("Conectado a Azure IoT Hub")

    enviar = (iot.enviar_telemetria if iot else http.enviar_telemetria)
    log(f"Simulando {a.device} → {'IoT Hub' if iot else api}  (envío cada {intervalo}s, Ctrl+C para salir)")

    detener = threading.Event()
    signal.signal(signal.SIGINT, lambda *_: detener.set())

    en_linea = True
    t_envio = t_comandos = t_camara = t_peatonal = 0.0
    while not detener.is_set():
        inicio = time.time()
        cruce.paso_segundo()

        if inicio - t_peatonal > random.randint(35, 70):
            t_peatonal = inicio
            cruce.boton_peatonal()
            log("🚶 botón peatonal presionado")

        # ---- telemetría ----
        if inicio - t_envio >= intervalo:
            t_envio = inicio
            mensaje = {"deviceId": a.device, "eventos": cruce.tomar_lecturas()}
            try:
                if not en_linea:
                    n = sincronizar_buffer(enviar)
                    log(f"✅ conexión recuperada: {n} lote(s) sincronizados desde el buffer")
                    en_linea = True
                enviar(mensaje)
                colas = " ".join(f"{CARRILES[e['carril']][0]}:{e['enCola']}" for e in mensaje["eventos"] if e["tipo"] == "lectura")
                log(f"⇨ telemetría [{cruce.modo}{' EMERGENCIA' if cruce.emergencia else ''}] fase {cruce.fase} "
                    f"verde {cruce.verde['NorteSur']}/{cruce.verde['EsteOeste']}s · cola {colas}")
            except (urllib.error.URLError, OSError, Exception) as e:
                guardar_en_buffer(mensaje)
                if en_linea:
                    log(f"⚠ sin conexión ({e}); guardando en {os.path.basename(BUFFER)} y operando con el temporizador local")
                en_linea = False

        # ---- comandos por HTTP (modo local, y RESPALDO cuando se usa IoT Hub:
        #      recoge los que IoT Hub no haya podido entregar) ----
        if en_linea and inicio - t_comandos >= (5 if iot else 2):
            t_comandos = inicio
            try:
                for cmd in http.comandos_pendientes():
                    cid = procesar_comando(cmd)
                    http.confirmar(cid)
            except Exception:
                pass

        # ---- cámara ----
        if not a.sin_camara and en_linea and inicio - t_camara >= 5:
            t_camara = inicio
            jpg = dibujar_captura(cruce)
            if jpg:
                try:
                    http.subir_captura(jpg)
                except Exception as e:
                    log(f"no se pudo subir la captura: {e}")
            elif t_camara and not getattr(main, "_aviso_pillow", False):
                main._aviso_pillow = True
                log("(instala Pillow para simular la cámara: pip install pillow)")

        detener.wait(max(0, 1 - (time.time() - inicio)))

    log("Simulador detenido")


if __name__ == "__main__":
    main()
