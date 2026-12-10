# Azure — Configuración completa del Alimentador Inteligente

Guía para montar en Azure todo lo que usa el proyecto: base de datos, backend, almacenamiento de archivos, panel de administración, el workspace de ML y los cuatro servicios de las funciones nuevas (correo de alertas, mapa de tiendas, cola de alertas e identificación de la mascota por foto). Todo con la **Azure CLI**, para que se pueda repetir y documentar en el README.

**Shell:** los comandos están escritos para **PowerShell 7** en Windows (`winget install -e --id Microsoft.PowerShell`). También funcionan en Windows PowerShell 5.1. Si alguien del equipo usa bash o fish, al final hay una tabla de equivalencias.

**Región:** todo va en **Canada Central** (`canadacentral`), la misma del workspace `spencerML`. Hay dos excepciones, y cada una se explica en su sección: el Static Web App del panel, que no existe en esa región (sección 9), y los servicios nuevos que la suscripción no ofrezca ahí (sección 5).

---

## Ruta rápida (automatizada)

`aprovisionar.ps1` hace todo lo de esta guía en orden y es **idempotente**: revisa qué existe y solo crea lo que falta. Si un paso falla, se corrige la causa y se vuelve a correr sin repetir lo ya hecho. Las secciones de abajo quedan como referencia de lo que hace cada paso.

```powershell
cd Alimentador\Embebidos\Azure
az login

# 1. Una sola vez: copiar la plantilla y poner la contraseña de PostgreSQL.
#    Si ya tienes un variables.ps1 de antes, déjalo: cargar-variables.ps1 completa lo nuevo con valores por defecto.
Copy-Item variables.example.ps1 variables.ps1   # solo si no existe
notepad variables.ps1

# 2. Revisar sin crear nada: qué existe, qué falta, proveedores, extensiones y si el modelo de OpenAI está en la región
.\aprovisionar.ps1 -SoloValidar

# 3. Todo: infraestructura, servicios, roles, app settings, migraciones, API, panel y verificación
.\aprovisionar.ps1 -Admin 'tu-correo@alumnos.upa.edu.mx'
```

| Opción | Para qué |
| --- | --- |
| `-SoloValidar` | Modo de solo lectura: no crea ni cambia nada |
| `-SinDeploy` | Solo infraestructura y configuración, sin migraciones ni publicar la API o el panel |
| `-Omitir Panel,DeployPanel` | Salta pasos por nombre |
| `-Admin 'correo'` | Correos que se vuelven administradores al iniciar sesión |

**Pasos:**
1. **Prerequisitos:** `az`, sesión, extensión `communication`, proveedores registrados, `dotnet` y `node`.
2. **GrupoRecursos**
3. **PostgreSQL:** servidor, firewall para Azure y para tu IP actual, y base `feeder`.
4. **Storage:** cuenta, tu permiso y contenedores.
5. **AppService:** plan B1, webapp .NET 10, WebSockets, Always On e identidad administrada con permiso al Blob.
6. **Panel:** Static Web App.
7. **Servicios** (`configurar-api.ps1`): correo, Maps, Service Bus, OpenAI, roles y app settings.
8. **Migraciones:** `dotnet ef database update`.
9. **DeployApi** (`deploy.ps1`): pruebas y zip deploy.
10. **DeployPanel:** compila el panel con la URL de la API y lo publica.
11. **Verificar:** espera `/health` y corre `verificar.ps1`.

**Al final** muestra una tabla con el estado y la duración de cada paso, y deja el registro en `logs/aprovisionar-<fecha>.log`, que Git ignora. Nunca imprime contraseñas, llaves ni la cadena de PostgreSQL.

**Lo que queda a mano:**
- **Cuota de Azure OpenAI:** si la suscripción no tiene cuota para el modelo en la región, `-SoloValidar` lo avisa. Cambia `$AOAI_LOC` o pide la cuota en el portal y vuelve a correr el script.
- **APK nuevo:** `cd ..\..\Frontend\mobile; npx eas-cli@latest build -p android --profile preview`.
- **Raspberry Pi y ESP32:** sección 11.

---

## 0. Qué va en Azure y qué no

| Recurso | Para qué | Plan sugerido | Costo aprox. |
| --- | --- | --- | --- |
| Grupo de recursos `rg-alimentador` | Agrupa todo; borrarlo borra todo | — | — |
| **Azure Database for PostgreSQL – Flexible Server** | BD del backend | Burstable **B1MS**, 32 GB | Gratis 750 h/mes los primeros 12 meses (si la cuenta es nueva); después ~US$13–15/mes |
| **App Service** (Linux) | API .NET 10 + SignalR + tareas en segundo plano | **B1** | ~US$13/mes de los créditos |
| **Storage Account** (Blob) | Fotos dudosas, fotos de identificación, modelos `.tflite` y firmware para OTA | Standard LRS | Centavos al mes |
| **Static Web Apps** | Panel de administradores (React + Fluent 2) | Free | Gratis |
| **Azure ML** (`spencerML`, ya existe) | Entrenar y versionar el modelo | Clúster CPU con mínimo 0 nodos | Solo mientras entrena |
| **Communication Services + Email** | Correo de las alertas importantes (sección 5.1) | Dominio administrado por Azure (`AzureManagedDomain`) | Sin cuota fija; se paga por correo enviado (centavos al mes) |
| **Azure Maps** | Pantalla de tiendas cercanas (sección 5.2) | **Gen2**, SKU **G2** | Unos miles de transacciones gratis al mes por API; después centavos |
| **Service Bus** | Cola de las alertas que después salen por push y correo (sección 5.3) | **Basic** | ~US$0.05 por millón de operaciones: centavos |
| **Azure OpenAI** | Identificar a la mascota por foto (sección 5.4) | **S0** con un deployment de `gpt-5.4-mini` GlobalStandard | ~US$0.15 por millón de tokens de entrada: menos de un centavo por foto |
| Contenedor `identificaciones` (dentro del Storage) | Fotos que se mandan a Azure OpenAI | — | Sin costo aparte del Storage |

**No hace falta en Azure:**

- **Azure SignalR Service**: con una sola instancia del App Service, SignalR corre dentro de la API.
- **Notification Hubs**: las notificaciones van por Expo (`exp.host`).
- **IoT Hub**: la Raspberry Pi habla con la API por HTTPS con su `X-Device-Id` / `X-Device-Key`; el ESP32 nunca toca Azure.

### Por qué B1 y no el plan gratis (F1)

El plan F1 no tiene **Always On** y solo da 60 min de CPU al día. Con eso:

- El `MaintenanceJob` (ajuste nocturno, alertas de "no ha comido", comandos vencidos) se detiene cuando la app se descarga por inactividad.
- La Pi consulta comandos cada 5 s, lo que consume la cuota de CPU diaria y la app se apaga a media tarde.

B1 cuesta unos US$13/mes: con los US$100 de Azure for Students alcanza para todo el cuatrimestre. Si quieren ahorrar, pueden usar F1 mientras desarrollan y cambiar a B1 antes de la demostración (`az appservice plan update -g $RG -n $PLAN --sku B1`).

