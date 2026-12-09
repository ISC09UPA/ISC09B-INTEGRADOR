"""Constantes, bitácora y lectura de config.toml (compartido por todos los módulos)."""
import copy
import logging
import os
import sys
from datetime import datetime, timezone

try:
    import tomllib                      # Python 3.11+ (Raspberry Pi OS Bookworm o más nuevo)
except ModuleNotFoundError:             # pragma: no cover
    import tomli as tomllib             # Python 3.10: pip install tomli

CARPETA = os.path.dirname(os.path.abspath(__file__))
DATOS = os.path.join(CARPETA, "datos")

# 1 Norte, 2 Sur, 3 Este, 4 Oeste (igual que el backend y Docs/CONTRATO_TELEMETRIA.md)
CARRILES = {1: "norte", 2: "sur", 3: "este", 4: "oeste"}
NUMERO = {v: k for k, v in CARRILES.items()}
FASE_DE = {1: "NorteSur", 2: "NorteSur", 3: "EsteOeste", 4: "EsteOeste"}
FASES = ("NorteSur", "EsteOeste")
OTRA = {"NorteSur": "EsteOeste", "EsteOeste": "NorteSur"}

log = logging.getLogger("cruce")


def configurar_bitacora(nivel=logging.INFO):
    logging.basicConfig(level=nivel, format="%(asctime)s %(levelname)-7s %(message)s", datefmt="%H:%M:%S",
                        stream=sys.stdout)
    # la librería de IoT Hub imprime trazas enormes en cada reconexión; nosotros ya avisamos en español
    logging.getLogger("azure").setLevel(logging.CRITICAL)
    logging.getLogger("paho").setLevel(logging.CRITICAL)


def ahora_iso():
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%fZ")


PREDETERMINADA = {
    "dispositivo": {"id": "raspberry-cruce-01"},
    # Carriles que existen en la maqueta. La nuestra: 2 calles de un sentido -> norte (calle 1) y este (calle 2)
    "maqueta": {"carriles": ["norte", "este"]},
    "nube": {"api": "", "clave_dispositivo": "", "iothub_conexion": "", "iothub_websockets": True,
             "intervalo_telemetria": 5, "intervalo_comandos": 5, "intervalo_camara": 1},
    "semaforo": {"modo_inicial": "adaptativo", "verde_fijo": 30, "amarillo": 3, "todo_rojo": 1,
                 "verde_minimo": 8, "verde_maximo": 90, "plan_caduca_min": 5},
    "peatonal": {"cruce_seg": 8, "acortar_verde_a": 5},
    # fuente: "camara" (solo hay autos si la cámara los ve; los IR de respaldo) o "sensores" (los IR)
    "conteo": {"fuente": "camara", "tiempo_minimo_entre_autos_ms": 400, "cola_maxima": 40},
    # Igual que la PCB (J4/J5). 0 = no conectado.
    "pines": {"leds_activo_en_alto": True, "sensores_activo_en_bajo": True, "boton_activo_en_bajo": True,
              "boton_peatonal": 4, "boton_modo": 21, "buzzer": 18, "peaton": [0, 8],
              "semaforos": {"norte": [5, 6, 13], "sur": [0, 0, 0], "este": [19, 26, 20], "oeste": [0, 0, 0]},
              "sensores": {"norte": [24, 25], "sur": [0, 0], "este": [17, 27], "oeste": [0, 0]}},
    "camara": {"tipo": "picamera", "indice_usb": 0, "resolucion": [960, 540], "girar_180": False,
               "zoom": 1.0, "enfoque": "auto", "ajustar_aspecto": True, "vista_en_vivo": 8081,
               "umbral_diferencia": 30, "escala": 1.6, "largo_auto": 1.6, "area_minima": 0.3,
               "calidad_jpeg": 85,
               "zonas": {"norte": [0.40, 0.00, 0.20, 0.38], "sur": [0.40, 0.62, 0.20, 0.38],
                         "este": [0.62, 0.40, 0.38, 0.20], "oeste": [0.00, 0.40, 0.38, 0.20]}},
}


def carriles_activos(cfg):
    """Números de los carriles que existen en la maqueta, p. ej. [1, 3] para norte y este."""
    nombres = cfg.get("maqueta", {}).get("carriles") or list(CARRILES.values())
    activos = sorted({NUMERO[str(n).strip().lower()] for n in nombres if str(n).strip().lower() in NUMERO})
    if not activos:
        raise ValueError("[maqueta] carriles debe tener al menos uno de: norte, sur, este, oeste")
    return activos


def _mezclar(base, extra):
    for k, v in extra.items():
        if isinstance(v, dict) and isinstance(base.get(k), dict):
            _mezclar(base[k], v)
        else:
            base[k] = v
    return base


def cargar_config(ruta=None):
    ruta = ruta or os.path.join(CARPETA, "config.toml")
    cfg = copy.deepcopy(PREDETERMINADA)
    if os.path.exists(ruta):
        with open(ruta, "rb") as f:
            _mezclar(cfg, tomllib.load(f))
    else:
        log.warning("No existe %s: se usan los valores predeterminados (copia config.ejemplo.toml)", ruta)
    validar_pines(cfg)
    carriles_activos(cfg)
    os.makedirs(DATOS, exist_ok=True)
    return cfg


def validar_pines(cfg):
    """Evita los errores típicos de cableado: un pin usado dos veces o semáforos de fases distintas juntos."""
    p = cfg["pines"]
    usos = {}

    def usar(pin, quien):
        if pin:
            usos.setdefault(int(pin), []).append(quien)

    for carril, pines in p["semaforos"].items():
        if carril not in NUMERO or len(pines) != 3:
            raise ValueError(f"[pines.semaforos] {carril} debe ser [rojo, amarillo, verde]")
        for color, pin in zip(("rojo", "amarillo", "verde"), pines):
            usar(pin, f"semaforo:{FASE_DE[NUMERO[carril]]}:{color}:{carril}")
    for carril, pines in p["sensores"].items():
        if carril not in NUMERO or len(pines) != 2:
            raise ValueError(f"[pines.sensores] {carril} debe ser [llegada, paso]")
        usar(pines[0], f"sensor:{carril}:llegada")
        usar(pines[1], f"sensor:{carril}:paso")
    usar(p.get("boton_peatonal"), "boton")
    usar(p.get("boton_modo"), "boton_modo")
    usar(p.get("buzzer"), "buzzer")
    peaton = p.get("peaton") or [0, 0]
    usar(peaton[0], "peaton:rojo")
    usar(peaton[1], "peaton:verde")

    for pin, quienes in usos.items():
        if pin < 2 or pin > 27:
            raise ValueError(f"GPIO{pin} no existe en la Raspberry (usa números BCM 2 a 27)")
        if len(quienes) == 1:
            continue
        # compartir solo se permite entre semáforos de la MISMA fase y el MISMO color
        if all(q.startswith("semaforo:") for q in quienes):
            claves = {tuple(q.split(":")[1:3]) for q in quienes}
            if len(claves) == 1:
                continue
        raise ValueError(f"GPIO{pin} está asignado a varias cosas: {', '.join(quienes)}")
