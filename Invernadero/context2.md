# Invernadero Inteligente — context2.md (qué se implementó y cómo usar el backend)

Documento de cierre de la integración backend ↔ frontend. Complementa a `context.md`
(estado inicial) y describe **qué se agregó/corrigió**, los **endpoints nuevos**, el
**esquema de BD**, la **configuración** y los **comandos** para dejarlo corriendo.

> Alcance de este cambio: se dejó el backend listo para la BD Azure, se conectaron
> Machine Learning (predicción → notificación), Blob Storage (URL de imagen para galería),
> Custom Vision (predicción de imagen persistida en BD), Email (listo para enviar) y se
> agregó el **riego desde la app**. También se sustituyó el cliente mock del frontend por
> `fetch` real contra el backend. No se hicieron commits ni push.

---

## 1. Resumen de cambios

### Backend (`.NET 10`)

| Área | Qué se hizo |
|------|-------------|
| Configuración | `appsettings.json` alineado: `AzureBlob`, `AzureCommunicationServices` (con `SenderAddress`), `ServiceBus` (`LecturasConnectionString`/`ComandosConnectionString`/`ColaLecturas`/`ColaComandos`), `MachineLearning`, `CustomVision`. Se eliminaron las secciones viejas `AzureCommunication` y `BusService`. |
| Dominio | 4 entidades nuevas: `PrediccionRiegoRegistro`, `ClasificacionImagen`, `EventoRiego`, `ConfiguracionRiego`. |
| Persistencia | `AppDbContext` mapea 13 tablas (9 existentes + 4 nuevas). Se **regeneró la migración** `Inicial` (la anterior estaba obsoleta). |
| Repositorios | `PrediccionRiegoRepository`, `ClasificacionImagenRepository`, `RiegoRepository` (nuevos) con sus interfaces. |
| ML | `ProcesarLecturasService` ahora **persiste** las `PrediccionRiego` en la tabla `Predicciones`. |
| Blob | `BlobStorageService`: arreglado el prefijo (sube con `foto_`), agregados `ListAsync`, `GetBlobUriAsync`, `DeleteAsync`; contenedor con lectura pública de blobs. |
| Custom Vision | `ImageClassificationService` **persiste** el resultado en `Clasificaciones`; `LatestImageClassificationStore` y `LatestImageClassificationWorker` ahora se registran en DI. |
| Email | `AuthService.RegisterAsync` envía el correo de bienvenida **fuera de la transacción** y con try/catch (ya no rompe el registro con 500). |
| Riego | `WateringService` nuevo: publica comandos al Service Bus (`RIEGO`/`DETENER`) y persiste eventos en `EventosRiego` + config en `ConfiguracionRiego`. |
| DI | `Program.cs` registra repositorios, `WateringService`, `LatestImageClassificationStore` (singleton), worker condicional y fallback `NullBusService` cuando no hay Service Bus de comandos. |
| Endpoints | Nuevos controllers: `Images` (ampliado), `Predictions`, `Watering`, `Sensors`, `Plants`, `Alerts`, `Profile`. |

### Frontend (Expo SDK 58)

| Área | Qué se hizo |
|------|-------------|
| Red | `src/services/api.js` sustituye el mock por `fetch` real, con token Bearer, query string y upload multipart (`FormData`). |
| Config | `src/config.js` nuevo con `API_BASE_URL`. |
| Auth | `authService` mapea campos (`email` → `correo`) y transforma la sesión al formato de la app. |
| Riego | `wateringService` apunta a `/api/watering/*`. |
| Galería | `galleryService` lista fotos con URL real y toma foto con `expo-image-picker` subiéndola a `/api/images/upload`. `GalleryScreen` y `PlantScreen` renderizan `<Image>` cuando hay URL. |
| Sensores / Plantas / Alertas / Perfil | servicios apuntan a los endpoints `/api/*`. |

---

## 2. Esquema de base de datos (13 tablas)

Las 9 tablas existentes de `DB-Sembradio` (creadas por el proyecto SQL `BD/BD-Sembradio`)
más 4 tablas nuevas que crea la migración EF:

