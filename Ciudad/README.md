# CruceSmart · Proyecto Integrador (Cruce Inteligente)

Semáforo adaptativo con fusión de sensores (IR + cámara), app móvil con roles de administrador y ciudadano, y backend en microservicios .NET 10 preparado para Azure.

```
Ciudad/
├── Backend/                                  .NET 10 · EF Core · arquitectura por capas + microservicios
│   ├── CiudadInteligente.Domain              entidades, enums, FusionSensores, AlgoritmoAdaptativo
│   ├── CiudadInteligente.Application         DTOs, interfaces, servicios (lógica de negocio), seguridad
│   ├── CiudadInteligente.Infrastructure      EF Core (SQLite / Azure SQL), repositorios, adaptadores LOCAL y AZURE, colas
│   ├── CiudadInteligente.Web                 endpoints, JWT/roles, configuración común de los microservicios
│   ├── CiudadInteligente.API                 HOST LOCAL "todo en uno" (los 3 microservicios en un proceso)
│   ├── CiudadInteligente.Usuarios.API        microservicio → App Service ciudad-inteligente-usuarios
│   ├── CiudadInteligente.Alertas.API         microservicio → App Service ciudad-inteligente-alertas
│   ├── CiudadInteligente.Telemetria.Functions microservicio → Function App ciudad-inteligente-telemetria
│   └── CiudadInteligente.http                pruebas rápidas de la API
├── Frontend/mobile/                          Expo SDK 57 / React Native (api, services, context, screens, components)
├── Database/cruce_db.sql                     script para Azure SQL
├── Raspberry/                                PROGRAMA REAL DE LA RASPBERRY (GPIO, cámara, IoT Hub, offline)
│   ├── cruce.py                              programa principal (arranca solo con el servicio "cruce")
│   ├── probar_hardware.py                    pruebas de la PCB: leds, sensores, camara, calibrar, nube
│   ├── config.ejemplo.toml                   pines, tiempos, cámara y datos de Azure
│   └── instalar.sh                           instala todo en la Raspberry
├── Herramientas/simular_raspberry.py         simulador de la maqueta (HTTP o IoT Hub, modo offline, cámara)
├── Azure/crear_todo.sh                       crea y publica TODO en Azure con un comando (Cloud Shell)
├── Azure/prender.sh · apagar.sh · estado.sh  prender/apagar los servicios para no gastar el cupo gratis
├── Azure/datos_raspberry.sh                  imprime los datos de Azure para config.toml de la Raspberry
├── Docs/
│   ├── GUIA_AZURE.md                         QUÉ CREAR Y CONFIGURAR EN AZURE (paso a paso)
│   ├── RASPBERRY.md                          CONEXIONES DE LA PCB, instalación, pruebas y día de la presentación
│   ├── PRUEBAS_FINALES.md                    LISTA PASO A PASO PARA CONECTAR LA PCB Y PROBAR TODO
│   ├── CONTRATO_TELEMETRIA.md                mensajes Raspberry ⇄ nube (para Sistemas Embebidos)
│   └── RUBRICA.md                            dónde se cumple cada punto de la rúbrica y la propuesta
└── .github/workflows/                        CI y despliegue a Azure (CI/CD)
```

## Cómo correrlo en local (sin Azure)

Requisitos: **.NET SDK 10**, **Node 20+**, **Python 3** (y `pip install pillow` para simular la cámara).

### 1) API (host local "todo en uno")
```bash
cd Backend/CiudadInteligente.API
dotnet run --launch-profile http
```
- Swagger: http://localhost:5116/swagger · Salud: http://localhost:5116/salud
- Al arrancar crea `ciudad.db` (SQLite) con usuarios, el cruce y 7 días de historial de ejemplo.
- Funciona igual que en Azure, pero con colas en memoria, fotos en `wwwroot/uploads` y clasificador simulado.

> Si ya tenían un `ciudad.db` de la versión anterior, **bórrenlo**: el esquema cambió para alinearse con `cruce_db`.

### 2) Simular la Raspberry (datos en vivo, cámara, comandos)
```bash
python Herramientas/simular_raspberry.py              # tráfico normal
python Herramientas/simular_raspberry.py --hora-pico  # más tráfico: provoca alertas de congestión
```

### 3) App
```bash
cd Frontend/mobile
npm install
npx expo start          # escanear el QR con Expo Go, o tecla "w" para la versión web
```
La app **detecta sola la IP de su PC** (la misma de Expo), así que funciona en web, emulador y celular físico (en la misma red Wi-Fi). En `Frontend/mobile/.env` se elige el servidor con una línea: `EXPO_PUBLIC_SERVIDOR=local` (backend de la PC) o `EXPO_PUBLIC_SERVIDOR=azure`; después de cambiarla, `npx expo start -c`.

En Visual Studio: abran `Backend/CiudadInteligente.slnx`, clic derecho en `CiudadInteligente.API` (carpeta Local) → **Establecer como proyecto de inicio**, perfil **http** y F5. En local también se muestran solo los 2 carriles de la maqueta (`"CarrilesActivos": "1,3"` en `appsettings.json`).