---

## 1. Antes de empezar

1. Activar **Azure for Students** con el correo de la UPA (si no lo tienen ya por el workspace de ML).
2. Instalar la CLI, **cerrar y abrir PowerShell** (para que encuentre `az`) y entrar:

```powershell
winget install -e --id Microsoft.AzureCLI
# cierra y vuelve a abrir la terminal
az login
az account show --query "{suscripcion:name, id:id}" -o table
```

3. **Permitir scripts locales.** Windows bloquea por defecto los `.ps1`, y aquí se usan dos (`variables.ps1` y el `Activate.ps1` del entorno de Python). Una sola vez:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

4. **Región: Canada Central**, igual que `spencerML`. Así el Blob (fotos dudosas) y el ML quedan juntos y no hay cargos por mover datos entre regiones. Para confirmar:

```powershell
az ml workspace list --query "[].{nombre:name, grupo:resourceGroup, region:location}" -o table
```

> Las suscripciones de estudiante a veces solo permiten ciertas regiones o ciertos tamaños por región. Si un comando falla con `RequestDisallowedByAzure`, `LocationNotAvailableForResourceType` o falta de cuota (por ejemplo al crear el PostgreSQL B1MS), prueben **`canadaeast`** y, si tampoco, `eastus`. Pueden mezclar regiones; lo ideal es que al menos la API y la BD queden en la misma.

5. **Variables.** Guárdalas en `azure/variables.ps1` y agrega ese archivo al `.gitignore` (lleva la contraseña de la BD):

```powershell
# azure/variables.ps1 — cargar con:  . .\azure\variables.ps1   (punto, espacio, ruta)
$RG       = 'rg-alimentador'
$LOC      = 'canadacentral'                    # misma región que spencerML
$SUFIJO   = 'upa4821'                          # pon un número tuyo una sola vez y no lo cambies
$PG       = "pg-alimentador-$SUFIJO"
$PG_ADMIN = 'feederadmin'
$PG_PASS  = 'Cambia-Esta-Clave-2026!'          # ver reglas abajo
$PLAN     = 'plan-alimentador'
$API      = "api-alimentador-$SUFIJO"          # quedará como https://<API>.azurewebsites.net
$ST       = 'stalimentador' + $SUFIJO.Replace('-', '')   # solo minúsculas y números, máx. 24
$SWA      = 'admin-alimentador'
$SWA_LOC  = 'eastus2'                          # Static Web Apps no existe en Canada Central
$PG_CONN  = "Host=$PG.postgres.database.azure.com;Port=5432;Database=feeder;Username=$PG_ADMIN;Password=$PG_PASS;Ssl Mode=Require"
```

**Reglas de la contraseña:** mínimo 8 caracteres con mayúsculas, minúsculas, números y símbolo, y **sin** `& | ^ < > % " ;`. En Windows `az` es un `.cmd` que pasa por `cmd.exe`, y esos caracteres se interpretan antes de llegar a Azure; el `;` además rompe la cadena de conexión. Símbolos seguros: `! - _ . @ # *`.

Los nombres de los servicios nuevos (`$ACS`, `$ACS_EMAIL`, `$ACS_DOMINIO`, `$ACS_DATOS`, `$MAPS`, `$SB`, `$SB_COLA`, `$AOAI`, `$AOAI_LOC`, `$AOAI_MODELO`, `$AOAI_VERSION`, `$AOAI_SKU`, `$AOAI_CAPACIDAD`) ya vienen en `azure/variables.example.ps1`, todos derivados de `$SUFIJO`: cópialos a tu `variables.ps1` sin cambiarles la forma.

Las comillas importan en PowerShell: `'simples'` es texto literal; `"dobles"` reemplaza las variables. Por eso la contraseña va entre simples y las cadenas que arman nombres van entre dobles.

Para elegir el sufijo puedes usar `Get-Random -Minimum 1000 -Maximum 99999` una vez y escribir el resultado en el archivo. Si lo generas dentro del archivo, cada carga daría nombres distintos y ya no encontrarías tus recursos.

```powershell
. .\azure\variables.ps1
"$SUFIJO $ST"
```

Cada terminal nueva necesita volver a cargar el archivo. Tiene que ser con **punto y espacio** al inicio (*dot-sourcing*); si lo ejecutas como `.\azure\variables.ps1`, las variables se pierden al terminar.

6. Crear el grupo de recursos:

```powershell
az group create -n $RG -l $LOC
```

---

## 2. PostgreSQL (Flexible Server)

```powershell
$MI_IP = Invoke-RestMethod https://api.ipify.org     # siempre devuelve IPv4, que es la que acepta el firewall
$MI_IP

az postgres flexible-server create `
  -g $RG -n $PG -l $LOC `
  --tier Burstable --sku-name Standard_B1ms `
  --storage-size 32 --version 17 `
  --admin-user $PG_ADMIN --admin-password $PG_PASS `
  --public-access $MI_IP `
  --backup-retention 7

# Permitir que los servicios de Azure (el App Service) se conecten
az postgres flexible-server firewall-rule create `
  -g $RG --server-name $PG --name PermitirAzure `
  --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0

# Base de datos de la app
az postgres flexible-server db create -g $RG --server-name $PG --name feeder
```

