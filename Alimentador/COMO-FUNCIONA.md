# Cómo funciona Spencer, el Alimentador Inteligente

Este documento explica las tres partes del sistema: el **embebido** (ESP32-S3 y Raspberry Pi), el **backend con los servicios de Azure** y la **app móvil**. Al final están los recorridos completos de punta a punta y la relación con las rúbricas.

Marcas: ✅ terminado y verificado (código compilado y probado; falta desplegarlo en Azure) · ⚠️ pendiente

---

## Vista general

```mermaid
flowchart LR
    subgraph Casa["Casa (red local)"]
        ESP["ESP32-S3<br/>cámara · modelo TFLite · básculas<br/>sensores ToF · motores"]
        PI["Raspberry Pi<br/>gateway + Mosquitto"]
        ESP -- "MQTT :1883" --> PI
        PI -- "HTTP :8080 (OTA, fotos)" --- ESP
    end

    subgraph Azure["Azure (rg-alimentador, Canada Central)"]
        API["App Service<br/>API .NET 10 + SignalR + tareas"]
        DB[(PostgreSQL)]
        BLOB[(Blob Storage)]
        SB[["Service Bus<br/>cola alertas"]]
        MAIL["Communication Services<br/>Email"]
        MAPS["Azure Maps"]
        AI["Azure OpenAI<br/>visión"]
        ML["Azure ML<br/>spencerML"]
        API --- DB
        API --- BLOB
        API -- publica --> SB -- consume --> API
        API --> MAIL
        API --> MAPS
        API --> AI
        ML -. entrena modelo .-> BLOB
    end

    PI -- "HTTPS /api/device/*<br/>X-Device-Id / X-Device-Key" --> API
    APP["App móvil Spencer<br/>Expo / React Native"] -- "HTTPS + JWT · SignalR" --> API
    APP -- "WebView Web SDK" --> MAPS
    ADMIN["Panel admin<br/>Static Web Apps"] -- HTTPS --> API
    API -- push --> EXPO["Expo Push"] --> APP
    MAIL -- correo --> USR["Bandeja del usuario"]
```

**Las tres capas en una frase:**
- **Embebido.** El ESP32 reconoce a la mascota y sirve la ración pesando el plato. La Pi conecta la casa con la nube y guarda lo pendiente si se cae el internet.
- **Backend.** La API en Azure guarda todo, calcula raciones, detecta anomalías, genera alertas y conecta los servicios de Azure.
- **App.** Es la interfaz del dueño: ve, configura, alimenta, recibe alertas, identifica mascotas con IA y encuentra tiendas.

---

# Parte 1 · Embebido

## 1.1 ESP32-S3 (el dispensador)

Firmware en C++ (Arduino + PlatformIO) en `Embebidos/esp32s3/`. Un solo equipo atiende **dos tolvas**: la 1 es de perro y la 2 de gato.

### Hardware
| Componente | Módulo | Función |
| --- | --- | --- |
| Cámara | OV2640 | Toma fotos cuando alguien se acerca al plato |
| Reconocimiento | Modelo **TFLite Micro** (`/model.tflite` en LittleFS) | Clasifica entre **Perro, Gato o Nada**, promediando varias fotos |
| Presencia | VL53L0X (ToF) frente a los platos | Detecta que llegó una mascota |
| Nivel de tolva | 2 × VL53L0X en la tapa | Mide la distancia al alimento → % de llenado |
| Básculas | 2 × HX711 + celda de carga | Gramos en cada plato, a 10 Hz con promedio móvil |
| Dispensado | 2 × NEMA17 + TMC2209 con tornillo sinfín | Sirve el alimento de cada tolva |
| RFID (opcional) | RDM6300 de 125 kHz | Distingue a dos mascotas de la misma especie por el llavero del collar |
| Expansor | MCP23017 (I²C) | Habilitación y dirección de motores, XSHUT de los ToF, buzzer y botón |
| Reloj | DS3231 + NTP + `gateway/time` | Mantiene la hora sin internet |
| Indicadores | LED RGB WS2812, buzzer y botón | Muestra el estado y permite pedir un reporte inmediato |

