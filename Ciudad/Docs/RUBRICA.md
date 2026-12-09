# Cumplimiento de la rúbrica y de la propuesta

Dónde está implementado cada requisito de **Rubrica_Integrador_Final (6. Cruce Inteligente)** y de la **Propuesta del Proyecto Integrador**.

## Aplicación móvil

Diseño sencillo en grises. Administrador: 4 pestañas (**Cruce, Cámara, Estadísticas, Alertas**). Ciudadano: 2 pestañas (**Tráfico, Reportar**).

## Rúbrica — Aplicación móvil, rol Administrador

| Requisito | Dónde |
|---|---|
| Ver en todo momento el estado del cruce: fase actual de cada semáforo y vehículos por carril | Pestaña **Cruce** (dibujo del cruce + luz, vehículos, espera e índice de cada carril; se actualiza cada 3 s) · `GET /Cruce` |
| Visualizar la cámara | Pestaña **Cámara**: captura real que sube la Raspberry cada 5 s y densidad por carril · `GET /Dispositivos/camara` |
| Cambiar entre modo fijo y adaptativo | **Cruce** → interruptor "Modo adaptativo" (también el botón de modo de la maqueta) · `PUT /Cruce/modo` → comando `cambio_modo` |
| Control manual de los semáforos | **Cruce** → "Control manual" Norte–Sur / Este–Oeste · `PUT /Cruce/fase` → comando `fase_manual` |
| Dar paso a un vehículo de emergencia | **Cruce** → "Vehículo de emergencia" por dirección · `POST /Cruce/emergencia` (genera alerta) |
| Flujo vehicular por hora | **Estadísticas → Flujo** (gráfica por hora, total 24 h, variación, hora pico, por carril) |
| Predicción de congestión | **Estadísticas → Predicción** (próximas horas y mejor momento; tendencia reciente + patrón histórico) |
| Relación entre tráfico | **Estadísticas → Relación** (correlación volumen–espera y Norte–Sur vs Este–Oeste por hora) |
| Comparativo de tiempos de espera con y sin algoritmo adaptativo | **Estadísticas → Comparativo** (por carril y global, 7 días) |
| Recibir alertas cuando se detecte congestión | Pestaña **Alertas** con contador y notificación en el teléfono; push con Notification Hubs · alerta automática cuando el índice de congestión es ≥ 80 % |

## Rúbrica — Aplicación móvil, rol Ciudadano

| Requisito | Dónde |
|---|---|
| Consultar el estado del tráfico en tiempo real | Pestaña **Tráfico** (estado general, mapa por calle y estado por carril, cada 5 s) · `GET /Cruce/trafico` |
| Predicción de congestión para la siguiente hora / mejor momento para transitar | **Tráfico** → tarjeta "Próxima hora" con el mejor momento para pasar · `GET /Estadisticas/prediccion` |
| Tomar foto de un vehículo, enviarla a Azure y clasificarla por tipo | Pestaña **Reportar** → `POST /Reportes/clasificar` (Blob Storage + Computer Vision) |
| Reportar incidentes (mal estacionado, accidente, obstrucción) con imagen y clasificación | `POST /Reportes` → tabla Incidentes; el administrador los atiende en **Alertas → Reportes** |
| (extra) Historial de sus reportes y su estado | **Reportar** → lista "Mis reportes" · `GET /Reportes/mios` |
| (extra) Crear cuenta | Pantalla **Registro** · `POST /Auth/registro` |

## Rúbrica — Maqueta / datos

| Requisito | Dónde |
|---|---|
| Sensores por carril: conteo y tiempo de espera en rojo | Eventos `llegada` / `paso` / `lectura` (`Docs/CONTRATO_TELEMETRIA.md`) → tablas Eventos y ConteoHora |
| Cámara que estima la densidad por carril | Campo `densidad` de `lectura` + captura `POST /Dispositivos/{id}/captura` |
| Modo fijo y modo adaptativo según vehículos y tendencia prevista | `Domain/Logica/AlgoritmoAdaptativo.cs` (demanda por fase × factor de tendencia) |
| Botón peatonal que solicita el cambio de fase | Evento `boton_peatonal`; se muestra en la app y se atiende en el cambio de fase |
| Datos recolectados por Raspberry, almacenados en la nube y visibles en la app | IoT Hub → Service Bus → Function → Azure SQL → microservicios → app |

