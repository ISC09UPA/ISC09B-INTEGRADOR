"""
Cámara del cruce: estima la DENSIDAD (0-100) de cada carril, CUENTA los autos que ve y prepara la foto
que ve la app.

Método (ligero, corre en la Raspberry sin internet):
  1. Se guarda una foto del cruce VACÍO (referencia) con  probar_hardware.py calibrar.
  2. En cada foto nueva se compara contra la referencia, píxel por píxel y en color, dentro del rectángulo
     de cada carril ([camara.zonas] en config.toml).
  3. Densidad = % de píxeles que cambiaron × escala (tope 100).
     Autos = manchas que cambiaron dentro de la zona (una mancha larga = varios autos pegados en fila,
     según el largo de un auto: largo_auto, ajustable desde la cámara en vivo).
  4. Cuando los sensores IR dicen que un carril está vacío, la referencia de ese carril se
     actualiza poco a poco: así se adapta a cambios de luz del salón.

Esta densidad se manda en cada "lectura" y el backend la combina con los IR (fusión 60 % IR + 40 % cámara).

Motores:
  opencv -> con OpenCV (sudo apt install python3-opencv): cámara oficial o USB.
  numpy  -> SIN OpenCV, solo con lo que ya trae Raspberry Pi OS (Picamera2 + numpy + PIL):
            sirve con la cámara oficial aunque la Raspberry no tenga internet para instalar nada.
"""
import io
import json
import os
import threading
import time
from collections import deque
from datetime import datetime
from urllib.parse import parse_qs, urlparse

from comun import CARRILES, DATOS, NUMERO, carriles_activos, log

try:
    import cv2
except ImportError:
    cv2 = None
try:
    import numpy as np
except ImportError:
    np = None
try:
    from PIL import Image, ImageDraw
except ImportError:
    Image = ImageDraw = None

REFERENCIA = os.path.join(DATOS, "referencia.png")
AJUSTES = os.path.join(DATOS, "camara_ajustes.json")     # largo de un auto elegido en la cámara en vivo


def _picamera_instalada():
    try:
        import picamera2  # noqa: F401
        return True
    except Exception:
        return False


def motor():
    """'opencv', 'numpy' (cámara oficial sin OpenCV) o None si no hay cómo usar la cámara."""
    if cv2 is not None and np is not None:
        return "opencv"
    if np is not None and Image is not None and _picamera_instalada():
        return "numpy"
    return None


def disponible():
    return motor() is not None


def que_falta():
    """Texto para el usuario cuando la cámara no se puede usar."""
    faltan = [n for n, ok in (("numpy", np is not None), ("PIL", Image is not None),
                              ("picamera2", _picamera_instalada())) if not ok]
    return ("falta " + ", ".join(faltan) if faltan else "falta OpenCV") + \
        " (con internet: sudo apt install python3-opencv python3-picamera2)"


def leer_imagen(ruta):
    """Imagen BGR (como OpenCV) desde un archivo, o None."""
    if cv2 is not None:
        return cv2.imread(ruta)
    with Image.open(ruta) as im:
        return np.ascontiguousarray(np.asarray(im.convert("RGB"))[:, :, ::-1])


def guardar_imagen(ruta, img):
    if cv2 is not None:
        cv2.imwrite(ruta, img)
    else:
        Image.fromarray(np.ascontiguousarray(img[:, :, ::-1])).save(ruta)


def _rellenar(img, x0, y0, x1, y1, color):
    """Rectángulo relleno (incluye x1, y1), igual que cv2.rectangle(..., -1)."""
    img[max(0, y0):y1 + 1, max(0, x0):x1 + 1] = color


def _desenfocar(img):
    """Suaviza el ruido de la cámara: Gaussiano 5x5 con OpenCV o promedio 5x5 (imagen integral) con numpy."""
    if cv2 is not None:
        return cv2.GaussianBlur(img, (5, 5), 0).astype(np.float32)
    f = np.pad(img.astype(np.float64), ((2, 2), (2, 2), (0, 0)), mode="edge")
    s = np.pad(f.cumsum(0).cumsum(1), ((1, 0), (1, 0), (0, 0)))
    h, w = img.shape[:2]
    caja = s[5:5 + h, 5:5 + w] - s[0:h, 5:5 + w] - s[5:5 + h, 0:w] + s[0:h, 0:w]
    return (caja / 25.0).astype(np.float32)


def leer_ajustes():
    """Ajustes hechos desde la cámara en vivo (largo de un auto, zonas de cada calle)."""
    try:
        with open(AJUSTES, encoding="utf-8") as f:
            datos = json.load(f)
            return datos if isinstance(datos, dict) else {}
    except (OSError, ValueError):
        return {}


def guardar_ajustes(**cambios):
    datos = leer_ajustes()
    datos.update(cambios)
    try:
        with open(AJUSTES, "w", encoding="utf-8") as f:
            json.dump(datos, f, indent=1)
    except OSError as e:
        log.warning("No se pudieron guardar los ajustes de la cámara (%s)", e)