**Colores del LED:**
- Azul parpadeando: sin conexión con la Pi.
- Verde tenue: conectado.
- Amarillo: tolva baja.
- Rojo: atasco o falla de hardware.

### Ciclo de una visita al plato
1. **Detección.** El ToF de presencia detecta a alguien frente a los platos, o el RFID lee un llavero nuevo.
2. **Reconocimiento.** La cámara toma varias fotos; `clasificador` las preprocesa, el modelo las clasifica y se promedian las probabilidades. Resultado: `Perro`, `Gato` o `Nada`, con su confianza.
3. **¿Le toca comer?** `planificador` revisa si un horario dejó abierta una comida para esa mascota. La comida queda abierta `ventanaMin` minutos y **nunca se sirve antes de `minIntervalHours`** desde su comida anterior, contando las manuales.
4. **Ración.** `racion` calcula los gramos para llegar a la ración objetivo, **descontando lo que ya hay en el plato**. Nunca pasa del máximo y no sirve cantidades ridículas.
5. **Dispensado controlado por peso.** El motor gira hasta que la báscula llega a la ración. Si el peso no sube, gira en reversa para desatascar y, si no lo logra, publica un evento **`JAM`** (atasco).
6. **Fin de la visita.** Termina tras unos segundos sin presencia o al llegar a la duración máxima. Publica `feeder/{id}/visit` con el peso antes y después, lo dispensado, la clase y la confianza.
   - Las visitas `Nada` sin cambio de peso son falsas alarmas y no se publican.
7. **Foto dudosa.** Si la confianza fue baja, sube la foto a la Pi (`POST /photos`) para revisarla y reentrenar el modelo.

### Otros procesos del ESP32
- **Estado cada 60 s** en `feeder/{id}/status` (retained): % de cada tolva, gramos en cada plato, versiones de firmware y modelo.
  - Si el ESP32 se desconecta, el broker publica su LWT `online: false`.
- **Tolva baja.** `nivel_tolva` toma la mediana de varias lecturas; al bajar del umbral publica `HOPPER_LOW` y el LED se pone amarillo.
- **Configuración remota.** Recibe en `feeder/{id}/config` las mascotas, raciones, horarios, zona horaria e intervalo mínimo que el usuario edita en la app.
- **Comandos.** `dispense` (alimentar ahora desde la app) y `ota` (actualizar firmware o modelo); responde en `cmd/result`.
- **Sin conexión.** Guarda en LittleFS las visitas, eventos y resultados que no pudo publicar y los reenvía al reconectar.
- **OTA segura.** Descarga desde la Pi y verifica el **SHA-256**.
  - Firmware: lo instala en la partición OTA y reinicia. **Rollback automático** si el firmware nuevo no se conecta a MQTT en 60 s.
  - Modelo: lo guarda en LittleFS y lo recarga sin reiniciar.
- **Consola serie** para calibrar: tara y factor de escala de cada báscula, flujo en g/s de cada sinfín, y tolva vacía/llena.

## 1.2 Raspberry Pi (gateway)

Servicio en Python 3.11 con asyncio, en `Embebidos/gateway/`. Corre con systemd junto a **Mosquitto**: sin acceso anónimo, con un usuario por ESP32 y una ACL que limita a cada uno a `feeder/<su id>/#`.