El acento grave (`` ` ``) al final de la línea continúa el comando en la siguiente. **No puede haber ningún espacio después de él**; si copias y algo falla con "missing argument", revisa eso primero.

El `create` tarda entre 5 y 10 minutos y puede preguntar `(y/n)`; contesta `y`.

Si la versión 17 no está disponible en la región, revisen con `az postgres flexible-server list-skus -l $LOC -o table` y usen la más reciente que aparezca (16 también funciona con Npgsql y EF Core).

La cadena de conexión ya quedó en `$PG_CONN` (Azure exige SSL, por eso lleva `Ssl Mode=Require`).

Para comprobar:

```powershell
az postgres flexible-server show -g $RG -n $PG --query "{estado:state, version:version, host:fullyQualifiedDomainName}" -o table
az postgres flexible-server firewall-rule list -g $RG --server-name $PG -o table
az postgres flexible-server db list -g $RG --server-name $PG --query "[].name" -o tsv
```

Notas:

- La regla `0.0.0.0` deja pasar a **cualquier** servicio dentro de Azure, no solo al suyo; para un proyecto escolar es aceptable porque la BD sigue protegida por usuario y contraseña. La alternativa sin esa regla es una red virtual privada, que no entra en el plan B1 sin costo extra.
- Cada integrante que quiera conectarse desde su casa (DBeaver, pgAdmin, migraciones) agrega su IP:

```powershell
$IP = Invoke-RestMethod https://api.ipify.org
az postgres flexible-server firewall-rule create -g $RG --server-name $PG `
  --name casa-diego --start-ip-address $IP --end-ip-address $IP
```

En las versiones recientes de la CLI, los comandos `firewall-rule` y `db` usan `--server-name` (`-s`) para el servidor y `--name` (`-n`) para la regla o la base de datos. En versiones viejas era distinto (`-n` servidor, `--rule-name` regla, `-d` base de datos). Si te da `the following arguments are required`, revisa tu versión con `az version` y actualiza con `az upgrade`.

- Para ahorrar créditos fuera de clases: `az postgres flexible-server stop -g $RG -n $PG` (Azure lo vuelve a encender solo después de 7 días).
- Si cambias la contraseña en `variables.ps1` después de crear el servidor: `az postgres flexible-server update -g $RG -n $PG --admin-password $PG_PASS`.

### Aplicar las migraciones

Desde la carpeta del backend, con tu IP ya permitida:

```powershell
dotnet tool update --global dotnet-ef        # debe quedar en 10.x
dotnet ef database update --project AlimentadorInteligente.Infrastructure `
  --startup-project AlimentadorInteligente.API --connection $PG_CONN
dotnet ef migrations list --project AlimentadorInteligente.Infrastructure `
  --startup-project AlimentadorInteligente.API --connection $PG_CONN   # ninguna debe decir (Pending)
```

---

## 3. Storage Account (Blob)

```powershell
az storage account create -g $RG -n $ST -l $LOC `
  --sku Standard_LRS --kind StorageV2 `
  --min-tls-version TLS1_2 `
  --allow-blob-public-access false

# Darte permiso a ti para crear contenedores sin usar llaves
$ST_ID = az storage account show -g $RG -n $ST --query id -o tsv
$YO    = az ad signed-in-user show --query id -o tsv
az role assignment create --assignee $YO --role "Storage Blob Data Contributor" --scope $ST_ID
```

Espera 1–2 minutos a que el permiso se propague y crea los contenedores (todos privados):

```powershell
# 'ota' e 'identificaciones' los usa el backend; configurar-api.ps1 también los crea
foreach ($c in 'fotos-dudosas', 'modelos', 'firmware', 'ota', 'identificaciones') {
    az storage container create --account-name $ST -n $c --auth-mode login
}
```

| Contenedor | Quién escribe | Quién lee |
| --- | --- | --- |
| `fotos-dudosas` | La Pi (con URL SAS que le da la API) | Ustedes, para revisar y armar el siguiente dataset |
| `modelos` | Ustedes, después de entrenar | La Pi, para la OTA del modelo |
| `firmware` | Ustedes / GitHub Actions | La Pi, para la OTA del firmware |
| `ota` | `deploy.ps1` y ustedes (firmware y modelo vigentes) | La Pi, con la URL SAS de `/api/device/ota/latest` |
| `identificaciones` | La API, con la foto que sube el usuario | La API, con una URL SAS de 15 minutos para mostrarla |

### Borrar fotos dudosas viejas (RNF-10, privacidad)

`azure/lifecycle.json`:

```json
{
  "rules": [
    {
      "enabled": true,
      "name": "borrar-fotos-dudosas",
      "type": "Lifecycle",
      "definition": {
        "filters": { "blobTypes": ["blockBlob"], "prefixMatch": ["fotos-dudosas/"] },
        "actions": { "baseBlob": { "delete": { "daysAfterModificationGreaterThan": 90 } } }
      }
    }
  ]
}
```

```powershell
az storage account management-policy create -g $RG --account-name $ST --policy '@azure/lifecycle.json'
```

El `@archivo` va **entre comillas**: sin ellas, PowerShell interpreta `@azure` como *splatting* de una variable y falla. Pasar el JSON en un archivo también evita el problema de PowerShell con las comillas dobles dentro de argumentos.

---

## 4. App Service (backend .NET 10)

```powershell
az appservice plan create -g $RG -n $PLAN -l $LOC --is-linux --sku B1

az webapp create -g $RG -p $PLAN -n $API --runtime "DOTNETCORE:10.0"
```

Si `DOTNETCORE:10.0` no aparece, revisa los disponibles con `az webapp list-runtimes --os linux` y usa el de .NET 10 que salga.

### Si sale `Operation cannot be completed without additional quota`

Las suscripciones de estudiante suelen tener cuota **0** de App Service en algunas regiones (pasó en Canada Central). El plan puede ir en otra región aunque la BD y el Blob se queden en Canada Central; el grupo de recursos no cambia. Este ciclo prueba regiones en orden de cercanía y se detiene en la primera que acepte:

```powershell
foreach ($r in 'canadaeast', 'eastus', 'eastus2', 'centralus', 'southcentralus', 'westus2', 'westus3') {
    Write-Host "Probando $r..."
    az appservice plan create -g $RG -n $PLAN -l $r --is-linux --sku B1 -o none 2>$null
    if ($LASTEXITCODE -eq 0) { Write-Host "Plan creado en $r"; $API_LOC = $r; break }
}
$API_LOC
```

Después sigue con `az webapp create` igual: la app toma la región del plan. Agrega `$API_LOC = '<región>'` a `variables.ps1` para recordarla.

Con la API en otra región, cada consulta a la BD tarda unos milisegundos más (canadaeast o eastus: ~15–30 ms) y el tráfico entre regiones cuesta centavos al mes; para este proyecto no se nota.

Si ninguna región acepta B1:

- Prueben `--sku F1` en Canada Central para desarrollar (con las limitaciones de la sección 0) y pidan cuota.
- Para pedir cuota: portal → **Quotas** (https://aka.ms/azure-quota) → proveedor **App Service** → región → *New Quota Request* por 1 instancia B1. En cuentas de estudiante puede tardar o rechazarse.

### Ajustes de la plataforma

```powershell
az webapp update -g $RG -n $API --https-only true

az webapp config set -g $RG -n $API `
  --web-sockets-enabled true `
  --always-on true `
  --http20-enabled true `
  --min-tls-version 1.2 `
  --ftps-state Disabled

# El App Service revisa /health y reinicia la app si deja de responder
az webapp config set -g $RG -n $API --generic-configurations healthCheckPath=/health
```

`--generic-configurations` acepta `clave=valor`; así no hay que pasar JSON, que en PowerShell pierde las comillas dobles al llegar a `az`.

- **WebSockets** es necesario para SignalR (`/hubs/feeder`); sin él cae a long polling.
- **Always On** mantiene vivo el `MaintenanceJob`.
- El `/health` también lo usa la Pi para detectar si hay internet (sección 8.3 de los requerimientos).

### Identidad administrada (para el Blob sin llaves)

```powershell
$API_PRINCIPAL = az webapp identity assign -g $RG -n $API --query principalId -o tsv
az role assignment create --assignee $API_PRINCIPAL --role "Storage Blob Data Contributor" --scope $ST_ID
```

Con esto la API genera URLs SAS firmadas con su identidad; no hay ninguna llave de la cuenta de almacenamiento en la configuración.

### Variables de configuración

Windows no trae `openssl`; la clave JWT se genera con .NET (funciona en PowerShell 5.1 y 7):

```powershell
$bytes = New-Object byte[] 48
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$JWT_KEY = [Convert]::ToBase64String($bytes)

az webapp config appsettings set -g $RG -n $API --settings `
  ASPNETCORE_ENVIRONMENT=Production `
  "ConnectionStrings__Default=$PG_CONN" `
  "Jwt__Key=$JWT_KEY" `
  Jwt__Issuer=petfeeder-api `
  Jwt__Audience=petfeeder-app `
  Feeder__TimeZone=America/Mexico_City `
  "Storage__BlobEndpoint=https://$ST.blob.core.windows.net" `
  WEBSITE_TIME_ZONE=America/Mexico_City
```

Comprueba que la cadena de conexión llegó completa (debe terminar en `Ssl Mode=Require`):

```powershell
az webapp config appsettings list -g $RG -n $API --query "[?name=='ConnectionStrings__Default'].value" -o tsv
```

El CORS del panel (`Cors__Origenes__0`) se agrega en la sección 9, cuando ya tengas su URL. Los endpoints de los servicios de la sección 5 los escribe `configurar-api.ps1`; no hay que copiarlos a mano.

En .NET, `__` equivale a `:`; por eso `Jwt__Key` llena `Jwt:Key` del `appsettings.json`. Los valores de Azure **reemplazan** a los del archivo, así que en Git nunca va la clave real. La `$JWT_KEY` solo vive en Azure; si cierras la terminal no pasa nada, no la necesitas de nuevo (cambiarla cierra la sesión de todos los usuarios).

Aunque el servidor esté en Canadá, la zona horaria de la lógica es la de México: el backend guarda todo en UTC y convierte con `Feeder__TimeZone`.

---

## 5. Servicios de alertas, mapas, correo e identificación por foto

Cuatro servicios para las funciones nuevas: el correo de las alertas, el mapa de tiendas cercanas, la cola de alertas y el modelo de visión que identifica a la mascota. Todos van en `$LOC` y en el mismo grupo de recursos, y los que lo necesitan dan permiso a la **identidad administrada del App Service** de la sección 4.

Si la suscripción todavía no tiene registrados los proveedores, se registran una vez (si ya lo están, el comando no hace nada):

```powershell
foreach ($p in 'Microsoft.Communication', 'Microsoft.Maps', 'Microsoft.ServiceBus', 'Microsoft.CognitiveServices') {
    az provider register -n $p --wait
}
```

Estos comandos se pueden correr a mano; `azure/configurar-api.ps1` hace lo mismo (crea lo que falte, asigna los roles y copia endpoints y nombres al App Service), así que están aquí para entenderlo y para poder repetirlo paso a paso.

### 5.1 Correo de las alertas (Communication Services + Email)

```powershell
# Recurso de Communication Services: el "sobre" y el endpoint que usa el backend
az communication create -g $RG -n $ACS -l global --data-location $ACS_DATOS

# Servicio de correo
az communication email create -g $RG -n $ACS_EMAIL -l global --data-location $ACS_DATOS

# Dominio administrado por Azure: viene verificado, no hay dominio que comprar ni DNS que tocar
az communication email domain create -g $RG --email-service-name $ACS_EMAIL `
  -n $ACS_DOMINIO --domain-management AzureManaged

# El dominio tiene que quedar vinculado al recurso de Communication Services para poder enviar
$DOMINIO_ID = az communication email domain show -g $RG --email-service-name $ACS_EMAIL `
  -n $ACS_DOMINIO --query id -o tsv
az communication update -g $RG -n $ACS --linked-domains $DOMINIO_ID
```

`-l global` es lo correcto: los recursos de Communication Services son globales. La región que se elige de verdad es el `--data-location`, que decide en qué geografía se procesan los correos (`United States`, `Europe`, `Asia Pacific`, …; la lista exacta la imprime `az communication email create --help`). México no aparece en esa lista, así que se usa la más cercana; el data-location no cambia el grupo de recursos ni la latencia de la API.

Los dos datos que necesita el backend:

```powershell
$EMAIL_ENDPOINT = az communication show -g $RG -n $ACS --query hostName -o tsv
$EMAIL_DOMINIO  = az communication email domain show -g $RG --email-service-name $ACS_EMAIL `
  -n $ACS_DOMINIO --query fromSenderDomain -o tsv

$EMAIL_ENDPOINT                  # → https://acs-alimentador-XXXX.xxxx.communication.azure.com
"DoNotReply@$EMAIL_DOMINIO"      # → DoNotReply@xxxxxxxx-....azurecomm.net
```

`hostName` ya viene con `https://` y es el valor de `Email__Endpoint`; el remitente completo va en `Email__Remitente`. El prefijo `DoNotReply` lo fija Azure en un dominio administrado: para usar `alertas@alimentador.mx` habría que registrar un dominio propio y pegar los registros SPF y DKIM que da el portal.

Alternativa si la suscripción no permite autenticar el correo con la identidad administrada: el recurso también acepta una cadena de conexión.

```powershell
az communication list-key -g $RG -n $ACS --query primaryConnectionString -o tsv
```

Ese valor **es una llave**: va como app setting `Email__ConnectionString` y nunca al repositorio. `configurar-api.ps1` no lo escribe; si lo necesitan, se agrega a mano:

```powershell
az webapp config appsettings set -g $RG -n $API --settings "Email__ConnectionString=<cadena>" -o none
```

Comprobar:

```powershell
az communication show -g $RG -n $ACS --query '{estado:properties.provisioningState, endpoint:hostName}' -o table
az communication email domain show -g $RG --email-service-name $ACS_EMAIL -n $ACS_DOMINIO `
  --query '{remitente:fromSenderDomain, estado:verificationStatus}' -o table
```

Costo: el dominio administrado no se cobra y el envío se factura por correo (fracción de centavo); con el volumen de las alertas de un cuatrimestre son centavos.

### 5.2 Azure Maps (pantalla de tiendas cercanas)

```powershell
az maps account create -g $RG -n $MAPS -l $LOC --sku G2 --kind Gen2

$MAPS_ID        = az maps account show -g $RG -n $MAPS --query id -o tsv
$MAPS_CLIENT_ID = az maps account show -g $RG -n $MAPS --query properties.uniqueId -o tsv

az role assignment create --assignee $API_PRINCIPAL --role "Azure Maps Data Reader" --scope $MAPS_ID
```

`$API_PRINCIPAL` es el `principalId` de la identidad administrada del App Service (sección 4; `configurar-api.ps1` lo crea si falta).

- Gen2 es la única generación que se vende: `--sku G2` y `--kind Gen2` van juntos. Las cuentas viejas eran Gen1 con SKU S0/S1 y las migró Azure solo.
- `properties.uniqueId` es el `AzureMaps__ClientId`: con él y el scope `https://atlas.microsoft.com/.default`, tanto la API como el Web SDK del móvil piden token a Entra ID, sin llaves. Si tu versión de la CLI imprime el `uniqueId` en la raíz del JSON, `--query uniqueId` da lo mismo (el script de configuración prueba las dos formas).
- Cuando todo funcione con el token, se puede apagar la autenticación por llave: `az maps account update -g $RG -n $MAPS --disable-local-auth true`. Si la apagan, `AzureMaps__SubscriptionKey` deja de servir.
- Para probar en una PC sin rol asignado: `az maps account keys list -g $RG -n $MAPS --query primaryKey -o tsv` y ese valor va en `AzureMaps__SubscriptionKey` (solo desarrollo, nunca en Git).

Comprobar:

```powershell
az maps account show -g $RG -n $MAPS --query '{estado:properties.provisioningState, sku:sku.name, clientId:properties.uniqueId}' -o table
az role assignment list --assignee $API_PRINCIPAL --scope $MAPS_ID --query '[].roleDefinitionName' -o tsv
```

Costo: Gen2 cobra por transacción y cada API trae un margen gratis al mes (unas 5,000 transacciones en las de mapa base y búsqueda, según la página de precios vigente). La pantalla de tiendas no llega ni al 10 % de eso.

### 5.3 Service Bus (cola de alertas)

```powershell
az servicebus namespace create -g $RG -n $SB -l $LOC --sku Basic

az servicebus queue create -g $RG --namespace-name $SB -n $SB_COLA `
  --max-delivery-count 10 --lock-duration PT1M

$SB_ID = az servicebus namespace show -g $RG -n $SB --query id -o tsv
az role assignment create --assignee $API_PRINCIPAL --role "Azure Service Bus Data Sender"   --scope $SB_ID
az role assignment create --assignee $API_PRINCIPAL --role "Azure Service Bus Data Receiver" --scope $SB_ID
```

- **Basic** es lo que pide una cola de alertas: solo colas (ni temas, ni sesiones, ni particiones) y sin cuota fija, ~US$0.05 por millón de operaciones.
- `--max-delivery-count 10`: un mensaje que falla 10 veces va a la cola de no entregados (`$deadletterqueue`). En Basic el *dead-letter* de los mensajes vencidos está siempre encendido; en Standard y Premium se controla con `--enable-dead-lettering-on-message-expiration true`.
- `--lock-duration PT1M` es el valor por defecto (mínimo `PT5S`, máximo `PT5M`); queda explícito para que se lea en el comando.
- La deduplicación real (`--enable-duplicate-detection`) pide Standard como mínimo; con Basic la idempotencia la da `Alerta.NotificadaEn`, que es lo que revisa el consumidor.
- Van **dos roles**: *Data Sender* para publicar desde la API y *Data Receiver* para el proceso en segundo plano que despacha push y correo. Es la misma identidad, de ahí que necesite los dos.

El nombre que espera la app es `$SB.servicebus.windows.net`, que va en `ServiceBus__FullyQualifiedNamespace`, y `$SB_COLA` en `ServiceBus__Cola`. Si no se configura, el backend despacha la alerta dentro del mismo proceso: así funciona en local y en las pruebas.

Comprobar:

```powershell
az servicebus namespace show -g $RG -n $SB --query '{estado:status, endpoint:serviceBusEndpoint}' -o table
az servicebus queue show -g $RG --namespace-name $SB -n $SB_COLA `
  --query '{estado:status, reintentos:maxDeliveryCount, bloqueo:lockDuration, enEspera:countDetails.activeMessageCount, noEntregados:countDetails.deadLetterMessageCount}' -o table
```

### 5.4 Azure OpenAI (identificación por foto)

Primero, confirmar que el modelo existe en la región (la tabla trae nombre, versión y SKU de cada modelo):

```powershell
az cognitiveservices model list -l $AOAI_LOC -o table
```

```powershell
az cognitiveservices account create -g $RG -n $AOAI -l $AOAI_LOC `
  --kind OpenAI --sku S0 --custom-domain $AOAI --yes

az cognitiveservices account deployment create -g $RG -n $AOAI `
  --deployment-name $AOAI_MODELO --model-format OpenAI `
  --model-name $AOAI_MODELO --model-version $AOAI_VERSION `
  --sku-name $AOAI_SKU --sku-capacity $AOAI_CAPACIDAD

$AOAI_ID = az cognitiveservices account show -g $RG -n $AOAI --query id -o tsv
az role assignment create --assignee $API_PRINCIPAL --role "Cognitive Services OpenAI User" --scope $AOAI_ID
```

- `--kind OpenAI` es Azure OpenAI; `--sku S0` es el único nivel que hay.
- `--custom-domain $AOAI` (con el `--yes`, porque no se puede cambiar después) deja el endpoint como `https://$AOAI.openai.azure.com/`. Sin él, el endpoint lleva un hash delante y sale igual en `properties.endpoint`, que es lo único que lee el backend.
- El **nombre del deployment** es el que va en `AzureOpenAI__Deployment`; `--model-name` y `--model-version` son el modelo real. Se pueden cambiar sin tocar el código: edita `$AOAI_MODELO` / `$AOAI_VERSION` en `variables.ps1` y vuelve a correr el `deployment create` con otro nombre.
- `--sku-capacity 10` son 10 mil tokens por minuto con `GlobalStandard`. Si sale un error de cuota, baja `$AOAI_CAPACIDAD` a 1.
- **Si `gpt-5.4-mini` no está en `$LOC`**: igual que con el Static Web App, el recurso puede vivir en otra región. Pon `$AOAI_LOC = 'eastus2'` (o `westus3`) en `variables.ps1` y crea la cuenta ahí; el backend solo necesita el endpoint y una llamada por foto no se nota con 30–60 ms más. Los demás recursos se quedan donde están.

Comprobar:

```powershell
az cognitiveservices account show -g $RG -n $AOAI --query '{estado:properties.provisioningState, endpoint:properties.endpoint}' -o table
az cognitiveservices account deployment list -g $RG -n $AOAI `
  --query '[].{deployment:name, modelo:properties.model.name, version:properties.model.version, sku:sku.name}' -o table
```

Costo: `gpt-5.4-mini` cobra ~US$0.15 por millón de tokens de entrada y ~US$0.60 por millón de salida. Una foto con su respuesta gasta del orden de 1–2 mil tokens, así que cada identificación cuesta menos de un centavo.

### 5.5 Cómo queda en el App Service

```powershell
.\configurar-api.ps1
```

Ese script crea lo que falte, asigna los cuatro roles (Maps, Service Bus y Azure OpenAI) y escribe estos app settings (ninguno es secreto):

| App setting | De dónde sale |
| --- | --- |
| `Email__Endpoint` | `hostName` del recurso de Communication Services |
| `Email__Remitente` | `DoNotReply@` + `fromSenderDomain` del dominio |
| `AzureMaps__ClientId` | `uniqueId` de la cuenta de Maps (alternativa: `AzureMaps__SubscriptionKey`, solo desarrollo) |
| `ServiceBus__FullyQualifiedNamespace` | `$SB.servicebus.windows.net` |
| `ServiceBus__Cola` | `$SB_COLA` (`alertas`) |
| `AzureOpenAI__Endpoint` | `properties.endpoint` de la cuenta |
| `AzureOpenAI__Deployment` | `$AOAI_MODELO` (`gpt-5.4-mini`) |

Después, `.\verificar.ps1` comprueba que existan los servicios, la cola con sus 10 reintentos, el deployment, los roles de la identidad y esos app settings.

---

## 6. Cómo se usa cada servicio desde la app

Sirve para saber qué se rompe si falta un recurso y qué pantalla revisar en la demostración.

| Servicio | Pantalla o acción del usuario | Qué pasa por detrás |
| --- | --- | --- |
| **Blob Storage** (`identificaciones`) | *Identificar mascota*: el usuario toma o elige una foto | La API guarda `identificaciones/{usuarioId}/{guid}.jpg` y devuelve una URL SAS de 15 minutos en `fotoUrl` |
| **Azure OpenAI** | La misma pantalla, después de subir la foto | `POST /api/identificaciones` manda la imagen al deployment y la respuesta llena especie, raza, tamaño, alimentación, hábitat, temperamento y cuidados |
| **Blob Storage** (`ota`) | Cuando la Pi busca firmware o modelo nuevo | `/api/device/ota/latest` firma una URL SAS de lectura de 1 hora; la Pi descarga y valida el SHA-256 |
| **Service Bus** (cola `alertas`) | Campana, notificación push y correo de la alerta | La API guarda la alerta, manda SignalR y publica `{ "alertaId": 123 }`; un servicio en segundo plano consume la cola y despacha push (Expo) y correo |
| **Azure Maps** | *Tiendas cercanas*: mapa con las tiendas que venden el alimento | La app manda su GPS a `/api/tiendas/cercanas`; la API consulta Maps, ordena por distancia y devuelve hasta 60. `/api/tiendas/credencial-mapa` entrega el token de Entra ID que usa el Web SDK dentro del WebView |
| **Email (Communication Services)** | *Ajustes* → interruptor "Recibir alertas por correo" | `PUT /api/auth/preferencias` guarda `Usuario.RecibirAlertasEmail`. Solo se manda correo de los tipos importantes (no comió, atasco, tolva baja, alimentador sin conexión, gateway sin conexión), uno por destinatario y sin exponer el correo de los demás |

Si un servicio no está configurado, la app no se cae: tiendas e identificación responden **503** con `ProblemDetails` (la app muestra "no disponible") y las alertas se despachan dentro del mismo proceso, sin correo. Eso permite que alguien levante el backend en local con solo PostgreSQL y el Storage.

---

## 7. Cambios en el backend para producción

### 7.1 `/health`, CORS desde la configuración y Scalar

En `Program.cs`:

```csharp
// Servicios
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();          // paquete Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore

var origins = cfg.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:8081", "http://localhost:5173"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// ...

app.MapHealthChecks("/health").AllowAnonymous();
```

```powershell
dotnet add PetFeeder.Api package Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore
```

Si el maestro quiere revisar la documentación en el servidor, saquen `MapOpenApi()` y `MapScalarApiReference()` del `if (IsDevelopment())`. Es documentación de la API, no expone datos.

### 7.2 Blob Storage: URLs SAS para la Pi

```powershell
dotnet add PetFeeder.Api package Azure.Storage.Blobs
dotnet add PetFeeder.Api package Azure.Identity
```

`Services/BlobService.cs`:

```csharp
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Sas;

namespace PetFeeder.Api.Services;

public class BlobService
{
    private readonly BlobServiceClient _client;

    public BlobService(IConfiguration cfg) =>
        // En Azure usa la identidad administrada; en tu PC usa tu sesión de `az login`
        _client = new BlobServiceClient(new Uri(cfg["Storage:BlobEndpoint"]!), new DefaultAzureCredential());

    /// URL para que la Pi suba UNA foto. Válida 10 minutos, solo escritura.
    public Task<Uri> UploadUrlAsync(Guid deviceId, string eventId) =>
        SasAsync("fotos-dudosas", $"{deviceId}/{eventId}.jpg",
                 BlobSasPermissions.Create | BlobSasPermissions.Write, TimeSpan.FromMinutes(10));

    /// URL para que la Pi descargue un modelo o firmware. Válida 1 hora, solo lectura.
    public Task<Uri> DownloadUrlAsync(string container, string blobName) =>
        SasAsync(container, blobName, BlobSasPermissions.Read, TimeSpan.FromHours(1));

    private async Task<Uri> SasAsync(string container, string blobName, BlobSasPermissions perms, TimeSpan ttl)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(-5);
        var end = DateTimeOffset.UtcNow.Add(ttl);
        var key = await _client.GetUserDelegationKeyAsync(start, end);

        var sas = new BlobSasBuilder
        {
            BlobContainerName = container,
            BlobName = blobName,
            Resource = "b",
            StartsOn = start,
            ExpiresOn = end
        };
        sas.SetPermissions(perms);

        var blob = _client.GetBlobContainerClient(container).GetBlobClient(blobName);
        return new BlobUriBuilder(blob.Uri)
        {
            Sas = sas.ToSasQueryParameters(key, _client.AccountName)
        }.ToUri();
    }
}
```

Regístralo con `builder.Services.AddSingleton<BlobService>();` y agrega al controlador de dispositivo:

| Método | Ruta | Respuesta |
| --- | --- | --- |
| POST | `/api/device/photos/upload-url` `{ "eventId": "boot42-0011" }` | `{ "url": "https://...sas" }` |
| GET | `/api/device/ota/latest` | `{ "firmware": { "version", "url", "sha256" }, "model": { ... } }` |

La Pi sube la foto así:

```python
requests.put(url, data=open(ruta, "rb"), headers={"x-ms-blob-type": "BlockBlob", "Content-Type": "image/jpeg"}, timeout=30)
```

**Para probar en tu PC:** `az login` y el permiso "Storage Blob Data Contributor" de la sección 3 bastan; `DefaultAzureCredential` toma tu sesión.

---

## 8. Desplegar el backend

### Opción A — desde tu computadora (la más simple)

```powershell
Set-Location Alimentador\Backend            # ajusta a la ruta real en la rama AlimentadorBack
Remove-Item -Recurse -Force publish, api.zip -ErrorAction SilentlyContinue
dotnet publish PetFeeder.Api -c Release -o .\publish
tar -a -c -f api.zip -C publish .
az webapp deploy -g $RG -n $API --src-path api.zip --type zip
```

Se usa `tar` (viene con Windows 10 y 11) en lugar de `Compress-Archive` porque este último, en PowerShell 5.1, guarda las rutas del zip con `\`, y en el App Service de Linux las carpetas internas (`wwwroot`, `runtimes`) quedan como archivos con nombres raros. `tar -a` decide el formato por la extensión `.zip` y usa `/`.

Comprueba:

```powershell
Invoke-RestMethod "https://$API.azurewebsites.net/health"     # → Healthy
az webapp log tail -g $RG -n $API                               # logs en vivo (Ctrl+C para salir)
```

Un script para no repetirlo cada vez, `azure/deploy.ps1`:

```powershell
# Uso, desde la raíz del repo:  .\azure\deploy.ps1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\variables.ps1"

