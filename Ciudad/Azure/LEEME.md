# Crear todo en Azure con comandos (desde cero)

`crear_todo.sh` crea, configura y publica **todo** el proyecto en su suscripción, con un solo comando:

| Crea | Nombre |
|---|---|
| Grupo de recursos | `rg-crucesmart` |
| Cuenta de almacenamiento + contenedor privado `incidentes` | `stcrucesmart<sufijo>` |
| Service Bus Basic + colas `telemetria` y `alertas` + directiva `backend` | `ciudad-inteligente-bus-<sufijo>` |
| IoT Hub F1 + dispositivo `raspberry-cruce-01` + ruta a la cola `telemetria` | `ciudad-inteligente-hub-<sufijo>` |
| Azure SQL (oferta gratuita serverless) + `cruce_db` con sus tablas | `ciudad-inteligente-sql-<sufijo>` |
| Computer Vision (F0 gratis) | `ciudad-inteligente-vision-<sufijo>` |
| Notification Hubs (Free) + centro `alertas-cruce` | `ciudad-inteligente-notif-<sufijo>` |
| Plan App Service F1 Linux + 2 Web Apps .NET 10 | `ciudad-inteligente-usuarios-<sufijo>`, `ciudad-inteligente-alertas-<sufijo>` |
| Function App .NET 10 isolated (Consumo en Windows) | `ciudad-inteligente-telemetria-<sufijo>` |

Además genera las contraseñas y claves (JWT, clave del dispositivo, administrador de SQL), configura todas las variables de entorno, compila el código, lo publica y crea `Frontend/mobile/.env` con las URLs de Azure. El `<sufijo>` son 6 caracteres aleatorios, porque los nombres deben ser únicos en todo Azure.

## Pasos

### 0. (Solo si van "desde cero") Borrar lo que crearon antes a mano

Azure solo permite **un IoT Hub gratis (F1)** y **un Computer Vision gratis (F0)** por suscripción, así que los anteriores estorban. En Cloud Shell:

```bash
az group list -o table                          # busca el grupo anterior (ej. Ciudad_Inteligente)
az group delete -n <GRUPO_ANTERIOR> --yes       # ⚠ borra todo lo que contiene
```

### 1. Abrir Cloud Shell

Portal de Azure → icono `>_` en la barra de arriba → **Bash**. La primera vez pide crear un almacenamiento: acéptenlo.

### 2. Subir el proyecto

En la barra de Cloud Shell: **Administrar archivos → Cargar** → elijan `Ciudad.zip`. Luego:

```bash
unzip -o Ciudad.zip && cd Ciudad
```

(Si lo tienen en GitHub: `git clone https://github.com/<usuario>/<repo>.git && cd <repo>`.)

### 3. Crear todo

```bash
bash Azure/crear_todo.sh
```

Tarda unos **15 minutos**. Al final muestra las URLs, el usuario administrador y el comando para simular la Raspberry. Si cambian de región: `REGION=eastus bash Azure/crear_todo.sh`.

### 4. Probar

```bash
source ~/crucesmart-azure.env && export IOTHUB_DEVICE_CONNECTION_STRING
pip install --user azure-iot-device pillow
python3 Herramientas/simular_raspberry.py --iothub --api https://ciudad-inteligente-usuarios-$SUFIJO.azurewebsites.net --clave $DEVICE_API_KEY
```

Y en su PC, para la app:

1. Descarguen `Ciudad/Frontend/mobile/.env` desde Cloud Shell (**Administrar archivos → Descargar**) y pónganlo en su carpeta `Frontend/mobile/`.
2. Ejecuten `npx expo start -c`.

## Día a día: prender y apagar (para no gastar la base gratis)

La base de datos gratis tiene **100,000 vCore-segundos al mes**. Solo gasta mientras está despierta, y se duerme sola cuando nadie la usa durante 1 hora. Si los servicios se quedan prendidos con la Raspberry, el simulador o la app mandando datos, nunca se duerme y el cupo se acaba en 2 o 3 días. Por eso:

| Cuándo | Comando (en Cloud Shell, dentro de la carpeta Ciudad) |
|---|---|
| Antes de trabajar o de presentar | `bash Azure/prender.sh` (espera a que diga PRENDIDO) |
| Al terminar | `bash Azure/apagar.sh` y detener la Raspberry o el simulador |
| Ver cómo está todo | `bash Azure/estado.sh` |
| Datos para `config.toml` de la Raspberry | `bash Azure/datos_raspberry.sh` |
| Alerta "Raspberry sin conexión" (revisa cada 2 min y no deja dormir la base) | `bash Azure/alerta_sin_conexion.sh prender` solo para la presentación; `apagar` después |

