"""
Capa de hardware: LEDs de los semáforos, sensores IR, botón peatonal y buzzer.

  HardwareGPIO     -> la maqueta real (gpiozero: funciona en Raspberry Pi 3, 4 y 5)
  HardwareVirtual  -> sin maqueta: simula autos, sensores y botón para probar en la PC

Las dos clases tienen los mismos métodos, así el resto del programa no sabe cuál está usando.
Los sensores NO cambian el semáforo directamente: avisan con al_evento(tipo, carril) y el
programa principal procesa todo en un solo hilo (sin carreras entre hilos).
"""
import math
import random
import threading
import time

from comun import CARRILES, NUMERO, carriles_activos, log

COLORES = ("rojo", "amarillo", "verde")


class HardwareGPIO:
    def __init__(self, cfg, al_evento):
        from gpiozero import LED, Buzzer, DigitalInputDevice, Button  # noqa: import tardío (solo en la Pi)

        p = cfg["pines"]
        alto = bool(p["leds_activo_en_alto"])
        self._leds = {}                      # pin -> LED (un pin compartido se crea una sola vez)
        self._semaforo = {}                  # carril -> {color: LED}
        for nombre, pines in p["semaforos"].items():
            self._semaforo[nombre] = {}
            for color, pin in zip(COLORES, pines):
                if pin:
                    if pin not in self._leds:
                        self._leds[pin] = LED(pin, active_high=alto, initial_value=False)
                    self._semaforo[nombre][color] = self._leds[pin]

        peaton = p.get("peaton") or [0, 0]
        self._peaton_rojo = LED(peaton[0], active_high=alto) if peaton[0] else None
        self._peaton_verde = LED(peaton[1], active_high=alto) if peaton[1] else None
        self._buzzer = Buzzer(p["buzzer"]) if p.get("buzzer") else None

        min_ms = cfg["conteo"]["tiempo_minimo_entre_autos_ms"]
        bajo = bool(p["sensores_activo_en_bajo"])
        self._sensores = []
        for nombre, (llegada, paso) in p["sensores"].items():
            for tipo, pin in (("llegada", llegada), ("paso", paso)):
                if not pin:
                    continue
                # pull_up=True: la entrada flota en alto y el sensor la baja a 0 V al detectar
                s = DigitalInputDevice(pin, pull_up=bajo, bounce_time=min(0.05, min_ms / 1000))
                s.when_activated = (lambda t=tipo, c=NUMERO[nombre]: al_evento(t, c))
                self._sensores.append(s)

        self._boton = None
        if p.get("boton_peatonal"):
            self._boton = Button(p["boton_peatonal"], pull_up=bool(p["boton_activo_en_bajo"]), bounce_time=0.05)
            self._boton.when_pressed = lambda: al_evento("boton", None)

        # Botón de modo: cada pulsación alterna fijo <-> adaptativo (y avisa a Azure)
        self._boton_modo = None
        if p.get("boton_modo"):
            self._boton_modo = Button(p["boton_modo"], pull_up=bool(p["boton_activo_en_bajo"]), bounce_time=0.05)
            self._boton_modo.when_pressed = lambda: al_evento("boton_modo", None)
        log.info("GPIO listo: %d LEDs, %d sensores IR, botón peatonal %s, botón de modo %s, buzzer %s",
                 len(self._leds) + bool(self._peaton_rojo) + bool(self._peaton_verde), len(self._sensores),
                 "sí" if self._boton else "no", "sí" if self._boton_modo else "no", "sí" if self._buzzer else "no")

    # ---- salidas ----
    def luces(self, estado):
        """estado: {"norte": "verde", "sur": "verde", "este": "rojo", "oeste": "rojo"}"""
        for nombre, color in estado.items():
            for c, led in self._semaforo.get(nombre, {}).items():
                led.on() if c == color else led.off()

    def peaton(self, modo):
        """modo: "rojo", "verde", "parpadeo" (últimos segundos del cruce) o "apagado" """
        if self._peaton_verde:
            if modo == "verde":
                self._peaton_verde.on()
            elif modo == "parpadeo":
                self._peaton_verde.blink(0.3, 0.3)
            else:
                self._peaton_verde.off()
        if self._peaton_rojo:
            self._peaton_rojo.on() if modo == "rojo" else self._peaton_rojo.off()

    def buzzer(self, patron):
        """patron: None, "lento", "rapido" o "pitido" (uno corto)"""
        if not self._buzzer:
            return
        if patron == "lento":
            self._buzzer.beep(0.1, 0.9)
        elif patron == "rapido":
            self._buzzer.beep(0.1, 0.2)
        elif patron == "pitido":
            self._buzzer.beep(0.08, 0.1, n=1)
        else:
            self._buzzer.off()

    def cerrar(self):
        for led in list(self._leds.values()) + [self._peaton_rojo, self._peaton_verde, self._buzzer]:
            if led:
                led.off()
                led.close()
        for s in self._sensores + [b for b in (self._boton, self._boton_modo) if b]:
            s.close()


