#!/usr/bin/env python3
"""
PRUEBA DEL CIRCUITO, parte por parte, con los pines de nuestra PCB.

  python3 probar_circuito.py              -> prueba TODO en orden
  python3 probar_circuito.py semaforo1    -> solo una parte
  python3 probar_circuito.py vivo         -> muestra en vivo los 4 sensores y los 2 botones (para revisar puentes)
  python3 probar_circuito.py medir        -> deja PRENDIDA una salida para medirla con el multímetro

Partes (en este orden):
  semaforo1  semaforo2  peaton  buzzer  boton_peatonal  boton_modo  sensores  ciclo

Solo necesita gpiozero (ya viene en Raspberry Pi OS). Ctrl+C para salir.
Si ya instalaron el programa del cruce, deténganlo antes:  sudo systemctl stop cruce
"""
import sys
import time
from gpiozero import LED, Buzzer, Button

# ------------- pines (BCM) · cable · pin físico de la Raspberry -------------
SEMAFORO_1 = [("ROJO", 5, "naranja", 29), ("AMARILLO", 6, "café", 31), ("VERDE", 13, "verde", 33)]
SEMAFORO_2 = [("ROJO", 19, "naranja", 35), ("AMARILLO", 26, "café", 37), ("VERDE", 20, "verde", 38)]
PEATON = ("LED peatón VERDE", 8, "negro", 24)
BUZZER = ("Buzzer", 18, "morado", 12)
BOTON_PEATONAL = ("Botón peatonal", 4, "gris", 7)
BOTON_MODO = ("Botón de modo", 21, "amarillo", 40)
# En la maqueta los IR quedaron cruzados: los de J4-3/4 (GPIO 24/25) están en la calle 1 y los de J4-1/2 en la 2
SENSORES = [("IR 3 · llegada calle 1", 24, "azul", 18), ("IR 4 · paso calle 1", 25, "azul", 22),
            ("IR 1 · llegada calle 2", 17, "azul", 11), ("IR 2 · paso calle 2", 27, "azul", 13)]

resultados = []          # (parte, ok o None si solo se observa, nota)


def titulo(texto):
    print("\n" + "=" * 60 + f"\n  {texto}\n" + "=" * 60)


def seguir():
    input("\n   [Enter] para seguir...")


def detalle(nombre, gpio, cable, fisico):
    return f"{nombre:<24} GPIO {gpio:<2} · cable {cable:<8} · pin físico {fisico}"


def probar_semaforo(numero, luces):
    titulo(f"SEMÁFORO {numero}: rojo, amarillo y verde (2 s cada uno)")
    leds = []
    for nombre, gpio, cable, fisico in luces:
        led = LED(gpio)
        leds.append(led)
        print("   ● Ahora debe prender:", detalle(nombre, gpio, cable, fisico))
        led.on(); time.sleep(2); led.off()
    print("   ● Las 3 juntas parpadean 3 veces")
    for _ in range(3):
        for l in leds: l.on()
        time.sleep(0.4)
        for l in leds: l.off()
        time.sleep(0.4)
    for l in leds: l.close()
    resultados.append((f"Semáforo {numero}", None, "revisen que hayan prendido las 3 luces"))


def probar_peaton():
    nombre, gpio, cable, fisico = PEATON
    titulo("LED DEL PEATÓN (2 s y luego parpadea)")
    led = LED(gpio)
    print("   ● Ahora debe prender:", detalle(nombre, gpio, cable, fisico))
    led.on(); time.sleep(2); led.off()
    led.blink(on_time=0.3, off_time=0.3, n=4, background=False)
    led.close()
    resultados.append(("LED peatón", None, "con resistencia de 27 kΩ no prende; con 1-2 kΩ prende débil"))