| Función | Qué hace |
| --- | --- |
| **Puente MQTT → nube** | Recibe `status`, `visit`, `event` y `cmd/result` de los ESP32 y los manda a la API (`/api/device/*`) con su `X-Device-Id` / `X-Device-Key` |
| **Cola offline** | SQLite (`gateway.db`). Si no hay internet, guarda todo y lo reenvía **en orden** con reintentos (2 s … 5 min). El backend descarta duplicados por `eventId`; lo rechazado definitivamente pasa a `descartados` para no bloquear la cola |
| **Heartbeat** | Cada 60 s manda el último estado de cada ESP32. Con la hora del servidor corrige el reloj de la Pi, que no tiene RTC |
| **Configuración** | Consulta cambios cada 30 s (`204` si no hay) y publica en `feeder/{id}/config` solo lo que cambió |
| **Comandos** | Consulta comandos cada 5 s. Los guarda antes de ejecutarlos para retomarlos si se reinicia |
| **OTA** | Descarga el artefacto desde Blob (URL SAS), verifica el SHA-256 y lo sirve en la LAN (`http://<ip-pi>:8080/ota/…`) |
| **Fotos dudosas** | Recibe la foto del ESP32, pide una URL SAS a la API, la sube a **Blob** y lo confirma |
| **Hora** | Publica `gateway/time` cada 60 s, por si el ESP32 no tiene NTP |

Errores que reporta en los comandos: `expired`, `feeder_offline`, `mqtt_unavailable`, `timeout`, `sha256_mismatch`, `download_failed`, `invalid_command` y `gateway_error`.

El contrato completo de los temas MQTT y del HTTP en la LAN está en [`Embebidos/PROTOCOLO.md`](Embebidos/PROTOCOLO.md).

## 1.3 Simulación (Proteus)

`Embebidos/Alimentador_Sim/` es un proyecto PlatformIO para **Arduino Uno** que simula en Proteus el ciclo de dosificado. El circuito carga el `.hex` generado. Sirve para demostrar la lógica sin el hardware físico.

---

# Parte 2 · Backend y Azure

## 2.1 API .NET 10 (Clean Architecture)

Vive en `Backend/` y está desplegada en **Azure App Service**.

| Proyecto | Contenido |
| --- | --- |
| `Domain` | Entidades (Alimentador, Mascota, Horario, Visita, Alerta, Comando, Gateway, Usuario…), enums y reglas puras (`CalculadoraRacion`, `CalendarioLocal`) |
| `Application` | Casos de uso (`AlertaService`, `MascotaService`, `ComandoService`, `DispositivoService`…), DTOs, validadores y las interfaces de los servicios externos |
| `Infrastructure` | EF Core + PostgreSQL, Blob, Expo Push, Email, Maps, Service Bus, OpenAI, JWT y tareas en segundo plano |
| `API` | Controladores REST, hub de SignalR, autenticación (JWT para usuarios, llave por dispositivo para la Pi), manejo de errores y `/health` |
| `Tests` | xUnit: **81 pruebas** en verde tras la fase 1 |

**Tareas en segundo plano** (`BackgroundJobs/`):
- **`MonitorConexionJob`.** Alerta si un ESP32 o una Pi dejan de reportarse y cuando se restablecen. También marca como vencidos los comandos sin respuesta.
- **`DeteccionAnomaliasJob`.** Alerta si una mascota **no ha comido** o si **bajó su apetito** respecto a su historial.
- **`AjusteNocturnoJob`.** Cada noche recalcula la ración recomendada con `CalculadoraRacion` (peso, especie, kcal por gramo del alimento y consumo real) y guarda el `AjusteRacion`.

**Tiempo real.** El hub `/hubs/alimentador` avisa a la app de cuatro eventos: `VisitaRegistrada`, `AlertaCreada`, `ComandoActualizado` y `EstadoAlimentador`.

## 2.2 Servicios de Azure

| Servicio | Para qué se usa | Dónde lo dispara el usuario | Estado |
| --- | --- | --- | --- |
| App Service + PostgreSQL | API y base de datos | Toda la app | ✅ |
| Static Web Apps | Panel de administración | Panel web | ✅ |
| Azure ML (`spencerML`) | Entrenar y versionar el modelo TFLite del ESP32 | (Indirecto) OTA del modelo | ✅ |
| Blob Storage | Fotos dudosas, OTA y fotos de identificación | Identificar mascota · actualizar dispensador | ✅ |
| Communication Services Email | Correo en alertas importantes | Ajustes → Notificaciones | ✅ |
| Azure Maps | Tiendas cercanas con ruta | Inicio → Comprar alimento cerca | ✅ |
| Service Bus | Cola de alertas (push y correo) | Cualquier alerta | ✅ |
| Azure OpenAI (visión) | Identifica raza, alimentación y hábitat a partir de una foto | Cámara → Identificar mascota | ✅ |

