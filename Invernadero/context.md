# Invernadero Inteligente — Contexto de integración Backend ↔ Frontend

Documento de contexto para conectar el **backend** (.NET 10, Clean Architecture) con el
**frontend** (Expo/React Native) y dejar listas las integraciones con los servicios de Azure:
Machine Learning, Blob Storage, Custom Vision, Email y la base de datos SQL.

> Estado general: la autenticación (JWT + BCrypt) funciona contra la BD Azure, y la mayoría
> de piezas de Azure están **codificadas pero no terminadas de conectar** (config vacía,
> DI incompleto, sin persistencia ni endpoints de lectura). Más abajo está el apartado
> **Gaps / TODO** con lo que falta.

---

## 1. Backend

Ruta: `Backend/`

Estructura (Clean Architecture):

```
Backend/
├── InvernaderoInteligente.API            # Controllers, Program.cs, appsettings.json
│   ├── Controllers/
│   │   ├── AuthController.cs             # POST /api/auth/registro, /login, GET /me
│   │   ├── ImagesController.cs           # POST /api/images/upload, /classify
│   │   ├── CommandsController.cs         # POST /api/commands
│   │   └── WeatherForecastController.cs  # demo por defecto
│   └── Program.cs                        # DI, JWT, CORS, workers condicionales
├── InvernaderoInteligente.Application    # DTOs, Interfaces, Services
├── InvernaderoInteligente.Domain         # Entities (9)
└── InvernaderoInteligente.Infrastructure # AppDbContext, AuthService, EmailService, workers
```

Dependencias: `API → Application + Infrastructure`, `Infrastructure → Application + Domain`,
`Application → Domain`.

### Endpoints actuales

| Método | Ruta                 | Auth   | Descripción |
|--------|----------------------|--------|-------------|
| POST   | `/api/auth/registro` | No     | Crea cuenta + envía correo de bienvenida + devuelve token |
| POST   | `/api/auth/login`    | No     | Devuelve token + datos |
| GET    | `/api/auth/me`       | Bearer | Perfil del usuario autenticado |
| POST   | `/api/images/upload` | No     | Sube imagen (multipart, ≤5MB, jpg/png/webp) → devuelve `blobName` |
| POST   | `/api/images/classify`| No    | Clasifica un blob ya subido por `blobName` |
| POST   | `/api/commands`      | No     | Publica un `ComandoDto` en Service Bus |

Paquetes clave (`Infrastructure`): `Azure.Storage.Blobs`, `Azure.Messaging.ServiceBus`,
`Azure.Communication.Email`, `Microsoft.ML`, `BCrypt.Net-Next`, `EF Core SqlServer`.

---

## 2. Frontend

Ruta: `Frontend/mobile/`

- **Expo SDK 58**, **React Native 0.88**, **JavaScript** (sin TypeScript).
- React Navigation (bottom tabs + stacks), Context API (`src/context/AppContext.js`).
- **Hoy toda la app consume datos mock** a través de `src/services/api.js`
  (base de datos en memoria). Está diseñada para reemplazar el cuerpo de `request`
  por `fetch` real sin tocar pantallas.

Estructura relevante:

```
src/
├── services/       # authService, sensorsService, wateringService,
│                   # plantsService, alertsService, galleryService, profileService, api.js
├── context/AppContext.js   # estado global + acciones
├── data/mock.js            # datos simulados (plantas, alertas, galería, notificaciones…)
├── navigation/             # AuthStack, MainTabs, MoreStack, RootNavigator
└── screens/                # auth/, tabs/, more/
```

Pantallas: `tabs/` (Home, Plant, Water, History, More), `more/` (Alerts, Gallery, Guide,
NewPlant, Notifications, PlantsDevices, Preferences, ProfileEdit, Profile, WateringHistory),
`auth/` (Login, Register).

El `AppContext` hace polling de lecturas cada 30s y expone acciones (`iniciarSesion`,
`registrar`, `marcarAlertasLeidas`, `agregarFoto`, etc.). Las pantallas nunca hablan con
los servicios directamente.

---

## 3. Machine Learning (predicción de riego → notificación en frontend)

### Piezas existentes

