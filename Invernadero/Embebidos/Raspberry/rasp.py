import os
import json
import time
import re
import threading
from datetime import datetime
from azure.storage.blob import BlobServiceClient
from azure.servicebus import ServiceBusClient, ServiceBusMessage
import serial

# CONFIGURACIÓN
PUERTO_SERIAL = '/dev/ttyUSB0'
BAUD_RATE = 115200

CONNECTION_STRING = ""
CONTAINER_NAME = "tsukkistorage"

SB_CONNECTION_STRING = ""
SB_QUEUE_NAME = "lecturas"

INTERVALO_ENVIO_SB = 180          # 3 minutos

# Buffer compartido entre el hilo serial y el hilo de envío
buffer_lecturas = []
buffer_lock = threading.Lock()

def parsear_reporte(lineas):
    texto = "\n".join(lineas)

    resultado_temperatura = re.search(
        r"^\s*Temperatura\s*:\s*([\d.,]+)\s*°C",
        texto,
        re.IGNORECASE | re.MULTILINE,
    )
    temperatura = (
        float(resultado_temperatura.group(1).replace(",", "."))
        if resultado_temperatura
        else None
    )
    resultado_nivel = re.search(r"^\s*Nivel\s*:\s*(.+?)\s*$", texto, re.IGNORECASE | re.MULTILINE)
    if not resultado_nivel:
        raise ValueError("No encontré el dato: Nivel del tanque")
    nivel_tanque = resultado_nivel.group(1).strip().upper()

    sensores = []
    for i in range(1, 5):
        resultado_humedad = re.search(
            rf"^\s*Sensor\s*{i}\b.*?\bHumedad\s*:\s*([\d.,]+)\s*%",
            texto,
            re.IGNORECASE | re.MULTILINE,
        )
        if not resultado_humedad:
            raise ValueError(f"No encontré la humedad del Sensor {i}")
        sensores.append({
            "maceta": f"Sensor {i}",
            "humedad": float(resultado_humedad.group(1).replace(",", ".")),
        })

    return {
        "dispositivo": "invernadero-01",
        "temperaturaC": temperatura,
        "nivelTanque": nivel_tanque,
        "macetas": sensores,
    }

def escuchar_serial():
    print(f"Iniciando escucha del puerto serial en {PUERTO_SERIAL}...")
    try:
        puerto = serial.Serial(PUERTO_SERIAL, BAUD_RATE, timeout=1)
        puerto.flush()

        bloque = []

        while True:
            linea = puerto.readline().decode("utf-8", errors="ignore").strip()

            if "====" in linea:
                if bloque:
                    try:
                        lectura = parsear_reporte(bloque)
                        with buffer_lock:
                            buffer_lecturas.append(lectura)
                        print("[LECTURA]", lectura)
                    except ValueError as e:
                        print(f"[ERROR SERIAL] {e}")

                    bloque.clear()

                continue

            if linea:
                bloque.append(linea)

    except Exception as e:
        print(f"[ERROR SERIAL] No se pudo abrir el puerto: {e}")


def enviar_a_service_bus():
    """Cada INTERVALO_ENVIO_SB segundos manda lo acumulado como UN solo mensaje."""
    print("Iniciando envío periódico a Service Bus...")
    while True:
        time.sleep(INTERVALO_ENVIO_SB)

        # Tomamos lo acumulado y vaciamos el buffer
        with buffer_lock:
            if not buffer_lecturas:
                continue
            lote = buffer_lecturas.copy()
            buffer_lecturas.clear()

        payload = {
            "dispositivo": "invernadero-01",
            "enviado": datetime.now().isoformat(),
            "lecturas": lote
        }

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


# Función para tomar la foto y subirla a Azure
def tomar_y_subir_foto():
    timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    nombre_archivo = f"foto_{timestamp}.jpg"
    
    comando_camara = f"libcamera-still -o {nombre_archivo} --width 1280 --height 720 --nopreview"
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

# Bucle para programar las 10 fotos por hora (cada 360 segundos / 6 minutos)
def bucle_camara():
    # 360 s * 10 veces = 10 veces por hora
    # 180 s * 10 veces = 10 veces por 30 min
    intervalo_segundos = 180
    
    print("Iniciando servicio de cámara y subida a Azure...")
    while True:
        tomar_y_subir_foto()
        time.sleep(intervalo_segundos)


if __name__ == "__main__":
    if not SB_CONNECTION_STRING:
        raise SystemExit("Define la variable de entorno SERVICEBUS_CONNECTION_STRING antes de iniciar.")
    threading.Thread(target=escuchar_serial, daemon=True).start()
    threading.Thread(target=enviar_a_service_bus, daemon=True).start()

    try:
        bucle_camara()
    except KeyboardInterrupt:
        print("\nPrograma detenido por el usuario.")
