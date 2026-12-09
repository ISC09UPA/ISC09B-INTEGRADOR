# Guía para conectar Cruce Inteligente con Azure

> **Opción automática (recomendada):** `bash Azure/crear_todo.sh` en Azure Cloud Shell crea **todos** los recursos desde cero, los configura y publica el código. Instrucciones en [`Azure/LEEME.md`](../Azure/LEEME.md). Esta guía explica qué hace cada pieza y cómo hacerlo a mano.

El código ya está preparado para Azure. **Para conectar cada servicio no hay que cambiar código**: basta con configurar su variable de entorno. Si una variable está vacía, el backend usa la versión local equivalente (SQLite, carpeta de fotos, colas en memoria, clasificador simulado). Así pueden conectar un servicio a la vez y probar cada paso.

> Pueden revisar en cualquier momento qué está conectado abriendo `https://<servicio>.azurewebsites.net/salud`. La respuesta dice, por ejemplo, `"baseDatos": "Azure SQL"`, `"fotos": "Blob Storage (incidentes)"`, `"colas": "Service Bus (telemetria, alertas)"`.

---

## 1. Arquitectura final

```
                 MQTT (clave del dispositivo)                ruta de mensajes
 Raspberry Pi  ─────────────────────────────►  IoT Hub  ─────────────────────►  Service Bus · cola "telemetria"
 (maqueta)     ◄─────────────────────────────  (C2D: comandos de la app)                     │
     │   HTTPS + X-Device-Key: foto de la cámara                                             ▼
     │   (y telemetría de respaldo, que también se encola)                    Function App  ciudad-inteligente-telemetria
     ▼                                                                        (ServiceBusTrigger + timer)
 App Service  ciudad-inteligente-usuarios  ◄──── App móvil (JWT) ────►  App Service  ciudad-inteligente-alertas
 · login/roles (JWT)                                                    · alertas e incidentes
 · estado y control del cruce ──► IoT Hub (comandos)                    · fotos ──► Blob Storage (contenedor privado, SAS)
 · cámara, estadísticas                                                 · clasificación ──► Computer Vision
 · entrada HTTP de telemetría ──► cola "telemetria"                     · push ──► Notification Hubs ──► celular admin
                    │                                                              ▲
                    └───────────── Azure SQL (cruce_db) ◄──────────────────────────┤
                                                                                   │
   Function / usuarios ──► Service Bus · cola "alertas" ──────────────────────────┘
```

| Microservicio | Recurso de Azure | Proyecto | Qué hace |
|---|---|---|---|
| Usuarios y dispositivos | App Service `ciudad-inteligente-usuarios` | `Backend/CiudadInteligente.Usuarios.API` | Login con JWT y roles, estado y control del cruce, comandos a la Raspberry, cámara, estadísticas. Crea las tablas y los datos iniciales. |
| Alertas e incidentes | App Service `ciudad-inteligente-alertas` | `Backend/CiudadInteligente.Alertas.API` | Alertas, reportes ciudadanos con foto (Blob + Computer Vision), notificaciones push. Escucha la cola `alertas`. |
| Telemetría | Function App `ciudad-inteligente-telemetria` | `Backend/CiudadInteligente.Telemetria.Functions` | Se activa con cada mensaje de la cola `telemetria`; guarda Eventos y ConteoHora, aplica fusión de sensores y el algoritmo adaptativo, genera alertas. Cada 2 min revisa si la Raspberry dejó de enviar datos. |

**Comunicación desacoplada:** los microservicios no se llaman entre sí. Telemetría y usuarios guardan la alerta en SQL y publican un aviso en la cola `alertas`; el microservicio de alertas manda la notificación cuando está disponible. Si alertas está apagado, los avisos esperan en la cola, y la Raspberry puede seguir enviando aunque la Function esté detenida.

---

## 2. Lista de pendientes en el portal

Lo que ya tienen creado está marcado con ✅. El resto, en este orden:

