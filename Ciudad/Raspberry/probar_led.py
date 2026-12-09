#!/usr/bin/env python3
"""
DIAGNÓSTICO DE UN LED que no prende (por defecto: el ROJO del semáforo 1).

    python3 probar_led.py                      -> rojo del semáforo 1
    python3 probar_led.py semaforo2 amarillo   -> cualquier otro

Qué revisa, paso por paso:
  1. Que el pin de la Raspberry sí suba a 3.3 V (si no sube: corto a tierra o GPIO dañado).
  2. Si el LED prende con el pin en ALTO (lo normal) o en BAJO (LED conectado al revés: a 3.3 V).
  3. Que los otros 2 LEDs del mismo semáforo prendan (si tampoco: falla la tierra/GND del semáforo).
  4. Prueba cruzada: el mismo cable en otro pin libre (GPIO16, pin 36). Así se sabe si falla el pin
     de la Raspberry o el LED / resistencia / soldadura / cable.
  5. Deja el pin prendido para medir con el multímetro.
Al final dice la causa más probable y cómo arreglarla.
"""
import os
import subprocess
import sys
import time

# color -> posición en [rojo, amarillo, verde]
COLORES = {"rojo": 0, "amarillo": 1, "verde": 2}
# semáforo -> (carril en config.toml, cables de la PCB, pines J4)
SEMAFOROS = {"semaforo1": ("norte", ["NARANJA", "CAFÉ", "VERDE"], ["J4-6", "J4-7", "J4-8"]),
             "semaforo2": ("este", ["NARANJA", "CAFÉ", "VERDE"], ["J4-9", "J4-10", "J4-11"])}
# BCM -> pin físico de la Raspberry
FISICO = {2: 3, 3: 5, 4: 7, 5: 29, 6: 31, 7: 26, 8: 24, 9: 21, 10: 19, 11: 23, 12: 32, 13: 33, 14: 8, 15: 10,
          16: 36, 17: 11, 18: 12, 19: 35, 20: 38, 21: 40, 22: 15, 23: 16, 24: 18, 25: 22, 26: 37, 27: 13}
PIN_LIBRE = 16          # GPIO16 = pin físico 36: no lo usa nuestra PCB


def pregunta(texto):
    while True:
        r = input(f"   {texto} (s/n): ").strip().lower()
        if r in ("s", "si", "sí", "y"):
            return True
        if r in ("n", "no"):
            return False


def leer_pin(pin):
    """Texto de pinctrl (o raspi-gpio) con la función y el nivel REAL del pin, o None."""
    for cmd in (["pinctrl", "get", str(pin)], ["raspi-gpio", "get", str(pin)]):
        try:
            salida = subprocess.run(cmd, capture_output=True, text=True, timeout=3).stdout.strip()
            if salida:
                return salida
        except (OSError, subprocess.TimeoutExpired):
            pass
    return None


def esta_en_alto(texto):
    if texto is None:
        return None
    return "| hi" in texto or "level=1" in texto


def detener_cruce():
    """El programa del cruce ocupa los pines: se detiene antes de la prueba."""
    activo = subprocess.run(["systemctl", "is-active", "--quiet", "cruce"]).returncode == 0
    if activo:
        print("Deteniendo el servicio del cruce (si pide contraseña, es la de la Raspberry)...")
        subprocess.run(["sudo", "systemctl", "stop", "cruce"])
    if subprocess.run(["pgrep", "-f", r"python.*cruce(_simple)?\.py"], capture_output=True).returncode == 0:
        print("Cerrando el cruce que estaba corriendo (la ventana de 7_CRUCE_AZURE se va a detener)...")
        subprocess.run(["pkill", "-f", r"python.*cruce(_simple)?\.py"])
        for _ in range(30):            # el cruce apaga las luces y suelta los pines al salir (hasta ~10 s)
            time.sleep(0.5)
            if subprocess.run(["pgrep", "-f", r"python.*cruce(_simple)?\.py"], capture_output=True).returncode:
                break
        time.sleep(1)


def pines_de_config(carril):
    try:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        from comun import cargar_config
        p = cargar_config()["pines"]
        return list(p["semaforos"][carril]), bool(p["leds_activo_en_alto"])
    except Exception as e:
        print(f"(no se pudo leer config.toml: {e}; se usan los pines de la PCB)")
        return {"norte": [5, 6, 13], "este": [19, 26, 20]}[carril], True


