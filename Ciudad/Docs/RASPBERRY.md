# Raspberry Pi del cruce: conexiones, instalación y pruebas

El programa está en `Raspberry/`. Hace todo lo que pide la rúbrica del lado de la maqueta y ya está probado con la nube (mismo contrato que el simulador).

**Nuestra maqueta:** 2 calles de **un solo sentido** que se cruzan.

| Calle | Carril en el sistema | Sentido | Semáforo | Sensores IR |
|---|---|---|---|---|
| Calle 1 (Av. Central) | 1 · Norte | de norte a sur | Semáforo 1 (D1 rojo, D2 amarillo, D3 verde) | IR 1 llegada · IR 2 paso |
| Calle 2 (Calle Reforma) | 3 · Este | de este a oeste | Semáforo 2 (D4 rojo, D8 amarillo, D9 verde) | IR 3 llegada · IR 4 paso |

Sur (2) y Oeste (4) no existen en la maqueta. Eso se configura en dos lugares y **deben coincidir**:
`[maqueta] carriles = ["norte", "este"]` en `config.toml` y `Ciudad__CarrilesActivos=1,3` en Azure (lo pone `Azure/crear_todo.sh`).

- 2 semáforos en 2 fases, con amarillo y un segundo de todo en rojo entre fases. Nunca hay dos verdes a la vez.
- 2 sensores IR por calle: el de **llegada** suma un auto a la fila y el de **paso** lo saca. Con eso se cuentan los autos y se mide cuánto esperó cada uno en rojo.
- **Botón peatonal** (GPIO 4): acorta el verde a 5 s y da 8 s de cruce con todo en rojo (LED peatón verde y buzzer; parpadea los últimos 3 s).
- **Botón de modo** (GPIO 21): cada pulsación alterna modo fijo ↔ adaptativo, suena un pitido y la app se actualiza sola.
- Cámara: calcula la densidad 0-100 de cada calle y sube la foto anotada a la app cada 5 s.
- Modo fijo y adaptativo. Los tiempos adaptativos los calcula Azure (fusión 60 % IR + 40 % cámara) y llegan como comandos.
- Comandos de la app: cambio de modo, control manual, emergencia y plan adaptativo. Todo cambio pasa por amarillo.
- **Sin internet sigue funcionando**: usa el último plan, a los 5 min vuelve al temporizador fijo, guarda la telemetría en `datos/buffer_telemetria.jsonl` y la sube al reconectar.
- Envía la telemetría por **IoT Hub** (puerto 443); si falla, por HTTP; si falla, al buffer.

| Archivo | Qué es |
|---|---|
| `cruce.py` | Programa principal (lo arranca el servicio `cruce` al prender la Raspberry) |
| `semaforo.py` | Máquina de estados del semáforo y conteo por carril |
| `hardware.py` | LEDs, sensores, botón y buzzer (gpiozero) + maqueta virtual para probar en la PC |
| `vision.py` | Cámara y densidad por carril (OpenCV) |
| `nube.py` | IoT Hub, HTTP, comandos y buffer offline |
| `probar_hardware.py` | Pruebas de la PCB: LEDs, sensores, cámara, calibración y nube |
| `config.ejemplo.toml` | Pines, tiempos, cámara y datos de Azure (se copia a `config.toml`) |
| `instalar.sh` | Instala todo y crea el servicio que arranca solo |

---

## 1. Material

| Cantidad | Pieza | Nota |
|---|---|---|
| 1 | Raspberry Pi 4 o 5 + microSD 16 GB+ + fuente oficial | Raspberry Pi OS (Bookworm o más nuevo) |
| 1 | Cámara Raspberry Pi (Camera Module 2/3) o webcam USB | Arriba del cruce, viendo las 2 calles |
| 4 | Sensores IR de obstáculo (FC-51, TCRT5000 o E18-D80NK) | 2 por calle |
| 2 | Semáforos de 3 LEDs (rojo, amarillo, verde) | 6 LEDs |
| 1 | LED verde de peatón | D11 en la PCB |
| 1 | Buzzer **activo** | |
| 2 | Push buttons | peatonal y modo |
| 7 | Resistencias de 330 Ω | una por LED (ya soldadas en la PCB) |
| 48 | Cables macho–hembra | ver la guía de colores |

## 2. Conexiones: PCB → Raspberry (igual que `config.ejemplo.toml`)

Numeración **BCM** (GPIOxx). El **pin físico** es el número que se cuenta en el conector de 40 pines de la Raspberry (el pin 1 es el de la esquina, junto a la ranura de la microSD; los impares van del lado de adentro).