- `Application/Interfaces/IMachinLearningService.cs`
- `Application/Services/MachinLearningService.cs` — llama al endpoint de scoring de Azure ML.
- `Application/DTOs/MachineLearningSettings.cs` → `MachineLearningSettings` + `PrediccionRiego`.
- `Application/DTOs/LoteLecturas.cs` → `LoteLecturas` + `LecturaMaceta`.
- `Application/Services/ProcesarLecturasService.cs` — orquesta la predicción.
- `Infrastructure/BackgroundServices/LecturasWorker.cs` — consume la cola de Service Bus.
- `Application/Services/BusSerivice.cs` + `IBusServices` — publica comandos.

### Contratos

```csharp
public sealed record LoteLecturas(
    string Dispositivo,
    double? TemperaturaC,
    IReadOnlyList<LecturaMaceta> Macetas,
    string NivelTanque = "");

public sealed record LecturaMaceta(string Maceta, double Humedad, double? TemperaturaC = null);

public sealed record PrediccionRiego(string Maceta, string Regar); // Regar = "SI" | "NO"

public sealed class MachineLearningSettings
{
    public string ScoringUri { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
}
```

### Request que envía `MachinLearningService` a Azure ML

```json
{
  "input_data": {
    "columns": ["humedadSueloPct", "nivelTanque"],
    "index": [0, 1, 2],
    "data": [
      [65.0, "MEDIO"],
      [42.0, "MEDIO"],
      [70.0, "MEDIO"]
    ]
  }
}
```

La respuesta se interpreta buscando las claves `predictions|prediction|outputs|output` y se
espera una etiqueta `"SI"` o `"NO"` por maceta (una por cada maceta, en orden).

### Flujo actual

```
Service Bus (cola "lecturas")
   → LecturasWorker (ProcessMessage) deserializa LoteLecturas
   → ProcesarLecturasService.ProcesarAsync(lote)
        ├─ Si NivelTanque en {VACIO, ERROR DE SENSOR} → recomienda "NO REGAR"
        └─ MachinLearningService.PredecirRiegoAsync(lote) → PrediccionRiego[]
   → (hoy) solo hace Log.Information de cada recomendación
```

### Qué falta para notificar al frontend

1. **Persistir** las predicciones (hoy no se guardan en BD).
2. **Exponerlas por API** (p. ej. `GET /api/predicciones` o incluirlas en `GET /api/alerts`).
3. En el frontend, mapear cada `PrediccionRiego` a una **alerta/notificación** (la pantalla
   `AlertsScreen` ya renderiza alertas; `NotificationsScreen` ya tiene toggles por tipo).
4. Opcional: push reales (Expo Notifications) — hoy solo hay configuración local de preferencias.

---

## 4. Blob Storage (URL de imagen para la galería)

### Piezas existentes

- `Application/Interfaces/IBlobStorageService.cs`
- `Application/Services/BlobStorageService.cs`
- `Application/DTOs/BlobStorageOptions.cs`, `BlobPhotoInfo.cs`

```csharp
public interface IBlobStorageService
{
    Task<string> UploadPhotoAsync(Stream content, string fileName, string contentType, CancellationToken ct = default);
    Task<bool> ExistsAsync(string blobName, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string blobName, CancellationToken ct = default);
    Task<BlobPhotoInfo?> GetLatestPhotoAsync(CancellationToken ct = default);
}
public sealed class BlobStorageOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public string ContainerName { get; set; } = string.Empty;
}
public sealed record BlobPhotoInfo(string Name, DateTimeOffset LastModified);
```

`ImagesController.Upload` recibe `multipart/form-data`, valida tamaño/extensiones y llama
`UploadPhotoAsync`, que sube con nombre `{Guid:N}{extension}` y devuelve `blobName`.

### Problemas detectados

- **Prefijo inconsistente:** `UploadPhotoAsync` guarda con `Guid` (sin prefijo), pero
  `GetLatestPhotoAsync` y `LatestImageClassificationWorker` filtran por prefijo `"foto_"`.
  → el worker de "última foto" nunca encontrará las imágenes subidas por la API.
- **No hay URL pública:** solo existe `OpenReadAsync` (stream). Para mostrar la imagen en la
  galería del frontend hace falta un endpoint que devuelva el **URI del blob** (con SAS o
  contenedor público) o que sirva el binario directamente (`GET /api/images/{blobName}`).

### Config esperada (`appsettings.json`)

```json
"AzureBlob": {
  "ConnectionString": "DefaultEndpointsProtocol=https;AccountName=...;AccountKey=...;EndpointSuffix=core.windows.net",
  "ContainerName": "blobstorage"
}
```

### Qué falta para la galería

