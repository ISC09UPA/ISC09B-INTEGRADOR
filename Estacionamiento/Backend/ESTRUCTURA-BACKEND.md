# Backend · Estacionamiento Inteligente

Propuesta de estructura y endpoints del backend en .NET 10 con arquitectura limpia. Consume servicios de Azure y se comunica con la maqueta (Raspberry Pi) por Service Bus.

## Avance

| Parte | Estado |
|---|---|
| Domain (modelos, DTOs, `Placa`, `ReglasAcceso`) | ✅ Hecho |
| Estructura de carpetas según el profesor | ✅ Hecho |
| Contrato de la API (controllers + DTOs) | ✅ Hecho, con **datos de ejemplo** (`API/Ejemplos/DatosEjemplo.cs`) |
| Configuración para las llaves de Azure | ✅ `appsettings.json` (vacío) + `.env.example`; las llena Carlos |
| Domain/DAOs (interfaces de acceso a datos + `IUnidadDeTrabajo`) | ✅ Hecho |
| Application/Interfaces (9 servicios + `IProcesadorPasoPluma` + puertos en `Externos/`) | ✅ Hecho |
| Base de datos: tablas y datos iniciales (`Infrastructure/Scripts/`) | ✅ Hecho, alineado con el diagrama ER |
| Application/Services | ⏳ Pendiente |
| Infrastructure (DbContext, DAOs, Azure, JWT) | ⏳ Pendiente |
| Login real con JWT y roles, SignalR | ⏳ Pendiente |

**Para el front:** con la API corriendo (`dotnet run --project EstacionamientoInteligente.API`), la documentación interactiva está en `http://localhost:5141/scalar` y el JSON de OpenAPI en `/openapi/v1.json`. Los enums viajan como texto (`"Libre"`, `"Carro"`). Las fechas reales se devolverán en UTC (terminan en `Z`), así que la app debe pasarlas a hora local. Por ahora el login devuelve un token de ejemplo y ningún endpoint lo valida.

**Dónde va cada cosa:** endpoints en `EstacionamientoInteligente.API/Controllers/`, DTOs en `EstacionamientoInteligente.Domain/DTOs/<Módulo>Dtos.cs`, modelos en `EstacionamientoInteligente.Domain/Models/`.

---

## 1. Capas y dependencias

Basada en la estructura que pidió el profesor de back (API → Controllers, Application → Services/Interfaces, Domain → Models/DTOs/DAOs, Infrastructure → SQL y Azure), respetando la arquitectura limpia.

```
API  ──►  Application  ──►  Domain
 │                            ▲
 └──►  Infrastructure ────────┘
```

- **Domain**: no depende de nada. Tiene los modelos, los DTOs y las *interfaces* de los DAOs.
- **Application**: depende solo de Domain. Define las interfaces de los servicios y las implementa.
- **Infrastructure**: implementa los DAOs (queries a Azure SQL) y lo que se conecta con Azure.
- **API**: expone los endpoints y SignalR. Usa Infrastructure solo para registrar dependencias.

Flujo de una petición: `Controller → IXxxService → XxxService → IXxxDao → XxxDao → Azure SQL`.

---

## 2. Estructura de carpetas

