"""
Lógica local del cruce: conteo por carril y máquina de estados del semáforo.
Funciona igual con o sin internet (requisito de conectividad offline).

Ciclo:  VERDE(fase) -> AMARILLO -> TODO_ROJO -> [PEATONAL -> TODO_ROJO] -> VERDE(otra fase)
Nunca hay dos fases en verde: cualquier cambio (manual, emergencia) pasa por amarillo y todo en rojo.
"""
import time
from collections import deque

from comun import CARRILES, FASE_DE, FASES, OTRA, ahora_iso, log


class Carril:
    """Fila de autos de un carril. Con [conteo] fuente = "camara" la fila es la que ve la cámara (ajustar_a);
    con "sensores", el IR de LLEGADA suma un auto y el de PASO lo saca (orden FIFO).
    Espera de cada auto = hora de paso - hora de llegada."""

    def __init__(self, numero, min_seg, cola_maxima, con_llegada=True):
        self.numero = numero
        self.nombre = CARRILES[numero]
        self.cola = deque()            # instantes de llegada (time.monotonic)
        self.esperas = []              # esperas de los que pasaron desde el último lote
        self._min = min_seg
        self._max = cola_maxima
        self._t_llegada = self._t_paso = -1e9
        self.con_llegada = con_llegada
        self.total = 0

    def llegada(self, t):
        if t - self._t_llegada < self._min:
            return
        self._t_llegada = t
        if len(self.cola) < self._max:
            self.cola.append(t)

    def paso(self, t):
        if t - self._t_paso < self._min:
            return
        self._t_paso = t
        self.esperas.append(t - self.cola.popleft() if self.cola else 0.0)
        self.total += 1

    def vaciar(self):
        self.cola.clear()

    def ajustar_a(self, autos, t):
        """Fila según los autos que ve la cámara: si ve más, llegaron; si ve menos, pasaron los primeros
        de la fila (orden FIFO, así se sigue midiendo la espera de cada uno)."""
        autos = max(0, min(int(autos), self._max))
        while len(self.cola) < autos:
            self.cola.append(t)
        while len(self.cola) > autos:
            self.esperas.append(t - self.cola.popleft())
            self.total += 1

    def lectura(self, t, modo, densidad):
        """evento 'lectura' del contrato y reinicia el acumulado"""
        if self.esperas:
            espera = sum(self.esperas) / len(self.esperas)
        elif self.cola:
            espera = t - self.cola[0]                   # lo que lleva esperando el primero de la fila
        else:
            espera = 0.0
        ev = {"tipo": "lectura", "fecha": ahora_iso(), "carril": self.numero, "modo": modo,
              "enCola": len(self.cola), "vehiculos": len(self.esperas), "esperaSeg": round(espera, 1)}
        if densidad is not None:
            ev["densidad"] = int(densidad)
        self.esperas = []
        return ev