Push-Location (Join-Path $PSScriptRoot '..\Alimentador\Backend')
try {
    Remove-Item -Recurse -Force publish, api.zip -ErrorAction SilentlyContinue
    dotnet publish PetFeeder.Api -c Release -o .\publish
    if ($LASTEXITCODE -ne 0) { throw 'Falló dotnet publish' }

    tar -a -c -f api.zip -C publish .
    if ($LASTEXITCODE -ne 0) { throw 'Falló al crear el zip' }

    az webapp deploy -g $RG -n $API --src-path api.zip --type zip
    if ($LASTEXITCODE -ne 0) { throw 'Falló el despliegue' }
}
finally {
    Pop-Location
}

Invoke-RestMethod "https://$API.azurewebsites.net/health"
```

`$ErrorActionPreference = 'Stop'` no detiene el script cuando falla un programa externo (`dotnet`, `az`, `tar`); por eso se revisa `$LASTEXITCODE` después de cada uno. Ajusta la ruta de `Join-Path` si su backend está en otra carpeta.

### Opción B — GitHub Actions desde la rama `AlimentadorBack`

Solo si tienen permiso para crear **secrets** en el repo `ISC09B-INTEGRADOR` (normalmente lo tiene el dueño del repo o el profe). Si no, usen la opción A.

1. Descarga el perfil de publicación y guárdalo como secret `AZURE_API_PUBLISH_PROFILE`:

```powershell
az webapp deployment list-publishing-profiles -g $RG -n $API --xml | Set-Clipboard
```

(Queda copiado; pégalo en GitHub → Settings → Secrets and variables → Actions. Si sale un error de autenticación básica deshabilitada: `az resource update -g $RG --namespace Microsoft.Web --resource-type basicPublishingCredentialsPolicies --name scm --parent "sites/$API" --set properties.allow=true`.)

2. `.github/workflows/alimentador-backend.yml` **en la rama `AlimentadorBack`** (este archivo lo ejecuta GitHub con bash en sus servidores; no tiene que ver con tu shell):

```yaml
name: Alimentador backend
on:
  push:
    branches: [AlimentadorBack]
    paths: ["Alimentador/Backend/**"]
  workflow_dispatch:

