// ============================================================
//  INVERNADERO AUTOMATIZADO v3 (basado en el v2 del equipo)
//  - Bomba de riego: rele GPIO23 (activo en LOW)
//  - Lampara/luz: GPIO12 (HIGH enciende) + automatico por temperatura
//  - DHT11 (GPIO4): temperatura/humedad ambiente
//  - Ultrasonico (TRIG5/ECHO34): nivel del tanque (ALTO/MEDIO/BAJO/VACIO)
//  - Humedad de suelo SIMULADA con un array que se modifica cada cierto tiempo
//  - Estado: LED verde (14) = todo OK | LED rojo (13) + BUZZER (18) = algo mal
//  - LEDs de nivel: verde(32)=ALTO, amarillo(2)=MEDIO, rojo(15)=BAJO/VACIO
//
//  APP / AZURE (ESP32 -> Raspberry Pi -> Azure):
//    El ESP32 imprime una linea JSON cada 5 s (comando 'j' tambien).
//    La Raspberry la lee por el puerto serial y la manda a Azure.
//    Desde la app, la Raspberry envia un caracter o una linea al ESP32:
//      'r' = REGAR ahora (3 s)   |  'u' = LUZ ON  |  'o' = LUZ OFF
//      'a' = LUZ AUTOMATICA (por temperatura)
//      'p' = pulso de bomba 3 s  |  'n' = nivel  |  'j' = json  |  'c' = calibrar
//
//    COMANDOS NUEVOS DE TEXTO (una linea terminada en \n):
//      LUZ:ON | LUZ:OFF | LUZ:AUTO
//      BOMBA:ON | BOMBA:OFF          -> bomba manual sostenida (switch de la app)
//      RIEGO:<segundos> (1..120)     -> riego con duracion, NO bloqueante
//      DETENER                       -> apaga bomba/riego
//
//  CAMBIO IMPORTANTE vs v2: el riego ya no usa delay() de 3 s dentro del
//  procesamiento serial (eso provocaba el panic de watchdog y el reinicio
//  del ESP32). Ahora es una maquina de estados con millis().
// ============================================================

#include <DHT.h>
#include <Preferences.h>

// ==================== PINES ====================
#define DHTPIN 4
#define DHTTYPE DHT11

#define LED_ROJO  13
#define LED_VERDE 14
#define BUZZER    18

#define BOMBA 23
// Rele de 5V ACTIVO EN LOW: ON = pin a GND (LOW); OFF = pin LIBERADO (open-drain).
// Un HIGH de 3.3V NO suelta la bobina del modulo de 5V -> por eso open-drain.

#define LED_FOCO 12
#define FOCO_ACTIVO_BAJO false   // HIGH enciende

#define TRIG 5
#define ECHO 34

#define LED_AGUA_VERDE   32
#define LED_AGUA_AMARILLO 2
#define LED_AGUA_ROJO    15

// ==================== UMBRALES ====================
#define TEMP_LUZ_ON   25.0   // por debajo -> encender luz
#define TEMP_LUZ_OFF  27.0   // por encima -> apagar luz
#define TEMP_ALARMA   29.0   // muy alta -> alerta
#define HUM_SUELO_MIN 50.0   // humedad < 50% => regar (segun CSV)
#define USAR_BUZZER   false  // buzzer apagado por ahora

const unsigned long INTERVALO_DHT       = 2000;
const unsigned long INTERVALO_SIM       = 5000;   // cada 5 s se "seca" un sensor simulado
const unsigned long INTERVALO_JSON      = 5000;   // cada 5 s manda JSON
const unsigned long TIEMPO_RIEGO_MS     = 3000;
const unsigned long ESPERA_ENTRE_RIEGOS = 30000;

DHT dht(DHTPIN, DHTTYPE);
Preferences prefs;

// ==================== VARIABLES ====================
float temperatura = 0;
float humedadAmbiente = 0;
bool falloTemperatura = false;
unsigned long ultimaLecturaDHT = 0;

