"""
PROGRAMA PRINCIPAL DE LA RASPBERRY PI DEL CRUCE INTELIGENTE
==========================================================

Qué hace (rúbrica 6. Cruce Inteligente):
  * Maneja los semáforos en 2 fases (Norte–Sur / Este–Oeste), con amarillo y todo-en-rojo.
    La maqueta tiene 2 calles de un sentido: norte (calle 1) y este (calle 2) -> [maqueta] carriles.
  * Cuenta los autos de cada carril con la CÁMARA (solo hay autos si la cámara los ve) y mide su espera
    en rojo. Si la cámara falla, cuenta con los 2 sensores IR (llegada y paso). [conteo] fuente en config.toml.
  * Botón peatonal: acorta el verde y da un tiempo de cruce con todo en rojo, luz y buzzer.
  * Botón de modo: alterna modo fijo / adaptativo desde la maqueta y lo avisa a la app.
  * Cámara: estima la densidad de cada carril y sube la foto para la app.
  * Modo fijo y modo adaptativo (los tiempos los calcula Azure con la fusión IR + cámara).
  * Comandos de la app: cambio de modo, control manual, emergencia y plan adaptativo.
  * Sin internet sigue funcionando: usa el último plan (o el temporizador fijo si pasan 5 min),
    guarda la telemetría en un buffer y la sincroniza al reconectar.

Uso:
    venv/bin/python cruce.py                    # la maqueta real con config.toml
    python3 cruce.py --virtual                  # sin maqueta: autos simulados (para probar en la PC)
    python3 cruce.py --virtual --sin-nube       # todo local, sin Azure
"""
import argparse
import logging
import json
import os
import queue
import signal
import time
from collections import deque

from comun import CARRILES, FASE_DE, cargar_config, carriles_activos, configurar_bitacora, log
from semaforo import Carril, Semaforo