```
Backend/
├─ EstacionamientoInteligente.API/             ← endpoints
│  ├─ Controllers/          Auth, Cajones, Historial, Estadisticas, Vehiculos,
│  │                        Escaner, Pluma, Alertas, Simulacion
│  ├─ Ejemplos/             DatosEjemplo (temporal: se borra cuando existan los Services)
│  ├─ Hubs/                 EstacionamientoHub (SignalR)
│  ├─ Program.cs
│  ├─ appsettings.json
│  └─ EstacionamientoInteligente.API.http   pruebas de todos los endpoints
│
├─ EstacionamientoInteligente.Application/     ← casos de uso
│  ├─ Interfaces/           IAuthService, ICajonesService, IHistorialService,
│  │                        IEstadisticasService, IVehiculosService, IEscanerService,
│  │                        IPlumaService, IAlertasService, ISimulacionService
│  │                        + las de servicios externos: IAlmacenFotos (Blob),
│  │                        ILectorPlacas (Vision), IComandosMaqueta (Service Bus),
│  │                        INotificadorTiempoReal (SignalR), IGeneradorToken, IHasherContrasenas
│  ├─ Services/             AuthService, CajonesService, … (uno por interfaz)
│  │                        ProcesarPasoPlumaService (lógica principal de entrada y salida)
│  └─ DependencyInjection.cs
│
├─ EstacionamientoInteligente.Domain/          ← reglas del negocio, sin dependencias
│  ├─ Models/         Usuario, Vehiculo, Cajon, Acceso, Alerta, EventoSensor
│  ├─ DTOs/           AuthDtos, CajonesDtos, HistorialDtos, … (lo que entra y sale de la API)
│  ├─ DAOs/           IUsuarioDao, IVehiculoDao, ICajonDao, IAccesoDao,
│  │                  IAlertaDao, IEventoSensorDao (solo interfaces)
│  ├─ Enums/          RolUsuario, TipoVehiculo, EstadoVehiculo, EstadoCajon,
│  │                  TipoPaso (Entrada/Salida), AccionPluma (Abrir/Negar), TipoAlerta
│  ├─ ValueObjects/   Placa (normaliza "abc 123a" → "ABC-123-A" y la valida)
│  ├─ Servicios/      ReglasAcceso (¿entrada o salida?, ¿hay cupo?, lecturas repetidas en 10 s)
│  └─ Comun/          EntidadBase, ExcepcionDominio
│
├─ EstacionamientoInteligente.Infrastructure/  ← SQL y todo lo que se conecta con Azure
│  ├─ Data/                 EstacionamientoDbContext (conexión a Azure SQL), semilla de datos
│  ├─ DAOs/                 UsuarioDao, VehiculoDao, CajonDao, … (implementan Domain/DAOs con los queries)
│  ├─ Scripts/              archivos .sql (crear tablas, datos iniciales)
│  ├─ Azure/                Blob, Computer Vision, Service Bus
│  └─ DependencyInjection.cs
│
├─ ESTRUCTURA-BACKEND.md
└─ .gitignore           ← bin/ y obj/ (solo de esta carpeta)
```

---

## 3. Modelo de datos

La definición oficial de la base está en `Infrastructure/Scripts/`:
`01_CrearTablas.sql` (tablas, llaves e índices) y `02_DatosIniciales.sql` (los 4 cajones). Se corren en ese orden.

| Tabla (modelo) | Columnas | Para qué sirve |
|---|---|---|
| **Usuarios** (`Usuario`) | id, nombre, correo (UK), contrasena_hash, rol, fecha_registro | Login y permisos |
| **Vehiculos** (`Vehiculo`) | id, placa?, placa_clave? (UK si no es null), tipo_vehiculo, id_usuario? (FK), estado, fecha_alta, fecha_baja? | Registro de placas |
| **Cajones** (`Cajon`) | id, numero (UK), estado, ultimo_cambio | Mapa en tiempo real |
| **Accesos** (`Acceso`) | id, id_vehiculo (FK), id_cajon? (FK), estacionado, sin_cajon_desde?, hora_entrada, hora_salida?, foto_entrada, foto_salida?, confianza_ocr, origen | Historial, estancias y estadísticas |
| **Alertas** (`Alerta`) | id, tipo, mensaje, placa?, foto?, id_vehiculo? (FK), fecha, atendida, fecha_atencion?, id_usuario_atiende? (FK) | Avisos al administrador |
| **EventosSensor** (`EventoSensor`) | id, dispositivo, tipo, valor, detalle?, fecha | Auditoría de la maqueta y estado de la pluma |

Reglas de la base:
- **Ids `UNIQUEIDENTIFIER` (Guid).** El backend genera el id al crear la entidad, así un paso por la pluma (acceso + alerta + evento) se guarda en una sola transacción, y la API ya usa Guid en sus rutas y DTOs.
- **Fechas `DATETIME2` en UTC.**
- **Enums como texto** (`'Libre'`, `'Carro'`, `'Administrador'`), con `CHECK` que limita los valores válidos.
- **Placa:** `placa` es el texto que se muestra (`ABC-123-A`) y `placa_clave` solo letras y números (`ABC123A`); la clave es la que se compara y es única. Ambas son `NULL` cuando la placa no fue legible.
- **Nada se borra:** los vehículos se dan de baja y las alertas se atienden, por eso las FKs no tienen cascada.
- **Diferencias con el primer diagrama ER:** se cambiaron los ids `INT` por Guid, la placa ahora acepta `NULL` y se agregaron las columnas que pide el dominio (fechas de alta, baja y atención, `estacionado`, `sin_cajon_desde`, `confianza_ocr`, `origen`, `placa`/`foto` en alertas y `detalle` en eventos). Se quitó `id_cajon` de Alertas y EventosSensor: el cajón del evento ya va en `dispositivo` (`cajon-3`).