def main():
    semaforo = sys.argv[1] if len(sys.argv) > 1 else "semaforo1"
    color = sys.argv[2] if len(sys.argv) > 2 else "rojo"
    if semaforo not in SEMAFOROS or color not in COLORES:
        sys.exit("Uso: python3 probar_led.py [semaforo1|semaforo2] [rojo|amarillo|verde]")
    carril, cables, conectores = SEMAFOROS[semaforo]
    pines, activo_en_alto = pines_de_config(carril)
    i = COLORES[color]
    pin = pines[i]
    nombre = f"LED {color.upper()} del {semaforo.replace('semaforo', 'semáforo ')}"
    print("=" * 66)
    print(f"  DIAGNÓSTICO: {nombre}")
    print(f"  GPIO{pin} = pin físico {FISICO.get(pin, '?')} = cable {cables[i]} ({conectores[i]} de la PCB)")
    print("=" * 66)
    if not pin:
        sys.exit("En config.toml ese LED tiene el pin 0 (no conectado). Pongan su número de GPIO.")
    if not activo_en_alto:
        print("Aviso: config.toml dice leds_activo_en_alto = false (los LEDs prenden con el pin en BAJO).")

    detener_cruce()
    try:
        from gpiozero import DigitalOutputDevice
    except ImportError:
        sys.exit("Falta gpiozero (viene con Raspberry Pi OS): sudo apt install python3-gpiozero")

    hallazgos = {}
    print(f"\nAntes de empezar, el GPIO{pin} está así: {leer_pin(pin) or '(no se pudo leer: falta pinctrl)'}")

    # ---------------- 1. pin en ALTO ----------------
    print(f"\n[1] Pongo el GPIO{pin} en ALTO (3.3 V), que es como el programa prende el LED.")
    salida = DigitalOutputDevice(pin, active_high=True, initial_value=True)
    time.sleep(0.5)
    texto = leer_pin(pin)
    hallazgos["sube"] = esta_en_alto(texto)
    print(f"    Lectura del pin: {texto or '(sin pinctrl)'}")
    if hallazgos["sube"] is False:
        print("    ⚠ El pin NO sube aunque la Raspberry lo manda en alto: está en corto a tierra (GND)")
        print("      o el GPIO está dañado.")
    hallazgos["prende_alto"] = pregunta(f"Miren el semáforo: ¿se PRENDIÓ el {nombre}?")

    # ---------------- 2. pin en BAJO ----------------
    salida.off()
    time.sleep(0.3)
    print(f"\n[2] Ahora el GPIO{pin} en BAJO (0 V).")
    hallazgos["prende_bajo"] = pregunta(f"¿Se prendió el {nombre} AHORA (con el pin en bajo)?")
    salida.close()

    # ---------------- 3. los otros LEDs del mismo semáforo ----------------
    otros = [(c, p) for c, p in zip(("rojo", "amarillo", "verde"), pines) if c != color and p]
    if otros:
        print(f"\n[3] Prendo los otros LEDs del mismo semáforo: {', '.join(c for c, _ in otros)} (3 s cada uno).")
        for c, p in otros:
            led = DigitalOutputDevice(p, active_high=activo_en_alto, initial_value=True)
            print(f"    -> {c.upper()} prendido")
            time.sleep(3)
            led.close()
        hallazgos["otros_prenden"] = pregunta("¿Prendieron bien los otros?")

    # ---------------- 4. prueba cruzada en un pin libre ----------------
    print(f"\n[4] PRUEBA CRUZADA (opcional, 1 minuto): mueve el cable {cables[i]} del pin {FISICO.get(pin)} "
          f"al pin {FISICO[PIN_LIBRE]} de la Raspberry (GPIO{PIN_LIBRE}, libre: fila de afuera, justo antes del 38). "
          f"Sin apagar nada.")
    if pregunta("¿Hacemos la prueba cruzada? (ya moviste el cable)"):
        libre = DigitalOutputDevice(PIN_LIBRE, active_high=True, initial_value=True)
        time.sleep(0.5)
        hallazgos["cruzada"] = pregunta(f"Con el cable en el pin {FISICO[PIN_LIBRE]}: ¿se PRENDIÓ el {nombre}?")
        libre.close()
        if hallazgos["cruzada"]:
            if pregunta(f"¿Lo dejamos así? (cambio config.toml para que el {color} use el GPIO{PIN_LIBRE})"):
                hallazgos["cambiado"] = cambiar_config(carril, i, PIN_LIBRE)
            else:
                print(f"    Regresen el cable al pin {FISICO.get(pin)}.")
        else:
            print(f"    Regresen el cable {cables[i]} al pin {FISICO.get(pin)}.")

    # ---------------- 5. multímetro ----------------
    print(f"\n[5] MULTÍMETRO (opcional): dejo el GPIO{pin} en ALTO 60 s.")
    if pregunta("¿Quieren medir?"):
        salida = DigitalOutputDevice(pin, active_high=True, initial_value=True)
        print(f"    • Entre el pin {FISICO.get(pin)} y GND (pin 9): debe marcar ~3.3 V.")
        print("    • En la PCB, en la pata LARGA del LED (+) contra GND: ~1.8 a 2.2 V si el LED está bien.")
        print("      3.3 V en la pata larga = LED abierto/quemado o al revés · 0 V = resistencia o pista abierta.")
        print("    • Multímetro en modo DIODO sobre el LED (rojo en la pata larga): debe encender tenuemente.")
        for s in range(60, 0, -10):
            print(f"      ... {s} s")
            time.sleep(10)
        salida.close()

    diagnostico(hallazgos, nombre, pin, cables[i], FISICO.get(pin))