**Principios comunes a todos los servicios:**
- **La app nunca guarda llaves de Azure.** Todo pasa por la API con el JWT del usuario. El mapa solo recibe una credencial temporal.
- **La API se autentica con identidad administrada** (`DefaultAzureCredential`) en Azure. En desarrollo acepta llaves o cadenas de conexión.
- **Si un servicio falta o falla, nada más se rompe:**
  - El correo no se envía.
  - Las alertas se despachan sin cola.
  - Tiendas e identificación responden `503` con un mensaje claro.

### Correo de alertas importantes (Communication Services Email) ✅
- **Tipos que mandan correo:** `NoHaComido`, `Atasco`, `TolvaBaja`, `AlimentadorSinConexion` y `GatewaySinConexion`. Se configuran en `Email:TiposImportantes`; `BajaApetito` y `ConexionRestablecida` solo mandan push.
- **Destinatarios:** miembros del alimentador con `Activo` y `RecibirAlertasEmail`. Se envía **un correo por persona**, nunca en copia, para no exponer direcciones.
- **Contenido:** HTML que escapa el texto de la base de datos, más una versión en texto plano.
- **Asunto:** `Spencer · <título>`. El cuerpo incluye el mensaje, el alimentador y la hora local.
- **Envío:** con `WaitUntil.Started`. Si ACS falla, solo registra un warning; **nunca tumba la alerta**.
- **API:** `GET` / `PUT /api/auth/preferencias` → `{ "recibirAlertasEmail": true }`.
- **Base de datos:** migración `AlertasPorEmail`, columna `RecibirAlertasEmail` con valor por defecto `TRUE`.
- **Configuración:** `Email:Endpoint` (identidad administrada) o `Email:ConnectionString`, más `Email:Remitente`.

### Tiendas cercanas (Azure Maps) ✅
- **Búsqueda en la API** (`GET /api/tiendas/cercanas?lat&lon&radio`; radio de 500 a 10000 m, por defecto 3000):
  1. Descarga el árbol de categorías de POI y lo guarda 24 h, clasificándolo así:
     - *supermarket* o *hypermarket* → **Super**
     - *convenience* → **Mini**
     - *grocery* o *market* → **Abarrotes**
  2. Busca con `search/nearby`, quita duplicados, ordena por distancia y devuelve un máximo de 60.
  3. Guarda cada búsqueda 10 min, agrupada por zona de unos 100 m y radio.
- **Mapa en la app:**
  - `GET /api/tiendas/credencial-mapa` devuelve un token de Entra ID de corta duración (`aad`) o, en desarrollo, la llave (`clave`).
  - La app dibuja con el **Azure Maps Web SDK v3** dentro de un WebView.
- **¿Por qué Search v1?** La versión 2026-01-01 no busca negocios por categoría. La v1 sigue funcionando sin fecha de retiro y quedó aislada en `IBuscadorTiendas`.
- **Configuración:** `AzureMaps:ClientId` con el rol **Azure Maps Data Reader**, o `AzureMaps:SubscriptionKey` en desarrollo.