1. Método `GetBlobUriAsync(blobName)` (o devolver SAS) en `IBlobStorageService`.
2. Endpoint `GET /api/images/{blobName}` que devuelva la imagen (o un JSON con la URL).
3. Hacer que `POST /api/images/upload` devuelva la **URL** además de `blobName`.
4. En frontend, `galleryService` debe usar la URL real en vez del `color` simulado.

---

## 5. Custom Vision (predicción de imagen → base de datos)

### Piezas existentes

- `Application/Interfaces/ICustomVisionService.cs` → `ICustomVisionClient`
- `Application/Services/CustomVisionService.cs` → `CustomVisionClient`
- `Application/Services/ImageClassificationService.cs`
- `Application/Interfaces/IImageClassificationService.cs`
- `Application/Services/ImageClassificationRegistration.cs` (DI)
- `Application/Services/LatestImageClassificationStore.cs`
- `Infrastructure/BackgroundServices/LatestImageClassificationWorker.cs`
- `Application/DTOs/ImageClassificationDtos.cs`, `CustomVisionOptions.cs`

```csharp
public record PredictionDto(string Tag, double Probability);
public record ImageClassificationResultDto(
    string BlobName, string? TopTag, double TopProbability,
    IReadOnlyList<PredictionDto> Predictions, DateTime ClassifiedAtUtc);
public record ClassifyRequestDto(string BlobName);

public sealed class CustomVisionOptions
{
    public string Endpoint { get; set; } = string.Empty;
    public string PredictionKey { get; set; } = string.Empty;
    public string ProjectId { get; set; } = string.Empty;
    public string PublishedName { get; set; } = string.Empty;
}
```

`CustomVisionClient` llama a:
`POST {Endpoint}/customvision/v3.0/Prediction/{ProjectId}/classify/iterations/{PublishedName}/image`
con header `Prediction-Key` y `application/octet-stream`.

### Flujo

- Síncrono: `POST /api/images/classify` → `ImageClassificationService.ClassifyBlobAsync(blobName)`
  → verifica blob → abre stream → clasifica → `ImageClassificationResultDto`.
- Automático: `LatestImageClassificationWorker` (cada 1 min, "quiet period" de 5 min) busca la
  última foto con prefijo `foto_` y guarda el resultado en `LatestImageClassificationStore`.

### Problemas detectados

- `LatestImageClassificationStore` **no está registrado en DI**.
- `LatestImageClassificationWorker` **no está registrado en `Program.cs`** → no corre.
- El resultado **no se persiste en BD** (falta tabla/entidad para clasificaciones).
- No hay endpoint para leer la **última clasificación** desde el frontend.

### Config esperada

```json
"CustomVision": {
  "Endpoint": "https://<recurso>.cognitiveservices.azure.com/",
  "PredictionKey": "…",
  "ProjectId": "…",
  "PublishedName": "IterationX"
}
```

### Qué falta

1. Registrar `LatestImageClassificationStore` (singleton) y `LatestImageClassificationWorker`
   (hosted service) en `Program.cs`.
2. Arreglar el prefijo `foto_` (o quitarlo) para que el worker encuentre las fotos.
3. Persistir `ImageClassificationResultDto` en BD (nueva entidad + migración).
4. Endpoint `GET /api/images/latest` para que el frontend muestre la última predicción.
5. En frontend, mostrar el `TopTag`/`TopProbability` junto a la foto de la galería.

---

## 6. Email (Azure Communication Services)

### Piezas existentes

- `Application/Interfaces/IEmailService.cs`
- `Infrastructure/ExternalServices/EmailService.cs`
- `Application/DTOs/EnviarCorreoDto.cs` (namespace `...DTOs.Emails`)

```csharp
public interface IEmailService
{
    Task EnviarCorreoAsync(EnviarCorreoDto request, CancellationToken cancellationToken = default);
}

public class EnviarCorreoDto
{
    public string Destinatario { get; set; } = string.Empty; // [Required, EmailAddress]
    public string Asunto { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
}
```

`EmailService` usa `Azure.Communication.Email` (`EmailClient`) y envía en texto plano.
Está registrado en DI (`AddScoped<IEmailService, EmailService>()`). `AuthService.RegisterAsync`
lo invoca para el correo de bienvenida.

### Problemas detectados (email NO está listo)

- `EmailService` lee las claves `AzureCommunicationServices:ConnectionString` y
  `AzureCommunicationServices:SenderAddress`, **pero `appsettings.json` no las tiene**.
  En su lugar hay una sección `AzureCommunication` con `ConnectionString`/`ContainerName`.
