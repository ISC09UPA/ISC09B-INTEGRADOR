"""
PRUEBAS DE LA PCB Y LA MAQUETA (córranlas en este orden la primera vez)

    venv/bin/python probar_hardware.py leds        # enciende cada LED uno por uno y dice su GPIO
    venv/bin/python probar_hardware.py sensores    # muestra en vivo cada sensor IR y los 2 botones
    venv/bin/python probar_hardware.py camara      # guarda datos/prueba_camara.jpg con las zonas dibujadas
    venv/bin/python probar_hardware.py calibrar    # con el cruce VACÍO: guarda la referencia y muestra densidades
    venv/bin/python probar_hardware.py nube        # revisa la conexión con Azure (API, clave e IoT Hub)

Antes de correrlas, detengan el servicio si está activo:  sudo systemctl stop cruce
"""
import json
import os
import sys
import time

from comun import CARRILES, DATOS, cargar_config, configurar_bitacora

COLORES = ("rojo", "amarillo", "verde")


def probar_leds(cfg):
    from gpiozero import LED, Buzzer
    p = cfg["pines"]
    alto = bool(p["leds_activo_en_alto"])
    lista = []
    vistos = {}
    for nombre, pines in p["semaforos"].items():
        for color, pin in zip(COLORES, pines):
            if pin:
                vistos.setdefault(pin, []).append(f"{nombre} {color}")
    for pin, quienes in vistos.items():
        lista.append((pin, " + ".join(quienes)))
    peaton = p.get("peaton") or [0, 0]
    if peaton[0]:
        lista.append((peaton[0], "peatón rojo"))
    if peaton[1]:
        lista.append((peaton[1], "peatón verde"))
    print("Cada LED se enciende 1.5 s. Si uno no prende o prende otro, revisen ese GPIO en la PCB.\n")
    for pin, quien in lista:
        led = LED(pin, active_high=alto)
        print(f"  GPIO{pin:<3} -> {quien}")
        led.on()
        time.sleep(1.5)
        led.off()
        led.close()
    if p.get("buzzer"):
        print(f"  GPIO{p['buzzer']:<3} -> buzzer (3 pitidos)")
        b = Buzzer(p["buzzer"])
        b.beep(0.15, 0.25, n=3, background=False)
        b.close()
    print("\nPrueba de fases: semáforo 1 (calle 1, norte) verde y luego semáforo 2 (calle 2, este) verde")
    from hardware import HardwareGPIO
    hw = HardwareGPIO(cfg, lambda *a: None)
    for luces in ({"norte": "verde", "sur": "verde", "este": "rojo", "oeste": "rojo"},
                  {"norte": "amarillo", "sur": "amarillo", "este": "rojo", "oeste": "rojo"},
                  {"norte": "rojo", "sur": "rojo", "este": "verde", "oeste": "verde"},
                  {"norte": "rojo", "sur": "rojo", "este": "amarillo", "oeste": "amarillo"}):
        print("  ", luces)
        hw.luces(luces)
        time.sleep(2)
    hw.cerrar()
    print("Listo.")


def probar_sensores(cfg):
    from gpiozero import Button, DigitalInputDevice
    p = cfg["pines"]
    bajo = bool(p["sensores_activo_en_bajo"])
    dispositivos = []
    print("Pasen la mano o un autito frente a cada sensor y presionen el botón. Ctrl+C para salir.\n")
    for nombre, (llegada, paso) in p["sensores"].items():
        for tipo, pin in (("llegada", llegada), ("paso", paso)):
            if not pin:
                continue
            s = DigitalInputDevice(pin, pull_up=bajo, bounce_time=0.03)
            etiqueta = f"{nombre:<6} {tipo:<8} (GPIO{pin})"
            s.when_activated = lambda e=etiqueta: print(time.strftime("%H:%M:%S"), "DETECTA ", e)
            s.when_deactivated = lambda e=etiqueta: print(time.strftime("%H:%M:%S"), "libre   ", e)
            dispositivos.append((etiqueta, s))
    if p.get("boton_peatonal"):
        b = Button(p["boton_peatonal"], pull_up=bool(p["boton_activo_en_bajo"]), bounce_time=0.05)
        b.when_pressed = lambda: print(time.strftime("%H:%M:%S"), "BOTÓN PEATONAL presionado")
        dispositivos.append((f"botón peatonal (GPIO{p['boton_peatonal']})", b))
    if p.get("boton_modo"):
        bm = Button(p["boton_modo"], pull_up=bool(p["boton_activo_en_bajo"]), bounce_time=0.05)
        bm.when_pressed = lambda: print(time.strftime("%H:%M:%S"), "BOTÓN DE MODO presionado")
        dispositivos.append((f"botón de modo (GPIO{p['boton_modo']})", bm))
    print("Estado inicial (con la pista vacía todos deben decir 'libre'):")
    for etiqueta, s in dispositivos:
        activo = s.is_pressed if hasattr(s, "is_pressed") else s.is_active
        print(f"   {'ACTIVO ' if activo else 'libre  '}  {etiqueta}")
    print("\nSi un sensor dice DETECTA sin nada enfrente, cambien sensores_activo_en_bajo o ajusten su potenciómetro.\n")
    try:
        while True:
            time.sleep(1)
    except KeyboardInterrupt:
        pass