| Tabla | PK | Descripción |
|-------|----|-------------|
| Usuarios | id_Usuario | (existente) |
| Tipo_Sensor | id_T_Sensor | (existente) |
| Maceta | id_Maceta | (existente) |
| Cultivos | id_Cultivo | (existente) |
| Especies | id_Planta | (existente) |
| Sensores | id_Sensor | (existente) |
| Lectura | id_Lectura | (existente) |
| Actuadores | id_Actuador | (existente) |
| His_Riesgos | id_Historial | (existente) |
| **Predicciones** | id_Prediccion | nueva — predicciones de riego (Azure ML) |
| **Clasificaciones** | id_Clasificacion | nueva — resultados de Custom Vision |
| **EventosRiego** | id_Evento | nueva — historial de riegos |
| **ConfiguracionRiego** | id_Configuracion | nueva — fila única (id=1) con umbral/auto/bomba |

> La migración queda en `InvernaderoInteligente.Infrastructure/Migrations/20261130213000_Inicial.cs`.

### Creación automática de las tablas nuevas (DbInitializer)

El backend ahora crea automáticamente las **4 tablas nuevas** al arrancar
(`Infrastructure/Persistence/DbInitializer.cs`, invocado desde `Program.cs`). Es
idempotente (`IF OBJECT_ID(...) IS NULL`), por lo que **no hace falta aplicar la migración**
contra la BD Azure existente: al iniciar la API se crean `Clasificaciones`, `Predicciones`,
`EventosRiego` y `ConfiguracionRiego` si no existen.

Esto evita el error `Invalid object name 'Clasificaciones'` (y similares) que ocurría al
persistir clasificaciones/predicciones/riegos cuando esas tablas no estaban en la BD.

### Aplicar la migración

```bash
cd Backend
dotnet tool restore
dotnet tool run dotnet-ef database update --project InvernaderoInteligente.Infrastructure --startup-project InvernaderoInteligente.API
```

> **Atención con la BD Azure existente:** `DB-Sembradio` ya tiene las 9 tablas creadas por el
> proyecto SQL (no por EF). Si aplicas `database update` directo, EF intentará crear de nuevo
> las 9 tablas y fallará con "ya existe". Dos opciones:
> 1. **BD nueva** (recomendado para homologar): crea una BD limpia y apunta
>    `ConnectionStrings:DefaultConnection` a ella; `database update` crea las 13 tablas.
> 2. **Reconciliar** sobre la BD actual: genera el script (`dotnet tool run dotnet-ef
>    migrations script -o migracion.sql ...`) y ejecuta manualmente solo los `CREATE TABLE`
>    de las 4 tablas nuevas + el registro en `__EFMigrationsHistory`.

---

## 3. Endpoints nuevos / cambiados

### Auth (sin cambios de ruta)
| Método | Ruta | Auth | Nota |
|--------|------|------|------|
| POST | `/api/auth/registro` | No | Ahora el correo de bienvenida es best-effort (no rompe el registro) |
| POST | `/api/auth/login` | No | |
| GET | `/api/auth/me` | Bearer | |

### Imágenes / Galería / Custom Vision
| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| POST | `/api/images/upload` | No | Sube imagen (multipart `file`). Devuelve `{ blobName, url, message }` |
| POST | `/api/images/classify` | No | Clasifica por `blobName` y **persiste** en `Clasificaciones` |
| GET | `/api/images/latest` | No | Última clasificación guardada |
| GET | `/api/images` | No | Lista de fotos (galería) con `url` de cada blob |
| GET | `/api/images/{blobName}` | No | Sirve el binario de la imagen |
| DELETE | `/api/images/{blobName}` | No | Elimina el blob |

### Predicciones / Alertas (ML)
| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| GET | `/api/predictions` | No | Últimas `PrediccionRiego` persistidas |
| GET | `/api/alerts` | No | Alertas derivadas de las predicciones (`Regar == "SI"` → alta) |
| POST | `/api/alerts/read-all` | No | Devuelve las alertas (marcado como leído es local en la app) |

### Riego (nuevo)
| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| GET | `/api/watering/state` | No | Estado: `{ automatico, umbral, ..., bomba }` |
| PATCH | `/api/watering/auto` | No | `{ automatico }` |
| PATCH | `/api/watering/threshold` | No | `{ umbral }` |
| POST | `/api/watering/start` | No | `{ segundos }` → publica comando `RIEGO` + guarda evento |
| POST | `/api/watering/stop` | No | Publica comando `DETENER` |
| GET | `/api/watering/events?mes=6` | No | Eventos del mes |
| GET | `/api/watering/consumption` | No | Consumo semanal |