def cambiar_config(carril, indice, nuevo):
    ruta = os.path.join(os.path.dirname(os.path.abspath(__file__)), "config.toml")
    try:
        lineas = open(ruta, encoding="utf-8").read().splitlines(keepends=True)
    except OSError:
        print("    No encontré config.toml; cámbienlo a mano en [pines.semaforos].")
        return False
    import re
    for k, linea in enumerate(lineas):
        m = re.match(rf"^(\s*{carril}\s*=\s*)\[([^\]]*)\](.*)$", linea.rstrip("\n"))
        if m:
            valores = [v.strip() for v in m.group(2).split(",")]
            if len(valores) == 3:
                valores[indice] = str(nuevo)
                lineas[k] = f"{m.group(1)}[{', '.join(valores)}]{m.group(3)}\n"
                open(ruta, "w", encoding="utf-8").writelines(lineas)
                print(f"    Listo: config.toml -> {carril} = [{', '.join(valores)}]. Dejen el cable en el pin 36.")
                return True
    print(f"    No encontré la línea '{carril} = [...]' en config.toml; cámbienla a mano.")
    return False


def diagnostico(h, nombre, pin, cable, fisico):
    print("\n" + "=" * 66 + "\n  RESULTADO\n" + "=" * 66)
    if h.get("prende_alto"):
        print(f"  ✅ El {nombre} SÍ prende con el pin. El circuito está bien:")
        print("     si en el cruce no prende, avísenle a Claude (sería el programa, no el circuito).")
    elif h.get("prende_bajo"):
        print(f"  ⚠ El {nombre} prende con el pin en BAJO: está conectado al revés (a 3.3 V en lugar de a GND).")
        print("     Revisen esa conexión en la PCB: la pata corta del LED (cátodo, lado plano) va a GND.")
    elif h.get("sube") is False:
        print(f"  ⚠ El GPIO{pin} no sube a 3.3 V: hay un CORTO a GND en el pin {fisico} o el GPIO está dañado.")
        print("     Revisen que no haya soldadura uniendo pistas cerca de ese pin, y usen el pin 36 (GPIO16).")
    elif h.get("cruzada"):
        print(f"  ⚠ Falla el pin {fisico} (GPIO{pin}) o el contacto del cable en ese pin: el LED está bien.")
        if h.get("cambiado"):
            print("     Ya quedó usando el pin 36 (GPIO16). Vuelvan a abrir 7_CRUCE_AZURE.bat.")
        else:
            print("     Dejen el cable en el pin 36 y cambien config.toml (o corran esta prueba otra vez).")
    elif h.get("otros_prenden") is False:
        print("  ⚠ Tampoco prenden los otros LEDs: falla la TIERRA (GND) del semáforo o el conector J4.")
    else:
        print(f"  ⚠ El pin funciona pero el LED no prende: el problema está en el LED, su resistencia,")
        print(f"     la soldadura o el cable {cable}. Lo más común:")
        print("     1. LED al revés: la pata LARGA (+) va hacia la resistencia/GPIO; la CORTA (lado plano) a GND.")
        print("     2. LED quemado: cámbienlo por otro (pruébenlo en el lugar del amarillo, que sí sirve).")
        print("     3. Soldadura fría o pista abierta: revisen con el multímetro en modo continuidad.")
        print(f"     4. El cable {cable} roto o flojo dentro del conector: cámbienlo por otro.")
    print("\n  Para volver a arrancar el cruce: abran 7_CRUCE_AZURE.bat\n")


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        print("\nPrueba cancelada.")