### Cola de alertas (Service Bus)
```
AlertaService.CrearAsync
  ├─ guarda la Alerta (PostgreSQL) y avisa por SignalR
  └─ publica { "alertaId": N } en la cola "alertas"
ProcesadorAlertasJob ──► DespachadorAlertas
  ├─ si ya tiene NotificadaEn → no hace nada (idempotente)
  ├─ push (Expo) + correo (ACS, si es importante)
  └─ NotificadaEn = ahora
```
- **Por qué:** la alerta ya no espera a Expo ni a ACS. Si el envío falla, se **reintenta**; tras 10 intentos va a **dead-letter**, en vez de perderse.
- **Duplicados:** el plan Basic no los detecta, por eso `NotificadaEn` (migración `ColaAlertas`) evita duplicar avisos.
- **Respaldos:**
  - Sin configuración de Service Bus, se despacha en proceso.
  - Si el envío a la cola falla, también se despacha en proceso.
- **Configuración:** `ServiceBus:FullyQualifiedNamespace` con los roles **Data Sender** y **Data Receiver**, o `ServiceBus:ConnectionString`. Cola: `alertas`.

### Identificar mascota (Azure OpenAI con visión)
1. La app manda la foto reducida a `POST /api/identificaciones` (multipart, máximo 5 MB, JPEG o PNG).
2. La API la guarda en **Blob** (`identificaciones/{usuarioId}/{guid}.jpg`).
3. La envía al modelo con visión con **respuesta en esquema JSON estricto**.
4. Responde: `esMascota, especie, raza, confianza, tamano, alimentacion, habitat, temperamento, cuidados[]` y `fotoUrl` (SAS de 15 min).

- **Configuración:** `AzureOpenAI:Endpoint` y `AzureOpenAI:Deployment` (p. ej. `gpt-5.4-mini`), con el rol **Cognitive Services OpenAI User**, o `ApiKey`.
- **Relación con el modelo del ESP32:** son complementarios.
  - El modelo TFLite reconoce **a cuál de tus mascotas** se acercó al plato, sin internet.
  - Azure OpenAI responde **qué raza es y cómo cuidarla** a partir de una foto del celular.

### Blob Storage ✅
| Contenedor | Qué guarda | Escribe | Lee |
| --- | --- | --- | --- |
| `ota` | Firmware y modelos `.tflite` | Administrador (panel) | Pi → ESP32, con SAS temporal |
| (fotos dudosas) | Capturas con baja confianza | Pi, con SAS de subida | Panel admin, para reentrenar en `spencerML` |
| `identificaciones` | Fotos que el usuario manda a identificar | API | App, con SAS de 15 min |

## 2.3 Panel de administración

Está en `Frontend/admin/`: Vite + React + **Fluent UI v9**, desplegado en **Static Web Apps**.

Desde ahí se revisan cuentas, alimentadores y mascotas, el estado de las Pi y sus ESP32, y los eventos de hardware. También se etiquetan las **fotos dudosas** para reentrenar el modelo y se publican y lanzan **actualizaciones OTA**.

---

# Parte 3 · App móvil

Está en `Frontend/mobile/`: **Expo SDK 58**, React Native 0.88, Expo Router y TypeScript. Se distribuye como APK con **EAS Build** (perfil `preview`).

## 3.1 Base técnica
| Pieza | Cómo funciona |
| --- | --- |
| Sesión | Login o registro → JWT de 15 min + refresh token en **SecureStore**. Si una petición recibe `401`, renueva la sesión una sola vez y la repite |
| API | `src/api/client.ts` arma las URLs, maneja los errores `ProblemDetails` y la renovación. Los endpoints tipados están en `endpoints.ts` y `types.ts` |
| Tiempo real | `src/api/realtime.ts` usa SignalR: visitas, alertas, resultado de dispensados y estado del alimentador sin recargar |
| Push | `expo-notifications` registra el token de Expo en `PUT /api/auth/push-token` |
| Estado global | `AuthContext` (usuario) y `AlimentadorContext` (alimentador y mascota seleccionados, mascotas, rol Dueño o Cuidador) |
| Roles | **Dueño:** configura todo, agrega miembros y lanza OTA. **Cuidador:** consulta y alimenta |