jobs:
  deploy:
    runs-on: ubuntu-latest
    defaults:
      run:
        working-directory: Alimentador/Backend
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: "10.0.x"
      - run: dotnet test
      - run: dotnet publish PetFeeder.Api -c Release -o ${{ github.workspace }}/publish
      - uses: azure/webapps-deploy@v3
        with:
          app-name: api-alimentador-XXXX          # el valor de $API
          publish-profile: ${{ secrets.AZURE_API_PUBLISH_PROFILE }}
          package: ${{ github.workspace }}/publish
```

El filtro `paths` hace que solo se despliegue cuando cambia su carpeta, no por cambios de otros equipos.

---

## 9. Panel de administradores (Static Web Apps)

Static Web Apps solo existe en algunas regiones (`eastus2`, `centralus`, `westus2`, `westeurope`, `eastasia`), y **Canada Central no está entre ellas**. No importa: es contenido estático que se sirve desde una red global, y el grupo de recursos puede seguir en Canada Central; solo el recurso del panel va en `eastus2`.

```powershell
az staticwebapp create -g $RG -n $SWA -l $SWA_LOC --sku Free
$SWA_HOST = az staticwebapp show -g $RG -n $SWA --query defaultHostname -o tsv
$SWA_HOST                          # → xxx.azurestaticapps.net
```

Actualiza el CORS del backend con esa URL:

```powershell
az webapp config appsettings set -g $RG -n $API --settings "Cors__Origins__0=https://$SWA_HOST"
```

En el proyecto del panel (Vite + React + Fluent 2):

- `.env.production`: `VITE_API_URL=https://api-alimentador-XXXX.azurewebsites.net`
- `public/staticwebapp.config.json` para que las rutas de React Router no den 404 al recargar:

```json
{
  "navigationFallback": {
    "rewrite": "/index.html",
    "exclude": ["/assets/*", "*.{css,js,png,svg,ico,json}"]
  }
}
```

Desplegar sin tocar los secrets del repo, con el token del recurso:

```powershell
$SWA_TOKEN = az staticwebapp secrets list -g $RG -n $SWA --query properties.apiKey -o tsv
npm run build
npx '@azure/static-web-apps-cli' deploy .\dist --deployment-token $SWA_TOKEN --env production
```

El nombre del paquete va entre comillas por la misma razón que el `@archivo` de la sección 3.

El panel se protege con el mismo JWT del backend (el campo de administrador en la tabla Usuarios); Static Web Apps solo sirve los archivos.

---

## 10. Azure ML (`spencerML`)

El workspace ya existe en Canada Central. En vez de crear `ws-alimentador` como dice `modelo-alimentador.md`, apunten la CLI al suyo:

```powershell
az extension add -n ml --upgrade
$ML_RG = az ml workspace list --query "[?name=='spencerML'].resourceGroup" -o tsv
az configure --defaults group=$ML_RG workspace=spencerML
```

`az configure --defaults` cambia el grupo por defecto de **toda** la CLI. Los comandos de esta guía siempre pasan `-g $RG`, así que no se ven afectados.

