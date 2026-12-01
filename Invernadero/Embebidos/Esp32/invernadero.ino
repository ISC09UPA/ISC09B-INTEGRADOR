
#include <Wire.h>
#include <SPI.h>
#include <DHT.h>
#include <Adafruit_MCP3008.h>
#include <Adafruit_PWMServoDriver.h>

// ==================== TEMPERATURA ====================
#define DHTPIN 4
#define DHTTYPE DHT11

#define LED_ROJO 16
#define LED_VERDE 17
#define BUZZER 18

#define TEMP_ABRIR 27.0
#define TEMP_CERRAR 25.0
#define TEMP_ALARMA 29.0

DHT dht(DHTPIN, DHTTYPE);

// ==================== BOMBA ====================
#define BOMBA 23
bool bombaEncendida = false;
int sensorRegando = -1;

// ==================== MCP3008 ====================
#define CLK 14
#define MISO 19
#define MOSI 13
#define CS 27

Adafruit_MCP3008 mcp;

// ==================== PCA9685 ====================
Adafruit_PWMServoDriver pca = Adafruit_PWMServoDriver(0x40);

#define SERVO_VENTANA1 0
#define SERVO_VENTANA2 1

#define SERVO_CERRADO 150
#define SERVO_ABIERTO 600

bool ventanasAbiertas = false;
// ==================== Lampara =====================

#define LED_FOCO 2 // Canal 2 del PCA9685

bool focoEncendido = false;

// ==================== BANDA TRANSPORTADORA ====================
#define IN3 25
#define IN4 26
#define ENB 33

int posicionBanda = 0;
const int TIEMPO_SECCION = 110;
const int VELOCIDAD_BANDA = 150;

// ==================== SENSOR ULTRASONICO ====================
#define TRIG 5
#define ECHO 34

// ==================== LEDS NIVEL AGUA ====================
#define LED_AGUA_VERDE 32
#define LED_AGUA_AMARILLO 2
#define LED_AGUA_ROJO 15

// ==================== VARIABLES ====================
float temperatura = 0;
float humedadAmbiente = 0;
float distanciaAgua = -1;

bool falloTemperatura = false;
bool falloUltrasonico = false;
bool tanqueCritico = false;
bool alarmaTemperatura = false;

// Calibracion sensores de suelo
int valorSeco[4] = {950, 950, 950, 950};
int valorHumedo[4] = {460, 460, 460, 460};

int humedadSuelo[4];
int lecturaSuelo[4];

// Nivel del tanque
String nivelTanque = "SIN LECTURA";

// =====================================================
// SETUP
// =====================================================
void setup() {

  Serial.begin(115200);

  pinMode(LED_ROJO, OUTPUT);
  pinMode(LED_VERDE, OUTPUT);
  pinMode(BUZZER, OUTPUT);

  pinMode(BOMBA, OUTPUT);
  digitalWrite(BOMBA, LOW);

  pinMode(IN3, OUTPUT);
  pinMode(IN4, OUTPUT);
  pinMode(ENB, OUTPUT);

  analogWrite(ENB, 0);

  pinMode(TRIG, OUTPUT);
  pinMode(ECHO, INPUT);
  digitalWrite(TRIG, LOW);

  pinMode(LED_AGUA_VERDE, OUTPUT);
  pinMode(LED_AGUA_AMARILLO, OUTPUT);
  pinMode(LED_AGUA_ROJO, OUTPUT);

  dht.begin();

  SPI.begin(CLK, MISO, MOSI, CS);
  mcp.begin(CS);

  Wire.begin(21, 22);

  pca.begin();
  pca.setPWMFreq(50);

  cerrarVentanas();

  digitalWrite(LED_VERDE, HIGH);
  digitalWrite(LED_ROJO, LOW);

  Serial.println();
  Serial.println("==========================================");
  Serial.println("       INVERNADERO AUTOMATIZADO");
  Serial.println("==========================================");
  Serial.println("Sistema iniciado correctamente.");

  delay(1500);
}

// =====================================================
// LOOP
// =====================================================
void loop() {

  leerComandos();

  leerTemperatura();

  leerSensoresSuelo();

  distanciaAgua = medirDistancia();

  actualizarNivelAgua();

  actualizarEstado();

  // Regar sensores que lo necesiten
  for (int i = 0; i < 4; i++) {

    if (humedadSuelo[i] < 50 &&
        !tanqueCritico &&
        !falloUltrasonico) {

      sensorRegando = i;

      moverBanda(i);

      regar();

      sensorRegando = -1;
    }
  }

  mostrarDatos();

  delay(1000);
}

// =====================================================
// TEMPERATURA Y HUMEDAD AMBIENTE
// =====================================================
void leerTemperatura() {

  float t = dht.readTemperature();
  float h = dht.readHumidity();

  if (isnan(t) || isnan(h)) {

    falloTemperatura = true;
    alarmaTemperatura = false;

    digitalWrite(BUZZER, LOW);

    return;
  }

  falloTemperatura = false;

  temperatura = t;
  humedadAmbiente = h;

  // Control de ventanas
  if (temperatura >= TEMP_ABRIR && !ventanasAbiertas) {
    abrirVentanas();
  }

  if (temperatura <= TEMP_CERRAR && ventanasAbiertas) {
    cerrarVentanas();
  }

  // Alarma de temperatura
  alarmaTemperatura = temperatura > TEMP_ALARMA;

  digitalWrite(BUZZER, alarmaTemperatura);
}