## Propuesta — Elementos obligatorios (4.1)

| Elemento | Implementación |
|---|---|
| **Conectividad offline** | La Raspberry/simulador opera con lógica local y temporizador de respaldo, guarda en `buffer_telemetria.jsonl` y sincroniza al reconectar. El backend distingue eventos viejos (solo histórico) de vigentes. Si no llegan datos, se crea la alerta "Raspberry sin conexión". |
| **Comunicación vía cola de mensajes** | Raspberry → IoT Hub → cola `telemetria` (Service Bus). La entrada HTTP de respaldo también encola, nunca procesa directo. En local, colas en memoria con el mismo flujo. |
| **Microservicios desacoplados** | 3 microservicios (usuarios/dispositivos, alertas/incidentes, telemetría) que no se llaman entre sí: se comunican por las colas `telemetria` y `alertas` y comparten la base. Código común en `CiudadInteligente.Web`, sin duplicar. |
| **Fusión de sensores** | `Domain/Logica/FusionSensores.cs`: índice = 60 % IR + 40 % cámara; si falta una fuente usa la otra y detecta desacuerdo entre sensores (alerta "Revisar sensor"). El índice alimenta el algoritmo adaptativo y las alertas. |
| **Roles de usuario** | `admin` y `ciudadano` en el JWT; cada endpoint valida el rol (`RequireAuthorization("admin")`) y la app muestra navegación distinta por rol. |

## Propuesta — Elementos opcionales (4.2)

| Elemento | Estado |
|---|---|
| CI/CD | ✅ `.github/workflows/` (CI + despliegue de los 3 microservicios) |
| Comportamiento adaptativo | ✅ La predicción usa el patrón histórico aprendido de los datos y el algoritmo ajusta los verdes con la tendencia |
| Autenticación por certificado | ☐ Documentado como siguiente paso (IoT Hub X.509) |
| Segundo nodo embebido / modelo propio de IA | ☐ No incluido |

## Seguridad Informática

PBKDF2 con sal, JWT con expiración y roles, clave de dispositivo con comparación en tiempo constante, límite de intentos, validación del contenido real de las imágenes, protección contra rutas manipuladas en las fotos, contenedor privado con SAS, secretos solo en variables de entorno, encabezados de seguridad, HSTS, mensajes de error sin detalles internos, bitácora de comandos con el usuario que los ordenó, token guardado cifrado en el teléfono y cierre de sesión al vencer el token. Detalle en `Docs/GUIA_AZURE.md`, sección 5.

## Maqueta: programa de la Raspberry (`Raspberry/`)

| Requisito | Dónde |
|---|---|
| Semáforos funcionales para cada sentido | `semaforo.py` (VERDE → AMARILLO → TODO ROJO, nunca dos fases en verde) + `hardware.py` (gpiozero) |
| Conteo por carril y espera en rojo | 2 IR por carril (llegada/paso, FIFO) en `semaforo.py` → evento `lectura` |
| Cámara que estima la densidad por carril | `vision.py`: diferencia contra el cruce vacío dentro de la zona de cada carril; foto anotada a la app |
| Modo fijo / adaptativo | Comandos `cambio_modo` y `plan_adaptativo`; respaldo local a los 5 min sin plan |
| Control manual y emergencia | Comandos `fase_manual` y `emergencia` (siempre pasando por amarillo) |
| Botón peatonal | Acorta el verde y da cruce peatonal con luz y buzzer; evento `boton_peatonal` |
| Conectividad offline | Lógica local + `datos/buffer_telemetria.jsonl` + sincronización agrupada al reconectar |
| Comunicación por cola | IoT Hub → Service Bus; si IoT Hub falla, HTTP (que también encola); si falla, buffer |
| Fusión de sensores (también en la maqueta) | La cámara corrige la fila del IR cuando ve el carril vacío con verde |
| Pruebas de la PCB | `probar_hardware.py leds / sensores / camara / calibrar / nube` |

## Pendiente fuera del alcance del software

- **Calidad del aire** (mencionada en la propuesta general, no en la rúbrica final): no se implementó, igual que en la documentación de Azure ("decisión abierta"). Quedan libres los pines I2C (GPIO 2 y 3) por si se agrega.
- **Firebase** para notificaciones push con la app cerrada: se configura en la consola de Google (`Docs/GUIA_AZURE.md`, sección 3.8). Sin eso, las alertas se ven dentro de la app.
