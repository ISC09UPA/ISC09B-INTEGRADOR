#!/usr/bin/env python3
"""
Diagnóstico de la PCB, pieza por pieza.

  1. Prende cada LED (y el buzzer) UNO POR UNO y pregunta si prendió.
  2. Muestra en vivo los 4 sensores IR y los 2 botones durante 40 segundos.
  3. Al final dice qué falló y qué revisar.

Correr en la Raspberry (con el programa del cruce detenido):
    sudo systemctl stop cruce        # solo si ya instalaron el servicio
    python3 diagnostico.py
Solo necesita gpiozero (ya viene en Raspberry Pi OS).
"""
import time
from gpiozero import LED, Buzzer, Button

# (GPIO, pin físico, agujero PCB, cable, qué es)
SALIDAS = [
    (5, 29, "J4-6", "naranja", "Semáforo 1 ROJO      (D1, resistencia R1)"),
    (6, 31, "J4-7", "café", "Semáforo 1 AMARILLO  (D2, resistencia R2)"),
    (13, 33, "J4-8", "verde", "Semáforo 1 VERDE     (D3, resistencia R4)"),
    (19, 35, "J4-9", "naranja", "Semáforo 2 ROJO      (D4, resistencia R3)"),
    (26, 37, "J4-10", "café", "Semáforo 2 AMARILLO  (D8, resistencia R7)"),
    (20, 38, "J4-11", "verde", "Semáforo 2 VERDE     (D9, resistencia R5)"),
    (8, 24, "J5-12", "negro", "LED peatón VERDE     (D11, resistencia R10)"),
]
BUZZER = (18, 12, "J5-13", "morado", "Buzzer")
ENTRADAS = [
    (24, 18, "J4-3", "azul", "IR 3 llegada calle 1"),     # en la maqueta J4-3/4 quedaron en la calle 1
    (25, 22, "J4-4", "azul", "IR 4 paso calle 1"),
    (17, 11, "J4-1", "azul", "IR 1 llegada calle 2"),     # y J4-1/2 en la calle 2
    (27, 13, "J4-2", "azul", "IR 2 paso calle 2"),
    (4, 7, "J4-5", "gris", "Botón peatonal"),
    (21, 40, "J5-14", "amarillo", "Botón de modo"),
]


def fila(pin_fisico):
    return "fila de ADENTRO (impares)" if pin_fisico % 2 else "fila de la ORILLA (pares)"


def preguntar(texto):
    while True:
        r = input(texto + "  ¿prendió? (s/n): ").strip().lower()
        if r in ("s", "n"):
            return r == "s"


def probar_salidas():
    print("\n===== 1. LEDs y buzzer, uno por uno =====")
    fallas = []
    for gpio, fisico, pcb, cable, nombre in SALIDAS:
        led = LED(gpio)
        print(f"\n→ {nombre}\n  GPIO {gpio} · pin físico {fisico} · {pcb} · cable {cable}")
        led.on()
        ok = preguntar("  Está PRENDIDO ahora.")
        led.off(); led.close()
        if not ok:
            fallas.append((gpio, fisico, pcb, cable, nombre))
    gpio, fisico, pcb, cable, nombre = BUZZER
    bz = Buzzer(gpio)
    print(f"\n→ Buzzer · GPIO {gpio} · pin físico {fisico} · {pcb} · cable {cable}")
    for _ in range(3):
        bz.on(); time.sleep(0.25); bz.off(); time.sleep(0.25)
    if not preguntar("  Debió sonar 3 veces."):
        fallas.append(BUZZER)
    bz.close()
    return fallas