### Sensores / Plantas / Perfil
| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| GET | `/api/sensors/readings` | No | Últimas lecturas de los 4 tipos de sensor |
| GET | `/api/sensors/history?periodo=7d` | No | Serie histórica |
| GET | `/api/plants` | No | Plantas (desde `Maceta`/`Especies`) |
| POST | `/api/plants` | No | Crea una `Maceta` |
| PATCH | `/api/plants/active` | No | Planta activa |
| GET | `/api/plants/device` | No | Dispositivo Raspberry Pi |
| GET/PATCH | `/api/profile` | Bearer | Perfil del usuario autenticado |
| GET/PATCH | `/api/profile/preferences` | Bearer | Preferencias |
| GET/PATCH | `/api/profile/notifications` | Bearer | Config de notificaciones |
| GET | `/api/profile/guide` | Bearer | Guía de soporte |

---

## 4. `appsettings.json` corregido (valores a rellenar)

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=tcp:db-invernadero.database.windows.net,1433;Database=DB-Sembradio;User ID=Invernadero;Password=...;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;"
  },
  "Jwt": {
    "SecretKey": "CLAVE_SECRETA_INVERNADERO_INTELIGENTE_2026_CAMBIAR_EN_PRODUCCION",
    "Issuer": "InvernaderoInteligente.API",
    "Audience": "InvernaderoInteligenteApp"
  },
  "AzureBlob": {
    "ConnectionString": "DefaultEndpointsProtocol=https;AccountName=...;AccountKey=...;EndpointSuffix=core.windows.net",
    "ContainerName": "blobstorage"
  },
  "AzureCommunicationServices": {
    "ConnectionString": "endpoint=https://<recurso>.communication.azure.com/;accesskey=...",
    "SenderAddress": "no-reply@<dominio-verificado>"
  },
  "ServiceBus": {
    "LecturasConnectionString": "Endpoint=sb://...servicebus.windows.net/;...",
    "ComandosConnectionString": "Endpoint=sb://...servicebus.windows.net/;...",
    "ColaLecturas": "lecturas",
    "ColaComandos": "comando"
  },
  "MachineLearning": {
    "ScoringUri": "https://...azurewebsites.net/score",
    "ApiKey": "..."
  },
  "CustomVision": {
    "Endpoint": "https://<recurso>.cognitiveservices.azure.com/",
    "PredictionKey": "...",
    "ProjectId": "...",
    "PublishedName": "IterationX"
  },
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } },
  "AllowedHosts": "*"
}
```

---

## 5. Flujo de datos (cómo se conecta todo)

### Machine Learning → notificación
```
Service Bus (cola "lecturas")
 → LecturasWorker → ProcesarLecturasService
      ├─ tanque VACIO/ERROR → guarda "NO" en Predicciones
      └─ MachinLearningService.PredecirRiegoAsync → guarda SI/NO en Predicciones
 → GET /api/alerts  → AlertsScreen (frontend)
```

### Custom Vision → BD
```
POST /api/images/upload (o Raspberry) → Blob Storage (foto_<guid>.ext)
 → LatestImageClassificationWorker (cada 1 min) → ImageClassificationService
      → Custom Vision → Clasificaciones (BD)
 → GET /api/images/latest → frontend
```

### Riego desde la app
```
POST /api/watering/start { segundos }
 → WateringService.IniciarRiegoAsync
      ├─ IBusServices.EnviarComandoAsync({ dispositivo:"GH-001", comando:"RIEGO", valor: segundos })
      └─ EventosRiego (BD) + ConfiguracionRiego.bombaEstado = "regando"
 → GET /api/watering/events  → WateringHistoryScreen
```

### Email
```
POST /api/auth/registro
 → AuthService crea usuario (transacción) → commit
 → EmailService.EnviarCorreoAsync (best-effort, fuera de la transacción)
```

---

## 6. Frontend: configuración de la URL de la API

Archivo `Frontend/mobile/src/config.js`:

```js
export const API_BASE_URL = 'http://localhost:5010';
```

Según el entorno:
- Web / simulador iOS: `http://localhost:5010`
- Emulador Android: `http://10.0.2.2:5010`
- Dispositivo físico (misma red Wi-Fi): `http://<IP-LAN-de-tu-PC>:5010`

> El backend corre en `http://localhost:5010` (ver
> `Backend/.../Properties/launchSettings.json`). El token JWT se guarda en SecureStore y se
> adjunta como `Authorization: Bearer` automáticamente.

---

## 7. Cómo ejecutar