La duración de una estancia no se guarda: se calcula como `hora_salida - hora_entrada`, o con la hora actual si el auto sigue dentro.

---

## 4. Endpoints REST

Prefijo `/api`. Autenticación con JWT (`Authorization: Bearer <token>`).
Roles: 👤 usuario · 🛠 administrador · ✅ ambos.

### Auth
| Método y ruta | Rol | Descripción |
|---|---|---|
| `POST /api/auth/login` | público | Pantalla 1. Recibe `{correo, contrasena, rol}` y devuelve `{token, nombre, rol}`. Si el rol elegido no es el del usuario, responde error. |
| `POST /api/auth/registro` | público | Crea una cuenta con rol usuario. |
| `GET /api/auth/yo` | ✅ | Datos del usuario y sus placas ("Hola, Vane" y Perfil). |
| `POST /api/auth/recuperar` | público | "¿Olvidaste tu contraseña?" paso 1: `{correo}`. Manda un código de 6 dígitos por correo (vence en 15 min). Siempre responde 204, exista o no la cuenta. |
| `POST /api/auth/restablecer` | público | Paso 2: `{correo, codigo, nuevaContrasena}`. 400 si el código es incorrecto, venció o ya se intentó 5 veces. |

### Cajones
| Método y ruta | Rol | Descripción |
|---|---|---|
| `GET /api/cajones` | ✅ | Pantalla 2 (mapa): los 4 cajones con estado y `esMio`, libres/total y estado de la pluma. |
| `GET /api/cajones/{numero}` | ✅ | Pantalla 3 (detalle): foto, placa, tipo, hora de entrada, estancia y hora de salida. El usuario solo ve el detalle de su propio auto; el administrador ve todos. |
| `POST /api/cajones/{numero}/liberar` | ✅ | Pantalla 3 (detalle), solo admin: botón "Liberar cajón". Si hay un auto registrado le registra la salida sin foto (el historial no se borra) y deja el cajón libre. Si la Pi sigue viendo algo en ese sensor, se vuelve a ocupar. |

### Historial (usuario)
| Método y ruta | Rol | Descripción |
|---|---|---|
| `GET /api/historial/actual` | 👤 | Tarjeta "Tu auto está en el cajón 3". |
| `GET /api/historial?periodo=semana\|mes\|todo` | 👤 | Pantalla 4: lista de entradas y salidas con su duración. |
| `GET /api/historial/resumen?mes=2026-10` | 👤 | Visitas del mes, estancia promedio y cajón frecuente. |

### Estadísticas (admin)
| Método y ruta | Rol | Descripción |
|---|---|---|
| `GET /api/estadisticas/panel?fecha=2026-10-27` | 🛠 | Pantalla 5: ocupación actual, entradas del día, estancia promedio y cajón más usado. |
| `GET /api/estadisticas/ocupacion-por-hora?fecha=` | 🛠 | Datos de la gráfica de barras. |
| `GET /api/estadisticas/uso-por-cajon?desde=&hasta=` | 🛠 | Usos por cajón. |

### Vehículos (admin)
| Método y ruta | Rol | Descripción |
|---|---|---|
| `GET /api/vehiculos?placa=&filtro=todos\|dentro\|fuera\|baja` | 🛠 | Pantalla 6: lista con búsqueda y filtros. |
| `POST /api/vehiculos` | 🛠 | Dar de alta: `{placa, tipo, correoUsuario?}`. |
| `PATCH /api/vehiculos/{id}/baja` | 🛠 | Dar de baja. |
| `PATCH /api/vehiculos/{id}/reactivar` | 🛠 | Reactivar. |
| `PATCH /api/vehiculos/{id}/placa` | 🛠 | Corregir una "placa no legible": `{placa}`. |
| `PATCH /api/vehiculos/{id}` | ✅ | Pantalla 6: editar placa (opcional), tipo y correo del dueño, por ejemplo de un auto que registró el escáner. Correo vacío lo desliga de la cuenta. Si se le pone placa a uno "no legible", su alerta queda atendida. |