El resto de `modelo-alimentador.md` (clúster `cpu-cluster` con `--min-instances 0`, `az ml data create`, entorno y `job.yml`) funciona en PowerShell con dos cambios:

- Los comandos de varias líneas con `\` al final se escriben con `` ` `` (o en una sola línea).
- El entorno de Python se crea y activa así:

```powershell
py -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install datasets requests pillow
```

Si `Standard_DS3_v2` no tiene cuota en Canada Central, revisen los tamaños disponibles con `az ml compute list-sizes -l canadacentral -o table` y usen otro de 4 vCPU (por ejemplo `Standard_D4s_v3`).

### Conectar las fotos dudosas al ML (opcional)

Para leer `fotos-dudosas` desde un notebook o un job sin descargarlas:

`azure/datastore-fotos.yml`:

```yaml
$schema: https://azuremlschemas.azureedge.net/latest/azureBlob.schema.json
name: fotos_dudosas
type: azure_blob
account_name: stalimentadorXXXX       # el valor de $ST
container_name: fotos-dudosas
```

```powershell
az ml datastore create -f azure/datastore-fotos.yml
```

Sin `credentials`, Azure ML usa la identidad de quien ejecuta; dale también "Storage Blob Data Reader" en la cuenta de almacenamiento a cada integrante que entrene. Como el Storage y `spencerML` están en la misma región, leer las fotos desde el ML no genera cargos de transferencia entre regiones.

### Publicar un modelo nuevo para OTA

```powershell
$MODELO = 'resultado\RUTA\outputs\modelo_int8.tflite'     # ajusta la ruta del job
az storage blob upload --account-name $ST -c modelos --auth-mode login `
  -n v3/modelo_int8.tflite -f $MODELO
(Get-FileHash $MODELO -Algorithm SHA256).Hash.ToLower()    # guárdalo en la BD con la versión
```

El `.ToLower()` deja el hash en minúsculas, igual que `sha256sum` en Linux, para que coincida con lo que calcule la Pi o el ESP32.

---

## 11. Raspberry Pi y app

Nada de esto se configura en el portal, pero depende de lo anterior:

| Dónde | Variable | Valor |
| --- | --- | --- |
| Gateway de la Pi (`/etc/alimentador/gateway.env`, permisos 600) | `API_URL` | `https://api-alimentador-XXXX.azurewebsites.net` |
| | `DEVICE_ID` / `DEVICE_KEY` | Los que devuelve `POST /api/devices` al registrar el alimentador |
| App React Native (`.env`) | `EXPO_PUBLIC_API_URL` | La misma URL de la API |
| Panel admin | `VITE_API_URL` | La misma URL de la API |