| Conector PCB | Color del cable | Función | GPIO (BCM) | Pin físico |
|---|---|---|---|---|
| J4-1 | Azul | IR 1 · calle 1 llegada | 17 | 11 |
| J4-2 | Azul | IR 2 · calle 1 paso | 27 | 13 |
| J4-3 | Azul | IR 3 · calle 2 llegada | 24 | 18 |
| J4-4 | Azul | IR 4 · calle 2 paso | 25 | 22 |
| J4-5 | Gris | Botón peatonal | 4 | 7 |
| J4-6 | Naranja | Semáforo 1 rojo (D1) | 5 | 29 |
| J4-7 | Café | Semáforo 1 amarillo (D2) | 6 | 31 |
| J4-8 | Verde | Semáforo 1 verde (D3) | 13 | 33 |
| J4-9 | Naranja | Semáforo 2 rojo (D4) | 19 | 35 |
| J4-10 | Café | Semáforo 2 amarillo (D8) | 26 | 37 |
| J4-11 | Verde | Semáforo 2 verde (D9) | 20 | 38 |
| J5-12 | Negro | LED peatón verde (D11) | 8 | 24 |
| J5-13 | Morado | Buzzer + | 18 | 12 |
| J5-14 | Amarillo | Botón de modo | 21 | 40 |
| J5-15 | Rojo | 3.3 V (alimenta sensores) | — | 1 |
| J5-16 | Blanco | GND (tierra común) | — | 9 |

Los pines 4 (5 V) y 6 (GND) los usa el ventilador de la Raspberry; por eso la tierra va al pin 9 (también sirven 14, 20, 25, 30, 34 o 39: todos son GND).

Quedan libres GPIO 2 y 3 (I2C), 14 y 15 (UART) y 7, 9, 10, 11, 12, 16, 22 y 23.

Si al probar un LED o sensor responde en otro GPIO, no hay que tocar el programa: solo cambien el número en `config.toml`. El programa revisa al arrancar que ningún pin esté repetido.

### Reglas eléctricas (importantes)

- **Los GPIO son de 3.3 V. Nunca les lleguen 5 V.** Alimenten los sensores IR con 3.3 V. Si un módulo solo funciona con 5 V (E18-D80NK), usen un divisor de voltaje (10 kΩ + 20 kΩ) o un convertidor de nivel en su salida.
- LED: GPIO → resistencia 330 Ω → ánodo (pata larga) → cátodo → GND. Con 330 Ω cada LED consume unos 4 mA; dos LEDs en un pin (8 mA) están dentro del límite.
- Botones: una pata al GPIO (4 o 21) y la otra a GND (blanco). No necesitan resistencia (se usa la interna de la Raspberry). Si los conectaron a 3.3 V en lugar de GND, pongan `boton_activo_en_bajo = false`.
- Sensores IR: VCC a 3.3 V (rojo), GND a GND (blanco) y OUT directo al GPIO (azul). Los módulos comunes dan **0 V al detectar** (`sensores_activo_en_bajo = true`). Si los suyos dan 3.3 V al detectar, pongan `false`.
- Buzzer: si es de 5 V o consume más de 15 mA, actívenlo con un transistor (2N2222 + resistencia de 1 kΩ en la base).
- Si su PCB maneja los LEDs con transistores o con un ULN2803 (se encienden con 0 V), pongan `leds_activo_en_alto = false`.

### Dónde van los sensores en cada carril

```
   (entrada del carril)                                       (cruce)
   ──────[IR LLEGADA]──────── autos esperando ────────[IR PASO]│ línea de alto
```

Cada auto que pasa frente al de llegada entra a la fila. Cuando pasa frente al de paso, sale de la fila, y su espera es la diferencia entre las dos horas. Coloquen los sensores a la altura de los autitos y ajusten el potenciómetro azul del módulo para que solo detecte su carril.

---

## 3. Instalación en la Raspberry

1. Instalen **Raspberry Pi OS** con Raspberry Pi Imager. En la configuración del Imager pongan usuario, contraseña, Wi-Fi y activen SSH.
2. Copien la carpeta `Raspberry` del zip a la Raspberry, por ejemplo en `/home/<usuario>/Raspberry`. Pueden usar una USB, WinSCP o `scp -r Raspberry <usuario>@<ip>:~`.
3. En la Raspberry:
   ```bash
   cd ~/Raspberry
   bash instalar.sh
   ```
   Instala OpenCV, la cámara, gpiozero y la librería de IoT Hub. También crea `config.toml` y el servicio `cruce`, que arranca solo al prender la Raspberry.