### Escáner y pluma (admin)
| Método y ruta | Rol | Descripción |
|---|---|---|
| `POST /api/escaner/analizar` (multipart, `foto`) | 🛠 | Pantalla 7: sube la foto a Blob, lee la placa con Computer Vision y el tipo con Custom Vision. Devuelve `{placa, confianza, tipo, fotoBlob, seRegistraraComo: entrada\|salida, entradaAbierta?}`. **No registra nada.** |
| `POST /api/escaner/registrar` | 🛠 | Confirma el paso con `{placa, tipo, fotoBlob}`; la placa se puede editar. Aplica las mismas reglas que la maqueta y, si procede, abre la pluma. |
| `GET /api/pluma/estado` | ✅ | `{abierta, ultimoCambio}`. |

### Alertas (admin)
| Método y ruta | Rol | Descripción |
|---|---|---|
| `GET /api/alertas?pendientes=true` | 🛠 | "Entrada negada · 11:05" y las demás alertas. |
| `PATCH /api/alertas/{id}/atender` | 🛠 | Marca la alerta como atendida. |

### Simulación (solo en el entorno Development)
| Método y ruta | Rol | Descripción |
|---|---|---|
| `POST /api/simulacion/vehiculo-en-pluma` | 🛠 | `{placa, tipo}`: simula que llegó un auto, sin cámara ni Service Bus. |
| `POST /api/simulacion/cajon` | 🛠 | `{numero, ocupado}`: simula un sensor IR. |

---

## 5. Tiempo real (SignalR)

El hub está en `/hubs/estacionamiento` y pide JWT (por query string `access_token`). Los administradores se unen al grupo `administradores` y cada usuario a `usuario-{id}`. La app solo escucha. Los enums llegan como texto (`"Ocupado"`).

| Evento | Quién lo recibe | Contenido |
|---|---|---|
| `CajonActualizado` | todos | `{numero, estado, libres, total}` |
| `PlumaActualizada` | todos | `{abierta, fecha}` |
| `AccesoRegistrado` | admins y el dueño del auto | `{tipo, placa, cajon, hora}` |
| `VehiculoEstacionado` | admins y el dueño del auto | `{cajon, placa, hora}`: el sensor ligó al auto que entró con ese cajón |
| `AlertaCreada` | admins | el mismo `AlertaDto` que devuelve `GET /api/alertas` |

---

## 6. Raspberry ↔ backend (Service Bus)

La Raspberry no usa la API HTTP. Sube la foto a Blob Storage (contenedor `fotos-placas`) y manda por Service Bus solo el nombre del archivo. El backend sigue el formato del programa `estacionamiento.py` que ya está grabado en la Pi.

| Cola | Dirección | Campo `evento` | Contenido (JSON en snake_case) |
|---|---|---|---|
| `eventos-maqueta` | Pi → backend | `cajones` | `{evento, dispositivo, hora, cajones: [{numero, ocupado}, …]}`: los 4 cajones, cada vez que alguno cambia |
| | | `acceso` | `{evento, dispositivo, id_evento, foto, hora, libres}`: llegó un auto a la pluma |
| | | `pluma` *(opcional)* | `{evento, abierta, hora}`: la Pi actual no lo manda |
| `comandos-maqueta` | backend → Pi | *(Subject `acceso.respuesta`)* | `{id_evento, accion: abrir\|negar, tipo: entrada\|salida, placa, motivo}` |
| | | *(Subject `pluma.abrir`)* | `{comando: "abrir", motivo}`: después de un paso registrado con el escáner de la app; la Pi actual no la escucha |