- ✅ IoT Hub `ciudad-inteligente-hub` con el dispositivo `raspberry-cruce-01` y la ruta a la cola `telemetria`
- ✅ Service Bus `ciudad-inteligente-bus-cola` con la cola `telemetria`
- ✅ Azure SQL `cruce_db`
- ✅ Cuenta de almacenamiento con el contenedor `incidentes`
- ✅ Computer Vision `ciudad-inteligente-vision`
- ✅ Notification Hubs `ciudad-inteligente-notificacion` / `alertas-cruce`
- ☐ **Ejecutar `Database/cruce_db.sql`** en `cruce_db` (sección 3.1)
- ☐ **Crear la cola `alertas`** y la directiva `backend` en Service Bus (3.2)
- ☐ **Copiar la cadena de la directiva `service`** de IoT Hub y **regenerar la clave del dispositivo** (3.3)
- ☐ Crear las 2 Web Apps con **.NET 10** (3.6)
- ☐ Crear la Function App con **.NET 10 isolated** en **Flex Consumption** o **Consumo en Windows** (3.7)
- ☐ Configurar Firebase en Notification Hubs (3.8, solo para push con la app cerrada)
- ☐ Presupuesto de 10 USD con alertas al 50 % y 80 % (Cost Management)

> **Importante: .NET 10, no .NET 8.** La documentación original pedía .NET 8, pero Microsoft terminó el soporte de .NET 8 el 10 de noviembre de 2026, y el proyecto ya está en .NET 10 (versión LTS, con soporte hasta noviembre de 2028). Al crear los recursos elijan **.NET 10**. Para la Function App, el plan **Consumo en Linux no soporta .NET 10**: usen **Flex Consumption** o **Consumo en Windows**.

---

## 3. Paso a paso

### 3.1 Azure SQL (`cruce_db`)

1. Portal → `cruce_db` → **Editor de consultas** → inicien sesión con el administrador del servidor.
2. Peguen todo `Database/cruce_db.sql` y ejecútenlo. Debe listar 9 tablas.
   El script reemplaza las 6 tablas vacías: conserva sus nombres y columnas, agrega algunas columnas y cambia `EstadoCruce` (que solo soportaba 2 carriles) por `Cruces` + `Carriles`.
3. En **Cadenas de conexión** copien la de ADO.NET, pongan la contraseña y **agreguen `Connection Timeout=60;`**, porque la base serverless tarda cerca de un minuto en despertar después de una pausa. El backend ya trae reintentos automáticos para ese caso.

```
SQL_CONNECTION_STRING = Server=tcp:ciudad-inteligente-sql.database.windows.net,1433;Initial Catalog=cruce_db;User ID=<admin>;Password=<contraseña>;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;
```

4. Firewall: la casilla **Permitir que los servicios y recursos de Azure accedan a este servidor** debe estar activa, porque así entran las Web Apps y la Function.

Al arrancar por primera vez, el microservicio de usuarios crea el administrador, el cruce con sus 4 carriles y, si `Semilla__DatosDemo=true`, 7 días de historial de ejemplo para que las estadísticas tengan datos en la demostración.

### 3.2 Service Bus

1. **Crear la cola `alertas`** con las mismas opciones que `telemetria` (1 GB, 10 entregas, 14 días, bloqueo de 1 min, sin sesiones ni particiones).
2. **Directivas de acceso compartido** del espacio de nombres → **Agregar** → nombre `backend`, permisos **Enviar** y **Escuchar** (sin Administrar). Copien su cadena de conexión:

```
SERVICEBUS_CONNECTION_STRING = Endpoint=sb://ciudad-inteligente-bus-cola.servicebus.windows.net/;SharedAccessKeyName=backend;SharedAccessKey=...
```

No usen `RootManageSharedAccessKey` en el código.

### 3.3 IoT Hub

1. **Regeneren la clave del dispositivo** `raspberry-cruce-01`, porque quedó visible en una captura. Después copien su cadena de conexión para la Raspberry (`IOTHUB_DEVICE_CONNECTION_STRING`; esa va **solo en la Raspberry**).
2. Para que el backend mande comandos a la Raspberry: IoT Hub → **Directivas de acceso compartido** → `service` → cadena principal:

```
IOTHUB_SERVICE_CONNECTION_STRING = HostName=ciudad-inteligente-hub.azure-devices.net;SharedAccessKeyName=service;SharedAccessKey=...
```

3. La ruta a Service Bus ya funciona (probaron 5 mensajes). En la Raspberry pongan `content_type = "application/json"` y `content_encoding = "utf-8"` en cada mensaje (el simulador ya lo hace).
4. **Límite del nivel F1: 8,000 mensajes al día**, contando telemetría y comandos. Por eso el simulador, en modo IoT Hub, manda un lote cada 15 s (unos 5,800 al día) y el backend manda como máximo un plan adaptativo cada 30 s (`Ciudad__SegundosEntrePlanes`).