float nivelAltoCm  = 16.0;   // <=16 cm -> ALTO
float nivelMedioCm = 17.0;   // <=17 cm -> MEDIO
float nivelBajoCm  = 18.0;   // <=18 cm -> BAJO | >18 cm -> VACIO
float distanciaAgua = -1;
bool falloUltrasonico = false;
String nivelTanque = "SIN LECTURA";

// Simulacion del nivel del tanque cuando el ultrasónico no responde
bool nivelSimulado = false;
float simDistancia = 14.0;
unsigned long ultimoCambioSim = 0;

// Suelo simulado (4 sensores)
float humSuelo[4] = {80.0, 80.0, 80.0, 80.0};
int simIdx = 0;
unsigned long ultimaSim = 0;
bool necesitaRiego = false;
unsigned long ultimoRiego = 0;

bool todoOK = true;

bool focoEncendido = false;
bool luzManual = false;      // true = la app controla la luz
bool luzManualValor = false;

unsigned long ultimaJSON = 0;

bool bombaEncendida = false;

// ==================== NUEVO: ESTADO DE RIEGO (no bloqueante) ====================
bool regando = false;            // riego con duracion en curso
bool riegoAutomatico = false;    // true si lo disparo la humedad simulada
bool bombaManual = false;        // BOMBA:ON sostenido desde la app
unsigned long riegoFinMs = 0;

// Buffer para comandos de texto
#define CMD_BUF_LEN 32
char cmdBuf[CMD_BUF_LEN];
int cmdLen = 0;

// Promedio movil de la distancia
const int MEDIA_N = 5;
float bufDist[MEDIA_N];
int idxDist = 0, cntDist = 0;

void pushBuffer(float *buf, int &idx, int &cnt, float v) {
  buf[idx] = v;
  idx = (idx + 1) % MEDIA_N;
  if (cnt < MEDIA_N) cnt++;
}

float promedioFloat(const float *buf, int cnt) {
  if (cnt <= 0) return 0;
  float s = 0;
  for (int i = 0; i < cnt; i++) s += buf[i];
  return s / cnt;
}

// ==================== BOMBA ====================
void bombaInit() {
  pinMode(BOMBA, OUTPUT_OPEN_DRAIN);
  digitalWrite(BOMBA, HIGH);   // liberado = apagada
  bombaEncendida = false;
}

void bombaOn() {
  digitalWrite(BOMBA, LOW);    // a GND = encendida
  bombaEncendida = true;
}

void bombaOff() {
  digitalWrite(BOMBA, HIGH);   // liberado = apagada
  bombaEncendida = false;
}

// ==================== FOCO / LUZ ====================
void focoEscribir(int duty) {
  pinMode(LED_FOCO, OUTPUT);
  bool on = duty > 0;
  if (FOCO_ACTIVO_BAJO) on = !on;
  digitalWrite(LED_FOCO, on ? HIGH : LOW);
  focoEncendido = on;
}

void focoOn()  { focoEscribir(4095); }
void focoOff() { focoEscribir(0); }

// ==================== ULTRASONICO ====================
float medirDistancia() {
  digitalWrite(TRIG, LOW);
  delayMicroseconds(5);
  digitalWrite(TRIG, HIGH);
  delayMicroseconds(10);
  digitalWrite(TRIG, LOW);

  unsigned long duracion = pulseIn(ECHO, HIGH, 30000);
  if (duracion < 100) {
    falloUltrasonico = true;
    return -1;
  }
  falloUltrasonico = false;
  return duracion * 0.0343 / 2.0;
}

float medirDistanciaPromediada() {
  float d = medirDistancia();
  if (d >= 2.0 && d <= 400.0) {
    pushBuffer(bufDist, idxDist, cntDist, d);
    nivelSimulado = false;
    return promedioFloat(bufDist, cntDist);
  }

  // Sin eco: SIMULAR el nivel del tanque (ciclo ALTO -> MEDIO -> VACIO cada 20 s)
  nivelSimulado = true;
  if (millis() - ultimoCambioSim >= 20000) {
    ultimoCambioSim = millis();
    if (simDistancia <= 14.5)      simDistancia = 16.5;   // ALTO -> MEDIO
    else if (simDistancia <= 17.5) simDistancia = 19.0;   // MEDIO -> VACIO
    else                           simDistancia = 14.0;   // VACIO -> ALTO
  }
  falloUltrasonico = false;   // simulado => sin fallo
  return simDistancia;
}