- **Falta `SenderAddress`** (dirección verificada del remitente) en la config.
- Efecto colateral: si el email falla, `RegisterAsync` lanza excepción **dentro** de la
  transacción antes del `CommitAsync` → el registro falla con 500.

### Config correcta esperada

```json
"AzureCommunicationServices": {
  "ConnectionString": "endpoint=https://<recurso>.communication.azure.com/;accesskey=...",
  "SenderAddress": "no-reply@<dominio-verificado>"
}
```

---

## 7. Base de datos Azure SQL

Connection string actual (`appsettings.json` → `ConnectionStrings:DefaultConnection`):

```
Server=tcp:db-invernadero.database.windows.net,1433;Database=DB-Sembradio;User ID=Invernadero;Password=...;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;
```

Esquema real (proyecto SQL `BD/BD-Sembradio`, 9 tablas):

| Tabla        | PK             | Notas |
|--------------|----------------|-------|
| Usuarios     | id_Usuario     | correo único, sin columna `rol` en SQL |
| Tipo_Sensor  | id_T_Sensor    | |
| Maceta       | id_Maceta      | FK Cultivos, Especies |
| Cultivos     | id_Cultivo     | |
| Especies     | id_Planta      | |
| Sensores     | id_Sensor      | FK Tipo_Sensor, Maceta |
| Lectura      | id_Lectura     | FK Sensores |
| Actuadores   | id_Actuador    | |
| His_Riesgos  | id_Historial   | FK Maceta, Actuadores |

Las entidades del `Domain` y el `AppDbContext.OnModelCreating` reflejan este esquema.

### Problemas detectados (migraciones)

- La única migración (`Migrations/20261111223539_Inicial.cs`) corresponde a un esquema
  **antiguo** (usa `Guid` como PK, columna `rol` en Usuarios, y solo 3 tablas: Sensores,
  Usuarios, Lecturas). **No coincide** con las entidades actuales.
- Hace falta una **nueva migración** y aplicar `database update` contra la BD Azure para que
  el DbContext quede alineado con las 9 tablas.

Comandos (desde `Backend/`):

```bash
dotnet ef migrations add NombreMigracion --project InvernaderoInteligente.Infrastructure --startup-project InvernaderoInteligente.API
dotnet ef database update --project InvernaderoInteligente.Infrastructure --startup-project InvernaderoInteligente.API
```

---

## 8. `appsettings.json` corregido (referencia)

Reúne las secciones que esperan las clases de configuración (con valores vacíos a rellenar):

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
    "PublishedName": "..."
  },
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } },
  "AllowedHosts": "*"
}
```

> Importante: `ServiceBusSettings` (usada en `Program.cs`) se lee de la sección **`ServiceBus`**
> y espera `LecturasConnectionString`/`ComandosConnectionString`/`ColaLecturas`/`ColaComandos`.
> El `appsettings.json` actual tiene una sección `BusService` que no usa nadie.

---

## 9. Contratos JSON (referencia de integración)

### Auth

```jsonc
// POST /api/auth/registro  y  POST /api/auth/login
{ "nombre": "Mariana", "correo": "mariana@invernadero.app", "contrasena": "clave1234" }

// Respuesta (login/registro)
{ "token": "eyJhbGciOi…", "nombre": "Mariana", "correo": "mariana@invernadero.app", "expiracion": "2026-11-12T06:36:27.36Z" }

// GET /api/auth/me  (Authorization: Bearer <token>)
{ "id_Usuario": 1, "nombre": "Mariana", "correo": "mariana@invernadero.app", "fecha_Registro": "…" }
```

> Nota de mapeo frontend: el backend usa `correo`/`contrasena`/`nombre`; el mock del frontend
> usa `email`/`contrasena`. Hay que alinear campos al integrar.

### Imágenes

```jsonc
// POST /api/images/upload  (multipart/form-data, campo "file")
{ "blobName": "8f2c…3a.png", "message": "Imagen guardada. Usa blobName en POST /api/images/classify." }

// POST /api/images/classify
{ "blobName": "8f2c…3a.png" }