Prueben el flujo completo sin la maqueta:

```bash
pip install azure-iot-device pillow
export IOTHUB_DEVICE_CONNECTION_STRING="HostName=...;DeviceId=raspberry-cruce-01;SharedAccessKey=..."
python Herramientas/simular_raspberry.py --iothub --api https://ciudad-inteligente-usuarios.azurewebsites.net --clave <DEVICE_API_KEY>
```

### 3.4 Blob Storage

1. Cuenta de almacenamiento → **Claves de acceso** → `key1` → cadena de conexión → `BLOB_CONNECTION_STRING`.
2. El contenedor `incidentes` es privado. Si no existiera, el backend lo crea privado. La app recibe enlaces SAS de solo lectura que caducan en 60 minutos (`BLOB_SAS_MINUTOS`).
3. Dentro del contenedor se guardan `incidentes/AAAA/MM/<id>.jpg` (fotos de los ciudadanos) y `camara/raspberry-cruce-01/ultima.jpg` (última captura del cruce, que se reemplaza).
4. Opcional: una regla de **Administración del ciclo de vida** que borre blobs de `incidentes/` con más de 90 días.

### 3.5 Computer Vision

`VISION_KEY` y `VISION_ENDPOINT` están en el recurso, en **Claves y punto de conexión**. El backend usa Image Analysis 4.0 (funciones `tags` y `objects`). Si la región no lo admite, cambia solo a la API 3.2; también pueden forzarla con `VISION_API=3.2`. El resultado se traduce a Automóvil, Camioneta, Camión, Motocicleta, Autobús o Bicicleta. Si no se detecta un vehículo, la app avisa al ciudadano.

### 3.6 Web Apps (los 2 microservicios)

Creen **dos** Web Apps con estas opciones:

| Opción | Valor |
|---|---|
| Publicar | Código |
| Pila del entorno de ejecución | **.NET 10 (LTS)** |
| Sistema operativo | Linux |
| Región | West US |
| Plan | Gratis F1 (o B1 si quieren "Always On") |
| Nombres | `ciudad-inteligente-usuarios` y `ciudad-inteligente-alertas` |

En cada una: **Configuración → Variables de entorno** (pestaña *Configuración de la aplicación*):

| Variable | usuarios | alertas | Valor |
|---|:-:|:-:|---|
| `JWT_KEY` | ✔ | ✔ | **La misma** en las dos. Texto aleatorio de 32+ caracteres (`openssl rand -base64 48`) |
| `DEVICE_API_KEY` | ✔ | | Clave que manda la Raspberry en `X-Device-Key` (aleatoria, 24+ caracteres) |
| `SQL_CONNECTION_STRING` | ✔ | ✔ | sección 3.1 |
| `SERVICEBUS_CONNECTION_STRING` | ✔ | ✔ | sección 3.2 |
| `IOTHUB_SERVICE_CONNECTION_STRING` | ✔ | | sección 3.3 |
| `BLOB_CONNECTION_STRING` | ✔ | ✔ | sección 3.4 (usuarios lo usa para la cámara) |
| `VISION_KEY`, `VISION_ENDPOINT` | | ✔ | sección 3.5 |
| `NOTIFHUB_FULL` | | ✔ | Centro `alertas-cruce` → Directivas de acceso → `DefaultFullSharedAccessSignature` |
| `Semilla__PasswordAdmin` | ✔ | | Contraseña del administrador inicial (no dejen `12345678`) |
| `Semilla__DatosDemo` | ✔ | | `true` para la demostración, `false` para datos reales |
| `Ciudad__ZonaHoraria` | ✔ | ✔ | `America/Mexico_City` (ya es el valor por defecto) |
| `Swagger__Habilitado` | opcional | opcional | `true` para ver `/swagger` en Azure |

Otros ajustes:
- **Configuración → General**: *Solo HTTPS* = Activado; versión mínima de TLS 1.2.
- **Supervisión → Comprobación de estado**: ruta `/salud`.
- **Arrancar primero `usuarios`**, que es el que crea las tablas y los datos iniciales.

**Publicar** (cualquiera de estas opciones):