// ==================== NIVEL DEL TANQUE ====================
void actualizarNivelAgua() {
  digitalWrite(LED_AGUA_VERDE, LOW);
  digitalWrite(LED_AGUA_AMARILLO, LOW);
  digitalWrite(LED_AGUA_ROJO, LOW);

  if (distanciaAgua < 0) {
    digitalWrite(LED_AGUA_ROJO, HIGH);
    nivelTanque = "ERROR DE SENSOR";
    return;
  }

  if (distanciaAgua <= nivelAltoCm) {
    digitalWrite(LED_AGUA_VERDE, HIGH);
    nivelTanque = "ALTO";
  } else if (distanciaAgua <= nivelMedioCm) {
    digitalWrite(LED_AGUA_AMARILLO, HIGH);
    nivelTanque = "MEDIO";
  } else if (distanciaAgua <= nivelBajoCm) {
    digitalWrite(LED_AGUA_ROJO, HIGH);
    nivelTanque = "BAJO";
  } else {
    digitalWrite(LED_AGUA_ROJO, HIGH);
    nivelTanque = "VACIO";
  }
}

// ==================== TEMPERATURA (DHT11) ====================
void leerTemperatura() {
  unsigned long ahora = millis();
  if (ahora - ultimaLecturaDHT < INTERVALO_DHT) {
    return;
  }
  ultimaLecturaDHT = ahora;

  float t = dht.readTemperature();
  float h = dht.readHumidity();

  bool malo = isnan(t) || isnan(h) || t < -10.0 || t > 60.0 || h < 0.0 || h > 100.0;

  // El DHT a veces devuelve basura 0.0/0.0 (checksum de ceros): descartarla
  if (t == 0.0 && h == 0.0) malo = true;

  if (malo) {
    falloTemperatura = true;
    return;
  }

  falloTemperatura = false;
  temperatura = t;
  humedadAmbiente = h;
}

// ==================== SUELO SIMULADO ====================
void simularSuelo() {
  unsigned long ahora = millis();
  if (ahora - ultimaSim < INTERVALO_SIM) {
    return;
  }
  ultimaSim = ahora;

  // Simula que un sensor se va secando
  humSuelo[simIdx] -= random(8, 26);
  if (humSuelo[simIdx] < 0) humSuelo[simIdx] = 0;
  simIdx = (simIdx + 1) % 4;
}

// ==================== RIEGO ====================
bool nivelPermiteRiego() {
  return nivelTanque != "VACIO" && nivelTanque != "ERROR DE SENSOR";
}

// Riego automatico (NO bloqueante): si UNO baja de 50%, se riegan TODAS
void controlarRiego() {
  if (regando || bombaManual) return;

  necesitaRiego = false;
  for (int i = 0; i < 4; i++) {
    if (humSuelo[i] < HUM_SUELO_MIN) necesitaRiego = true;
  }

  if (!necesitaRiego) return;
  if (millis() - ultimoRiego < ESPERA_ENTRE_RIEGOS) return;
  if (!nivelPermiteRiego()) return;

  ultimoRiego = millis();
  Serial.println("[RIEGO] Sensor bajo -> regando TODAS");
  regando = true;
  riegoAutomatico = true;
  riegoFinMs = millis() + TIEMPO_RIEGO_MS;
  bombaOn();
}

// Funcion para la APP (Raspberry -> 'r' o RIEGO:<seg>): riega ahora
void regarDesdeApp(unsigned long segundos) {
  if (segundos == 0) segundos = TIEMPO_RIEGO_MS / 1000;
  if (segundos > 120) segundos = 120;

  if (!nivelPermiteRiego()) {
    Serial.print("[APP] Riego bloqueado: tanque ");
    Serial.println(nivelTanque);
    return;
  }

  ultimoRiego = millis();
  bombaManual = false;
  riegoAutomatico = false;
  regando = true;
  riegoFinMs = millis() + segundos * 1000UL;
  bombaOn();

  Serial.print("[APP] Orden de REGAR recibida: ");
  Serial.print(segundos);
  Serial.println(" s");
}