def _componentes(mascara):
    """Manchas de una máscara booleana: lista de (área_px, x0, y0, x1, y1).
    Primero se quita el ruido (puntitos sueltos) y se cierran huecos chicos, para que un auto de varios
    colores o con ventanas no cuente como 2."""
    if mascara.size == 0:
        return []
    if cv2 is not None:
        m = mascara.astype(np.uint8)
        m = cv2.morphologyEx(m, cv2.MORPH_OPEN, np.ones((3, 3), np.uint8))
        m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, np.ones((7, 7), np.uint8))
        _, _, stats, _ = cv2.connectedComponentsWithStats(m, connectivity=8)
        return [(int(a), int(x), int(y), int(x + w), int(y + h)) for x, y, w, h, a in stats[1:]]
    # sin OpenCV: bloques de 4x4 px y recorrido de vecinos (8 direcciones)
    b = 4
    h, w = mascara.shape
    hb, wb = h // b, w // b
    if hb == 0 or wb == 0:
        return []
    # un bloque cuenta si al menos 25 % cambió: eso junta huecos chicos del mismo auto (ventanas)
    bloques = mascara[:hb * b, :wb * b].reshape(hb, b, wb, b).mean(axis=(1, 3)) >= 0.25
    visto = np.zeros_like(bloques)
    manchas = []
    for i, j in zip(*np.nonzero(bloques)):
        if visto[i, j]:
            continue
        visto[i, j] = True
        pila, area, y0, y1, x0, x1 = [(i, j)], 0, i, i, j, j
        while pila:
            a, c = pila.pop()
            area += 1
            y0, y1, x0, x1 = min(y0, a), max(y1, a), min(x0, c), max(x1, c)
            for na in (a - 1, a, a + 1):
                for nc in (c - 1, c, c + 1):
                    if 0 <= na < hb and 0 <= nc < wb and bloques[na, nc] and not visto[na, nc]:
                        visto[na, nc] = True
                        pila.append((na, nc))
        manchas.append((area * b * b, x0 * b, y0 * b, (x1 + 1) * b, (y1 + 1) * b))
    return manchas


def contar_autos(mascara, vertical, largo_auto=1.0, area_minima=0.3):
    """Autos dentro de la zona de una calle. mascara: píxeles que cambiaron contra el cruce vacío.
    vertical: la calle va de arriba a abajo (si no, de lado a lado).
    largo_auto: largo de un auto medido en anchos de calle (1.0 = tan largo como ancha es la calle).
    Una mancha más larga que un auto son varios autos pegados en la fila."""
    alto, ancho = mascara.shape[:2]
    calle = ancho if vertical else alto
    largo = max(4.0, float(largo_auto) * calle)
    area_auto = largo * calle * 0.5                           # lo que tapa un auto (aprox.)
    area_min = float(area_minima) * area_auto                 # menos de esto es ruido, una mano o una sombra
    # pedazos del MISMO auto (un auto negro sobre el asfalto se ve partido): se juntan los que quedan
    # a menos de 1/4 de auto de distancia a lo largo de la calle
    manchas = [list(m) for m in _componentes(mascara) if m[0] >= 0.05 * area_auto]
    jx = 0.25 * (calle if vertical else largo)
    jy = 0.25 * (largo if vertical else calle)
    juntas = True
    while juntas and len(manchas) > 1:
        juntas = False
        for i in range(len(manchas)):
            for j in range(i + 1, len(manchas)):
                a, b = manchas[i], manchas[j]
                if a[1] - jx <= b[3] and b[1] - jx <= a[3] and a[2] - jy <= b[4] and b[2] - jy <= a[4]:
                    manchas[i] = [a[0] + b[0], min(a[1], b[1]), min(a[2], b[2]), max(a[3], b[3]), max(a[4], b[4])]
                    del manchas[j]
                    juntas = True
                    break
            if juntas:
                break
    autos = 0
    for area, x0, y0, x1, y1 in manchas:
        if area < area_min:
            continue
        extension = (y1 - y0) if vertical else (x1 - x0)
        autos += max(1, int(extension / largo + 0.35))
    return autos