def _camara(cfg):
    import vision
    if not vision.disponible():
        sys.exit("No se puede usar la cámara: " + vision.que_falta())
    return vision, vision.Camara(cfg)


def probar_camara(cfg):
    vision, cam = _camara(cfg)
    img = cam.leer()
    cam.cerrar()
    est = vision.EstimadorDensidad(cfg)
    if est.referencia is None:
        est.referencia = est._preparar(img)
    jpg = est.anotar(img, est.calcular(img), "prueba de camara")
    ruta = os.path.join(DATOS, "prueba_camara.jpg")
    with open(ruta, "wb") as f:
        f.write(jpg)
    print(f"Foto guardada en {ruta}")
    print("Ábranla: cada rectángulo debe cubrir SOLO su carril (de la línea de alto hacia atrás).")
    print("Si no, ajusten [camara.zonas] en config.toml y repitan.")


def calibrar(cfg):
    vision, cam = _camara(cfg)
    input("Quiten TODOS los autos del cruce y presionen Enter para tomar la foto de referencia...")
    fotos = [cam.leer() for _ in range(5)]
    est = vision.EstimadorDensidad(cfg)
    est.guardar_referencia(fotos[-1])
    print(f"Referencia guardada en {vision.REFERENCIA}\n")
    print("Ahora pongan autitos en los carriles y vean la densidad (0-100). Ctrl+C para terminar.")
    print("Un carril LLENO debería marcar 80-100. Si marca poco suban 'escala'; si el vacío marca más de 5,")
    print("suban 'umbral_diferencia' en config.toml.\n")
    try:
        while True:
            d = est.calcular(cam.leer())
            print("   " + "   ".join(f"{CARRILES[c]:<6}{d[c]:>4}" for c in sorted(d)), end="\r", flush=True)
            time.sleep(0.5)
    except KeyboardInterrupt:
        print()
    finally:
        cam.cerrar()


def probar_nube(cfg):
    from nube import ClienteHttp, ClienteIoTHub
    n = cfg["nube"]
    if not n["api"] or "XXXXXX" in n["api"]:
        sys.exit("Llenen [nube] en config.toml (en Cloud Shell: bash Azure/datos_raspberry.sh)")
    http = ClienteHttp(n["api"], n["clave_dispositivo"], cfg["dispositivo"]["id"])
    print(f"1) API {n['api']}/salud ...")
    try:
        salud = http.salud()
        print("   OK:", json.dumps(salud, ensure_ascii=False)[:300])
        if isinstance(salud, dict) and salud.get("baseDatos") not in (None, "ok"):
            print("   ⚠ La base de datos no responde. ¿Prendieron todo con 'prender' en Cloud Shell?")
    except Exception as e:
        print("   ✗", e, "\n   (¿Los servicios están apagados? En Cloud Shell: bash Azure/prender.sh)")
    print("2) Clave del dispositivo (consulta de comandos) ...")
    try:
        pendientes = http.comandos_pendientes()
        print(f"   OK: {len(pendientes)} comando(s) pendiente(s)")
    except Exception as e:
        print("   ✗", e, "\n   (401 = clave_dispositivo incorrecta)")
    if n.get("iothub_conexion"):
        print("3) IoT Hub ...")
        try:
            c = ClienteIoTHub(n["iothub_conexion"], n.get("iothub_websockets", True), lambda t: None)
            c.enviar({"deviceId": cfg["dispositivo"]["id"], "eventos": []})
            c.cerrar()
            print("   OK: conectado y mensaje de prueba enviado")
        except Exception as e:
            print("   ✗", e, "\n   (revisen iothub_conexion; con iothub_websockets = true usa el puerto 443)")
    else:
        print("3) IoT Hub: no configurado (todo irá por HTTP)")


def main():
    configurar_bitacora()
    cfg = cargar_config()
    acciones = {"leds": probar_leds, "sensores": probar_sensores, "camara": probar_camara,
                "calibrar": calibrar, "nube": probar_nube}
    if len(sys.argv) < 2 or sys.argv[1] not in acciones:
        print(__doc__)
        sys.exit(1)
    acciones[sys.argv[1]](cfg)


if __name__ == "__main__":
    main()