Usuarios de prueba (contraseña `12345678`): `admin@crucesmart.mx` (Administrador) · `ana@email.com` (Ciudadano). También se pueden registrar ciudadanos desde la app.

### Correr los microservicios por separado (opcional)
```bash
cd Backend/CiudadInteligente.Usuarios.API && dotnet run    # :5117  (arrancar primero: crea la base)
cd Backend/CiudadInteligente.Alertas.API  && dotnet run    # :5118
```
En `.env` de la app: `EXPO_PUBLIC_API_USUARIOS_URL=http://<ip>:5117` y `EXPO_PUBLIC_API_ALERTAS_URL=http://<ip>:5118`.

## Maqueta (Raspberry Pi)

La maqueta tiene **2 calles de un sentido** (calle 1 = carril Norte, calle 2 = carril Este), 2 semáforos, 4 sensores IR, LED peatonal, buzzer, botón peatonal y botón de modo. La app y Azure muestran solo esos 2 carriles (`Ciudad__CarrilesActivos=1,3`; para un cruce de 4 carriles basta poner `1,2,3,4`).

El programa real está en `Raspberry/` y cumple el mismo contrato que el simulador. Conexiones de la PCB, instalación (`bash instalar.sh`), pruebas de cada LED y sensor, calibración de la cámara y la demostración offline: **[Docs/RASPBERRY.md](Docs/RASPBERRY.md)**.

Sin maqueta se puede correr igual: `python3 Raspberry/cruce.py --virtual --sin-nube`.

## Conexión con Azure

**Todo automático desde cero:** en Azure Cloud Shell, `bash Azure/crear_todo.sh` crea los 10 recursos, configura las variables, publica los 3 microservicios y deja la app apuntando a Azure. Ver **[Azure/LEEME.md](Azure/LEEME.md)**.

**No hay que cambiar código.** Cada servicio de Azure se activa al configurar su variable de entorno (`SQL_CONNECTION_STRING`, `BLOB_CONNECTION_STRING`, `SERVICEBUS_CONNECTION_STRING`, `VISION_KEY`/`VISION_ENDPOINT`, `IOTHUB_SERVICE_CONNECTION_STRING`, `NOTIFHUB_FULL`, `JWT_KEY`, `DEVICE_API_KEY`).

| Hoy (local) | En Azure | Clase |
|---|---|---|
| SQLite `ciudad.db` | Azure SQL `cruce_db` | `CiudadDbContext` (mismo modelo) |
| Carpeta `wwwroot/uploads` | Blob Storage, contenedor privado + SAS | `AlmacenImagenesBlob` |
| Clasificador simulado | Computer Vision (Image Analysis 4.0) | `ClasificadorAzureVision` |
| Colas en memoria | Service Bus (`telemetria`, `alertas`) | `ServiceBus.cs`, `Consumidores.cs` |
| La Raspberry consulta sus comandos por HTTP | IoT Hub, mensajes nube → dispositivo | `EnviadorComandosIoTHub` |
| Notificación en consola | Notification Hubs (FCM v1 / APNs) | `NotificadorNotificationHubs` |
| Host "todo en uno" | 2 App Services + 1 Function App | `Usuarios.API`, `Alertas.API`, `Telemetria.Functions` |

👉 Pasos completos, valores de cada variable y pruebas: **[Docs/GUIA_AZURE.md](Docs/GUIA_AZURE.md)**

## Endpoints

| Microservicio | Endpoint | Acceso |
|---|---|---|
| usuarios | `POST /Auth/login` · `POST /Auth/registro` · `GET /Auth/yo` | público / token |
| usuarios | `GET /Cruce` · `PUT /Cruce/modo` · `PUT /Cruce/fase` · `POST /Cruce/emergencia` | admin |
| usuarios | `GET /Cruce/trafico` · `GET /Estadisticas/prediccion` | admin y ciudadano |
| usuarios | `GET /Estadisticas/flujo` · `/comparativo` · `/relacion` · `GET /Dispositivos/camara` | admin |
| usuarios | `POST /Telemetria/eventos` · `GET /Dispositivos/{id}/comandos` · `POST …/comandos/{id}/confirmar` · `POST /Dispositivos/{id}/captura` · `POST /Cruce/peatonal` | Raspberry (`X-Device-Key`) |
| alertas | `GET /Alertas` · `GET /Alertas/resumen` · `PUT /Alertas/{id}/atender` · `PUT /Alertas/atender-todas` | admin |
| alertas | `GET /Reportes` · `PUT /Reportes/{id}/estado` | admin |
| alertas | `POST /Reportes/clasificar` · `POST /Reportes` · `GET /Reportes/mios` · `GET /Reportes/{id}` | token |
| alertas | `POST /Notificaciones/registro` · `POST /Notificaciones/baja` | token |
| todos | `GET /salud` | público |

## Migraciones (opcional)

La base se crea con `EnsureCreated` (SQLite) o con `Database/cruce_db.sql` (Azure SQL). Si prefieren migraciones de EF:
```bash
dotnet tool install --global dotnet-ef
cd Backend
dotnet ef migrations add Inicial -p CiudadInteligente.Infrastructure -s CiudadInteligente.Usuarios.API
```
y pongan `BaseDatos__CrearTablas=false`.