### Backend
```bash
cd Backend
dotnet tool restore
dotnet run --project InvernaderoInteligente.API
```

### Frontend
```bash
cd Frontend/mobile
npm install
npx expo start
```

---

## 8. Pendientes / consideraciones

- **Blob con lectura pública:** el contenedor se crea con `PublicAccessType.Blob` para que la
  galería muestre las imágenes por URL directa. Si el contenedor ya existía como privado,
  habrá que cambiar su ACL en el portal de Azure, o bien usar la URL del endpoint
  `GET /api/images/{blobName}` (que siempre funciona y es la que usa la app). Para producción
  se recomienda **SAS tokens** en lugar de contenedor público.
- **Reconciliación de la BD Azure:** ver sección 2 (la BD ya tiene 9 tablas del proyecto SQL).
- **Service Bus no configurado:** si `ComandosConnectionString` está vacío, el riego usa
  `NullBusService` (registra en log y persiste el evento, pero no mueve la bomba). Al
  rellenar la connection string, el riego real se publica a la cola `comando`.
- **Worker de Custom Vision:** solo se registra si `AzureBlob:ConnectionString` está
  configurado. Si además falta `CustomVision`, el worker registra errores en log cada minuto
  (sin romper la app).
- **Planta activa y preferencias:** la planta activa y las preferencias/notificaciones se
  devuelven desde el backend (por ahora preferencias/guía con valores por defecto); su
  persistencia dedicada queda como siguiente paso.
- **Galería "tomar foto":** usa `expo-image-picker` (cámara del teléfono). En web/emulador sin
  cámara puede fallar; el flujo físico funciona.

---

## 9. Archivos clave modificados/creados

### Backend
- `API/appsettings.json`
- `API/Program.cs`
- `API/Controllers/` → `ImagesController.cs` (ampliado), `PredictionsController.cs`,
  `WateringController.cs`, `SensorsController.cs`, `PlantsController.cs`,
  `AlertsController.cs`, `ProfileController.cs` (nuevos)
- `Domain/Entities/` → `PrediccionRiegoRegistro.cs`, `ClasificacionImagen.cs`,
  `EventoRiego.cs`, `ConfiguracionRiego.cs` (nuevos)
- `Application/Interfaces/` → `IPrediccionRiegoRepository.cs`, `IClasificacionImagenRepository.cs`,
  `IRiegoRepository.cs`, `IWateringService.cs` (nuevos)
- `Application/DTOs/IntegracionDtos.cs` (nuevo)
- `Application/Services/` → `WateringService.cs`, `NullBusService.cs` (nuevos);
  `BlobStorageService.cs`, `ImageClassificationService.cs`, `ProcesarLecturasService.cs` (modificados)
- `Infrastructure/Repositories/` → `PrediccionRiegoRepository.cs`, `ClasificacionImagenRepository.cs`,
  `RiegoRepository.cs` (nuevos)
- `Infrastructure/Persistence/AppDbContext.cs` (modificado)
- `Infrastructure/Persistence/DbInitializer.cs` (nuevo — crea las tablas nuevas al arrancar)
- `Infrastructure/Migrations/20261130213000_Inicial.cs` (nueva migración)
- `Infrastructure/ExternalServices/AuthService.cs` (email best-effort)
- `dotnet-tools.json` (manifiesto de herramienta local `dotnet-ef`)

### Frontend
- `src/config.js` (nuevo)
- `src/services/api.js` (fetch real)
- `src/services/authService.js`, `sensorsService.js`, `wateringService.js`, `plantsService.js`,
  `alertsService.js`, `galleryService.js`, `profileService.js`
- `src/screens/more/GalleryScreen.js`, `src/screens/tabs/PlantScreen.js` (render de imágenes)
- `src/services/actuatorsService.js` (nuevo), `src/context/AppContext.js`, `src/screens/tabs/HomeScreen.js`
  (control de luz/ventanas)

---

## 10. Control de luz/ventanas + flujo real con la Raspberry (actualización)

Esta segunda iteración agrega el control remoto de la **luz** y las **ventanas**, y deja el
flujo de Custom Vision / Machine Learning alineado con el código embebido (`Embebidos/`).

### Nuevos endpoints (actuadores)

| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| GET | `/api/actuators/state` | No | `{ focoEncendido, ventanasAbiertas, bombaEstado }` |
| POST | `/api/actuators/light` | No | `{ valor: bool }` → enciende/apaga la luz |
| POST | `/api/actuators/windows` | No | `{ valor: bool }` → abre/cierra las ventanas |