## 3.2 Pantallas
| Pantalla | Qué hace | Datos |
| --- | --- | --- |
| **Login / Registro** | Inicia sesión o crea una cuenta | `/api/auth/login`, `/registro` |
| **Inicio** | Estado del alimentador: tolvas, platos, conexión, próxima comida, última visita, alertas sin leer y acceso a **Comprar alimento cerca** | alimentadores, mascotas, horarios, comandos, alertas, visitas + SignalR |
| **Mascotas** | Lista, registro y perfil de cada mascota: especie, peso, ración, tolva, RFID | `/api/alimentadores/{id}/mascotas`, `/api/mascotas/{id}` |
| **Estadísticas** | Gráfica de consumo diario contra la ración recomendada e historial de visitas | `/api/mascotas/{id}/consumo`, `/visitas` |
| **Dispensador** | Horarios de comida, cantidad por comida, intervalo mínimo, versiones de firmware y modelo, y OTA (Dueño) | horarios, alimentador, OTA |
| **Alimentar ahora** | Elige mascota y gramos; el resultado llega por SignalR | `POST /api/alimentadores/{id}/dispensar` → `202` |
| **Cámara** | Toma o elige una foto para **identificar a la mascota** | → Resultado |
| **Resultado** | Análisis con **Azure AI**: raza, alimentación, hábitat, temperamento y cuidados. Permite guardar la raza en el perfil. También muestra las identificaciones que hizo el dispensador | `POST /api/identificaciones`, visitas |
| **Identificaciones** | Visitas de los últimos 7 días con la clase detectada y su confianza | `/api/mascotas/{id}/visitas` |
| **Alertas** | Lista con marcar como leída; las nuevas llegan en vivo. Las de tolva baja tienen el enlace **Buscar tiendas cercanas** | `/alertas` + SignalR |
| **Tiendas cercanas** | Mapa de Azure Maps, filtros Supers/Minis/Abarrotes, radio de 1/3/5 km, lista por distancia, **Cómo llegar** y **Llamar** | `/api/tiendas/*` |
| **Ajustes** | Alimentadores, alta de Raspberry Pi y ESP32, miembros y roles, interruptor de **correo de alertas** y cerrar sesión | gateways, alimentadores, miembros, `/api/auth/preferencias` |

## 3.3 Detalles de las pantallas nuevas
- **Tiendas cercanas:**
  - Pide ubicación solo mientras se usa (`expo-location`). Si el usuario la niega, ofrece abrir los ajustes del teléfono.
  - El mapa vive en un WebView (`react-native-webview`) y la lista funciona aunque el mapa no cargue.
  - **Cómo llegar** abre directamente la navegación hacia esa tienda:
    - Android: `google.navigation:q=LAT,LON`, con `geo:` como respaldo.
    - iOS: `maps://?daddr=…`.
    - Respaldo universal: Google Maps web.
- **Identificar mascota:** reduce la foto a 1280 px en JPEG al 70 % con `expo-image-manipulator` antes de enviarla.
  - Si no hay perro ni gato, sugiere tomar otra foto.
  - Si el servicio falla, permite reintentar y muestra la ficha local de la raza.
- **Correo de alertas:** el interruptor cambia al instante y vuelve a su estado anterior si falla el guardado.
- **Módulos nativos nuevos** (webview, location, image-manipulator): requieren un **APK nuevo**, no funcionan en Expo Go.

---

# Parte 4 · Recorridos de punta a punta

### A. Comida programada
1. En **Dispensador**, el dueño agrega el horario *08:00 · Max · 120 g*.
2. La API sube la versión de la configuración. La Pi la detecta en menos de 30 s y la publica en `feeder/{id}/config`.
3. A las 08:00 el ESP32 abre la comida de Max.
4. Max llega; el ToF lo detecta y la cámara (y el RFID, si hay) lo reconoce como **Perro**.
5. Se dispensa con control de peso hasta completar la ración.
6. Visita → Pi → API → PostgreSQL → **SignalR**: la app de toda la familia la muestra en **Inicio** y en **Estadísticas**.
7. En la noche, `AjusteNocturnoJob` ajusta la ración según lo que realmente comió.