// Switch manual de la bomba (BOMBA:ON / BOMBA:OFF)
void bombaOnApp() {
  if (!nivelPermiteRiego()) {
    Serial.print("[APP] Bomba bloqueada: tanque ");
    Serial.println(nivelTanque);
    return;
  }
  regando = false;
  bombaManual = true;
  bombaOn();
  Serial.println("[APP] Bomba ENCENDIDA (manual)");
}

void bombaOffApp() {
  bombaManual = false;
  bombaOff();
  Serial.println("[APP] Bomba APAGADA");
}

void detenerRiegoApp() {
  regando = false;
  riegoAutomatico = false;
  bombaManual = false;
  bombaOff();
  Serial.println("[APP] Riego detenido");
}

// Maquina de estados del riego (se llama cada vuelta del loop)
void actualizarRiego() {
  // Seguridad: tanque critico -> cortar todo
  if ((regando || bombaManual) && !nivelPermiteRiego()) {
    regando = false;
    riegoAutomatico = false;
    bombaManual = false;
    bombaOff();
    Serial.println("[RIEGO] Tanque critico: bomba apagada");
    return;
  }

  if (!regando) return;

  if (millis() >= riegoFinMs) {
    regando = false;
    bombaOff();
    for (int i = 0; i < 4; i++) humSuelo[i] = 90.0;
    if (riegoAutomatico) {
      Serial.println("[RIEGO] Terminado. Suelo a 90%");
    } else {
      Serial.println("[APP] Riego completado");
    }
    riegoAutomatico = false;
  }
}

// ==================== LUZ ====================
void controlarLuz() {
  if (luzManual) {
    if (luzManualValor) focoOn(); else focoOff();
    return;
  }

  if (falloTemperatura) return;

  if (temperatura < TEMP_LUZ_ON && !focoEncendido) {
    focoOn();
    Serial.println("LUZ ON (temp < 25 C)");
  }
  if (temperatura > TEMP_LUZ_OFF && focoEncendido) {
    focoOff();
    Serial.println("LUZ OFF (temp > 27 C)");
  }
}

// Funciones para la APP
void luzOnApp() {
  luzManual = true;
  luzManualValor = true;
  focoOn();
  Serial.println("[APP] Luz ENCENDIDA");
}

void luzOffApp() {
  luzManual = true;
  luzManualValor = false;
  focoOff();
  Serial.println("[APP] Luz APAGADA");
}

void luzAuto() {
  luzManual = false;
  Serial.println("[APP] Luz en AUTOMATICO (por temperatura)");
}

// ==================== ESTADO GENERAL ====================
void actualizarEstado() {
  bool nivelMalo = (nivelTanque == "BAJO" || nivelTanque == "VACIO" || nivelTanque == "ERROR DE SENSOR");
  bool tempAlta = (!falloTemperatura && temperatura > TEMP_ALARMA);
  bool hayFallo = falloTemperatura || falloUltrasonico;

  todoOK = !necesitaRiego && !nivelMalo && !tempAlta && !hayFallo;

  digitalWrite(LED_VERDE, todoOK ? HIGH : LOW);
  digitalWrite(LED_ROJO,  todoOK ? LOW : HIGH);

  // Buzzer pasivo: necesita tone() para sonar (apagado por ahora con USAR_BUZZER)
  if (!USAR_BUZZER || todoOK) {
    noTone(BUZZER);
  } else {
    tone(BUZZER, 2000);
  }
}