def probar_buzzer():
    nombre, gpio, cable, fisico = BUZZER
    titulo("BUZZER (3 pitidos cortos y 1 largo)")
    print("   ●", detalle(nombre, gpio, cable, fisico))
    bz = Buzzer(gpio)
    for _ in range(3):
        bz.on(); time.sleep(0.15); bz.off(); time.sleep(0.15)
    bz.on(); time.sleep(0.8); bz.off()
    bz.close()
    resultados.append(("Buzzer", None, "pata S al +, pata − al −, la de en medio sin conectar"))


def esperar_entrada(nombre, gpio, cable, fisico, accion, segundos=15):
    """Espera a que la entrada se active. Devuelve True si respondió."""
    b = Button(gpio, pull_up=True, bounce_time=0.05)
    print("   ●", detalle(nombre, gpio, cable, fisico))
    if b.is_pressed:
        print("     ⚠ Ya marca ACTIVO sin tocarlo.")
        b.close()
        resultados.append((nombre, False, "marca activo solo: botón de 4 patas mal elegido o sensor muy sensible"))
        return False
    print(f"     {accion} (tienen {segundos} s)...", end="", flush=True)
    ok = b.wait_for_press(timeout=segundos)
    print("  ✅ ¡respondió!" if ok else "  ❌ no respondió")
    b.close()
    if ok:
        nota = ""
    elif "Botón" in nombre:
        nota = f"cable {cable} en el pin físico {fisico}; la otra pata a tierra; si es de 4 patas, usen 2 en diagonal"
    else:
        nota = f"cable {cable} en el pin físico {fisico}; VCC al rojo, GND al blanco; ajusten el tornillito del sensor"
    resultados.append((nombre, ok, nota))
    return ok


def probar_boton(datos):
    titulo(datos[0].upper())
    esperar_entrada(*datos, accion="Aprieten el botón")


def probar_sensores():
    titulo("SENSORES IR (uno por uno)")
    for datos in SENSORES:
        esperar_entrada(*datos, accion="Pasen la mano o un autito frente a este sensor")


def probar_ciclo():
    titulo("CICLO COMPLETO DEL SEMÁFORO (como en la maqueta)")
    s1 = {n: LED(g) for n, g, _, _ in SEMAFORO_1}
    s2 = {n: LED(g) for n, g, _, _ in SEMAFORO_2}

    def mostrar(v1, v2, texto):
        for n in s1: s1[n].value = n == v1
        for n in s2: s2[n].value = n == v2
        print("   ●", texto)

    for _ in range(2):
        mostrar("VERDE", "ROJO", "Calle 1 VERDE  · Calle 2 ROJO"); time.sleep(4)
        mostrar("AMARILLO", "ROJO", "Calle 1 AMARILLO"); time.sleep(2)
        mostrar("ROJO", "ROJO", "Todo en ROJO"); time.sleep(1)
        mostrar("ROJO", "VERDE", "Calle 1 ROJO   · Calle 2 VERDE"); time.sleep(4)
        mostrar("ROJO", "AMARILLO", "Calle 2 AMARILLO"); time.sleep(2)
        mostrar("ROJO", "ROJO", "Todo en ROJO"); time.sleep(1)
    for l in list(s1.values()) + list(s2.values()):
        l.off(); l.close()
    resultados.append(("Ciclo completo", None, "nunca debe haber verde en las 2 calles a la vez"))


def probar_vivo(segundos=90):
    titulo(f"ENTRADAS EN VIVO ({segundos} s)  ·  █ = activo   · = libre")
    print("   Toquen los sensores y botones. Sin tocar nada, todo debe verse con  ·\n")
    nombres = ["C1-lleg", "C1-paso", "C2-lleg", "C2-paso", "Peatonal", "Modo"]   # mismo orden que SENSORES
    entradas = [Button(g, pull_up=True) for _, g, _, _ in SENSORES + [BOTON_PEATONAL, BOTON_MODO]]
    fin = time.time() + segundos
    while time.time() < fin:
        linea = "   " + "  ".join(f"{n}:{'█' if b.is_pressed else '·'}" for n, b in zip(nombres, entradas))
        print("\r" + linea + "   ", end="", flush=True)
        time.sleep(0.1)
    print()
    for b in entradas:
        b.close()


