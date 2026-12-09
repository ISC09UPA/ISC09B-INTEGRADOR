# Pruebas finales: PCB + Raspberry + Azure + app

> **Atajo: prueba automática de TODO** — en la laptop, con la Raspberry conectada por el cable de red,
> abran **`6_PRUEBA_FINAL.bat`** y elijan **A** (Azure) o **L** (backend local).
>
> - Revisa desde la laptop: internet, Azure (Usuarios y Alertas) o el backend local, y a dónde apunta la app (ofrece cambiar `Frontend/mobile/.env`).
> - Le da **internet a la Raspberry por el mismo cable** (túnel `ssh -R 1080` + `Raspberry/puente_internet.py`): no hace falta Wi-Fi.
> - Detiene el cruce, ajusta la hora y corre `Raspberry/prueba_final.py`: configuración, alimentación, cámara (detección, brillo, densidad con autitos, foto a la app),
>   nube (API, base de datos, clave, IoT Hub), maqueta (cada LED, buzzer, cada sensor IR y botón) y la **app de punta a punta**
>   con la cuenta de administrador (telemetría → IoT Hub → Service Bus → Function → SQL → app, foto en la app y un comando app → Raspberry confirmado).
> - La primera vez con Azure pide pegar las 3 líneas de `bash Azure/datos_raspberry.sh` (se guardan en `datos/nube_azure.toml`, que no se sube a GitHub).
> - Cada falla dice **qué revisar** (pin físico, color de cable, comando). El informe queda en `~/Raspberry/datos/prueba_final.txt`.
> - Al final ofrece arrancar el cruce con esa configuración (con Azure, la ventana debe quedarse abierta: es el internet de la Raspberry).
>
> En la Raspberry, a mano: `python3 prueba_final.py --help`.
>
> **Arrancar el cruce con Azure (sin repetir la prueba):** `7_CRUCE_AZURE.bat` → **N** (normal) o **D** (demostración:
> LEDs reales + autos simulados, mucho tráfico en la calle 1; en 1-2 min Azure le da más verde a la calle 1).
> Sin autos, el modo adaptativo también se prueba pasando la mano ~10 veces frente al IR 1 (llegada calle 1).
>
> **Cámara:** en `config.toml` → `[camara]`: `zoom = 1.0` (vista completa; 1.5 o 2 = más cerca),
> `enfoque = "auto"` (Camera Module 3; o dioptrías: 2.5 = 40 cm). Después de mover la cámara o el zoom,
> recalibren con el cruce vacío: `python3 probar_hardware.py calibrar`.
> Para apuntar y enfocar la cámara con video fluido (sin pasar por Azure): con el cruce corriendo, abran
> `8_VER_CAMARA_EN_VIVO.bat` → se abre `http://localhost:8081`. La app recibe una foto cada 2 s (no es video).

Lista para el día que conectan la PCB. Síganla en orden; cada paso dice qué deben ver.

## A. Azure (Cloud Shell, una sola vez con este zip)

1. Suban `Ciudad.zip` a Cloud Shell (botón **Administrar archivos → Cargar**) y ejecuten:
   ```bash
   set +H
   rm -rf Ciudad && unzip -oq Ciudad.zip && cd Ciudad
   bash Azure/prender.sh
   SOLO_CODIGO=1 bash Azure/crear_todo.sh
   ```
   - `prender.sh` debe terminar en **PRENDIDO ✅**.
   - `crear_todo.sh` tarda ~6 min (instala .NET 10 la primera vez). Debe mostrar **Ciudad__CarrilesActivos=1,3 en las 3 apps** y **usuarios en línea**.
2. Datos para la Raspberry: `bash Azure/datos_raspberry.sh` → copien las 3 líneas (api, clave_dispositivo, iothub_conexion). **No las compartan ni las suban a GitHub.**

## B. Raspberry sin PCB (5 min)

```bash
cd ~/Raspberry && bash instalar.sh          # solo la primera vez
nano config.toml                            # pegar las 3 líneas en [nube]
sudo reboot
```
Después del reinicio: `venv/bin/python probar_hardware.py nube` → API ✔, clave ✔, IoT Hub ✔.

