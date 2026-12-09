#!/usr/bin/env python3
"""
CruceSmart - versión SIMPLE de un solo archivo (sin internet, sin Azure, sin cámara).

Sirve para probar la maqueta completa con nuestra PCB: 2 semáforos, 4 sensores IR,
LED peatonal, buzzer, botón peatonal y botón de modo.
El programa completo del proyecto (con Azure y la app) es cruce.py.

Correr en la Raspberry:   python3 cruce_simple.py        (Ctrl+C para salir)
Solo necesita gpiozero, que ya viene en Raspberry Pi OS.

Pines (numeración BCM)              PCB     cable      pin físico
  Semáforo 1 (calle 1, norte)  rojo 5      J4-6    naranja    29
                           amarillo 6      J4-7    café       31
                              verde 13     J4-8    verde      33
  Semáforo 2 (calle 2, este)   rojo 19     J4-9    naranja    35
                           amarillo 26     J4-10   café       37
                              verde 20     J4-11   verde      38
  LED peatón verde                  8      J5-12   negro      24
  Buzzer                           18      J5-13   morado     12
  Botón peatonal                    4      J4-5    gris        7
  Botón de modo                    21      J5-14   amarillo   40
  IR 1 llegada calle 1             17      J4-1    azul       11
  IR 2 paso    calle 1             27      J4-2    azul       13
  IR 3 llegada calle 2             24      J4-3    azul       18
  IR 4 paso    calle 2             25      J4-4    azul       22
  3.3 V                             -      J5-15   rojo        1
  GND                               -      J5-16   blanco      9
"""
import threading
import time

from gpiozero import LED, Button, Buzzer

# ------------------------------- pines -------------------------------
SEMAFORO = {
    1: {"rojo": 5, "amarillo": 6, "verde": 13},    # calle 1 (norte)
    2: {"rojo": 19, "amarillo": 26, "verde": 20},  # calle 2 (este)
}
SENSORES = {1: (17, 27), 2: (24, 25)}              # calle: (llegada, paso)
PIN_PEATON_VERDE = 8
PIN_BUZZER = 18
PIN_BOTON_PEATONAL = 4
PIN_BOTON_MODO = 21

# ------------------------------- tiempos (segundos) -------------------------------
VERDE_FIJO = 15          # modo fijo: cada calle tiene siempre el mismo verde
VERDE_MIN, VERDE_MAX = 5, 30
SEG_POR_AUTO = 2         # modo adaptativo: verde = 5 s + 2 s por auto en la fila
AMARILLO = 3
TODO_ROJO = 1
CRUCE_PEATONAL = 8
PARPADEO_FINAL = 3

# ------------------------------- hardware -------------------------------
luces = {c: {color: LED(pin) for color, pin in pines.items()} for c, pines in SEMAFORO.items()}
peaton = LED(PIN_PEATON_VERDE)
buzzer = Buzzer(PIN_BUZZER)
# Sensores IR (FC-51 y similares): dan 0 V cuando detectan -> pull_up y "presionado" = detecta
sensores = {c: (Button(a, pull_up=True, bounce_time=0.05), Button(b, pull_up=True, bounce_time=0.05))
            for c, (a, b) in SENSORES.items()}
boton_peatonal = Button(PIN_BOTON_PEATONAL, pull_up=True, bounce_time=0.05)
boton_modo = Button(PIN_BOTON_MODO, pull_up=True, bounce_time=0.05)

# ------------------------------- estado compartido -------------------------------
candado = threading.Lock()
fila = {1: 0, 2: 0}               # autos esperando en cada calle
pasaron = {1: 0, 2: 0}            # autos que cruzaron
peatonal_pedido = False
modo = "adaptativo"               # o "fijo"


def pitar(veces=1, duracion=0.12):
    def _pitar():
        for _ in range(veces):
            buzzer.on(); time.sleep(duracion); buzzer.off(); time.sleep(duracion)
    threading.Thread(target=_pitar, daemon=True).start()


def llegada(calle):
    with candado:
        fila[calle] = min(fila[calle] + 1, 20)
    print(f"  🚗 llega auto a la calle {calle}   fila: {fila[calle]}")


def paso(calle):
    with candado:
        fila[calle] = max(fila[calle] - 1, 0)
        pasaron[calle] += 1
    print(f"  ✅ cruzó un auto de la calle {calle}   fila: {fila[calle]}   total: {pasaron[calle]}")


def pedir_peatonal():
    global peatonal_pedido
    with candado:
        peatonal_pedido = True
    pitar(1)
    print("  🚶 botón peatonal presionado")


def cambiar_modo():
    global modo
    with candado:
        modo = "fijo" if modo == "adaptativo" else "adaptativo"
    pitar(2, 0.08)
    print(f"  🔘 botón de modo: ahora en modo {modo.upper()}")


for calle, (s_llegada, s_paso) in sensores.items():
    s_llegada.when_pressed = lambda c=calle: llegada(c)
    s_paso.when_pressed = lambda c=calle: paso(c)
boton_peatonal.when_pressed = pedir_peatonal
boton_modo.when_pressed = cambiar_modo


# ------------------------------- semáforos -------------------------------
def mostrar(calle_verde=None, amarillo=None):
    """Prende verde en una calle (o amarillo) y rojo en la otra. Sin argumentos: todo en rojo."""
    for c, l in luces.items():
        l["verde"].value = c == calle_verde
        l["amarillo"].value = c == amarillo
        l["rojo"].value = c != calle_verde and c != amarillo


def duracion_verde(calle):
    with candado:
        if modo == "fijo":
            return VERDE_FIJO
        return max(VERDE_MIN, min(VERDE_MAX, VERDE_MIN + SEG_POR_AUTO * fila[calle]))


def esperar(segundos, calle=None):
    """Espera; si piden cruce peatonal durante el verde, lo acorta a máximo 5 s."""
    fin = time.monotonic() + segundos
    while time.monotonic() < fin:
        with candado:
            pedido = peatonal_pedido
        if calle and pedido and fin - time.monotonic() > 5:
            fin = time.monotonic() + 5
            print("     (se acorta el verde para que crucen los peatones)")
        time.sleep(0.05)


def cruce_peatonal():
    global peatonal_pedido
    print("🚶 CRUCE PEATONAL: todo en rojo")
    mostrar()
    peaton.on()
    pitar(3, 0.1)
    time.sleep(CRUCE_PEATONAL - PARPADEO_FINAL)
    for _ in range(PARPADEO_FINAL * 2):            # parpadea los últimos segundos
        peaton.toggle(); buzzer.toggle(); time.sleep(0.5)
    peaton.off(); buzzer.off()
    with candado:
        peatonal_pedido = False
    time.sleep(TODO_ROJO)


def main():
    print("CruceSmart simple: Ctrl+C para salir")
    mostrar(); time.sleep(1)
    calle = 1
    while True:
        verde = duracion_verde(calle)
        with candado:
            print(f"🟢 Calle {calle} en verde {verde} s  (modo {modo}, fila calle 1: {fila[1]}, calle 2: {fila[2]})")
        mostrar(calle_verde=calle)
        esperar(verde, calle)

        print(f"🟡 Calle {calle} en amarillo")
        mostrar(amarillo=calle)
        esperar(AMARILLO)

        mostrar()                                   # todo en rojo un momento
        esperar(TODO_ROJO)

        with candado:
            pedido = peatonal_pedido
        if pedido:
            cruce_peatonal()

        calle = 2 if calle == 1 else 1


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        print("\nApagando...")
    finally:
        for l in luces.values():
            for led in l.values():
                led.off()
        peaton.off(); buzzer.off()
