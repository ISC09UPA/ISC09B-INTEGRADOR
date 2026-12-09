import os
import json
import time
import threading
from datetime import datetime
from azure.storage.blob import BlobServiceClient
from azure.servicebus import ServiceBusClient, ServiceBusMessage
import serial

# CONFIGURACIÓN
PUERTO_SERIAL = '/dev/ttyUSB0'
BAUD_RATE = 115200

# Debe coincidir con AzureBlob:ContainerName del backend (appsettings.json).
CONNECTION_STRING = ""
CONTAINER_NAME = "tsukkistorage"

SB_CONNECTION_STRING = ""
SB_QUEUE_NAME = "lecturas"

# Service Bus de comandos (si es un namespace distinto, rellénalo;
# si no, se reutiliza SB_CONNECTION_STRING).
SB_COMANDOS_CONNECTION_STRING = ""
SB_QUEUE_COMANDOS = "comando"

INTERVALO_ENVIO_SB = 180          # 3 minutos

# Puerto serial compartido entre el hilo de lectura y el de comandos
puerto_serial = None
puerto_lock = threading.Lock()

# Buffer compartido entre el hilo serial y el hilo de envío
buffer_lecturas = []
buffer_lock = threading.Lock()


def abrir_puerto():
    """Abre el puerto serial y deja el ESP32 arrancando en modo normal."""
    global puerto_serial
    try:
        puerto_serial = serial.Serial(PUERTO_SERIAL, BAUD_RATE, timeout=1)

        # IMPORTANTE: el CP2102 tiene RTS/DTR conectados a IO0/EN del ESP32.
        # RTS alto  -> IO0 bajo -> modo download (no arranca).
        # RTS bajo  -> IO0 alto -> boot normal.
        # Dejamos RTS bajo y damos un pulso de reset en DTR para arrancar limpio.
        puerto_serial.rts = False
        puerto_serial.dtr = True
        time.sleep(0.1)
        puerto_serial.dtr = False
        puerto_serial.flush()

        print(f"Puerto serial abierto en {PUERTO_SERIAL}.")
    except Exception as e:
        print(f"[ERROR SERIAL] No se pudo abrir el puerto: {e}")


def escribir_comando(comando):
    """Escribe un comando al ESP32 (protocolo de texto del firmware v3).

    Ejemplos: "LUZ:ON\\n", "LUZ:OFF\\n", "BOMBA:ON\\n", "RIEGO:30\\n",
    "DETENER\\n". El firmware también acepta los caracteres sueltos del
    protocolo v2 (u=luces on, o=luces off, r=regar) por compatibilidad.
    """
    with puerto_lock:
        if puerto_serial is None:
            print("[ERROR SERIAL] No hay puerto para escribir el comando.")
            return
        try:
            puerto_serial.write(comando.encode("utf-8"))
            puerto_serial.flush()
            print(f"[COMANDO] -> {comando!r}")
        except Exception as e:
            print(f"[ERROR SERIAL] No se pudo escribir el comando: {e}")


def parsear_linea(linea):
    """Convierte una linea JSON del ESP32 al formato que espera el backend.

    El ESP32 imprime una linea JSON cada 5 s:
      {"temp":21.8,"hum_amb":37.7,"nivel":"ALTO","suelo":[90,90,90,77], ...}
    Devuelve None si la linea no es un JSON valido (banner, [RIEGO]...).
    """
    try:
        datos = json.loads(linea)
    except (ValueError, TypeError):
        return None

    if not isinstance(datos, dict) or "suelo" not in datos or "nivel" not in datos:
        return None

    suelo = datos.get("suelo") or []
    macetas = []
    for i, humedad in enumerate(suelo[:4], start=1):
        try:
            h = float(humedad)
        except (TypeError, ValueError):
            h = 0.0
        macetas.append({"maceta": f"Sensor {i}", "humedad": h})

    temp = datos.get("temp")
    try:
        temperatura = float(temp) if temp is not None else None
    except (TypeError, ValueError):
        temperatura = None

    return {
        "dispositivo": "invernadero-01",
        "temperaturaC": temperatura,
        "nivelTanque": str(datos.get("nivel", "")).strip().upper(),
        "humedadAmbiente": datos.get("hum_amb"),
        "macetas": macetas,
    }


def escuchar_serial():
    print(f"Iniciando escucha del puerto serial en {PUERTO_SERIAL}...")
    if puerto_serial is None:
        print("[ERROR SERIAL] No se pudo abrir el puerto.")
        return

    try:
        while True:
            linea = puerto_serial.readline().decode("utf-8", errors="ignore").strip()
            if not linea:
                continue

            lectura = parsear_linea(linea)
            if lectura is None:
                continue

            with buffer_lock:
                buffer_lecturas.append(lectura)
            print("[LECTURA]", lectura)

    except Exception as e:
        print(f"[ERROR SERIAL] Lectura interrumpida: {e}")