## C. Conectar la PCB (Raspberry APAGADA)

Conecten los 16 cables según `Docs/RASPBERRY.md`, sección 2. Antes de prender, revisen:

- [ ] Rojo (3.3 V) va al **pin físico 1**, nunca al pin 2 o 4 (5 V).
- [ ] Blanco (GND) va al **pin físico 9** (el 4 y el 6 son del ventilador).
- [ ] Ningún cable de señal quedó en un pin de 5 V (pines 2 y 4).
- [ ] Con multímetro: entre 3.3 V y GND de la PCB **no** hay corto (no debe marcar 0 Ω).

## D. Pruebas de la PCB (en la Raspberry)

```bash
cd ~/Raspberry
sudo systemctl stop cruce
venv/bin/python probar_hardware.py leds
venv/bin/python probar_hardware.py sensores
venv/bin/python probar_hardware.py camara
venv/bin/python probar_hardware.py calibrar
```

| Prueba | Qué deben ver | Si falla |
|---|---|---|
| leds | Prenden en orden: S1 rojo, amarillo, verde (GPIO 5, 6, 13) · S2 rojo, amarillo, verde (19, 26, 20) · peatón verde (8) · 3 pitidos (18) · luego las 2 fases | LED al revés (pata larga = +), soldadura, o el GPIO en `config.toml` |
| sensores | Con la pista vacía todo dice `libre`. Mano frente a IR 1→`norte llegada`, IR 2→`norte paso`, IR 3→`este llegada`, IR 4→`este paso`. Botones: `BOTÓN PEATONAL`, `BOTÓN DE MODO` | Potenciómetro del IR; si dice DETECTA sin nada, `sensores_activo_en_bajo = false` |
| camara | `datos/prueba_camara.jpg`: el rectángulo N cubre la calle 1 antes del cruce y el E la calle 2 | Ajustar `[camara.zonas]` |
| calibrar | Cruce vacío ≈ 0; calle llena de autitos 80–100 | Subir `escala` o `umbral_diferencia` |

Si algo no prende o no responde: `python3 diagnostico.py` prueba cada LED uno por uno, los sensores y los botones, y al final dice qué revisar.

## E. Prueba completa

```bash
sudo systemctl start cruce
journalctl -u cruce -f
```
Abran la app (Expo Go, el `.env` ya apunta a Azure) como **admin@crucesmart.mx** (la contraseña de admin de Azure se ve en Cloud Shell con `grep ADMIN_PASS ~/crucesmart-azure.env`) y revisen:

- [ ] **Cruce**: punto verde "raspberry-cruce-01 · en línea"; solo 2 semáforos (Norte y Este) que cambian igual que la maqueta (±15 s).
- [ ] Pasen autitos por IR 1 y 2: el número de vehículos de **Norte** sube y baja.
- [ ] **Botón peatonal**: el verde se acorta, LED peatón verde + buzzer, parpadea al final.
- [ ] **Botón de modo**: pitido; en la app cambia "Modo adaptativo/fijo" en el siguiente refresco.
- [ ] Switch de modo en la app → la bitácora dice `Comando … cambio_modo`.
- [ ] Control manual Norte–Sur / Este–Oeste → la maqueta pasa por amarillo y cambia.
- [ ] Emergencia → verde fijo en esa calle; al terminar vuelve al ciclo.
- [ ] **Cámara**: la foto se actualiza cada ~5 s con la densidad de N y E.
- [ ] **Estadísticas**: Flujo, Comparativo y Relación muestran solo Norte y Este.
- [ ] **Offline**: quiten el Wi-Fi 1 min → la maqueta sigue igual; al volver, la bitácora dice "Buffer sincronizado".
- [ ] Ciudadano (ana@email.com): mapa con las 2 calles coloreadas y flechas de sentido.

## F. Al terminar

`bash Azure/apagar.sh` en Cloud Shell (para no gastar el cupo gratis de la base).