Detalles:
- La Pi manda `id_evento` también como `correlation_id`, y la respuesta lleva el mismo `CorrelationId`: es lo único que usa la Pi para reconocerla. De la respuesta solo lee `accion` y `tipo`.
- La Pi espera la respuesta **10 segundos**. Si no llega, decide sola (abre si hay un cajón libre). Ojo: si la base de Azure SQL está en pausa, la primera petición puede tardar más que eso.
- De los 4 cajones de `cajones`, el backend solo registra los que cambiaron de estado.
- `hora` va en UTC. Si no se manda, el backend usa la hora en que llegó el mensaje.
- `foto` es el nombre dentro del contenedor (la Pi usa `AAAA/MM/DD/placa_AAAAMMDD_HHMMSS.jpg`).
- `libres` es solo informativo: el backend decide con su propia base.
- **Estado de la pluma:** la Pi sube la pluma al recibir "abrir" y la baja sola a los 3 s, sin avisar. Mientras `Azure:ServiceBus:InferirEstadoPluma` sea `true` (es el valor por defecto), el backend registra "abierta" al responder "abrir" y "cerrada" 5 s después, para que la app lo muestre. Si algún día la Pi manda el evento `pluma`, se pone en `false`.
- Los mensajes de `comandos-maqueta` caducan en 1 minuto. Si la Pi estaba apagada, no recibe órdenes viejas.
- Un mensaje mal formado, con datos inválidos (por ejemplo, el cajón 9) o con un `evento` desconocido se manda directo a la cola de mensajes muertos (dead-letter) con el motivo, y no frena a los demás.
- Solo debe haber **una** API escuchando `eventos-maqueta`. Si dos APIs con la llave de Service Bus están prendidas, se reparten los mensajes entre ellas.

---

## 7. Reglas de entrada y salida (`ReglasAcceso`)

| Situación | Qué hace el sistema |
|---|---|
| La placa tiene una entrada abierta | Es una **salida**: registra la salida y abre. No pide cajones libres. |
| La placa no tiene entrada abierta | Es una **entrada**: abre solo si hay un cajón libre, sin importar la placa. |
| La misma placa se lee varias veces en 10 s | Ignora las lecturas repetidas. |
| La placa no se lee bien | Se registra como entrada con "placa no legible", abre si hay lugar y crea una alerta para corregirla. |
| Estacionamiento lleno | Niega la entrada, guarda la foto y crea la alerta `EntradaNegada`. |
| Un sensor cambia a ocupado | Asigna el cajón al acceso abierto más reciente que todavía no esté estacionado. |
| Un sensor cambia a libre | El acceso sigue abierto, marcado como "no estacionado", porque el auto puede estar cambiando de cajón. |

---

## 8. Servicios de Azure y su uso

| Servicio | Dónde se usa | Si no está configurado |
|---|---|---|
| Azure SQL Database | `Data/` (EF Core) y `Scripts/` (tablas) | En desarrollo se usa SQLite (archivo `estacionamiento-dev.db`, se crea solo). |
| Blob Storage | `Azure/Blob/` | Las fotos se guardan en una carpeta local. |
| Computer Vision (Read/OCR) | `Azure/ComputerVision/` | La placa se marca como "no legible". |
| Custom Vision | `Azure/CustomVision/`, por HTTP (el SDK está obsoleto) | El tipo queda como `Desconocido`. |
| Service Bus | `Azure/ServiceBus/` | El consumidor no arranca y los comandos solo se escriben en el log. |
| Azure SignalR Service | `Program.cs` (`AddAzureSignalR`) | Se usa SignalR local. |
| Azure Communication Services (Email) | `Azure/Correo/` (`ColaCorreos` los manda en segundo plano) | Los correos se escriben en la consola de la API (ahí sale el código de recuperación). |

**Estadísticas:** las gráficas de la app se calculan con la base de datos. Azure Monitor no se usa (el equipo no lo contempla).

---

## 9. Decisiones por confirmar

1. ✅ Azure SQL + EF Core (SQLite en desarrollo), ids Guid y tablas definidas en `Infrastructure/Scripts/`.
2. Login con JWT propio y contraseñas con BCrypt.
3. ✅ Estadísticas calculadas desde la base de datos. Sin Azure Monitor.
4. Implementaciones simuladas cuando falta la configuración de Azure.
5. ¿Se queda el registro público (`POST /api/auth/registro`)?
6. ¿Se quedan los endpoints de simulación?