def medir():
    titulo("MEDIR CON EL MULTÍMETRO")
    salidas = [(f"Semáforo 1 {n}", g, c, f, f"J4-{6 + i}") for i, (n, g, c, f) in enumerate(SEMAFORO_1)]
    salidas += [(f"Semáforo 2 {n}", g, c, f, f"J4-{9 + i}") for i, (n, g, c, f) in enumerate(SEMAFORO_2)]
    salidas.append((PEATON[0], PEATON[1], PEATON[2], PEATON[3], "J5-12"))
    for i, (n, g, c, f, pcb) in enumerate(salidas, 1):
        print(f"   {i}. {n}")
    op = input("\n   ¿Cuál quieren medir? (número): ").strip()
    if not op.isdigit() or not 1 <= int(op) <= len(salidas):
        print("   Opción no válida."); return
    n, g, c, f, pcb = salidas[int(op) - 1]
    led = LED(g); led.on()
    print(f"""
   {n} está PRENDIDO (GPIO {g}). Multímetro en VOLTAJE DC (escala 20 V).
   Punta NEGRA en tierra: el agujero J5-16 de la placa (cable blanco) o el pin 9 de la Raspberry.
   Pongan la punta ROJA en cada punto, en orden, hasta encontrar dónde falla:

     1. Pin físico {f} de la Raspberry ......... debe marcar ~3.3 V   (0 V = el pin o el cable están mal puestos)
     2. Agujero {pcb} de la placa (cable {c}) ... ~3.3 V             (0 V = el cable no hace contacto)
     3. Pata de la resistencia del lado del conector ... ~3.3 V      (0 V = pista cortada entre {pcb} y la resistencia)
     4. Agujero + del LED ....................... ~2 V               (3.3 V = el LED no conduce: al revés, quemado o sin tierra;
                                                                     0 V = la resistencia o su soldadura)
     5. Agujero − del LED ....................... ~0 V               (2 V o más = NO le llega tierra: pongan un puente)
""")
    input("   [Enter] para apagarlo...")
    led.off(); led.close()


PARTES = {
    "semaforo1": lambda: probar_semaforo(1, SEMAFORO_1),
    "semaforo2": lambda: probar_semaforo(2, SEMAFORO_2),
    "peaton": probar_peaton,
    "buzzer": probar_buzzer,
    "boton_peatonal": lambda: probar_boton(BOTON_PEATONAL),
    "boton_modo": lambda: probar_boton(BOTON_MODO),
    "sensores": probar_sensores,
    "ciclo": probar_ciclo,
    "vivo": probar_vivo,
    "medir": medir,
}
EN_ORDEN = ["semaforo1", "semaforo2", "peaton", "buzzer", "boton_peatonal", "boton_modo", "sensores", "ciclo"]


def resumen():
    titulo("RESUMEN")
    for parte, ok, nota in resultados:
        marca = "👀" if ok is None else ("✅" if ok else "❌")
        print(f"   {marca} {parte:<26} {nota}")
    print("\n   👀 = lo revisan ustedes viendo la maqueta   ✅ = respondió   ❌ = no respondió")


def main():
    pedidas = sys.argv[1:] or EN_ORDEN
    for p in pedidas:
        if p not in PARTES:
            print(f"No existe la parte '{p}'. Opciones: {', '.join(PARTES)}")
            return
    print("Prueba del circuito CruceSmart")
    for i, p in enumerate(pedidas):
        PARTES[p]()
        if i < len(pedidas) - 1:
            seguir()
    if resultados:
        resumen()


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        print("\nPrueba cancelada.")
    except Exception as e:
        print(f"\nError: {e}")
        print("Si dice que un GPIO está ocupado (busy), detengan el cruce:  sudo systemctl stop cruce")