// ==================== JSON PARA AZURE ====================
void enviarJSON() {
  Serial.print("{\"temp\":");
  Serial.print(temperatura, 1);
  Serial.print(",\"hum_amb\":");
  Serial.print(humedadAmbiente, 1);
  Serial.print(",\"nivel\":\"");
  Serial.print(nivelTanque);
  Serial.print("\",\"suelo\":[");
  for (int i = 0; i < 4; i++) {
    Serial.print(humSuelo[i], 0);
    if (i < 3) Serial.print(",");
  }
  Serial.print("],\"riego\":");
  Serial.print(necesitaRiego ? "true" : "false");
  Serial.print(",\"bomba\":\"");
  Serial.print(bombaEncendida ? "ON" : "OFF");
  Serial.print("\",\"luz\":\"");
  Serial.print(focoEncendido ? "ON" : "OFF");
  Serial.print("\",\"sim\":");
  Serial.print(nivelSimulado ? "true" : "false");
  Serial.print(",\"estado\":\"");
  Serial.print(todoOK ? "OK" : "ALERTA");
  Serial.println("\"}");
}

// ==================== CALIBRACION DE NIVEL ====================
void esperarTeclaComando(char esperada) {
  while (true) {
    if (Serial.available() > 0) {
      char c = Serial.read();
      while (Serial.available() > 0) Serial.read();
      if (c == esperada) return;
    }
    Serial.print(".");
    delay(500);
  }
}

float muestrearDistanciaFija() {
  float muestras[30];
  int validas = 0;
  for (int i = 0; i < 30; i++) {
    float d = medirDistancia();
    if (d >= 0) muestras[validas++] = d;
    delay(100);
  }
  if (validas == 0) return -1;

  for (int i = 1; i < validas; i++) {
    float aux = muestras[i];
    int j = i - 1;
    while (j >= 0 && muestras[j] > aux) {
      muestras[j + 1] = muestras[j];
      j--;
    }
    muestras[j + 1] = aux;
  }
  return muestras[validas / 2];
}

void calibrarNivelAgua() {
  Serial.println("[CAL] PASO 1: tanque VACIO y envia 'v'");
  esperarTeclaComando('v');
  float vacio = muestrearDistanciaFija();
  if (vacio < 0) {
    Serial.println("[CAL] Sin lecturas. Cancelado.");
    return;
  }

  Serial.println("[CAL] PASO 2: tanque LLENO y envia 'l'");
  esperarTeclaComando('l');
  float lleno = muestrearDistanciaFija();
  if (lleno < 0 || lleno >= vacio) {
    Serial.println("[CAL] Error en las distancias. Cancelado.");
    return;
  }

  float rango = vacio - lleno;
  nivelAltoCm  = lleno + rango * 0.15;
  nivelMedioCm = lleno + rango * 0.45;
  nivelBajoCm  = lleno + rango * 0.75;

  prefs.putFloat("nivAlto",  nivelAltoCm);
  prefs.putFloat("nivMedio", nivelMedioCm);
  prefs.putFloat("nivBajo",  nivelBajoCm);

  Serial.print("[CAL] Umbrales: ALTO<=");
  Serial.print(nivelAltoCm, 1);
  Serial.print(" MEDIO<=");
  Serial.print(nivelMedioCm, 1);
  Serial.print(" BAJO<=");
  Serial.println(nivelBajoCm, 1);
}

// ==================== CONSOLA SERIAL ====================
bool esComandoChar(char c) {
  return c == 'r' || c == 'u' || c == 'o' || c == 'a' || c == 'l' ||
         c == 'p' || c == 'n' || c == 'j' || c == 'c' || c == 'v';
}

void ejecutarChar(char c) {
  switch (c) {
    case 'r':  regarDesdeApp(TIEMPO_RIEGO_MS / 1000);  break;  // APP: regar
    case 'u':  luzOnApp();                             break;  // APP: luz on
    case 'o':  luzOffApp();                            break;  // APP: luz off
    case 'a':  luzAuto();                              break;  // APP: luz automatica
    case 'l':  if (focoEncendido) luzOffApp(); else luzOnApp(); break;
    case 'p':
      Serial.println("[CMD] BOMBA 3s");
      if (nivelPermiteRiego()) {
        bombaOn();
        delay(3000);
        bombaOff();
        Serial.println("[CMD] BOMBA OFF");
      } else {
        Serial.print("[CMD] BOMBA bloqueada: tanque ");
        Serial.println(nivelTanque);
      }
      break;
    case 'n':
      Serial.print("[CMD] Nivel: ");
      Serial.print(nivelTanque);
      Serial.print(" (");
      Serial.print(distanciaAgua);
      Serial.print(" cm)");
      if (nivelSimulado) Serial.print(" [SIMULADO]");
      Serial.println();
      break;
    case 'j':
      enviarJSON();
      break;
    case 'c':
      calibrarNivelAgua();
      break;
    default:
      imprimirAyuda();
      break;
  }
}