### B. Alimentar ahora
1. En **Alimentar ahora** el usuario pide 30 g → `POST /dispensar` → `202`, con el comando en estado *Pendiente*.
2. La Pi lo recoge en menos de 5 s y lo publica en `feeder/{id}/cmd`.
3. El ESP32 dispensa y responde en `cmd/result` (*29.8 g*).
4. Pi → API → **SignalR `ComandoActualizado`** → la app muestra *"Listo: 29.8 g"*.
5. Si el ESP32 no responde, la Pi reporta `timeout` o `feeder_offline` y la app muestra el error.

### C. Se está acabando el alimento → tienda
1. El ToF de la tolva baja del umbral: el ESP32 publica `HOPPER_LOW` y el LED se pone amarillo.
2. Pi → API → `AlertaService` guarda la alerta `TolvaBaja` y la avisa por **SignalR**.
3. La alerta entra a la cola de **Service Bus**; el despachador manda el **push** y el **correo (ACS)** a quienes lo tengan activado.
4. El usuario abre la alerta → **Buscar tiendas cercanas** → **Azure Maps** muestra supers, minis y abarrotes cerca.
5. Elige una → **Cómo llegar** → se abre la navegación directo a esa tienda.

### D. Identificar una mascota con IA
1. **Cámara** → foto → la app la reduce y la sube a la API.
2. La API la guarda en **Blob** y la manda a **Azure OpenAI** con visión.
3. La app muestra raza, alimentación, hábitat, temperamento y cuidados; el usuario puede guardar la raza en el perfil de la mascota.

### E. Mejorar el modelo del dispensador (OTA)
1. Las fotos con baja confianza llegan a **Blob** por medio de la Pi.
2. En el panel admin se etiquetan; con ellas se reentrena en **Azure ML (`spencerML`)** y se exporta un nuevo `.tflite`.
3. El administrador lo publica en el panel (contenedor `ota`). El dueño lanza la actualización desde **Dispensador** en la app.
4. La Pi lo descarga y verifica el SHA-256; el ESP32 lo instala y reporta la versión nueva, todo sin desconectar nada.

### F. Se cae el internet de la casa
- **El ESP32 sigue sirviendo** las comidas programadas: tiene la configuración local y su reloj.
- **La Pi guarda en SQLite** todo lo que no pudo enviar.
- **La API detecta la desconexión** con `MonitorConexionJob` → alerta *Raspberry Pi sin conexión*, con push y correo.
- **Al volver el internet**, la Pi envía todo en orden. Las alertas que llegan tarde llevan la hora real en que ocurrieron (*"ocurrió a las 14:05"*), y se genera la alerta *Conexión restablecida*.

---

# Parte 5 · Infraestructura y despliegue (`Embebidos/Azure/`)

| Archivo | Qué hace |
| --- | --- |
| `variables.example.ps1` | Plantilla de nombres. Se copia a `variables.ps1`, que **no** se sube a Git porque tiene contraseñas |
| `cargar-variables.ps1` | Carga `variables.ps1` y completa con valores por defecto las variables nuevas, así un `variables.ps1` anterior sigue funcionando |
| `configurar-api.ps1` | Crea, solo si faltan, correo, Maps, Service Bus y OpenAI. Asigna los roles con reintentos y aplica todos los app settings |
| `deploy.ps1` | Corre las pruebas, compila y publica la API (zip deploy) |
| `verificar.ps1` | Comprueba que cada recurso exista y que sus settings estén puestos, sin imprimir secretos |
| `aprovisionar.ps1` ✅ | **Orquestador idempotente:** lleva una suscripción vacía hasta la app funcionando con un solo comando |
| `azure-alimentador.md` | Guía paso a paso con la *Ruta rápida (automatizada)* al inicio |