// =====================================================
// ABRIR VENTANAS
// =====================================================
void abrirVentanas() {

  pca.setPWM(SERVO_VENTANA1, 0, SERVO_ABIERTO);
  pca.setPWM(SERVO_VENTANA2, 0, SERVO_ABIERTO);

  ventanasAbiertas = true;
  apagarFoco();

  Serial.println("VENTANAS ABIERTAS");
  Serial.println("FOCO APAGADO");
}

// =====================================================
// CERRAR VENTANAS
// =====================================================
void cerrarVentanas() {

  pca.setPWM(SERVO_VENTANA1, 0, SERVO_CERRADO);
  pca.setPWM(SERVO_VENTANA2, 0, SERVO_CERRADO);

  ventanasAbiertas = false;
  encenderFoco();

  Serial.println("VENTANAS CERRADAS");
  Serial.println("FOCO ENCENDIDO");
}

//=====================================================
// CONTROL SE LA LAMPARA 
//=====================================================

void encenderFoco() {
  pca.setPin(LED_FOCO, 4095);
  focoEncendido = true;
}

void apagarFoco() {
  pca.setPin(LED_FOCO, 0);
  focoEncendido = false;
}

// =====================================================
// LEER SENSORES DE HUMEDAD DEL SUELO
// =====================================================
void leerSensoresSuelo() {

  for (int i = 0; i < 4; i++) {

    lecturaSuelo[i] = mcp.readADC(i);

    humedadSuelo[i] = map(
      lecturaSuelo[i],
      valorSeco[i],
      valorHumedo[i],
      0,
      100
    );

    humedadSuelo[i] = constrain(
      humedadSuelo[i],
      0,
      100
    );
  }
}

// =====================================================
// SENSOR ULTRASONICO
// =====================================================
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

// =====================================================
// ACTUALIZAR NIVEL DEL AGUA
// =====================================================
void actualizarNivelAgua() {

  digitalWrite(LED_AGUA_VERDE, LOW);
  digitalWrite(LED_AGUA_AMARILLO, LOW);
  digitalWrite(LED_AGUA_ROJO, LOW);

  if (distanciaAgua < 0) {

    digitalWrite(LED_AGUA_ROJO, HIGH);

    tanqueCritico = true;
    nivelTanque = "ERROR DE SENSOR";

    return;
  }

  if (distanciaAgua <= 3) {

    digitalWrite(LED_AGUA_VERDE, HIGH);
    digitalWrite(LED_AGUA_AMARILLO, HIGH);
    digitalWrite(LED_AGUA_ROJO, HIGH);

    tanqueCritico = false;
    nivelTanque = "ALTO";
  }

  else if (distanciaAgua <= 5) {

    digitalWrite(LED_AGUA_AMARILLO, HIGH);
    digitalWrite(LED_AGUA_ROJO, HIGH);

    tanqueCritico = false;
    nivelTanque = "MEDIO";
  }

  else if (distanciaAgua <= 7) {

    digitalWrite(LED_AGUA_ROJO, HIGH);

    tanqueCritico = false;
    nivelTanque = "BAJO";
  }

  else {

    digitalWrite(LED_AGUA_ROJO, HIGH);

    tanqueCritico = true;
    nivelTanque = "VACIO";
  }
}

// =====================================================
// LEDS DE ESTADO GENERAL
// =====================================================
void actualizarEstado() {

  bool fallo = falloTemperatura ||
               falloUltrasonico ||
               tanqueCritico ||
               alarmaTemperatura;

  digitalWrite(LED_VERDE, !fallo);
  digitalWrite(LED_ROJO, fallo);
}

// =====================================================
// BANDA TRANSPORTADORA
// =====================================================
void moverBanda(int destino) {

  if (destino == posicionBanda) {
    return;
  }

  int secciones = abs(destino - posicionBanda);

  digitalWrite(IN3, HIGH);
  digitalWrite(IN4, LOW);

  analogWrite(ENB, VELOCIDAD_BANDA);

  delay(TIEMPO_SECCION * secciones);

  analogWrite(ENB, 0);

  digitalWrite(IN3, LOW);
  digitalWrite(IN4, LOW);

  posicionBanda = destino;
}

// =====================================================
// RIEGO
// =====================================================
void regar() {

  bombaEncendida = true;
  digitalWrite(BOMBA, HIGH);

  delay(3000);

  digitalWrite(BOMBA, LOW);
  bombaEncendida = false;

  delay(3000);
}

