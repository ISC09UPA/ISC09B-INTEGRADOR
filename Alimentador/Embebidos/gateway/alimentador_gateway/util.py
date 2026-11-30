"""Utilidades: reloj corregido, espera con backoff e IP de la LAN."""
from __future__ import annotations

import asyncio
import logging
import random
import socket
import time

log = logging.getLogger(__name__)


class Reloj:
    """Hora Unix en segundos.

    La Raspberry Pi no tiene RTC: si arranca sin internet su hora puede estar atrasada.
    Con el serverTime del heartbeat se ancla la hora del backend a un reloj monotónico.

    No se guarda un desfase sobre la hora del sistema: cuando NTP corrige la Pi, la hora del
    sistema salta y "sistema + desfase" quedaría adelantada (o atrasada) hasta el siguiente
    heartbeat. En ese hueco se publicaban gateway/time y estados con hora futura, y el backend
    descartaba después los estados reales por ser "más viejos".
    """

    UMBRAL_DESFASE = 5

    def __init__(self, base=time.time, monotonico=time.monotonic):
        self._base = base
        self._monotonico = monotonico
        self._ancla: float | None = None   # hora del backend menos el reloj monotónico
        self.desfase = 0                   # solo informativo: backend - sistema en el último ajuste
        self.confiable = False

    def ahora(self) -> int:
        if self._ancla is None:
            return int(self._base())
        return int(self._monotonico() + self._ancla)

    def ajustar(self, server_time: int) -> None:
        self._ancla = server_time - self._monotonico()
        diferencia = int(server_time - self._base())
        nuevo = diferencia if abs(diferencia) > self.UMBRAL_DESFASE else 0
        if nuevo != self.desfase:
            log.warning("Reloj del sistema de la Pi desfasado %+d s respecto al backend; "
                        "se usa la hora del backend", nuevo)
        self.desfase = nuevo
        self.confiable = True


def backoff(intentos: int, base: float, maximo: float) -> float:
    """Espera exponencial con jitter: base * 2^(n-1), tope maximo."""
    if intentos <= 0:
        return 0.0
    espera = min(maximo, base * (2 ** min(intentos - 1, 20)))
    return espera * random.uniform(0.8, 1.0)


async def esperar_evento(evento: asyncio.Event, timeout: float) -> bool:
    """Espera a que se active el evento o pase el timeout. Lo limpia al salir."""
    try:
        await asyncio.wait_for(evento.wait(), timeout)
        return True
    except asyncio.TimeoutError:
        return False
    finally:
        evento.clear()


def ip_lan(referencia: str = "8.8.8.8") -> str:
    """IP de la interfaz con ruta por defecto (no envía paquetes)."""
    for destino in (referencia, "192.168.1.1", "10.0.0.1"):
        try:
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
                s.connect((destino, 80))
                ip = s.getsockname()[0]
                if not ip.startswith("127."):
                    return ip
        except OSError:
            continue
    return f"{socket.gethostname()}.local"