La Pi corre Linux: ahí los comandos siguen siendo de bash, aunque ustedes trabajen en Windows. `gateway.env` lo lee systemd con `EnvironmentFile=`, en formato `CLAVE=valor`. Si lo editan en Windows y lo copian a la Pi, guárdenlo con fin de línea **LF** (en VS Code, abajo a la derecha), porque con CRLF systemd lee los valores con un `\r` al final y la clave del dispositivo no coincide.

El certificado de `*.azurewebsites.net` es de una CA pública; Python en Raspberry Pi OS lo valida sin configurar nada.

La latencia de Aguascalientes a Canada Central ronda los 60–100 ms: no afecta la consulta de comandos cada 5 s ni el requisito de dispensado remoto en menos de 10 s (RNF-02).

---

## 12. No gastar los créditos

1. **Presupuesto con alerta:** portal → *Cost Management* → *Budgets* → nuevo presupuesto de US$25/mes en la suscripción, con alerta al 50 % y 90 % a sus correos.
2. Clúster de ML siempre con `--min-instances 0`.
3. Detener PostgreSQL cuando no lo usen por varios días (sección 2).
4. En vacaciones, bajar el App Service a F1: `az appservice plan update -g $RG -n $PLAN --sku F1`.
5. Los servicios de la sección 5 cobran por uso (correos enviados, transacciones de mapa, operaciones de la cola y tokens), no por existir: no hay que apagarlos ni borrarlos entre clases. Lo único que se acumula son las fotos de `identificaciones`, que conviene borrar cuando ya no se usen.
6. Al terminar el proyecto, después de la evaluación: `az group delete -n $RG` (borra todo menos el workspace de ML si está en otro grupo).

---

## 13. Lista de verificación

- [ ] `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`
- [ ] `azure/variables.ps1` con sufijo fijo, contraseña sin `& | ^ < > % " ;`, en el `.gitignore`
- [ ] Grupo de recursos en `canadacentral`
- [ ] PostgreSQL creado, regla `PermitirAzure` y la IP de cada integrante
- [ ] Migraciones aplicadas contra Azure
- [ ] Storage con `fotos-dudosas`, `modelos`, `firmware`, `ota` e `identificaciones`, todos privados
- [ ] Regla de borrado de fotos a los 90 días
- [ ] App Service B1 con .NET 10, HTTPS only, WebSockets, Always On y `/health`
- [ ] Identidad administrada con "Storage Blob Data Contributor"
- [ ] App settings: conexión (completa, hasta `Ssl Mode=Require`), `Jwt__Key`, zona horaria, Blob y CORS
- [ ] Contenedores `ota` e `identificaciones` creados
- [ ] Communication Services + Email con dominio `AzureManagedDomain` y remitente `DoNotReply@...`
- [ ] Azure Maps Gen2 (SKU G2) con el rol "Azure Maps Data Reader" para la identidad de la API
- [ ] Service Bus Basic con la cola `alertas` y los roles "Data Sender" y "Data Receiver"
- [ ] Azure OpenAI S0 con el deployment del modelo de visión y el rol "Cognitive Services OpenAI User"
- [ ] `configurar-api.ps1` corrido y `verificar.ps1` sin fallas
- [ ] Backend desplegado y `Invoke-RestMethod .../health` → `Healthy`
- [ ] Static Web App del panel en `eastus2`, con `staticwebapp.config.json` y CORS actualizado
- [ ] CLI de ML apuntando a `spencerML`
- [ ] Pi con `API_URL`, `DEVICE_ID` y `DEVICE_KEY` (archivo con fin de línea LF); app y panel con la URL de la API
- [ ] Presupuesto con alertas
- [ ] README con la URL de la API, del panel y estos comandos (criterio 8)

---

## 14. Equivalencias PowerShell ↔ bash ↔ fish

Para quien del equipo use Linux o macOS:

| PowerShell | bash / zsh | fish |
| --- | --- | --- |
| `$VAR = 'valor'` | `export VAR=valor` | `set -gx VAR valor` |
| `$VAR = comando` | `VAR=$(comando)` | `set VAR (comando)` |
| `. .\azure\variables.ps1` | `source azure/variables.sh` | `source azure/variables.fish` |
| `` ` `` al final de línea | `\` | `\` |
| `$SUFIJO.Replace('-', '')` | `${SUFIJO//-/}` | `string replace -a -- - '' $SUFIJO` |
| `Get-Random -Minimum 1000 -Maximum 99999` | `echo $RANDOM` | `random 1000 99999` |
| `foreach ($c in 'a','b') { ... }` | `for c in a b; do ... done` | `for c in a b` … `end` |
| `Invoke-RestMethod https://api.ipify.org` | `curl -4 -s https://ifconfig.me` | igual que bash |
| `tar -a -c -f api.zip -C publish .` | `cd publish && zip -r ../api.zip .` | igual que bash |
| `(Get-FileHash f -Algorithm SHA256).Hash.ToLower()` | `sha256sum f` | igual que bash |
| `'@azure/lifecycle.json'` (con comillas) | `@azure/lifecycle.json` | igual que bash |
| `.\.venv\Scripts\Activate.ps1` | `source .venv/bin/activate` | `source .venv/bin/activate.fish` |
| `--generic-configurations healthCheckPath=/health` | también acepta `'{"healthCheckPath": "/health"}'` | igual que bash |

Todo lo demás (`az ...`, `dotnet ...`, `npm ...`) se escribe igual en las tres.

---

## Fuentes

- [Azure for Students — servicios gratuitos](https://azure.microsoft.com/free/students)
- [Azure Database for PostgreSQL – Flexible Server](https://learn.microsoft.com/azure/postgresql/flexible-server/)
- [Desplegar ASP.NET Core en App Service](https://learn.microsoft.com/azure/app-service/quickstart-dotnetcore)
- [Azure CLI: diferencias de comillas entre shells](https://learn.microsoft.com/cli/azure/use-azure-cli-successfully-quoting)
- [SAS de delegación de usuario](https://learn.microsoft.com/azure/storage/blobs/storage-blob-user-delegation-sas-create-dotnet)
- [Azure Static Web Apps — configuración](https://learn.microsoft.com/azure/static-web-apps/configuration)
- [Azure Communication Services — correo](https://learn.microsoft.com/azure/communication-services/concepts/email/email-overview)
- [Dominio administrado por Azure para correo](https://learn.microsoft.com/azure/communication-services/quickstarts/email/add-azure-managed-domains)
- [Azure Maps — cuenta Gen2](https://learn.microsoft.com/azure/azure-maps/how-to-manage-account-keys) y [precios](https://azure.microsoft.com/pricing/details/azure-maps/)
- [Service Bus — colas desde la CLI](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-quickstart-cli)
- [Azure OpenAI — crear recurso y deployment](https://learn.microsoft.com/azure/ai-services/openai/how-to/create-resource)
- [Roles integrados de Azure](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles)