def enviar_a_service_bus():
    """Cada INTERVALO_ENVIO_SB segundos manda lo acumulado como mensajes."""
    print("Iniciando envío periódico a Service Bus...")
    while True:
        time.sleep(INTERVALO_ENVIO_SB)

        with buffer_lock:
            if not buffer_lecturas:
                continue
            lote = buffer_lecturas.copy()
            buffer_lecturas.clear()

        try:
            with ServiceBusClient.from_connection_string(SB_CONNECTION_STRING) as cliente:
                with cliente.get_queue_sender(queue_name=SB_QUEUE_NAME) as sender:
                    for lectura in lote:
                        mensaje = ServiceBusMessage(
                            json.dumps(lectura),
                            content_type="application/json"
                        )
                        sender.send_messages(mensaje)
            print(f"[SERVICE BUS] Enviadas {len(lote)} lecturas.")
        except Exception as e:
            print(f"[ERROR SERVICE BUS] {e}")
            # Si falla, devolvemos las lecturas al buffer para no perderlas
            with buffer_lock:
                buffer_lecturas[:0] = lote


def escuchar_comandos():
    """Recibe comandos de la cola "comando" y los reenvía al ESP32 por serial.

    El backend manda un JSON tipo:
      {"Dispositivo":"invernadero-01","Comando":"LUZ","Valor":"ON"}
    Se traduce al protocolo de texto del firmware v3:
      LUZ/ON   -> "LUZ:ON\\n"        LUZ/OFF  -> "LUZ:OFF\\n"
      BOMBA/ON -> "BOMBA:ON\\n"      BOMBA/OFF-> "BOMBA:OFF\\n"
      RIEGO    -> "RIEGO:<segundos>\\n" (Valor = duración en segundos)
      DETENER  -> "DETENER\\n"
    """
    conn = SB_COMANDOS_CONNECTION_STRING or SB_CONNECTION_STRING
    if not conn:
        print("[COMANDOS] Sin connection string; no se escuchan comandos.")
        return

    print(f"Escuchando comandos desde la cola {SB_QUEUE_COMANDOS}...")
    while True:
        try:
            with ServiceBusClient.from_connection_string(conn) as cliente:
                with cliente.get_queue_receiver(queue_name=SB_QUEUE_COMANDOS) as receiver:
                    mensajes = receiver.receive_messages(max_message_count=10, max_wait_time=10)
                    for mensaje in mensajes:
                        try:
                            datos = json.loads(str(mensaje))
                            comando = str(datos.get("Comando", datos.get("comando", ""))).upper()
                            valor = str(datos.get("Valor", datos.get("valor", ""))).upper()

                            if comando == "LUZ":
                                escribir_comando("LUZ:ON\n" if valor == "ON" else "LUZ:OFF\n")
                            elif comando == "BOMBA":
                                escribir_comando("BOMBA:ON\n" if valor == "ON" else "BOMBA:OFF\n")
                            elif comando == "RIEGO":
                                # El backend manda la duración en Valor (segundos).
                                try:
                                    segundos = max(1, min(120, int(float(valor))))
                                except (TypeError, ValueError):
                                    segundos = 10
                                escribir_comando(f"RIEGO:{segundos}\n")
                            elif comando == "DETENER":
                                escribir_comando("DETENER\n")
                            elif comando == "VENTANA":
                                print("[COMANDO] VENTANA ignorado (sin control de ventana en el ESP32).")
                            else:
                                print(f"[COMANDO] Desconocido: {comando}")

                            receiver.complete_message(mensaje)
                        except Exception as e:
                            print(f"[ERROR COMANDO] {e}")
                            try:
                                receiver.dead_letter_message(mensaje, reason="error_comando")
                            except Exception:
                                pass
        except Exception as e:
            print(f"[ERROR SERVICE BUS COMANDOS] {e}")
            time.sleep(10)


# Función para tomar la foto y subirla a Azure
def tomar_y_subir_foto():
    timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    nombre_archivo = f"foto_{timestamp}.jpg"

    comando_camara = f"rpicam-still -o {nombre_archivo} --width 1280 --height 720 --nopreview"
    resultado = os.system(comando_camara)

    if resultado != 0:
        print(f"[{timestamp}] Error al capturar la foto.")
        return

    try:
        blob_service_client = BlobServiceClient.from_connection_string(CONNECTION_STRING)
        blob_client = blob_service_client.get_blob_client(container=CONTAINER_NAME, blob=nombre_archivo)

        with open(nombre_archivo, "rb") as data:
            blob_client.upload_blob(data, overwrite=True)

        print(f"[{timestamp}] Foto {nombre_archivo} subida a Azure.")

    except Exception as e:
        print(f"[{timestamp}] Error al subir a Azure: {e}")

    finally:
        if os.path.exists(nombre_archivo):
            os.remove(nombre_archivo)


# Bucle para programar las fotos (cada 360 segundos / 6 minutos)
def bucle_camara():
    intervalo_segundos = 360

    print("Iniciando servicio de cámara y subida a Azure...")
    while True:
        tomar_y_subir_foto()
        time.sleep(intervalo_segundos)


if __name__ == "__main__":
    if not SB_CONNECTION_STRING:
        raise SystemExit("Define la variable de entorno SERVICEBUS_CONNECTION_STRING antes de iniciar.")

    abrir_puerto()
    threading.Thread(target=escuchar_serial, daemon=True).start()
    threading.Thread(target=enviar_a_service_bus, daemon=True).start()
    threading.Thread(target=escuchar_comandos, daemon=True).start()

    try:
        bucle_camara()
    except KeyboardInterrupt:
        print("\nPrograma detenido por el usuario.")