Cada POST publica un `ComandoDto` a la cola `comando` de Service Bus y persiste el estado en
`ConfiguracionRiego` (columnas nuevas `focoEncendido` y `ventanasAbiertas`).

Comandos publicados:

```jsonc
{ "dispositivo": "invernadero-01", "comando": "LUZ",     "valor": "ON" | "OFF" }
{ "dispositivo": "invernadero-01", "comando": "VENTANA", "valor": "ABRIR" | "CERRAR" }
{ "dispositivo": "invernadero-01", "comando": "RIEGO",   "valor": "10" }
```

> El `dispositivo` ahora es `invernadero-01` (el identificador real del firmware de la Raspberry),
> ya no `GH-001`.

### Frontend (control ambiental)

En `HomeScreen` se agregó una tarjeta «Control ambiental» con dos switches:
**Iluminación** y **Ventanas**. Las acciones `alternarLuz` / `alternarVentanas` están en
`AppContext` y usan `actuatorsService`.

### Flujo end-to-end con la Raspberry (revisado)

```
App (HomeScreen) → POST /api/actuators/light|windows → Service Bus "comando"
   → Raspberry (rasp.py, escuchar_comandos) → puerto serial → ESP32 (leerComandos)
        ├─ "LUZ:ON/OFF"       → encenderFoco() / apagarFoco()
        ├─ "VENTANA:ABRIR/CERRAR" → abrirVentanas() / cerrarVentanas()
        └─ "RIEGO:<segundos>" → bomba N segundos
```

Lecturas (Machine Learning):

```
ESP32 (Serial) → Raspberry (rasp.py, parsear_reporte) → Service Bus "lecturas"
   → LecturasWorker → ProcesarLecturasService → Azure ML → Predicciones (BD)
   → GET /api/alerts → frontend
```

### Cambios en el código embebido

- **`Embebidos/Raspberry/rasp.py`**
  - Agregado `escuchar_comandos()`: recibe la cola `comando` y reenvía por serial
    (`LUZ:...`, `VENTANA:...`, `RIEGO:...`).
  - Puerto serial ahora compartido (lectura + escritura de comandos).
  - `CONTAINER_NAME` unificado a `blobstorage` (coincide con `AzureBlob:ContainerName`).
  - Variable `SB_COMANDOS_CONNECTION_STRING` (si es otro namespace; si no, reutiliza
    `SB_CONNECTION_STRING`).
- **`Embebidos/Raspberry/serial_camara.py`** — `CONTAINER_NAME` unificado a `blobstorage`.
- **`Embebidos/Esp32/invernadero.ino`**
  - Agregado `leerComandos()` (llamado al inicio de `loop()`): interpreta
    `LUZ:ON/OFF`, `VENTANA:ABRIR/CERRAR`, `RIEGO:<segundos>` por serial.

### Ajustes en Custom Vision para la Raspberry

- El worker `LatestImageClassificationWorker` **ya no espera el "quiet period" de 5 min**.
  La Raspberry sube una foto cada ~3 min (`foto_<timestamp>.jpg`); con el periodo anterior el
  worker nunca clasificaba. Ahora clasifica cada foto nueva (la subida es atómica).
- Las fotos de la Raspberry (`foto_<timestamp>.jpg`) coinciden con el prefijo `foto_` que usa
  el backend, y `GetLatestPhotoAsync`/`ListAsync` listan todos los blobs del contenedor.

### Notas de firmware (ESP32)

- `invernadero.ino` acopla ventanas↔luz: `abrirVentanas()` apaga el foco y `cerrarVentanas()`
  lo enciende (natural vs artificial). Al mandar LUZ/VENTANA por separado desde la app, la
  orden más reciente en el ESP32 puede pisar a la otra; si se quiere control independiente
  hay que quitar ese acoplamiento en el firmware.
- El comando `RIEGO:<segundos>` bloquea el `loop()` durante el riego (usa `delay`); aceptable
  para la demo, pero convendría hacerlo no bloqueante con `millis()` en producción.

### Aplicar la migración (columnas nuevas)

La migración `20261130213000_Inicial.cs` incluye las columnas `focoEncendido` y
`ventanasAbiertas` en `ConfiguracionRiego`, además de las 13 tablas. Ver sección 2 para el
comando `database update` y la nota de reconciliación con la BD Azure existente.