```bash
# A) Azure CLI
dotnet publish Backend/CiudadInteligente.Usuarios.API -c Release -o pub-usuarios
cd pub-usuarios && zip -r ../usuarios.zip . && cd ..
az webapp deploy -g Ciudad_Inteligente -n ciudad-inteligente-usuarios --src-path usuarios.zip --type zip
# (lo mismo con CiudadInteligente.Alertas.API -> ciudad-inteligente-alertas)
```

- B) VS Code con la extensión **Azure App Service**: clic derecho sobre la carpeta publicada → *Deploy to Web App*.
- C) GitHub Actions: `.github/workflows/desplegar-usuarios.yml` y `desplegar-alertas.yml`. Las instrucciones están dentro de cada archivo y requieren descargar el perfil de publicación.

> **Plan F1 y la cola de alertas:** en F1 la app "se duerme" tras 20 minutos sin peticiones. Mientras duerme, los avisos de la cola `alertas` esperan (no se pierden) y la notificación sale cuando la app despierta. En la app, la pestaña Alertas consulta cada 8 s, así que el administrador ve las alertas aunque el push se retrase. Para push inmediato usen el plan B1 con *Always On*.

### 3.7 Function App (telemetría)

| Opción | Valor |
|---|---|
| Plan de hospedaje | **Flex Consumption** (Linux) o **Consumo** con sistema operativo **Windows** |
| Pila | **.NET**, versión **10 (isolated worker)** |
| Nombre | `ciudad-inteligente-telemetria` |
| Application Insights | Sí (`ciudad-inteligente-telemetria`) |

Variables de entorno:

| Variable | Valor |
|---|---|
| `SERVICEBUS_CONNECTION_STRING` | sección 3.2 |
| `SERVICEBUS_QUEUE_TELEMETRIA` | `telemetria` (**obligatoria**: el trigger la usa) |
| `SERVICEBUS_QUEUE_ALERTAS` | `alertas` |
| `SQL_CONNECTION_STRING` | sección 3.1 |
| `IOTHUB_SERVICE_CONNECTION_STRING` | sección 3.3 (para mandar el plan adaptativo) |
| `BaseDatos__CrearTablas` | `false` |
| `BaseDatos__Sembrar` | `false` |
| `Ciudad__ZonaHoraria` | `America/Mexico_City` |

Publicar:

```bash
cd Backend/CiudadInteligente.Telemetria.Functions
func azure functionapp publish ciudad-inteligente-telemetria      # Azure Functions Core Tools v4
```

o con `.github/workflows/desplegar-telemetria.yml`. Para probarla en su PC: copien `local.settings.example.json` como `local.settings.json` y ejecuten `func start`.

`host.json` procesa los mensajes de uno en uno (`maxConcurrentCalls: 1`) para respetar el orden y evitar conflictos al actualizar ConteoHora.

> **¿Sin Function App?** Pueden poner `Telemetria__ConsumirCola=true` en `ciudad-inteligente-usuarios` y ese App Service leerá la cola `telemetria`. En F1 se duerme, así que la Function es la opción recomendada.

### 3.8 Notificaciones push (Notification Hubs + Firebase)

Sin esto, la app ya avisa al administrador con notificaciones locales mientras está abierta (consulta cada 8 s). Para recibir push **con la app cerrada**:

1. Creen un proyecto en **Firebase** y agreguen una app Android con el paquete `com.univer.crucesmart`.
2. Descarguen `google-services.json`, colóquenlo en `Frontend/mobile/` y agreguen en `app.json`, dentro de `android`: `"googleServicesFile": "./google-services.json"`.
3. En Firebase: **Configuración del proyecto → Cuentas de servicio → Generar nueva clave privada**.
4. En Azure: centro `alertas-cruce` → **Configuración → Google (FCM v1)** → peguen *Private Key*, *Client Email* y *Project ID* del JSON → Guardar.
5. Las notificaciones push no funcionan en Expo Go. Generen una build de desarrollo: `npx expo run:android` (con Android Studio) o `eas build --profile development --platform android`.
6. Al iniciar sesión como administrador, la app registra el token en `POST /Notificaciones/registro` y el backend lo da de alta en Notification Hubs con la etiqueta `rol:admin`. Las alertas se envían a esa etiqueta.

### 3.9 App móvil apuntando a Azure

En `Frontend/mobile/` creen un archivo `.env` (vean `.env.example`):