// Comandos de texto (una linea por \n): LUZ:ON, BOMBA:ON, RIEGO:<seg>, DETENER...
void procesarLinea() {
  cmdBuf[cmdLen] = '\0';
  String cmd = String(cmdBuf);
  cmd.trim();
  cmd.toUpperCase();

  if (cmd == "LUZ:ON") {
    luzOnApp();
  } else if (cmd == "LUZ:OFF") {
    luzOffApp();
  } else if (cmd == "LUZ:AUTO") {
    luzAuto();
  } else if (cmd == "BOMBA:ON") {
    bombaOnApp();
  } else if (cmd == "BOMBA:OFF") {
    bombaOffApp();
  } else if (cmd.startsWith("RIEGO:")) {
    long seg = cmd.substring(6).toInt();
    regarDesdeApp(seg <= 0 ? (TIEMPO_RIEGO_MS / 1000) : (unsigned long)seg);
  } else if (cmd == "DETENER") {
    detenerRiegoApp();
  } else if (cmd.length() > 0) {
    imprimirAyuda();
  }
}

void imprimirAyuda() {
  Serial.println("[CMD] r=regar u=luz_on o=luz_off a=luz_auto l=luz_toggle p=bomba n=nivel j=json c=calibrar");
  Serial.println("[CMD] texto: LUZ:ON|OFF|AUTO  BOMBA:ON|OFF  RIEGO:<seg>  DETENER");
}

void procesarSerial() {
  while (Serial.available() > 0) {
    char c = Serial.read();

    // Comando de 1 caracter (protocolo v2): se ejecuta de inmediato
    if (cmdLen == 0 && esComandoChar(c)) {
      ejecutarChar(c);
      continue;
    }

    if (c == '\n') {
      procesarLinea();
      cmdLen = 0;
    } else if (c != '\r' && cmdLen < CMD_BUF_LEN - 1) {
      cmdBuf[cmdLen++] = c;
    }
  }
}

// ==================== SETUP ====================
void setup() {
  bombaInit();

  Serial.begin(115200);

  prefs.begin("invernadero", false);
  nivelAltoCm  = prefs.getFloat("nivAlto",  16.0);
  nivelMedioCm = prefs.getFloat("nivMedio", 17.0);
  nivelBajoCm  = prefs.getFloat("nivBajo",  18.0);

  pinMode(LED_ROJO, OUTPUT);
  pinMode(LED_VERDE, OUTPUT);
  pinMode(BUZZER, OUTPUT);

  pinMode(TRIG, OUTPUT);
  pinMode(ECHO, INPUT);
  digitalWrite(TRIG, LOW);

  pinMode(LED_AGUA_VERDE, OUTPUT);
  pinMode(LED_AGUA_AMARILLO, OUTPUT);
  pinMode(LED_AGUA_ROJO, OUTPUT);

  pinMode(LED_FOCO, OUTPUT);
  digitalWrite(LED_FOCO, LOW);

  dht.begin();

  delay(1500);

  Serial.println();
  Serial.println("==========================================");
  Serial.println("   INVERNADERO v3 (bomba+luz+DHT+nivel)");
  Serial.println("   Suelo SIMULADO | Datos JSON -> Azure");
  Serial.println("==========================================");
  imprimirAyuda();
}

// ==================== LOOP ====================
void loop() {
  procesarSerial();

  leerTemperatura();

  distanciaAgua = medirDistanciaPromediada();
  actualizarNivelAgua();

  simularSuelo();
  controlarRiego();
  actualizarRiego();

  controlarLuz();
  actualizarEstado();

  if (millis() - ultimaJSON >= INTERVALO_JSON) {
    ultimaJSON = millis();
    enviarJSON();
  }

  delay(200);
}