4. En **Azure Cloud Shell** (con el proyecto subido): `bash Azure/datos_raspberry.sh`. Copien las 3 líneas que imprime en la sección `[nube]` de `config.toml`:
   ```bash
   nano ~/Raspberry/config.toml      # pegar; Ctrl+O, Enter, Ctrl+X para guardar y salir
   ```
5. Reinicien una vez (para los permisos de GPIO y cámara): `sudo reboot`.

## 4. Pruebas de la PCB (en este orden)

```bash
cd ~/Raspberry
sudo systemctl stop cruce                      # que el servicio no esté usando los pines
venv/bin/python probar_hardware.py leds        # cada LED prende 1.5 s y dice su GPIO
venv/bin/python probar_hardware.py sensores    # pasen la mano frente a cada IR y aprieten los 2 botones
venv/bin/python probar_hardware.py camara      # guarda datos/prueba_camara.jpg con las zonas dibujadas
venv/bin/python probar_hardware.py calibrar    # con el cruce VACÍO: foto de referencia y densidad en vivo
venv/bin/python probar_hardware.py nube        # revisa API, clave del dispositivo e IoT Hub
sudo systemctl start cruce                     # arranca el cruce
journalctl -u cruce -f                         # ver qué está haciendo (Ctrl+C sale del visor, no del cruce)
```

- **Un LED no prende o prende otro:** revisen la soldadura o pista de ese GPIO, o corrijan el número en `config.toml`.
- **Un sensor dice DETECTA sin nada enfrente:** giren su potenciómetro o cambien `sensores_activo_en_bajo`.
- **Zonas de la cámara:** abran `datos/prueba_camara.jpg` (con WinSCP, o `scp` a su PC). Cada rectángulo debe cubrir solo su carril. Se ajustan en `[camara.zonas]` con fracciones de 0 a 1: `[x, y, ancho, alto]`.
- **Densidad:** un carril lleno debe marcar entre 80 y 100. Si marca poco, suban `escala`. Si el cruce vacío marca más de 5, suban `umbral_diferencia`. La calibración se repite si cambian la cámara de lugar o la luz del salón.

## 5. Día de la presentación

1. En Cloud Shell: `bash Azure/prender.sh` y esperen a que diga PRENDIDO. Si quieren mostrar la alerta "Raspberry sin conexión": `bash Azure/alerta_sin_conexion.sh prender`.
2. Prendan la Raspberry. El cruce arranca solo en unos 30 segundos.
3. En la app (administrador): el estado del cruce, las 2 calles, la cámara y las alertas se actualizan solos. Prueben el modo fijo y el adaptativo (desde la app y con el botón de modo), el control manual y la emergencia.
4. **Demostración offline:** desconecten el Wi-Fi de la Raspberry (o apaguen el router). El semáforo sigue con su ciclo y el botón sigue funcionando. Al reconectar, en `journalctl -u cruce -f` aparece "Buffer sincronizado" y la app recibe los datos.
5. Al terminar: `bash Azure/apagar.sh` (y `bash Azure/alerta_sin_conexion.sh apagar` si la prendieron).

## 6. Probar sin la maqueta (en su PC o en Cloud Shell)

```bash
cd Raspberry
pip install azure-iot-device opencv-python-headless numpy     # (en Windows: py -m pip install ...)
python3 cruce.py --virtual --sin-nube                         # todo local: autos simulados
python3 cruce.py --virtual                                    # con config.toml: manda datos reales a Azure
```

`--virtual` reemplaza los GPIO y la cámara por una maqueta simulada, pero el resto del programa es el mismo que corre en la Raspberry.

## 7. Detalles técnicos

- Al arrancar, la Raspberry avisa su modo (evento `cambio_modo`) para que la app muestre el mismo. El botón de modo manda el mismo evento.
- Un solo hilo maneja el semáforo. Los sensores, el botón y los comandos llegan por una cola, así que la red nunca detiene las luces.
- Los comandos llegan por IoT Hub y también se consultan por HTTP cada 5 s. Si el mismo comando llega dos veces, se aplica una sola vez, y siempre se confirma.
- Si la cámara ve un carril vacío durante 20 s con luz verde, pero el conteo IR todavía tiene autos (un paso que no se detectó), la fila se corrige a 0. Es otra parte de la fusión de sensores.
- La telemetría sale cada 15 s (IoT Hub gratis permite 8,000 mensajes al día). Al sincronizar el buffer, los lotes se agrupan en mensajes de hasta 150 KB para no gastar el cupo.
- La hora de los eventos es UTC y la toma la Raspberry. Si la Raspberry arranca sin internet, su reloj puede estar atrasado hasta que se conecte; con un módulo RTC (DS3231 en I2C) se evita.