```
EXPO_PUBLIC_API_USUARIOS_URL=https://ciudad-inteligente-usuarios.azurewebsites.net
EXPO_PUBLIC_API_ALERTAS_URL=https://ciudad-inteligente-alertas.azurewebsites.net
```

y reinicien con `npx expo start -c`. Sin `.env`, la app usa el backend local de su PC.

---

## 4. Verificación paso a paso

| Paso | Cómo comprobarlo |
|---|---|
| SQL | `GET https://ciudad-inteligente-usuarios.azurewebsites.net/salud` → `"baseDatos": "ok"` y `"conexiones.baseDatos": "Azure SQL"` |
| Login | La app inicia sesión con `admin@crucesmart.mx` y la contraseña de `Semilla__PasswordAdmin` |
| IoT Hub → cola → Function | Ejecuten el simulador con `--iothub`. En la Function → *Supervisión* deben aparecer ejecuciones de `ProcesarTelemetria`, y en la app el chip "raspberry-cruce-01 · en línea" |
| Comandos | En la app cambien a modo fijo; el simulador imprime `⇦ comando #N cambio_modo`. En SQL: `SELECT TOP 5 * FROM Comandos ORDER BY Id DESC` debe mostrar `confirmado` |
| Blob + Vision | El ciudadano toma una foto; la clasificación ya no dice "Simulado" y aparece el blob en el contenedor |
| Alertas | Con `--hora-pico` aparecen alertas de congestión; en el log de alertas se ve `Notification Hubs (FCM v1): Enqueued` |
| Offline | Detengan el internet de la Raspberry/simulador. Sigue operando, guarda en `buffer_telemetria.jsonl` y sincroniza al reconectar; a los 3 min llega la alerta "Raspberry sin conexión" |

---

## 5. Seguridad (lista de revisión)

- Ningún secreto está en el código ni en `appsettings.json`: todo va en variables de entorno. `local.settings.json` y `.env` están en `.gitignore`.
- Contraseñas con PBKDF2-SHA256, 100,000 iteraciones y sal por usuario. El registro público solo crea ciudadanos.
- JWT firmado (HS256) con expiración de 12 h y roles `admin` / `ciudadano` validados en cada endpoint. La app guarda el token cifrado (Keychain / Keystore).
- La Raspberry se autentica ante IoT Hub con su clave simétrica y ante la API con `X-Device-Key` (comparación en tiempo constante).
- Hay límite de intentos (10 logins por minuto por IP, 20 fotos por minuto por usuario).
- Las fotos se validan por contenido real (JPG/PNG/WEBP, máximo 6 MB). El contenedor es privado y se accede con SAS temporales.
- Directivas con permisos mínimos: `backend` (Enviar/Escuchar) en Service Bus y `service` en IoT Hub. Nunca usen `RootManageSharedAccessKey`.
- Pendiente recomendado: **regenerar la clave del dispositivo** de IoT Hub (quedó en una captura).
- Opcional (punto extra de la propuesta): autenticar la Raspberry con certificado X.509 en lugar de clave simétrica.

## 6. Costos

Todo cabe en Azure for Students: Web Apps F1 (gratis), Function en consumo (1 millón de ejecuciones gratis), SQL con la oferta gratuita, IoT Hub F1, Service Bus Basic (centavos), Notification Hubs Free, Vision S1 (pago por foto clasificada). Creen el presupuesto de 10 USD con alertas al 50 % y 80 %.

## 7. Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| La primera petición tarda ~1 minuto | Azure SQL serverless estaba en pausa. Es normal: el backend reintenta solo. |
| `/salud` muestra "baseDatos: sin conexión" | Firewall de SQL o contraseña mal puesta en la cadena. |
| Error "No se pudieron crear los datos iniciales" | Siguen las tablas del script original: ejecuten `Database/cruce_db.sql`. |
| 401 en todo el microservicio de alertas | `JWT_KEY` distinta entre usuarios y alertas. |
| 503 "Dispositivos deshabilitados" | Falta `DEVICE_API_KEY` en usuarios. |
| La Function no se dispara | Falta `SERVICEBUS_QUEUE_TELEMETRIA` o la cadena no tiene permiso de Escuchar. |
| Las horas salen 6 h adelantadas | Falta `Ciudad__ZonaHoraria` (por defecto ya es `America/Mexico_City`). |
| La app en el celular no conecta en local | El celular y la PC deben estar en la misma red Wi-Fi, y el firewall de Windows debe permitir el puerto 5116. |