class Camara:
    """Abre la cámara oficial (Picamera2) o una USB (OpenCV). leer() regresa una imagen BGR."""

    def __init__(self, cfg):
        c = cfg["camara"]
        self.tipo = c["tipo"]
        self.ancho, self.alto = (int(v) for v in c["resolucion"])
        self.girar = bool(c.get("girar_180"))
        self._cam = None
        if self.tipo == "picamera":
            from picamera2 import Picamera2               # sudo apt install python3-picamera2
            self._cam = Picamera2()
            self._configurar_picamera(c)
        elif self.tipo == "usb":
            if cv2 is None:
                raise RuntimeError("la cámara USB necesita OpenCV (sudo apt install python3-opencv); "
                                   "sin OpenCV usen la cámara oficial: [camara] tipo = \"picamera\"")
            self._cam = cv2.VideoCapture(int(c.get("indice_usb", 0)))
            self._cam.set(cv2.CAP_PROP_FRAME_WIDTH, self.ancho)
            self._cam.set(cv2.CAP_PROP_FRAME_HEIGHT, self.alto)
            if not self._cam.isOpened():
                raise RuntimeError(f"No se pudo abrir la cámara USB {c.get('indice_usb', 0)}")
        else:
            raise RuntimeError(f"tipo de cámara desconocido: {self.tipo}")

    # ---------------- cámara oficial: vista completa, zoom y enfoque ----------------
    def _configurar_picamera(self, c):
        cam = self._cam
        ancho_s, alto_s = (cam.camera_properties.get("PixelArraySize") or (0, 0))[:2]
        if c.get("ajustar_aspecto", True) and ancho_s and alto_s:
            # misma forma que el sensor: si no, la Camera Module 3 (16:9) recorta los lados para hacer 4:3
            self.alto = int(round(self.ancho * alto_s / ancho_s / 2)) * 2
        # "RGB888" de Picamera2 entrega los bytes en orden BGR, el mismo de OpenCV
        config = cam.create_video_configuration(main={"size": (self.ancho, self.alto), "format": "RGB888"})
        modo = self._modo_vista_completa(ancho_s, alto_s)
        if modo:
            # sin esto Picamera2 puede elegir un modo del sensor que solo ve el CENTRO (se ve con zoom).
            # "sensor" sirve en Picamera2 nuevas; el tamaño "raw" fuerza el mismo modo en las viejas.
            config["sensor"] = {"output_size": tuple(modo["size"]), "bit_depth": modo.get("bit_depth", 10)}
            crudo = dict(config.get("raw") or {})
            crudo["size"] = tuple(modo["size"])
            config["raw"] = crudo
        try:
            cam.configure(config)
        except Exception:
            config.pop("sensor", None)
            try:
                cam.configure(config)
            except Exception:
                config.pop("raw", None)
                cam.configure(config)
        try:
            usado = (cam.camera_configuration() or {}).get("raw", {}).get("size")
            if usado and modo:
                modo = dict(modo, size=tuple(usado))
        except Exception:
            pass
        cam.start()
        self._aplicar_zoom(float(c.get("zoom", 1.0) or 1.0))
        self._enfocar(str(c.get("enfoque", "auto")).strip().lower())
        time.sleep(1.0)                                   # deja que ajuste la exposición
        vista = "COMPLETA" if modo else "elegida por la cámara, puede estar recortada"
        log.info("Cámara %s: %dx%d, modo del sensor %s (vista " + vista + "), zoom %.1f, enfoque %s",
                 cam.camera_properties.get("Model", "?"), self.ancho, self.alto,
                 "x".join(map(str, modo["size"])) if modo else "automático", float(c.get("zoom", 1.0) or 1.0),
                 c.get("enfoque", "auto") if "AfMode" in cam.camera_controls else "fijo (se ajusta girando el lente)")

    def _modo_vista_completa(self, ancho_s, alto_s):
        """El modo más chico del sensor que ve TODO el campo de visión (no solo el centro)."""
        try:
            modos = list(self._cam.sensor_modes)
        except Exception:
            return None
        completos = []
        for m in modos:
            limites = m.get("crop_limits") or (0, 0, 0, 0)
            if ancho_s and limites[2] >= ancho_s * 0.95 and limites[3] >= alto_s * 0.95:
                completos.append(m)
        grandes = [m for m in completos if m["size"][0] >= self.ancho and m["size"][1] >= self.alto]
        candidatos = grandes or completos
        return min(candidatos, key=lambda m: m["size"][0] * m["size"][1]) if candidatos else None

    def _aplicar_zoom(self, zoom):
        """zoom 1 = todo lo que ve el sensor; 2 = el doble de cerca (recorte centrado)."""
        try:
            maximo = self._cam.camera_controls.get("ScalerCrop", (None, None))[1] \
                or self._cam.camera_properties.get("ScalerCropMaximum")
            if not maximo:
                return
            x, y, w, h = maximo
            zoom = max(1.0, zoom)
            aspecto = self.ancho / self.alto
            cw = w / zoom
            ch = cw / aspecto
            if ch > h / zoom:
                ch = h / zoom
                cw = ch * aspecto
            self._cam.set_controls({"ScalerCrop": (int(x + (w - cw) / 2), int(y + (h - ch) / 2), int(cw), int(ch))})
        except Exception as e:
            log.warning("No se pudo ajustar el zoom de la cámara (%s)", e)

    def _enfocar(self, enfoque):
        """Camera Module 3: 'auto' enfoca una vez al arrancar, 'continuo' siempre, o un número en
        dioptrías (1 / metros: 2.5 = a 40 cm). Las cámaras 1 y 2 tienen foco fijo: se gira el lente."""
        if "AfMode" not in self._cam.camera_controls:
            return
        try:
            from libcamera import controls
            manual, automatico, continuo = (controls.AfModeEnum.Manual, controls.AfModeEnum.Auto,
                                            controls.AfModeEnum.Continuous)
        except Exception:
            manual, automatico, continuo = 0, 1, 2
        try:
            if enfoque == "continuo":
                self._cam.set_controls({"AfMode": continuo})
            elif enfoque in ("auto", "", "automatico", "automático"):
                self._cam.set_controls({"AfMode": automatico})
                if hasattr(self._cam, "autofocus_cycle"):
                    listo = self._cam.autofocus_cycle()
                    log.info("Cámara: enfoque automático %s", "listo" if listo else "sin éxito (revisen la luz)")
            else:
                self._cam.set_controls({"AfMode": manual, "LensPosition": float(enfoque)})
        except Exception as e:
            log.warning("No se pudo enfocar la cámara (%s)", e)

    def leer(self):
        if self.tipo == "picamera":
            img = self._cam.capture_array()
        else:
            ok, img = self._cam.read()
            if not ok:
                return None
            if img.shape[1] != self.ancho:
                img = cv2.resize(img, (self.ancho, self.alto))
        if img is not None and img.ndim == 3 and img.shape[2] == 4:
            img = img[:, :, :3]
        if img is not None and self.girar:
            img = cv2.rotate(img, cv2.ROTATE_180) if cv2 is not None else np.ascontiguousarray(img[::-1, ::-1])
        return img

    def cerrar(self):
        try:
            if self.tipo == "picamera":
                self._cam.stop()
                self._cam.close()
            else:
                self._cam.release()
        except Exception:
            pass