```powershell
.\aprovisionar.ps1 -SoloValidar                # revisa y muestra qué falta, sin crear nada
.\aprovisionar.ps1 -Admin 'correo@upa.edu.mx'  # crea lo que falte, roles, settings, migraciones, API, panel y verificación
.\aprovisionar.ps1 -SinDeploy                  # solo infraestructura y configuración
.\aprovisionar.ps1 -Omitir Panel,DeployPanel   # salta pasos por nombre
```

**Pasos, en orden:**
1. Prerequisitos
2. GrupoRecursos
3. PostgreSQL
4. Storage
5. AppService
6. Panel
7. Servicios
8. Migraciones
9. DeployApi
10. DeployPanel
11. Verificar

**Cómo se comporta:**
- Si un paso falla, se corrige la causa y se vuelve a correr: lo ya hecho se detecta y no se repite.
- Deja un registro de cada corrida en `logs/`, que Git ignora, sin secretos.

**Roles de la identidad administrada del App Service:**
| Recurso | Rol |
| --- | --- |
| Storage | Storage Blob Data Contributor |
| Azure Maps | Azure Maps Data Reader |
| Service Bus | Azure Service Bus Data Sender + Azure Service Bus Data Receiver |
| Azure OpenAI | Cognitive Services OpenAI User |
| Communication Services | Rol con permiso de envío de correo, o `Email:ConnectionString` |

**Orden de despliegue:**
1. **Infraestructura y settings:** `aprovisionar.ps1 -SinDeploy`.
2. **Migraciones:** `AlertasPorEmail` y `ColaAlertas` con `dotnet ef database update`. **La API no migra sola al arrancar.**
3. **API:** `deploy.ps1`.
4. **APK nuevo:** `npx eas-cli@latest build -p android --profile preview`.

Si se instala el APK antes de desplegar la API, las pantallas nuevas responden con error.

**Raspberry Pi:** `Embebidos/gateway/deploy/instalar.sh` instala el servicio y Mosquitto; `agregar-esp32.sh` da de alta cada ESP32.

**ESP32:** se flashea con PlatformIO (`esp32s3cam`). El modelo va en `data/` (LittleFS) y las credenciales en `include/secrets.h`, que no se sube a Git.

---

# Parte 6 · Relación con las rúbricas

### Proyecto "Alimentador Inteligente de Mascotas"
| Requisito | Cómo se cumple |
| --- | --- |
| Maqueta con cámara y sensor de presencia | OV2640 + VL53L0X de presencia (+ RFID opcional) |
| Ración automática según estadísticas | `racion` en el ESP32 + `AjusteNocturnoJob` / `CalculadoraRacion` |
| Sensores en el depósito y en el tazón | VL53L0X en cada tolva + HX711 en cada plato |
| Cámara en tiempo real | ⚠️ Pendiente: hoy hay identificaciones y fotos dudosas, pero no video en vivo |
| Login, registro de mascota, estadísticas e historial | Pantallas de Login, Mascotas, Estadísticas e Identificaciones |
| Ajustar el dispensador y la cantidad; alimentar manual | Dispensador (horarios y gramos) y Alimentar ahora |
| Foto → raza, alimentación, hábitat | Cámara → Resultado con **Azure AI** |

### F-71-I · Servicios de Azure (20 pts), usados desde la app
| Servicio | Acción del usuario en la app | Utilidad |
| --- | --- | --- |
| Blob | Identificar mascota (foto) · actualizar el dispensador (OTA) | Guarda fotos y artefactos fuera de la BD, con acceso temporal por SAS |
| Service Bus | Cualquier alerta llega como push y correo | Desacopla y reintenta las notificaciones; nada se pierde gracias a dead-letter |
| Azure Maps | Comprar alimento cerca → Cómo llegar | Cuando se acaba el alimento, lleva al usuario a la tienda más cercana |
| Azure AI | Identificar mascota | Raza, alimentación, hábitat y cuidados |
| Email | Interruptor en Ajustes + correos de alertas graves | Avisa aunque el push esté apagado o se haya desinstalado la app |
