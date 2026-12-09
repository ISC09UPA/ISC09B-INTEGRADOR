"""
Comunicación con Azure (hilo aparte: el semáforo NUNCA espera a la red).

Telemetría:  IoT Hub  ->  si falla, HTTP (/Telemetria/eventos, que también encola)  ->  si falla, buffer en disco
Comandos:    IoT Hub (nube->dispositivo)  +  consulta HTTP cada N s como respaldo
Cámara:      la foto anotada se sube por HTTP cada N s
Offline:     los lotes que no se pudieron mandar se guardan en datos/buffer_telemetria.jsonl y se
             envían (agrupados) en cuanto vuelve la conexión, antes de los nuevos.
"""
import json
import os
import queue
import threading
import time
import urllib.error
import urllib.request
import uuid

from comun import DATOS, ahora_iso, log

BUFFER = os.path.join(DATOS, "buffer_telemetria.jsonl")
TAMANO_GRUPO = 150 * 1024          # bytes por mensaje al sincronizar (IoT Hub y la API aceptan 256 KB)
MAX_LOTES_BUFFER = 25000           # ~4 días a un lote cada 15 s; después se descartan los más viejos


class Buffer:
    def __init__(self, ruta=BUFFER):
        self.ruta = ruta
        self._agregados = 0

    def hay(self):
        return os.path.exists(self.ruta) and os.path.getsize(self.ruta) > 0

    def agregar(self, mensaje):
        with open(self.ruta, "a", encoding="utf-8") as f:
            f.write(json.dumps(mensaje, separators=(",", ":")) + "\n")
            f.flush()
            os.fsync(f.fileno())          # que sobreviva a un apagón
        self._agregados += 1
        if self._agregados % 500 == 0:
            lotes = self.leer()
            if len(lotes) > MAX_LOTES_BUFFER:
                self.reescribir(lotes[-MAX_LOTES_BUFFER:])
                log.warning("Buffer lleno: se descartaron %d lotes viejos", len(lotes) - MAX_LOTES_BUFFER)

    def leer(self):
        if not self.hay():
            return []
        lotes = []
        with open(self.ruta, encoding="utf-8") as f:
            for linea in f:
                try:
                    lotes.append(json.loads(linea))
                except ValueError:
                    pass                  # línea cortada por un apagón
        return lotes

    def reescribir(self, lotes):
        tmp = self.ruta + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            for m in lotes:
                f.write(json.dumps(m, separators=(",", ":")) + "\n")
        os.replace(tmp, self.ruta)

    def borrar(self):
        if os.path.exists(self.ruta):
            os.remove(self.ruta)


class ClienteHttp:
    def __init__(self, api, clave, device_id):
        self.api = api.rstrip("/")
        self.clave = clave
        self.device_id = device_id

    def peticion(self, metodo, ruta, cuerpo=None, contenido="application/json", timeout=10):
        datos = cuerpo if isinstance(cuerpo, (bytes, type(None))) else json.dumps(cuerpo).encode("utf-8")
        req = urllib.request.Request(self.api + ruta, data=datos, method=metodo,
                                     headers={"Content-Type": contenido, "X-Device-Key": self.clave})
        with urllib.request.urlopen(req, timeout=timeout) as r:
            texto = r.read().decode("utf-8")
            return json.loads(texto) if texto.strip() else None

    def enviar_telemetria(self, mensaje):
        self.peticion("POST", "/Telemetria/eventos", mensaje, timeout=20)

    def comandos_pendientes(self):
        return self.peticion("GET", f"/Dispositivos/{self.device_id}/comandos") or []

    def confirmar(self, comando_id, exito=True):
        self.peticion("POST", f"/Dispositivos/{self.device_id}/comandos/{comando_id}/confirmar", {"exito": exito})

    def subir_captura(self, jpg):
        limite = "----crucesmart" + uuid.uuid4().hex
        cuerpo = (f"--{limite}\r\nContent-Disposition: form-data; name=\"foto\"; filename=\"captura.jpg\"\r\n"
                  f"Content-Type: image/jpeg\r\n\r\n").encode() + jpg + f"\r\n--{limite}--\r\n".encode()
        self.peticion("POST", f"/Dispositivos/{self.device_id}/captura", cuerpo,
                      contenido=f"multipart/form-data; boundary={limite}", timeout=20)

    def salud(self):
        return self.peticion("GET", "/salud", timeout=60)


class ClienteIoTHub:
    """MQTT (o MQTT sobre WebSockets, puerto 443) con reconexión manual para no bloquear el hilo."""

    def __init__(self, conexion, websockets, al_mensaje):
        from azure.iot.device import IoTHubDeviceClient, Message      # pip install azure-iot-device
        self._Message = Message
        extra = {}
        socks = os.environ.get("CRUCE_SOCKS", "").strip()   # internet por el cable de la laptop (prueba_remota.sh)
        if socks:
            from azure.iot.device import ProxyOptions
            host, _, puerto = socks.rpartition(":")
            extra["proxy_options"] = ProxyOptions("SOCKS5", host or "127.0.0.1", int(puerto or 1080))
        self._cliente = IoTHubDeviceClient.create_from_connection_string(
            conexion, websockets=bool(websockets), connection_retry=False, keep_alive=60, **extra)
        self._al_mensaje = al_mensaje
        self._c2d = False

    def conectar(self):
        if not self._cliente.connected:
            self._cliente.connect()
        if not self._c2d:
            # se activa la recepción de comandos ya conectado (si no, la librería la desactiva)
            self._cliente.on_message_received = lambda m: self._al_mensaje(m.data.decode("utf-8"))
            self._c2d = True

    def enviar(self, mensaje):
        self.conectar()
        m = self._Message(json.dumps(mensaje, separators=(",", ":")))
        m.content_type = "application/json"          # necesario para que IoT Hub enrute por el cuerpo
        m.content_encoding = "utf-8"
        self._cliente.send_message(m)

    def cerrar(self):
        try:
            self._cliente.shutdown()
        except Exception:
            pass