Estos scripts no necesitan `~/crucesmart-azure.env`: buscan todo en el grupo `rg-crucesmart`.

**Si se acaba el cupo** (error *"This database has reached the monthly free amount allowance"*), la base queda pausada hasta el día 1 del mes siguiente. Cada suscripción puede tener hasta 10 bases gratis, así que se puede crear otra y conectar los 3 servicios a ella:

```bash
set +H; G=rg-crucesmart; S=$(az sql server list -g $G --query "[0].name" -o tsv); NUEVA=cruce_db3
az sql db create -g $G -s $S -n $NUEVA --edition GeneralPurpose --compute-model Serverless --family Gen5 --capacity 2 --use-free-limit --free-limit-exhaustion-behavior AutoPause -o none
U=$(az webapp list -g $G --query "[?contains(name,'usuarios')].name | [0]" -o tsv)
CONN=$(az webapp config appsettings list -g $G -n $U --query "[?name=='SQL_CONNECTION_STRING'].value | [0]" -o tsv | sed "s/Initial Catalog=[^;]*;/Initial Catalog=$NUEVA;/")
for A in $(az webapp list -g $G --query "[?contains(name,'usuarios') || contains(name,'alertas')].name" -o tsv); do az webapp config appsettings set -g $G -n $A --settings "SQL_CONNECTION_STRING=$CONN" -o none && echo "Conectado: $A"; done
F=$(az functionapp list -g $G --query "[0].name" -o tsv); az functionapp config appsettings set -g $G -n $F --settings "SQL_CONNECTION_STRING=$CONN" -o none && echo "Conectado: $F"
bash Azure/prender.sh
```

La base nueva empieza vacía: el microservicio de usuarios crea las tablas, el administrador y los datos de ejemplo al arrancar.

## Cloud Shell temporal

Si Cloud Shell dice *"Your Cloud Shell session will be ephemeral"*, al cerrarlo se borra todo lo que hay en su carpeta: `Ciudad`, `~/crucesmart-azure.env` y el .NET instalado. No se pierde nada importante, porque las claves también están guardadas en la configuración de las apps:

- `prender.sh`, `apagar.sh`, `estado.sh` y `datos_raspberry.sh` funcionan sin ese archivo.
- `crear_todo.sh` recupera solo el sufijo, las contraseñas y las claves desde Azure cuando no encuentra el archivo. Para volver a publicar código: suban otra vez `Ciudad.zip`, `unzip -o Ciudad.zip && cd Ciudad` y `SOLO_CODIGO=1 bash Azure/crear_todo.sh`.

## Otros comandos

| Para | Comando |
|---|---|
| Volver a publicar después de cambiar código | `SOLO_CODIGO=1 bash Azure/crear_todo.sh` |
| Cambiar los carriles que muestra la app (maqueta = `1,3`) | `CARRILES_ACTIVOS=1,3 SOLO_CODIGO=1 bash Azure/crear_todo.sh` |
| Ver las claves y nombres generados | `cat ~/crucesmart-azure.env` |
| Ver los logs en vivo de un microservicio | `az webapp log tail -g rg-crucesmart -n ciudad-inteligente-usuarios-<sufijo>` |
| Borrar todo y empezar otra vez | `bash Azure/borrar_todo.sh` |

## Si algo falla

- **El script se detiene en el paso 1 (compilación):** todavía no se creó nada en Azure. Copien el error y compártanlo para corregir el código.
- **Error en un paso de Azure:** el script se puede volver a ejecutar; lo que ya existe se reutiliza.
- **"policy" / región no permitida:** las suscripciones de estudiante a veces limitan regiones. Prueben con `REGION=eastus` o `REGION=centralus`.
- **IoT Hub F1 o Vision F0 ya existen:** borren el grupo anterior (paso 0). Un Computer Vision borrado queda reservado 48 h; `borrar_todo.sh` lo purga.
- **La primera petición tarda ~1 minuto:** la base serverless estaba en pausa. Es normal.
- **`bash: !contains: event not found`:** al pegar comandos con `!`, escriban antes `set +H`.

> Lo único que no se puede automatizar es **Firebase** (para notificaciones push con la app cerrada), porque se configura en la consola de Google. Los pasos están en `Docs/GUIA_AZURE.md`, sección 3.8. Sin eso, las alertas funcionan igual dentro de la app.