// Respuesta classify
{
  "blobName": "8f2c…3a.png",
  "topTag": "Saludable",
  "topProbability": 0.987,
  "predictions": [ { "tag": "Saludable", "probability": 0.987 } ],
  "classifiedAtUtc": "2026-11-27T12:00:00Z"
}
```

### Comandos (Service Bus)

```jsonc
// POST /api/commands
{ "dispositivo": "GH-001", "comando": "RIEGO", "valor": "10" }
```

### Lecturas (cola "lecturas" de Service Bus)

```jsonc
{
  "dispositivo": "GH-001",
  "temperaturaC": 24.5,
  "nivelTanque": "MEDIO",
  "macetas": [
    { "maceta": "M1", "humedad": 65.0, "temperaturaC": 24.1 },
    { "maceta": "M2", "humedad": 42.0 }
  ]
}
```

---

## 10. Gaps / TODO (lo que falta del backend para unir y usar en el frontend)

### Configuración (en `appsettings.json`)
- [ ] Rellenar `AzureBlob.ConnectionString`.
- [ ] Renombrar/crear `AzureCommunicationServices` (con `ConnectionString` y **`SenderAddress`**);
      quitar la sección `AzureCommunication` actual.
- [ ] Crear sección `ServiceBus` con `LecturasConnectionString` y `ComandosConnectionString`
      (hoy `Program.cs` lee `ServiceBus` que no existe; y `BusService` usa keyed service "comandos").
- [ ] Rellenar `MachineLearning.ScoringUri` + `ApiKey`.
- [ ] Rellenar `CustomVision.Endpoint` + `PredictionKey` + `ProjectId` + `PublishedName`.

### DI / workers (en `Program.cs`)
- [ ] Registrar `LatestImageClassificationStore` (singleton).
- [ ] Registrar `LatestImageClassificationWorker` (hosted service).
- [ ] Confirmar registro de `IBusServices` cuando exista la connection string de comandos.

### Blob / imágenes
- [ ] Arreglar inconsistencia de prefijo `foto_` vs `Guid` (o cambiar el filtro en
      `GetLatestPhotoAsync`/worker).
- [ ] Agregar `GetBlobUriAsync(blobName)` (o endpoint que sirva la imagen) para la galería.
- [ ] Devolver URL (no solo `blobName`) en `POST /api/images/upload`.

### Custom Vision
- [ ] Persistir el resultado de clasificación en BD (nueva entidad + migración).
- [ ] Endpoint `GET /api/images/latest` (o similar) para leer la última clasificación.

### Machine Learning
- [ ] Persistir las `PrediccionRiego` en BD (hoy solo `Log`).
- [ ] Endpoint para que el frontend obtenga las predicciones (o integrarlas en alertas).

### Email
- [ ] Garantizar config completa para que `AuthService.RegisterAsync` no lance 500
      (mover el envío del correo de bienvenida **fuera** de la transacción, o hacerlo
      best-effort con try/catch).

### Base de datos
- [ ] Generar y aplicar una **nueva migración** alineada a las 9 entidades actuales.

### Frontend (para consumir el backend real)
- [ ] Reemplazar el cuerpo de `request` en `src/services/api.js` por `fetch` (base URL de la API).
- [ ] Adjuntar `Authorization: Bearer <token>` usando la sesión guardada (SecureStore).
- [ ] Mapear campos: `email` ↔ `correo`, `contrasena`, `nombre`; y las rutas
      (`/auth/login` vs `/api/auth/login`, etc.).
- [ ] Mostrar imágenes reales (URL de blob) en `GalleryScreen` en vez del `color` simulado.
- [ ] Conectar alertas/notificaciones con las predicciones de ML y la clasificación de Custom Vision.

---

## Referencias rápidas de archivos clave

- `Backend/InvernaderoInteligente.API/Program.cs` — composición DI, JWT, CORS, workers.
- `Backend/InvernaderoInteligente.API/appsettings.json` — configuración (desalineada).
- `Backend/InvernaderoInteligente.Infrastructure/Persistence/AppDbContext.cs` — mapeo EF de las 9 tablas.
- `Backend/InvernaderoInteligente.Application/Services/MachinLearningService.cs` — scoring Azure ML.
- `Backend/InvernaderoInteligente.Application/Services/BlobStorageService.cs` — subida/lectura de blobs.
- `Backend/InvernaderoInteligente.Application/Services/CustomVisionService.cs` — cliente Custom Vision.
- `Backend/InvernaderoInteligente.Infrastructure/ExternalServices/EmailService.cs` — email ACS.
- `Frontend/mobile/src/services/api.js` — capa de red (mock → reemplazar por fetch).
- `Frontend/mobile/src/context/AppContext.js` — estado global del frontend.