class Nube(threading.Thread):
    def __init__(self, cfg, al_comando):
        super().__init__(name="nube", daemon=True)
        n = cfg["nube"]
        self.device_id = cfg["dispositivo"]["id"]
        self.http = ClienteHttp(n["api"], n["clave_dispositivo"], self.device_id) if n["api"] else None
        self.intervalo_comandos = float(n["intervalo_comandos"])
        self.al_comando = al_comando                 # función(comando_dict, origen)
        self.buffer = Buffer()
        self.en_linea = None                         # None = aún no se sabe
        self.transporte = "-"
        self._salida = queue.Queue()
        self._foto = None
        self._foto_lock = threading.Lock()
        self._confirmaciones = []                    # se mandan como evento si HTTP no pudo
        self._detener = threading.Event()
        self.iot = None
        if n.get("iothub_conexion"):
            try:
                self.iot = ClienteIoTHub(n["iothub_conexion"], n.get("iothub_websockets", True), self._mensaje_iot)
            except ImportError:
                log.error("Falta azure-iot-device (instalar.sh lo instala). Se usará solo HTTP.")
        if not self.http and not self.iot:
            log.warning("Sin [nube] configurada: el cruce funciona solo en local (todo se guarda en el buffer)")

    # ---- llamadas desde el hilo principal ----
    def enviar_lote(self, mensaje):
        self._salida.put(("lote", mensaje))

    def confirmar(self, comando_id, exito):
        self._salida.put(("confirmar", comando_id, exito))

    def subir_foto(self, jpg):
        with self._foto_lock:
            self._foto = jpg

    def detener(self):
        self._detener.set()

    # ---- hilo ----
    def _mensaje_iot(self, texto):
        try:
            self.al_comando(json.loads(texto), "IoT Hub")
        except ValueError:
            log.warning("Mensaje de IoT Hub no es JSON: %s", texto[:100])

    def run(self):
        t_comandos = 0.0
        if self.iot:
            try:
                self.iot.conectar()
                log.info("Conectado a Azure IoT Hub")
            except Exception as e:
                log.warning("IoT Hub no disponible al arrancar (%s); se reintentará", e)
        while not self._detener.is_set():
            try:
                item = self._salida.get(timeout=0.25)
                if item[0] == "lote":
                    self._enviar_lote(item[1])
                elif item[0] == "confirmar":
                    self._confirmar(item[1], item[2])
            except queue.Empty:
                pass
            ahora = time.time()
            if self.http and ahora - t_comandos >= self.intervalo_comandos:
                t_comandos = ahora
                self._consultar_comandos()
            with self._foto_lock:
                foto, self._foto = self._foto, None
            if foto and self.http and self.en_linea is not False:
                try:
                    self.http.subir_captura(foto)
                except Exception as e:
                    log.debug("No se subió la foto: %s", e)
        if self.iot:
            self.iot.cerrar()

    def _transmitir(self, mensaje):
        """IoT Hub -> HTTP. Lanza excepción si ninguno funcionó."""
        error = None
        if self.iot:
            try:
                self.iot.enviar(mensaje)
                self.transporte = "IoT Hub"
                return
            except Exception as e:
                error = e
        if self.http:
            self.http.enviar_telemetria(mensaje)
            self.transporte = "HTTP" + (" (respaldo)" if self.iot else "")
            return
        raise error or ConnectionError("sin nube configurada")

    def _enviar_lote(self, mensaje):
        if self._confirmaciones:
            mensaje["eventos"].extend(self._confirmaciones)
        try:
            if self.buffer.hay():
                self._sincronizar()
            self._transmitir(mensaje)
            self._confirmaciones = []
            if self.en_linea is False:
                log.info("✅ Conexión recuperada")
            self.en_linea = True
        except Exception as e:
            self.buffer.agregar(mensaje)
            self._confirmaciones = []
            if self.en_linea is not False:
                log.warning("⚠ Sin conexión (%s). Se guarda en el buffer y el semáforo sigue con su lógica local", e)
            self.en_linea = False

    def _sincronizar(self):
        lotes = self.buffer.leer()
        if not lotes:
            self.buffer.borrar()
            return
        i, enviados = 0, 0
        try:
            while i < len(lotes):
                grupo, tam, j = [], 0, i
                while j < len(lotes):
                    t = len(json.dumps(lotes[j]["eventos"]))
                    if grupo and tam + t > TAMANO_GRUPO:
                        break
                    grupo.extend(lotes[j]["eventos"])
                    tam += t
                    j += 1
                self._transmitir({"deviceId": self.device_id, "eventos": grupo})
                enviados += j - i
                i = j
        finally:
            if i >= len(lotes):
                self.buffer.borrar()
            elif i > 0:
                self.buffer.reescribir(lotes[i:])
        log.info("Buffer sincronizado: %d lote(s) guardados sin internet ya están en la nube", enviados)

    def _consultar_comandos(self):
        try:
            for cmd in self.http.comandos_pendientes():
                self.al_comando(cmd, "HTTP")
        except Exception:
            pass

    def _confirmar(self, comando_id, exito):
        try:
            if not self.http:
                raise ConnectionError
            self.http.confirmar(comando_id, exito)
        except Exception:
            self._confirmaciones.append({"tipo": "comando_confirmado", "comandoId": comando_id, "fecha": ahora_iso()})