def probar_entradas(segundos=40):
    print(f"\n===== 2. Sensores IR y botones ({segundos} s) =====")
    print("Pasen la mano frente a cada sensor y aprieten los 2 botones.\n")
    entradas = [(Button(g, pull_up=True, bounce_time=0.05), g, f, p, c, n) for g, f, p, c, n in ENTRADAS]
    atorados = []
    for b, g, f, p, c, n in entradas:
        if b.is_pressed:
            atorados.append((g, f, p, c, n))
            print(f"  ⚠ {n}: marca ACTIVO sin tocarlo")
    cambiaron = set()
    previo = {g: b.is_pressed for b, g, *_ in entradas}
    fin = time.time() + segundos
    while time.time() < fin:
        for b, g, f, p, c, n in entradas:
            ahora = b.is_pressed
            if ahora != previo[g]:
                previo[g] = ahora
                cambiaron.add(g)
                print(f"  {time.strftime('%H:%M:%S')}  {n:22s} {'ACTIVO' if ahora else 'libre'}")
        time.sleep(0.02)
    for b, *_ in entradas:
        b.close()
    sin_respuesta = [(g, f, p, c, n) for b, g, f, p, c, n in entradas if g not in cambiaron]
    return atorados, sin_respuesta


def resumen(fallas, atorados, sin_respuesta):
    print("\n===================== RESUMEN =====================")
    if not (fallas or atorados or sin_respuesta):
        print("Todo respondió bien. Ya pueden correr el cruce.")
        return
    sem1 = [f for f in fallas if f[0] in (5, 6, 13)]
    sem2 = [f for f in fallas if f[0] in (19, 26, 20)]
    for grupo, nombre in ((sem1, "semáforo 1"), (sem2, "semáforo 2")):
        if len(grupo) == 3:
            print(f"\n✗ No prendió NINGUNA luz del {nombre}. Como son 3 cables distintos, casi seguro es algo común:")
            print("   - la tierra de esos LEDs: el cable blanco (−) de cada LED y la pista de tierra que los une;")
            print("     con el multímetro midan continuidad del pad − de esos LEDs al pin 9 de la Raspberry;")
            print("   - o los 3 cables en la fila equivocada de la Raspberry (revisen que vayan en la fila correcta).")
    for gpio, fisico, pcb, cable, nombre in fallas:
        print(f"\n✗ {nombre.split('(')[0].strip()} (GPIO {gpio}) no funcionó. Revisen en este orden:")
        print(f"   1. Cable {cable}: de {pcb} al pin físico {fisico} de la Raspberry, {fila(fisico)}.")
        if gpio != 18:
            print("   2. LED al revés: la pata LARGA va en el agujero + (el de arriba de su resistencia).")
            print("   3. Resistencia: debe ser de 220 Ω o 330 Ω. Con 1 kΩ prende débil; con 27 kΩ no prende.")
            print("   4. Soldadura fría o pista cortada entre el pin del conector, la resistencia y el LED.")
        else:
            print("   2. La pata S del buzzer al agujero + y la pata − al agujero −; la de en medio sin conectar.")
    for gpio, fisico, pcb, cable, nombre in atorados:
        print(f"\n✗ {nombre} (GPIO {gpio}) marca ACTIVO sin tocarlo.")
        if "Botón" in nombre:
            print("   - Botón de 4 patas: usaron 2 patas que ya están unidas por dentro. Usen 2 patas en DIAGONAL.")
            print("   - O el cable de señal está tocando tierra.")
        else:
            print("   - Giren el tornillito (potenciómetro) del sensor hasta que su LED se apague sin nada enfrente.")
    for gpio, fisico, pcb, cable, nombre in sin_respuesta:
        if any(gpio == a[0] for a in atorados):
            continue
        print(f"\n✗ {nombre} (GPIO {gpio}) nunca cambió.")
        print(f"   1. Cable {cable}: de {pcb} al pin físico {fisico} de la Raspberry, {fila(fisico)}.")
        if "Botón" in nombre:
            print("   2. La otra pata del botón debe ir a TIERRA (blanco), no a 3.3 V.")
        else:
            print("   2. Sensor: VCC al rojo (3.3 V), GND al blanco y OUT al azul (sigan las letras del sensor).")


if __name__ == "__main__":
    print("Diagnóstico de la PCB CruceSmart  (Ctrl+C para salir)")
    try:
        f = probar_salidas()
        a, s = probar_entradas()
        resumen(f, a, s)
    except KeyboardInterrupt:
        print("\nCancelado.")
    except Exception as e:
        print(f"\nError: {e}")
        print("Si dice que un GPIO está ocupado (busy), detengan el cruce:  sudo systemctl stop cruce")