def main():
    p = argparse.ArgumentParser(description="Raspberry del Cruce Inteligente")
    p.add_argument("--config", default=None, help="ruta de config.toml")
    p.add_argument("--virtual", action="store_true", help="sin maqueta: simula autos, sensores y cámara")
    p.add_argument("--hora-pico", action="store_true", help="(con --virtual) más tráfico")
    p.add_argument("--demo", action="store_true",
                   help="maqueta real + autos simulados (para demostrar el modo adaptativo sin autos)")
    p.add_argument("--fuente", choices=["camara", "sensores"], default=None,
                   help="quién cuenta los autos (gana sobre [conteo] fuente de config.toml)")
    p.add_argument("--sin-nube", action="store_true", help="no conectarse a Azure")
    p.add_argument("--sin-camara", action="store_true")
    p.add_argument("--detalle", action="store_true", help="bitácora más detallada")
    a = p.parse_args()

    configurar_bitacora(10 if a.detalle else 20)
    cfg = cargar_config(a.config)
    if a.sin_nube:
        cfg["nube"].update(api="", iothub_conexion="")

    entradas = queue.Queue()        # TODO lo que llega de otros hilos se procesa aquí, en orden

    def al_evento(tipo, carril):
        entradas.put((tipo, carril, time.monotonic()))

    # ---------------- hardware ----------------
    if a.virtual:
        from hardware import HardwareVirtual
        hw = HardwareVirtual(cfg, al_evento, hora_pico=a.hora_pico)
    elif a.demo:
        from hardware import HardwareDemo
        hw = HardwareDemo(cfg, al_evento)
    else:
        from hardware import HardwareGPIO
        hw = HardwareGPIO(cfg, al_evento)

    min_seg = cfg["conteo"]["tiempo_minimo_entre_autos_ms"] / 1000
    activos = carriles_activos(cfg)
    carriles = {c: Carril(c, min_seg, cfg["conteo"]["cola_maxima"],
                          con_llegada=bool(cfg["pines"]["sensores"].get(CARRILES[c], [0, 0])[0]) or a.virtual or a.demo)
                for c in activos}
    log.info("Carriles de la maqueta: %s", ", ".join(CARRILES[c] for c in activos))
    semaforo = Semaforo(cfg, hw)

    # ---------------- nube ----------------
    from nube import Nube
    nube = Nube(cfg, lambda cmd, origen: entradas.put(("comando", cmd, origen)))
    nube.start()

    # ---------------- cámara ----------------
    camara = None
    if not a.sin_camara and cfg["camara"]["tipo"] != "ninguna":
        import vision
        if not vision.disponible():
            log.warning("Cámara no disponible (%s): el cruce funciona solo con los IR", vision.que_falta())
        else:
            try:
                camara = vision.HiloCamara(
                    cfg, nube.subir_foto,
                    carriles_vacios=lambda: {c for c, k in carriles.items() if not k.cola},
                    info=lambda: ("DEMO autos simulados  " if a.demo else "")
                    + f"fase {semaforo.fase} [{semaforo.estado}] modo {semaforo.modo}",
                    virtual=hw if (a.virtual or a.demo) else None)
                camara.start()
                log.info("Cámara lista (%s, motor %s)", "virtual" if (a.virtual or a.demo) else cfg["camara"]["tipo"],
                         vision.motor())
            except Exception as e:
                log.warning("No se pudo abrir la cámara (%s): el cruce funciona solo con los IR", e)

    # ---------------- de dónde salen los autos ----------------
    fuente = (a.fuente or str(cfg["conteo"].get("fuente", "camara"))).strip().lower()
    simulado = a.virtual or a.demo
    if simulado:
        log.info("Autos: los del simulador (modo %s)", "demostración" if a.demo else "virtual")
    elif fuente == "camara" and camara:
        log.info("Autos: los cuenta la CÁMARA (si la cámara falla, se usan los sensores IR). "
                 "Calibren con el cruce vacío en 8_VER_CAMARA_EN_VIVO.bat")
    else:
        log.info("Autos: los cuentan los sensores IR%s", "" if fuente != "camara" else " (no hay cámara)")

    # modo S: los autos y la preferencia del adaptativo salen SOLO de los sensores IR (la cámara solo da la foto)
    solo_sensores = not simulado and fuente == "sensores"
    if solo_sensores:
        log.info("Modo sensores: el adaptativo da preferencia según los IR (no se manda el %% de la cámara)")

    def autos_de_camara():
        """{carril: autos} de la cámara, o None si no se usa (simulador, fuente IR, cámara sin responder)."""
        if simulado or fuente != "camara" or not camara:
            return None
        return camara.autos() or None

    # ---------------- ciclo principal ----------------
    detener = {"si": False}
    signal.signal(signal.SIGINT, lambda *_: detener.update(si=True))
    signal.signal(signal.SIGTERM, lambda *_: detener.update(si=True))

    aplicados = deque(maxlen=200)               # el mismo comando puede llegar por IoT Hub y por HTTP
    vacio_desde = {c: None for c in carriles}   # corrección de la fila con la cámara
    fuente_actual = None
    t_arranque = time.monotonic()
    intervalo = float(cfg["nube"]["intervalo_telemetria"])
    t_lote = time.monotonic()
    log.info("Cruce en marcha: modo %s, lote cada %.0f s (Ctrl+C para salir)", semaforo.modo, intervalo)

    try:
        while not detener["si"]:
            # 0) autos de la cámara (si está activa, los IR se ignoran)
            vistos = autos_de_camara()
            if vistos is not None:
                ahora = time.monotonic()
                for c, carril in carriles.items():
                    carril.ajustar_a(vistos.get(c, 0), ahora)
            if not simulado and fuente == "camara" and camara and fuente_actual != (vistos is not None) \
                    and (vistos is not None or time.monotonic() - t_arranque > 15):
                fuente_actual = vistos is not None
                log.info("Conteo de autos: %s", "cámara" if fuente_actual else
                         "sensores IR (la cámara no responde)")

            # 1) entradas: sensores, botón y comandos
            while True:
                try:
                    tipo, dato, extra = entradas.get_nowait()
                except queue.Empty:
                    break
                if tipo in ("llegada", "paso"):
                    if dato in carriles and vistos is None:
                        getattr(carriles[dato], tipo)(extra)
                elif tipo == "boton":
                    semaforo.boton_peatonal()
                elif tipo == "boton_modo":
                    semaforo.alternar_modo()
                elif tipo == "comando":
                    cmd = dato
                    cid = cmd.get("id")
                    if cid in aplicados:
                        continue
                    aplicados.append(cid)
                    datos = cmd.get("datos") or {}
                    if isinstance(datos, str):
                        datos = json.loads(datos or "{}")
                    try:
                        exito, texto = semaforo.aplicar_comando(cmd.get("tipo"), datos)
                    except Exception as e:
                        exito, texto = False, f"error: {e}"
                    log.info("⇦ Comando #%s %s por %s: %s", cid, cmd.get("tipo"), extra, texto)
                    if cid is not None:
                        nube.confirmar(cid, exito)

            # 2) semáforo
            semaforo.tick()

            # 3) fusión local: si la cámara ve vacío un carril en verde por 20 s, la fila del IR se corrige
            dens = camara.densidades() if camara and not solo_sensores else {}
            ahora = time.monotonic()
            for c, carril in carriles.items():
                verde = semaforo.estado == "verde" and FASE_DE[c] == semaforo.fase
                if vistos is None and verde and carril.cola and dens.get(c, 100) < 5:
                    vacio_desde[c] = vacio_desde[c] or ahora
                    if ahora - vacio_desde[c] >= 20:
                        log.info("Carril %s: la cámara lo ve vacío; se corrige la fila de %d a 0",
                                 carril.nombre, len(carril.cola))
                        carril.vaciar()
                        vacio_desde[c] = None
                else:
                    vacio_desde[c] = None

            # 4) telemetría
            if ahora - t_lote >= intervalo:
                t_lote = ahora
                eventos = semaforo.tomar_eventos()
                eventos += [k.lectura(ahora, semaforo.modo, dens.get(c)) for c, k in carriles.items()]
                nube.enviar_lote({"deviceId": cfg["dispositivo"]["id"], "eventos": eventos})
                colas = " ".join(f"{k.nombre[0].upper()}:{len(k.cola)}" for k in carriles.values())
                v = semaforo.verdes_actuales()
                estado_red = {True: nube.transporte, False: "SIN INTERNET (buffer)", None: "..."}[nube.en_linea]
                log.info("⇨ Lote [%s%s] fase %s %s · verde %d/%d s · cola %s · %s",
                         semaforo.modo, " EMERGENCIA" if semaforo.emergencia else "", semaforo.fase,
                         semaforo.estado, v["NorteSur"], v["EsteOeste"], colas, estado_red)

            time.sleep(0.1)
    finally:
        log.info("Deteniendo...")
        pendientes = semaforo.tomar_eventos()
        if pendientes:          # lo que no alcanzó a salir se manda en el siguiente arranque
            nube.buffer.agregar({"deviceId": cfg["dispositivo"]["id"], "eventos": pendientes})
        if camara:
            camara.detener()
        nube.detener()
        nube.join(timeout=8)
        hw.luces({n: "apagado" for n in CARRILES.values()})
        hw.peaton("apagado")
        hw.buzzer(None)
        hw.cerrar()
        log.info("Cruce detenido")
        logging.shutdown()
        os._exit(0)          # la librería de IoT Hub deja hilos abiertos; aquí ya se guardó todo


if __name__ == "__main__":
    main()
