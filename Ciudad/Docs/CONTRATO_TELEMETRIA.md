# Contrato Raspberry ⇄ Nube

Este documento describe los mensajes entre la Raspberry y la nube. El programa real de la Raspberry (`Raspberry/`, ver `Docs/RASPBERRY.md`) y el simulador (`Herramientas/simular_raspberry.py`) lo cumplen.

## 1. Carriles y sensores

| Carril | Nombre | Fase en verde | Sensores sugeridos |
|---|---|---|---|
| 1 | Norte | NorteSur | IR de llegada + IR de paso |
| 2 | Sur | NorteSur | IR de llegada + IR de paso |
| 3 | Este | EsteOeste | IR de llegada + IR de paso |
| 4 | Oeste | EsteOeste | IR de llegada + IR de paso |

En la maqueta solo existen los carriles **1 (Norte, calle 1)** y **3 (Este, calle 2)**; los eventos de otros carriles se ignoran (`Ciudad__CarrilesActivos=1,3`).
La Raspberry manda `cambio_modo` al arrancar y cada vez que se presiona el botón de modo.

Con 2 detectores por carril (como propone el documento de sensores), el de **llegada** suma un vehículo a la cola y el de **paso** la resta. La espera de cada vehículo = hora de paso − hora de llegada (FIFO). La **cámara** estima la densidad de 0 a 100 por carril. El **botón peatonal** es una entrada digital.

## 2. Telemetría (Raspberry → IoT Hub → cola `telemetria`)

Un mensaje JSON puede traer un evento o un **lote**. Se recomienda un lote cada 15 s, porque IoT Hub F1 permite 8,000 mensajes al día.

```json
{
  "deviceId": "raspberry-cruce-01",
  "eventos": [
    { "tipo": "lectura", "fecha": "2026-11-12T20:15:03Z", "carril": 1, "modo": "adaptativo",
      "enCola": 6, "vehiculos": 4, "esperaSeg": 38.5, "densidad": 35 },
    { "tipo": "llegada", "fecha": "2026-11-12T20:15:04Z", "carril": 3, "enCola": 5 },
    { "tipo": "paso",    "fecha": "2026-11-12T20:15:06Z", "carril": 3, "enCola": 4, "esperaSeg": 23.5 },
    { "tipo": "fase",    "fecha": "2026-11-12T20:15:10Z", "fase": "EsteOeste", "modo": "adaptativo" },
    { "tipo": "boton_peatonal", "fecha": "2026-11-12T20:15:12Z" },
    { "tipo": "cambio_modo", "modo": "fijo" },
    { "tipo": "comando_confirmado", "comandoId": 42 }
  ]
}
```

| `tipo` | Campos | Qué hace el backend |
|---|---|---|
| `lectura` | `carril`, `enCola`, `densidad`, `vehiculos` (pasaron desde la lectura anterior), `esperaSeg` (promedio) | Actualiza el carril, suma a ConteoHora y aplica la fusión IR + cámara. **Es el evento principal.** |
| `llegada` | `carril`, `enCola` opcional | +1 en la cola (o el valor de `enCola`) |
| `paso` | `carril`, `esperaSeg`, `enCola` opcional | −1 en la cola, +1 vehículo en ConteoHora, promedio de espera |
| `fase` | `fase` (`NorteSur` / `EsteOeste`) | Fase real del semáforo; atiende la solicitud peatonal |
| `boton_peatonal` | — | Marca la solicitud peatonal |
| `cambio_modo` | `modo` (`fijo` / `adaptativo`) | La Raspberry cambió de modo por su cuenta |
| `comando_confirmado` | `comandoId` | Marca el comando como confirmado (cuando llega por IoT Hub) |

Reglas:
- `fecha` en **UTC** (ISO 8601). Si falta, se usa la hora de llegada.
- **Sincronización offline:** los eventos con más de 2 minutos de antigüedad solo se agregan al histórico (Eventos y ConteoHora) y no cambian el estado actual del cruce. Así la Raspberry puede mandar todo lo que guardó sin internet sin "viajar en el tiempo".
- En IoT Hub, cada mensaje con `content_type = "application/json"` y `content_encoding = "utf-8"`.
- Formato anterior aceptado: `{ "carriles": [ { "carril": "Norte", "vehiculosEnCola": 5, "vehiculosPasaron": 2, "esperaSegundos": 40, "densidad": 30 } ] }`.

### Respaldo por HTTP (y modo local)

```
POST {API_USUARIOS}/Telemetria/eventos
X-Device-Key: <DEVICE_API_KEY>
Content-Type: application/json
(mismo JSON)
→ 202 Accepted   (el mensaje se ENCOLA en "telemetria"; no se procesa directo)
```

## 3. Comandos (nube → Raspberry)

Llegan como mensajes de IoT Hub "nube a dispositivo" (`on_message_received`). Sin IoT Hub, se consultan por HTTP cada 2 s:

```
GET  {API_USUARIOS}/Dispositivos/raspberry-cruce-01/comandos                   (X-Device-Key)
POST {API_USUARIOS}/Dispositivos/raspberry-cruce-01/comandos/{id}/confirmar     { "exito": true }
```

```json
{ "id": 42, "tipo": "plan_adaptativo", "datos": { "verdeNorteSur": 38, "verdeEsteOeste": 22, "faseRecomendada": "NorteSur" } }
```

| `tipo` | `datos` | Qué debe hacer la Raspberry |
|---|---|---|
| `cambio_modo` | `modo`, `verdeNorteSur`, `verdeEsteOeste` | Cambiar de modo y usar esos tiempos de verde |
| `fase_manual` | `fase` | Pasar a modo fijo y poner en verde esa fase en cuanto termine el amarillo (por seguridad nunca se salta el amarillo) |
| `emergencia` | `activa`, `fase` | `activa=true`: dejar en verde esa fase indefinidamente y las demás en rojo. `false`: regresar al ciclo |
| `plan_adaptativo` | `verdeNorteSur`, `verdeEsteOeste` | Usar los nuevos tiempos en el siguiente ciclo (llega como máximo cada 30 s) |

Después de aplicar un comando, confírmenlo con HTTP o con el evento `comando_confirmado`.

## 4. Cámara

```
POST {API_USUARIOS}/Dispositivos/raspberry-cruce-01/captura     (X-Device-Key, multipart/form-data, campo "foto", JPG ≤ 6 MB)
```

Cada 5 s se sube un fotograma, que reemplaza al anterior y se guarda en Blob Storage. La app del administrador lo muestra en la pestaña Cámara. La densidad por carril se manda en los eventos `lectura`.

## 5. Funcionamiento offline (requisito del Proyecto Integrador)

1. **Lógica local siempre activa:** el semáforo nunca depende de la nube. Usa el último plan recibido y, si no recibe plan en 5 minutos, vuelve al temporizador fijo de respaldo (30 s por fase).
2. **Buffer:** si el envío falla, el lote se guarda en un archivo local (`buffer_telemetria.jsonl`). Al reconectar se mandan primero los lotes guardados y después los nuevos.
3. IoT Hub conserva los comandos hasta 1 hora mientras la Raspberry está desconectada.
4. Si pasan 3 minutos sin datos, la nube crea la alerta "Raspberry sin conexión" para el administrador.