class Semaforo:
    def __init__(self, cfg, hardware, reloj=time.monotonic):
        s, pe = cfg["semaforo"], cfg["peatonal"]
        self.hw = hardware
        self.reloj = reloj
        self.verde_fijo = float(s["verde_fijo"])
        self.t_amarillo = float(s["amarillo"])
        self.t_todo_rojo = float(s["todo_rojo"])
        self.verde_min, self.verde_max = float(s["verde_minimo"]), float(s["verde_maximo"])
        self.plan_caduca = float(s["plan_caduca_min"]) * 60
        self.cruce_peatonal = float(pe["cruce_seg"])
        self.acortar_a = float(pe["acortar_verde_a"])

        self.modo = s["modo_inicial"] if s["modo_inicial"] in ("fijo", "adaptativo") else "adaptativo"
        self.verde_modo_fijo = {f: self.verde_fijo for f in FASES}
        self.plan = None                    # {"NorteSur": s, "EsteOeste": s}
        self.t_plan = -1e9
        self.emergencia = None              # fase en emergencia o None
        self.forzar = None                  # fase pedida a mano (se atiende pasando por amarillo)
        self.peaton_pendiente = False

        self.estado = "inicio"
        self.fase = "NorteSur"              # fase en verde (o la que está terminando en amarillo)
        self.destino = "NorteSur"           # siguiente fase en verde
        self.t_fin = self.reloj() + 2       # 2 s todo en rojo al arrancar
        self.eventos = []                   # para el siguiente lote de telemetría
        self._tras_peatonal = False
        self._parpadeando = False
        # al arrancar se avisa el modo, así la app muestra el mismo que la maqueta
        self.eventos.append({"tipo": "cambio_modo", "fecha": ahora_iso(), "modo": self.modo})
        self._mostrar()

    # ------------------------------------------------------------------ tiempos
    def plan_vigente(self):
        return self.plan is not None and self.reloj() - self.t_plan <= self.plan_caduca

    def duracion_verde(self, fase):
        if self.modo == "fijo":
            t = self.verde_modo_fijo[fase]
        elif self.plan_vigente():
            t = self.plan[fase]
        else:
            t = self.verde_fijo                         # respaldo local: sin plan reciente
        return max(self.verde_min, min(self.verde_max, float(t)))

    def verdes_actuales(self):
        return {f: int(self.duracion_verde(f)) for f in FASES}

    def restante(self):
        return max(0, int(round(self.t_fin - self.reloj()))) if self.t_fin != float("inf") else None

    # ------------------------------------------------------------------ ciclo
    def tick(self):
        t = self.reloj()
        if self.estado == "verde":
            if self.emergencia:
                if self.emergencia != self.fase:
                    self._a_amarillo(self.emergencia)
                else:
                    self.t_fin = float("inf")            # se mantiene mientras dure la emergencia
            elif self.forzar:
                if self.forzar != self.fase:
                    self._a_amarillo(self.forzar)
                else:
                    self.t_fin = t + self.duracion_verde(self.fase)
                self.forzar = None
            elif t >= self.t_fin:
                self._a_amarillo(OTRA[self.fase])
        elif self.estado == "amarillo":
            if t >= self.t_fin:
                self._cambiar("todo_rojo", self.t_todo_rojo)
        elif self.estado in ("todo_rojo", "inicio"):
            if t >= self.t_fin:
                objetivo = self.emergencia or self.forzar or self.destino
                if self.peaton_pendiente and self.cruce_peatonal > 0 and not self.emergencia \
                        and self.estado == "todo_rojo" and not self._tras_peatonal:
                    self.peaton_pendiente = False
                    self._cambiar("peatonal", self.cruce_peatonal)
                else:
                    self._tras_peatonal = False
                    self.forzar = None
                    self._a_verde(objetivo)
        elif self.estado == "peatonal":
            if self.emergencia or t >= self.t_fin:
                self._tras_peatonal = True
                self._cambiar("todo_rojo", self.t_todo_rojo)
            elif self.t_fin - t <= 3 and not self._parpadeando:
                self._parpadeando = True
                self.hw.peaton("parpadeo")
                self.hw.buzzer("rapido")

    def _a_amarillo(self, destino):
        self.destino = destino
        self._cambiar("amarillo", self.t_amarillo)

    def _a_verde(self, fase):
        self.fase = fase
        self.destino = OTRA[fase]
        dur = float("inf") if self.emergencia == fase else self.duracion_verde(fase)
        self._cambiar("verde", dur)
        self.eventos.append({"tipo": "fase", "fecha": ahora_iso(), "fase": fase, "modo": self.modo})
        log.info("● Verde %s %s", fase, "(EMERGENCIA)" if dur == float("inf") else f"{int(dur)} s [{self.modo}]")

    def _cambiar(self, estado, duracion):
        self.estado = estado
        self.t_fin = self.reloj() + duracion
        self._parpadeando = False
        self._mostrar()

    def _mostrar(self):
        luces = {}
        for c, nombre in CARRILES.items():
            if self.estado == "verde" and FASE_DE[c] == self.fase:
                luces[nombre] = "verde"
            elif self.estado == "amarillo" and FASE_DE[c] == self.fase:
                luces[nombre] = "amarillo"
            else:
                luces[nombre] = "rojo"
        self.hw.luces(luces)
        if self.estado == "peatonal":
            self.hw.peaton("verde")
            self.hw.buzzer("lento")
        else:
            self.hw.peaton("rojo")
            self.hw.buzzer(None)
        self.luces = luces

    # ------------------------------------------------------------------ entradas
    def boton_peatonal(self):
        self.eventos.append({"tipo": "boton_peatonal", "fecha": ahora_iso()})
        if self.estado != "peatonal":
            self.hw.buzzer("pitido")
        if self.peaton_pendiente:
            return
        self.peaton_pendiente = True
        log.info("🚶 Botón peatonal: solicitud registrada")
        if self.estado == "verde" and not self.emergencia:
            self.t_fin = min(self.t_fin, self.reloj() + self.acortar_a)

    def alternar_modo(self):
        """Botón de modo de la maqueta: fijo <-> adaptativo. Se avisa a Azure con un evento cambio_modo."""
        self.modo = "fijo" if self.modo == "adaptativo" else "adaptativo"
        self.emergencia = None
        self._reiniciar_verde_si_infinito()
        self.eventos.append({"tipo": "cambio_modo", "fecha": ahora_iso(), "modo": self.modo})
        self.hw.buzzer("pitido")
        log.info("🔘 Botón de modo: ahora en modo %s", self.modo.upper())

    def aplicar_comando(self, tipo, datos):
        """Comandos de la app (contrato sección 3). Regresa (exito, descripcion)."""
        def verdes(d):
            return {"NorteSur": float(d["verdeNorteSur"]), "EsteOeste": float(d["verdeEsteOeste"])}

        if tipo == "cambio_modo":
            modo = datos.get("modo", self.modo)
            if modo not in ("fijo", "adaptativo"):
                return False, f"modo desconocido {modo}"
            self.modo = modo
            self.emergencia = None
            if "verdeNorteSur" in datos and "verdeEsteOeste" in datos:
                if modo == "fijo":
                    self.verde_modo_fijo = verdes(datos)
                else:
                    self.plan, self.t_plan = verdes(datos), self.reloj()
            self._reiniciar_verde_si_infinito()
            return True, f"modo {modo}"
        if tipo == "fase_manual":
            fase = datos.get("fase")
            if fase not in FASES:
                return False, f"fase desconocida {fase}"
            self.modo, self.emergencia, self.forzar = "fijo", None, fase
            self._reiniciar_verde_si_infinito()
            return True, f"control manual: {fase}"
        if tipo == "emergencia":
            if datos.get("activa"):
                fase = datos.get("fase", self.fase)
                if fase not in FASES:
                    return False, f"fase desconocida {fase}"
                self.emergencia = fase
                return True, f"EMERGENCIA: paso libre {fase}"
            self.emergencia = None
            self._reiniciar_verde_si_infinito()
            return True, "emergencia terminada"
        if tipo == "plan_adaptativo":
            self.plan, self.t_plan = verdes(datos), self.reloj()
            return True, f"plan N-S {int(self.plan['NorteSur'])} s / E-O {int(self.plan['EsteOeste'])} s"
        return False, f"comando desconocido {tipo}"

    def _reiniciar_verde_si_infinito(self):
        if self.estado == "verde" and self.t_fin == float("inf"):
            self.t_fin = self.reloj() + self.duracion_verde(self.fase)

    def tomar_eventos(self):
        ev, self.eventos = self.eventos, []
        return ev