// =====================================================
// COMANDOS SERIALES (desde la app vía Raspberry Pi)
// Formato esperado por línea:
//   LUZ:ON | LUZ:OFF
//   VENTANA:ABRIR | VENTANA:CERRAR
//   RIEGO:<segundos>
// =====================================================
void leerComandos() {

  if (!Serial.available()) {
    return;
  }

  String linea = Serial.readStringUntil('\n');
  linea.trim();
  linea.toUpperCase();

  if (linea.startsWith("LUZ:ON")) {
    encenderFoco();
    Serial.println("LUZ ENCENDIDA");
  }
  else if (linea.startsWith("LUZ:OFF")) {
    apagarFoco();
    Serial.println("LUZ APAGADA");
  }
  else if (linea.startsWith("VENTANA:ABRIR")) {
    abrirVentanas();
  }
  else if (linea.startsWith("VENTANA:CERRAR")) {
    cerrarVentanas();
  }
  else if (linea.startsWith("RIEGO:")) {
    String valor = linea.substring(6);
    int segundos = valor.toInt();
    if (segundos <= 0) segundos = 5;
    if (segundos > 120) segundos = 120;

    Serial.print("RIEGO MANUAL: ");
    Serial.print(segundos);
    Serial.println(" s");

    bombaEncendida = true;
    digitalWrite(BOMBA, HIGH);
    delay((unsigned long)segundos * 1000UL);
    digitalWrite(BOMBA, LOW);
    bombaEncendida = false;

    Serial.println("RIEGO MANUAL COMPLETADO");
  }
}

// =====================================================
// MOSTRAR TODOS LOS DATOS
// =====================================================
void mostrarDatos() {

  Serial.println();
  Serial.println("================================================");
  Serial.println("           MONITOREO DEL INVERNADERO");
  Serial.println("================================================");

  // TEMPERATURA Y AMBIENTE
  Serial.println("\n--- AMBIENTE ---");

  if (falloTemperatura) {
    Serial.println("Error: DHT11 no responde");
  } else {

    Serial.print("Temperatura: ");
    Serial.print(temperatura);
    Serial.println(" °C");

    Serial.print("Humedad ambiental: ");
    Serial.print(humedadAmbiente);
    Serial.println(" %");
  }

  // SENSORES DE SUELO
  Serial.println("\n--- HUMEDAD DEL SUELO ---");

  for (int i = 0; i < 4; i++) {

    Serial.print("Sensor ");
    Serial.print(i + 1);

    Serial.print(" | ADC: ");
    Serial.print(lecturaSuelo[i]);

    Serial.print(" | Humedad: ");
    Serial.print(humedadSuelo[i]);
    Serial.print("%");

    if (humedadSuelo[i] < 50) {
      Serial.println(" | NECESITA RIEGO");
    } else {
      Serial.println(" | HUMEDAD ADECUADA");
    }
  }

  // BANDA
  Serial.println("\n--- BANDA TRANSPORTADORA ---");

  Serial.print("Posicion actual: Sensor ");
  Serial.println(posicionBanda + 1);

  Serial.print("Velocidad configurada: ");
  Serial.println(VELOCIDAD_BANDA);

  // BOMBA
  Serial.println("\n--- SISTEMA DE RIEGO ---");

  Serial.print("Bomba: ");
  Serial.println(bombaEncendida ? "ENCENDIDA" : "APAGADA");

  if (sensorRegando >= 0) {
    Serial.print("Regando sensor: ");
    Serial.println(sensorRegando + 1);
  } else {
    Serial.println("Sensor en riego: NINGUNO");
  }

  // TANQUE
  Serial.println("\n--- NIVEL DEL TANQUE ---");

  if (falloUltrasonico) {
    Serial.println("Distancia: SIN LECTURA");
  } else {
    Serial.print("Distancia: ");
    Serial.print(distanciaAgua);
    Serial.println(" cm");
  }

  Serial.print("Nivel: ");
  Serial.println(nivelTanque);

  // VENTANAS
  Serial.println("\n--- VENTANAS ---");

  Serial.print("Ventana 1: ");
  Serial.println(ventanasAbiertas ? "ABIERTA" : "CERRADA");

  Serial.print("Ventana 2: ");
  Serial.println(ventanasAbiertas ? "ABIERTA" : "CERRADA");

  // ALARMA
  Serial.println("\n--- SISTEMA DE ALARMA ---");

  Serial.print("Alarma temperatura: ");
  Serial.println(alarmaTemperatura ? "ACTIVA" : "INACTIVA");

  Serial.print("Buzzer: ");
  Serial.println(alarmaTemperatura ? "ENCENDIDO" : "APAGADO");

  Serial.print("LED rojo estado: ");
  Serial.println(digitalRead(LED_ROJO) ? "ENCENDIDO" : "APAGADO");

  Serial.print("LED verde estado: ");
  Serial.println(digitalRead(LED_VERDE) ? "ENCENDIDO" : "APAGADO");

  // ERRORES
  Serial.println("\n--- DIAGNOSTICO ---");

  Serial.print("Fallo DHT11: ");
  Serial.println(falloTemperatura ? "SI" : "NO");

  Serial.print("Fallo ultrasonico: ");
  Serial.println(falloUltrasonico ? "SI" : "NO");

  Serial.print("Tanque critico: ");
  Serial.println(tanqueCritico ? "SI" : "NO");

  Serial.println("================================================");
}