class EstimadorDensidad:
    def __init__(self, cfg):
        c = cfg["camara"]
        self.umbral = int(c["umbral_diferencia"])
        self.escala = float(c["escala"])
        self.largo_auto = float(c.get("largo_auto", 1.6))
        self.area_minima = float(c.get("area_minima", 0.3))
        self.calidad = int(c.get("calidad_jpeg", 85))
        # lo que se ajustó en la cámara en vivo (botones +/- y zonas dibujadas) gana sobre config.toml
        ajustes = leer_ajustes()
        try:
            self.largo_auto = float(ajustes.get("largo_auto", self.largo_auto))
        except (TypeError, ValueError):
            pass
        if not 0.3 <= self.largo_auto <= 3.0:
            self.largo_auto = float(c.get("largo_auto", 1.6))
        self.autos = {}
        self._historial = {}
        activos = carriles_activos(cfg)
        self.zonas = {NUMERO[n]: list(z) for n, z in c["zonas"].items() if n in NUMERO and NUMERO[n] in activos}
        firma_vista = "v2|{}|{}|{}".format(c.get("resolucion"), c.get("zoom", 1.0), c.get("ajustar_aspecto", True))
        zonas_guardadas = ajustes.get("zonas") or {}
        if zonas_guardadas and ajustes.get("vista_zonas") != firma_vista:
            log.warning("La vista de la cámara cambió: dibujen otra vez las zonas de cada calle en la cámara en vivo")
            zonas_guardadas = {}
        for nombre, rect in zonas_guardadas.items():
            try:
                if nombre in NUMERO and NUMERO[nombre] in self.zonas and len(rect) == 4:
                    self.zonas[NUMERO[nombre]] = [float(v) for v in rect]
            except (TypeError, ValueError):
                pass
        self._guardar_automatica = True
        self.referencia = None
        # la referencia solo sirve con la misma vista de la cámara (resolución, zoom, versión del ajuste)
        self.firma = "v2|{}|{}|{}".format(c.get("resolucion"), c.get("zoom", 1.0), c.get("ajustar_aspecto", True))
        try:
            with open(REFERENCIA + ".firma", encoding="utf-8") as f:
                misma_vista = f.read().strip() == self.firma
        except OSError:
            misma_vista = False
        if os.path.exists(REFERENCIA) and not misma_vista:
            log.warning("La vista de la cámara cambió: con el cruce VACÍO se toma una nueva foto de referencia "
                        "(o calibren con: python3 probar_hardware.py calibrar)")
        elif os.path.exists(REFERENCIA):
            try:
                ref = leer_imagen(REFERENCIA)
                if ref is not None:
                    self.referencia = self._preparar(ref)
            except Exception as e:
                log.warning("No se pudo leer la foto de referencia (%s): se toma una nueva", e)

    @staticmethod
    def _preparar(img):
        # se compara en color (no en gris): un auto rojo y el asfalto gris pueden tener el mismo brillo
        return _desenfocar(img)

    def _rect(self, carril, forma):
        alto, ancho = forma[:2]
        x, y, w, h = self.zonas[carril]
        x0, y0 = int(x * ancho), int(y * alto)
        return x0, y0, max(x0 + 1, int((x + w) * ancho)), max(y0 + 1, int((y + h) * alto))

    def ajustar_largo(self, delta=0.0):
        """Cambia el largo de un auto (en anchos de calle) y lo guarda para los siguientes arranques."""
        if delta:
            self.largo_auto = round(min(3.0, max(0.3, self.largo_auto + float(delta))), 2)
            guardar_ajustes(largo_auto=self.largo_auto)
            log.info("Cámara: largo de un auto = %.1f anchos de calle", self.largo_auto)
        return f"{self.largo_auto:.1f}"

    def cambiar_zona(self, nombre, rect):
        """Nueva zona [x, y, ancho, alto] (fracciones 0-1) de una calle, dibujada en la cámara en vivo."""
        carril = NUMERO.get(nombre)
        if carril not in self.zonas:
            return "Esa calle no existe en la maqueta"
        x, y, w, h = (min(1.0, max(0.0, float(v))) for v in rect)
        w, h = min(w, 1.0 - x), min(h, 1.0 - y)
        if w < 0.03 or h < 0.03:
            return "La zona es muy chica: arrastren un rectángulo más grande sobre la calle"
        self.zonas[carril] = [round(x, 3), round(y, 3), round(w, 3), round(h, 3)]
        self._historial.pop(carril, None)
        zonas = {CARRILES[c]: z for c, z in self.zonas.items()}
        guardar_ajustes(zonas=zonas, vista_zonas=self.firma)
        log.info("Cámara: zona de %s = %s", nombre, self.zonas[carril])
        return "Zona guardada. Revisen que el rectángulo cubra la calle donde se forma la fila."

    def guardar_referencia(self, img):
        guardar_imagen(REFERENCIA, img)
        with open(REFERENCIA + ".firma", "w", encoding="utf-8") as f:
            f.write(self.firma)
        self.referencia = self._preparar(img)

    def calcular(self, img, carriles_vacios=()):
        """{carril: densidad 0-100}. carriles_vacios: los que los IR reportan sin autos."""
        actual = self._preparar(img)
        if self.referencia is None or self.referencia.shape != actual.shape:
            log.warning("Cámara sin referencia del cruce vacío: se toma la foto actual. "
                        "Calibren con: venv/bin/python probar_hardware.py calibrar")
            self.referencia = actual.copy()
            if self._guardar_automatica:
                try:
                    guardar_imagen(REFERENCIA, img)
                    with open(REFERENCIA + ".firma", "w", encoding="utf-8") as f:
                        f.write(self.firma)
                except Exception:
                    pass
        cambio = np.abs(actual - self.referencia).max(axis=2) > self.umbral
        densidades = {}
        autos = {}
        for carril in self.zonas:
            x0, y0, x1, y1 = self._rect(carril, img.shape)
            ocupado = float(cambio[y0:y1, x0:x1].mean()) if y1 > y0 and x1 > x0 else 0.0
            densidades[carril] = int(min(100, round(ocupado * 100 * self.escala)))
            # autos: mediana de las últimas 3 lecturas (una mano o un parpadeo de luz no cuentan)
            n = contar_autos(cambio[y0:y1, x0:x1], (y1 - y0) > (x1 - x0), self.largo_auto, self.area_minima)
            h = self._historial.setdefault(carril, deque(maxlen=3))
            h.append(n)
            autos[carril] = sorted(h)[len(h) // 2]
            # adaptación lenta a la luz: solo si los IR confirman que el carril está vacío
            if carril in carriles_vacios and densidades[carril] < 25:
                ref = self.referencia[y0:y1, x0:x1]
                ref *= 0.95
                ref += 0.05 * actual[y0:y1, x0:x1]
        self.autos = autos
        return densidades

    @staticmethod
    def _etiqueta(carril, d, autos):
        texto = f"{CARRILES[carril][0].upper()} {d}%"
        if autos is not None and carril in autos:
            n = autos[carril]
            texto += f"  {n} auto" + ("" if n == 1 else "s")
        return texto

    def anotar(self, img, densidades, texto="", autos=None):
        """Foto para la app: rectángulo, % y autos de cada carril, hora y estado del semáforo."""
        if cv2 is None:
            return self._anotar_pil(img, densidades, texto, autos)
        salida = img.copy()
        for carril, d in densidades.items():
            x0, y0, x1, y1 = self._rect(carril, img.shape)
            color = (60, 200, 60) if d < 40 else (0, 200, 255) if d < 75 else (40, 40, 230)
            cv2.rectangle(salida, (x0, y0), (x1 - 1, y1 - 1), color, 2)
            etiqueta = self._etiqueta(carril, d, autos)
            cv2.rectangle(salida, (x0 + 2, y0 + 2), (x0 + 8 + 13 * len(etiqueta), y0 + 24), (0, 0, 0), -1)
            cv2.putText(salida, etiqueta, (x0 + 5, y0 + 19), cv2.FONT_HERSHEY_SIMPLEX, 0.55, color, 2, cv2.LINE_AA)
        pie = datetime.now().strftime("CAM 01  %Y-%m-%d %H:%M:%S") + ("   " + texto if texto else "")
        cv2.rectangle(salida, (0, img.shape[0] - 24), (img.shape[1], img.shape[0]), (0, 0, 0), -1)
        cv2.putText(salida, pie, (6, img.shape[0] - 7), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1, cv2.LINE_AA)
        ok, jpg = cv2.imencode(".jpg", salida, [cv2.IMWRITE_JPEG_QUALITY, getattr(self, "calidad", 85)])
        return jpg.tobytes() if ok else None

    def _anotar_pil(self, img, densidades, texto="", autos=None):
        """Lo mismo que anotar() pero sin OpenCV (PIL), para la cámara oficial sin internet."""
        alto, ancho = img.shape[:2]
        foto = Image.fromarray(np.ascontiguousarray(img[:, :, ::-1]))       # BGR -> RGB
        d = ImageDraw.Draw(foto)
        for carril, dens in densidades.items():
            x0, y0, x1, y1 = self._rect(carril, img.shape)
            color = (60, 200, 60) if dens < 40 else (255, 200, 0) if dens < 75 else (230, 40, 40)
            d.rectangle([x0, y0, x1 - 1, y1 - 1], outline=color, width=2)
            etiqueta = self._etiqueta(carril, dens, autos)
            d.rectangle([x0 + 2, y0 + 2, x0 + 10 + 7 * len(etiqueta), y0 + 18], fill=(0, 0, 0))
            d.text((x0 + 6, y0 + 5), etiqueta, fill=color)
        pie = datetime.now().strftime("CAM 01  %Y-%m-%d %H:%M:%S") + ("   " + texto if texto else "")
        d.rectangle([0, alto - 20, ancho, alto], fill=(0, 0, 0))
        d.text((6, alto - 15), pie, fill=(255, 255, 255))
        salida = io.BytesIO()
        foto.save(salida, "JPEG", quality=getattr(self, "calidad", 85))
        return salida.getvalue()


def imagen_virtual(cfg, colas, capacidad=12):
    """Cruce dibujado para el modo --virtual: autitos dentro de la zona de cada carril."""
    ancho, alto = (int(v) for v in cfg["camara"]["resolucion"])
    img = np.full((alto, ancho, 3), (70, 110, 60), np.uint8)               # pasto
    est = EstimadorDensidad.__new__(EstimadorDensidad)
    activos = carriles_activos(cfg)
    est.zonas = {NUMERO[n]: z for n, z in cfg["camara"]["zonas"].items() if n in NUMERO and NUMERO[n] in activos}
    for carril in est.zonas:                                # asfalto: la calle completa, no solo la zona
        x0, y0, x1, y1 = est._rect(carril, img.shape)
        if (y1 - y0) > (x1 - x0):
            _rellenar(img, x0, 0, x1, alto - 1, (85, 85, 85))
        else:
            _rellenar(img, 0, y0, ancho - 1, y1, (85, 85, 85))
    for carril, n in colas.items():
        if carril not in est.zonas:
            continue
        x0, y0, x1, y1 = est._rect(carril, img.shape)
        vertical = (y1 - y0) > (x1 - x0)
        largo = (y1 - y0) if vertical else (x1 - x0)
        paso = largo / capacidad
        # la fila empieza en la línea de alto (lado del centro del cruce)
        hacia_centro = {1: 1, 2: -1, 3: -1, 4: 1}[carril]
        for i in range(min(n, capacidad)):
            k = (capacidad - 1 - i) if hacia_centro == 1 else i
            if vertical:
                a, b = y0 + int(k * paso) + 2, y0 + int((k + 1) * paso) - 2
                _rellenar(img, x0 + 4, a, x1 - 4, b, (30, 30, 200))
            else:
                a, b = x0 + int(k * paso) + 2, x0 + int((k + 1) * paso) - 2
                _rellenar(img, a, y0 + 4, b, y1 - 4, (200, 120, 30))
    return img


class VistaEnVivo:
    """Video en vivo de la cámara (unas 8 fotos por segundo) para apuntarla y enfocarla.
    Escucha SOLO en 127.0.0.1 de la Raspberry; 8_VER_CAMARA_EN_VIVO.bat lo pasa a la laptop por ssh
    (http://localhost:8081). No pasa por Azure: la app sigue recibiendo una foto cada pocos segundos."""

    PAGINA = """<!DOCTYPE html><html lang="es"><head><meta charset="utf-8"><title>Cámara en vivo · CruceSmart</title>
<style>body{margin:0;background:#111;color:#ddd;font-family:system-ui,sans-serif;text-align:center}
img{max-width:100%;max-height:78vh;margin-top:10px;border:1px solid #333}p{margin:8px;font-size:14px}
button{font-size:16px;padding:10px 18px;margin:6px;border-radius:8px;border:0;background:#2e7d32;color:#fff;cursor:pointer}
#estado{color:#9ccc65;min-height:20px}</style></head>
<body><div id="marco" style="position:relative;display:inline-block;margin-top:10px;cursor:crosshair">
<img id="video" src="/video" alt="cámara" style="margin-top:0" draggable="false">
<div id="sel" style="position:absolute;border:2px dashed #ffeb3b;display:none;pointer-events:none"></div></div>
<p>Cámara EN VIVO de la Raspberry (para apuntarla y enfocarla).
Los rectángulos son las zonas de cada calle: ahí se cuentan los autos. Zoom y enfoque: [camara] en config.toml.</p>
<p>Zonas: presionen una calle y arrastren el mouse sobre el video para dibujar su rectángulo
(la parte de la calle ANTES del cruce, donde se hace la fila): __BOTONES_ZONAS__</p>
<p>Cuando la cámara ya esté FIJA en su lugar y la calle VACÍA (sin autos ni manos):</p>
<button onclick="calibrar()">Calibrar con el cruce vacío</button><p id="estado"></p>
<p>Tamaño de un auto (cuántos anchos de calle mide de largo): <b id="largo">?</b>
<button onclick="ajustar(-0.1)">−</button><button onclick="ajustar(0.1)">+</button></p>
<p style="color:#999">Pongan 1 carro en cada calle. Si marca "2 autos", presionen +. Si con 2 carros pegados
marca "1 auto", presionen −. Se guarda solo.</p>
<script>async function calibrar(){const e=document.getElementById('estado');e.textContent='Tomando la foto...';
try{const r=await fetch('/calibrar',{method:'POST'});e.textContent=await r.text();}catch(x){e.textContent='No se pudo: '+x;}}
async function ajustar(d){try{const r=await fetch('/ajustar?delta='+d,{method:'POST'});
document.getElementById('largo').textContent=await r.text();}catch(x){}}
ajustar(0);
let zona=null,ini=null;const marco=document.getElementById('marco'),sel=document.getElementById('sel');
function marcar(n,t){zona=n;document.getElementById('estado').textContent='Arrastren sobre el video la zona de la '+t;}
function pos(e){const r=document.getElementById('video').getBoundingClientRect();
return{x:Math.min(Math.max(e.clientX-r.left,0),r.width),y:Math.min(Math.max(e.clientY-r.top,0),r.height),w:r.width,h:r.height};}
marco.addEventListener('mousedown',e=>{if(!zona)return;e.preventDefault();ini=pos(e);sel.style.display='block';mover(e);});
function mover(e){if(!ini)return;const p=pos(e);sel.style.left=Math.min(ini.x,p.x)+'px';sel.style.top=Math.min(ini.y,p.y)+'px';
sel.style.width=Math.abs(p.x-ini.x)+'px';sel.style.height=Math.abs(p.y-ini.y)+'px';}
marco.addEventListener('mousemove',mover);
window.addEventListener('mouseup',async e=>{if(!ini)return;const p=pos(e),a=ini;ini=null;sel.style.display='none';
const q='carril='+zona+'&x='+Math.min(a.x,p.x)/p.w+'&y='+Math.min(a.y,p.y)/p.h+'&w='+Math.abs(p.x-a.x)/p.w+'&h='+Math.abs(p.y-a.y)/p.h;
zona=null;try{const r=await fetch('/zona?'+q,{method:'POST'});document.getElementById('estado').textContent=await r.text();}
catch(x){document.getElementById('estado').textContent='No se pudo: '+x;}});</script>
</body></html>"""

    def __init__(self, puerto, al_calibrar=None, al_ajustar=None, al_zona=None, calles=()):
        from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
        self.al_calibrar = al_calibrar            # función() -> texto, toma la referencia del cruce vacío
        self.al_ajustar = al_ajustar              # función(delta) -> texto, largo de un auto
        self.al_zona = al_zona                    # función(nombre, [x, y, w, h]) -> texto
        botones = "".join(f'<button onclick="marcar(\'{n}\',\'calle {i}\')">Calle {i}</button>'
                          for i, n in enumerate(calles, 1))
        self.pagina = VistaEnVivo.PAGINA.replace("__BOTONES_ZONAS__", botones or "(sin calles)")
        self.clientes = 0
        self._jpg = None
        self._numero = 0
        self._cond = threading.Condition()
        vista = self

        class Manejador(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def do_POST(self):
                texto = "Calibración no disponible"
                if self.path.startswith("/calibrar") and vista.al_calibrar:
                    texto = vista.al_calibrar()
                elif self.path.startswith("/zona") and vista.al_zona:
                    q = parse_qs(urlparse(self.path).query)
                    try:
                        rect = [float(q[k][0]) for k in ("x", "y", "w", "h")]
                        texto = vista.al_zona(q.get("carril", [""])[0], rect)
                    except (KeyError, ValueError):
                        texto = "Datos de la zona incompletos"
                elif self.path.startswith("/ajustar") and vista.al_ajustar:
                    try:
                        delta = float(parse_qs(urlparse(self.path).query).get("delta", ["0"])[0])
                    except ValueError:
                        delta = 0.0
                    texto = vista.al_ajustar(max(-1.0, min(1.0, delta)))
                cuerpo = texto.encode("utf-8")
                self.send_response(200)
                self.send_header("Content-Type", "text/plain; charset=utf-8")
                self.send_header("Content-Length", str(len(cuerpo)))
                self.end_headers()
                self.wfile.write(cuerpo)

            def do_GET(self):
                if self.path.startswith("/video"):
                    return vista._video(self)
                cuerpo = vista.pagina.encode("utf-8")
                self.send_response(200)
                self.send_header("Content-Type", "text/html; charset=utf-8")
                self.send_header("Content-Length", str(len(cuerpo)))
                self.end_headers()
                self.wfile.write(cuerpo)

        class Servidor(ThreadingHTTPServer):
            daemon_threads = True
            allow_reuse_address = True

        self._servidor = Servidor(("127.0.0.1", int(puerto)), Manejador)
        threading.Thread(target=self._servidor.serve_forever, name="camara-en-vivo", daemon=True).start()
        log.info("Cámara en vivo lista en la Raspberry: http://127.0.0.1:%s (en la laptop: 8_VER_CAMARA_EN_VIVO.bat)",
                 puerto)

    def publicar(self, jpg):
        with self._cond:
            self._jpg = jpg
            self._numero += 1
            self._cond.notify_all()

    def _video(self, h):
        h.send_response(200)
        h.send_header("Content-Type", "multipart/x-mixed-replace; boundary=cuadro")
        h.send_header("Cache-Control", "no-cache")
        h.end_headers()
        with self._cond:
            self.clientes += 1
        visto = -1
        try:
            while True:
                with self._cond:
                    self._cond.wait_for(lambda: self._numero != visto, timeout=10)
                    jpg, visto = self._jpg, self._numero
                if not jpg:
                    continue
                h.wfile.write(b"--cuadro\r\nContent-Type: image/jpeg\r\nContent-Length: "
                              + str(len(jpg)).encode() + b"\r\n\r\n" + jpg + b"\r\n")
                h.wfile.flush()
        except (BrokenPipeError, ConnectionResetError, OSError):
            pass
        finally:
            with self._cond:
                self.clientes -= 1

    def cerrar(self):
        self._servidor.shutdown()


class HiloCamara(threading.Thread):
    """Toma una foto por segundo, calcula densidades y autos, y cada N s entrega la foto anotada."""

    def __init__(self, cfg, al_foto, carriles_vacios, info, virtual=None):
        super().__init__(name="camara", daemon=True)
        self.cfg = cfg
        self.al_foto = al_foto                    # función(jpg_bytes)
        self.carriles_vacios = carriles_vacios    # función() -> set de carriles sin autos (IR)
        self.info = info                          # función() -> texto del semáforo para la foto
        self.virtual = virtual                    # HardwareVirtual o None
        self.intervalo_foto = float(cfg["nube"]["intervalo_camara"])
        self._densidades = {}
        self._autos = {}
        self._t_densidades = 0.0
        self._lock = threading.Lock()
        self._detener = threading.Event()
        self.estimador = EstimadorDensidad(cfg)
        self._calibrar = threading.Event()
        self._calibrado = threading.Event()
        self.vista = None
        puerto = int(cfg["camara"].get("vista_en_vivo", 8081) or 0)
        if puerto:
            try:
                self.vista = VistaEnVivo(puerto, al_calibrar=self.pedir_calibracion,
                                         al_ajustar=self.estimador.ajustar_largo,
                                         al_zona=self.estimador.cambiar_zona,
                                         calles=[CARRILES[c] for c in carriles_activos(cfg)])
            except OSError as e:
                log.warning("No se pudo abrir la cámara en vivo en el puerto %s (%s)", puerto, e)
        self.camara = None
        if virtual is None:
            self.camara = Camara(cfg)
        else:
            vacio = imagen_virtual(cfg, {c: 0 for c in carriles_activos(cfg)})
            self.estimador.referencia = EstimadorDensidad._preparar(vacio)
            self.estimador._guardar_automatica = False

    def pedir_calibracion(self, espera=5):
        """La siguiente foto se guarda como referencia del cruce vacío (botón de la cámara en vivo)."""
        if self.virtual:
            return "En modo demostración la cámara es simulada: no hace falta calibrar."
        self._calibrado.clear()
        self._calibrar.set()
        if self._calibrado.wait(espera):
            return "Listo: foto del cruce vacío guardada. La densidad de cada calle debe marcar cerca de 0%."
        return "La cámara no respondió; intenten otra vez."

    def densidades(self):
        """Últimas densidades, o {} si la cámara lleva más de 10 s sin responder."""
        with self._lock:
            return dict(self._densidades) if time.time() - self._t_densidades < 10 else {}

    def autos(self):
        """Autos que ve la cámara en cada carril, o {} si la cámara lleva más de 10 s sin responder."""
        with self._lock:
            return dict(self._autos) if time.time() - self._t_densidades < 10 else {}

    def run(self):
        t_foto = t_dens = 0.0
        errores = 0
        while not self._detener.is_set():
            inicio = time.time()
            en_vivo = self.vista is not None and self.vista.clientes > 0
            try:
                img = imagen_virtual(self.cfg, dict(self.virtual.colas)) if self.virtual else self.camara.leer()
                if img is None:
                    raise RuntimeError("la cámara no entregó imagen")
                if self._calibrar.is_set():
                    self._calibrar.clear()
                    self.estimador.guardar_referencia(img)
                    t_dens = 0.0
                    log.info("Cámara calibrada: nueva foto del cruce vacío (desde la cámara en vivo)")
                    self._calibrado.set()
                if inicio - t_dens >= 0.9:                    # densidad y autos: 1 vez por segundo
                    t_dens = inicio
                    d = self.estimador.calcular(img, self.carriles_vacios())
                    with self._lock:
                        self._densidades, self._t_densidades = d, time.time()
                        self._autos = dict(self.estimador.autos)
                with self._lock:
                    d, autos = dict(self._densidades), dict(self._autos)
                autos = None if self.virtual else autos      # en la demo los autos son los del simulador
                jpg = None
                if inicio - t_foto >= self.intervalo_foto - 0.1:     # tolerancia: el ciclo dura ~1 s
                    t_foto = inicio
                    jpg = self.estimador.anotar(img, d, self.info(), autos)
                    if jpg:
                        self.al_foto(jpg)
                if en_vivo:
                    jpg = jpg or self.estimador.anotar(img, d, "EN VIVO  " + self.info(), autos)
                    if jpg:
                        self.vista.publicar(jpg)
                errores = 0
            except Exception as e:
                errores += 1
                if errores in (1, 30):
                    log.warning("Cámara con problemas (%s); el cruce sigue solo con los IR", e)
            periodo = 0.12 if en_vivo else 1.0              # ~8 fotos por segundo con alguien viendo
            self._detener.wait(max(0.02, periodo - (time.time() - inicio)))
        if self.vista:
            self.vista.cerrar()
        if self.camara:
            self.camara.cerrar()

    def detener(self):
        self._detener.set()