class HardwareVirtual:
    """Maqueta simulada: llegan autos al azar, pasan solo con verde y alguien aprieta el botón."""

    SEG_POR_AUTO = 2.0

    def __init__(self, cfg, al_evento, hora_pico=False, boton_cada=(35, 70), tasas=None):
        self._al_evento = al_evento
        self._activos = carriles_activos(cfg)
        self._hora_pico = hora_pico
        self._boton_cada = boton_cada
        self._tasas = tasas or {1: 0.30, 2: 0.22, 3: 0.20, 4: 0.18}       # autos por segundo de cada carril
        self.estado = {n: "rojo" for n in CARRILES.values()}
        self.peaton_modo = "rojo"
        self.colas = {c: 0 for c in self._activos}   # autos reales en la maqueta (lo que "ve" la cámara)
        self._credito = {c: 0.0 for c in self._activos}
        self._lock = threading.Lock()
        self._detener = threading.Event()
        threading.Thread(target=self._bucle, name="maqueta-virtual", daemon=True).start()
        if boton_cada:
            log.info("Hardware VIRTUAL: autos simulados en %s (sin GPIO)", ", ".join(CARRILES[c] for c in self._activos))

    def _tasa(self, c):
        base = self._tasas.get(c, 0.2)
        return base * (1 + 0.6 * math.sin(time.time() / 90 + c)) * (1.8 if self._hora_pico else 1.0)

    def _bucle(self):
        siguiente_boton = time.time() + (random.randint(*self._boton_cada) if self._boton_cada else 0)
        while not self._detener.wait(0.1):
            with self._lock:
                for c in self._activos:
                    nombre = CARRILES[c]
                    if random.random() < self._tasa(c) * 0.1 and self.colas[c] < 40:
                        self.colas[c] += 1
                        self._al_evento("llegada", c)
                    if self.estado[nombre] == "verde" and self.colas[c] > 0:
                        self._credito[c] += 0.1 / self.SEG_POR_AUTO
                        if self._credito[c] >= 1:
                            self._credito[c] -= 1
                            self.colas[c] -= 1
                            self._al_evento("paso", c)
                    else:
                        self._credito[c] = 0
            if self._boton_cada and time.time() >= siguiente_boton:
                siguiente_boton = time.time() + random.randint(*self._boton_cada)
                self._al_evento("boton", None)

    def luces(self, estado):
        with self._lock:
            self.estado.update(estado)

    def peaton(self, modo):
        self.peaton_modo = modo

    def buzzer(self, patron):
        pass

    def cerrar(self):
        self._detener.set()



class HardwareDemo:
    """DEMOSTRACIÓN del modo adaptativo sin autos: la maqueta REAL (LEDs, buzzer, botones y sensores IR
    siguen funcionando) y además llegan autos SIMULADOS, muchos más en la calle 1 que en la calle 2.
    Azure debe darle más verde a la calle 1. La foto de la app muestra los autos simulados."""

    def __init__(self, cfg, al_evento):
        self.real = HardwareGPIO(cfg, al_evento)
        activos = carriles_activos(cfg)
        tasas = {c: (0.45 if i == 0 else 0.10) for i, c in enumerate(activos)}
        self.sim = HardwareVirtual(cfg, al_evento, boton_cada=None, tasas=tasas)
        self.colas = self.sim.colas
        log.info("MODO DEMOSTRACIÓN: maqueta real + autos simulados (calle 1 con mucho tráfico, calle 2 con poco)")

    def luces(self, estado):
        self.real.luces(estado)
        self.sim.luces(estado)

    def peaton(self, modo):
        self.real.peaton(modo)
        self.sim.peaton(modo)

    def buzzer(self, patron):
        self.real.buzzer(patron)

    def cerrar(self):
        self.sim.cerrar()
        self.real.cerrar()
