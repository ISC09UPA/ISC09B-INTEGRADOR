// Alimentador_Sim.ino — simulación en Proteus del ciclo de dosificado.
// ATmega328P (Arduino Uno) a 16 MHz: Proteus no ejecuta el ESP32-S3 con
// firmware de Arduino, así que este sketch reproduce la lógica de
// ControlDispensado del firmware real (src/dispensador.cpp) con los mismos
// umbrales; solo cambian los números de pin y la fuente del peso.
//
// Hardware simulado:
//   - L297 + L298 con modelo MOTOR-STEPPER (muestra el ángulo girado)
//   - POT-HG en A0: báscula, 0-5 V = 0-400 g en el plato
//   - POT-HG en A1: ración, 10-50 g
//   - Divisor 1k/2k del RDM6300: generador de pulsos de 5 V (medir 3.33 V)
//   - BC547 + buzzer, LED RGB (azul dosificando, verde listo, rojo atasco)
//   - Virtual Terminal a 9600 baudios, osciloscopio en STEP y en el divisor

#include <Arduino.h>

const uint8_t PIN_STEP      = 9;  // OC1A -> STEP del L297
const uint8_t PIN_DIR       = 8;  // CW/CCW del L297 (alto = horario)
const uint8_t PIN_EN        = 7;  // ENABLE del L297
const uint8_t PIN_BUZZ      = 6;  // base del BC547
const uint8_t PIN_LED_AZUL  = 5;
const uint8_t PIN_LED_VERDE = 4;
const uint8_t PIN_LED_ROJO  = 3;
const uint8_t PIN_BOTON     = 2;  // a GND, pull-up interno
const uint8_t PIN_PESO      = A0; // báscula: 0-400 g
const uint8_t PIN_RACION    = A1; // 10-50 g

// Mismos umbrales del firmware real (include/config.h y racion.h)
const float  PESO_MAX_G          = 400.0f; // tope lógico del plato
const float  ANTICIPACION_G      = 2.0f;   // se apaga 2 g antes: sigue cayendo
const uint32_t VENTANA_ATASCO_MS = 4000;   // sin subir SUBIDA_MIN_G = atasco
const float  SUBIDA_MIN_G        = 1.0f;
const uint32_t REVERSA_MS        = 400;
const float  STEP_HZ             = 1666.0f; // ≈1.66 kHz en el osciloscopio

enum class Fase : uint8_t { Listo, Dosificando, Reversa, Fin };
Fase fase = Fase::Listo;

float    objetivoG = 0, pesoInicioG = 0, ultimoPesoG = 0;
uint32_t tVentana = 0, tReversa = 0, tLed = 0;
bool     reintentoHecho = false;

float leerPeso()   { return analogRead(PIN_PESO)   * PESO_MAX_G / 1023.0f; }
float leerRacion() { return 10.0f + analogRead(PIN_RACION) * 40.0f / 1023.0f; }

void motorOn(bool horario) {
  digitalWrite(PIN_DIR, horario ? HIGH : LOW);
  digitalWrite(PIN_EN, HIGH);
  TCCR1A = _BV(COM1A0);              // OC1A en modo toggle (CTC)
}

void motorOff() {
  TCCR1A = 0;                        // desconecta OC1A; STEP queda en bajo
  digitalWrite(PIN_STEP, LOW);
  digitalWrite(PIN_EN, LOW);
}

void pitido(uint8_t n) {
  for (uint8_t i = 0; i < n; i++) {
    digitalWrite(PIN_BUZZ, HIGH); delay(80);
    digitalWrite(PIN_BUZZ, LOW);  delay(120);
  }
}

void leds(bool azul, bool verde, bool rojo) {
  digitalWrite(PIN_LED_AZUL, azul);
  digitalWrite(PIN_LED_VERDE, verde);
  digitalWrite(PIN_LED_ROJO, rojo);
}

void iniciarDispensado(float g) {
  pesoInicioG = leerPeso();
  objetivoG = min(pesoInicioG + g, PESO_MAX_G);
  ultimoPesoG = pesoInicioG;
  tVentana = millis();
  reintentoHecho = false;
  leds(true, false, false);
  Serial.print("Dosificando "); Serial.print(g, 0); Serial.println(" g");
  motorOn(true);
  fase = Fase::Dosificando;
}

void setup() {
  Serial.begin(9600);
  pinMode(PIN_STEP, OUTPUT);  pinMode(PIN_DIR, OUTPUT);
  pinMode(PIN_EN, OUTPUT);    pinMode(PIN_BUZZ, OUTPUT);
  pinMode(PIN_LED_AZUL, OUTPUT); pinMode(PIN_LED_VERDE, OUTPUT);
  pinMode(PIN_LED_ROJO, OUTPUT); pinMode(PIN_BOTON, INPUT_PULLUP);
  TCCR1A = 0;
  TCCR1B = _BV(WGM12) | _BV(CS11) | _BV(CS10); // CTC, prescaler 64
  OCR1A  = (uint16_t)(16000000UL / 64 / (STEP_HZ * 2)) - 1; // 1.66 kHz
  leds(true, false, false);
  Serial.println("Alimentador listo");
}

void loop() {
  const float peso = leerPeso();

  if (fase == Fase::Listo) {
    static uint32_t tDebounce = 0;
    bool boton = digitalRead(PIN_BOTON) == LOW;
    if (boton && millis() - tDebounce > 250) {
      tDebounce = millis();
      iniciarDispensado(leerRacion());
    } else if (Serial.available() && Serial.read() == 'a') {
      iniciarDispensado(leerRacion());
    }

  } else if (fase == Fase::Dosificando) {
    if (peso >= objetivoG - ANTICIPACION_G) {
      motorOff();
      Serial.print("OK: servidos ");
      Serial.print(peso - pesoInicioG, 0);
      Serial.println(" g");
      pitido(1);
      leds(false, true, false);      // azul -> verde
      tLed = millis();
      fase = Fase::Fin;
    } else if (peso >= PESO_MAX_G - 0.01f) {   // tope del plato
      motorOff();
      Serial.println("TOPE: plato lleno (400 g)");
      leds(false, false, true);
      tLed = millis();
      fase = Fase::Fin;
    } else if (millis() - tVentana >= VENTANA_ATASCO_MS) {
      if (peso - ultimoPesoG < SUBIDA_MIN_G) {
        if (!reintentoHecho) {       // reversa de 0.4 s y un reintento
          reintentoHecho = true;
          motorOn(false);
          tReversa = millis();
          fase = Fase::Reversa;
        } else {                     // atasco: evento JAM
          motorOff();
          Serial.println("ATASCO");
          leds(false, false, true);
          pitido(3);
          tLed = millis();
          fase = Fase::Fin;
        }
      }
      ultimoPesoG = peso;
      tVentana = millis();
    }

  } else if (fase == Fase::Reversa) {
    if (millis() - tReversa >= REVERSA_MS) {
      motorOn(true);
      ultimoPesoG = leerPeso();
      tVentana = millis();
      fase = Fase::Dosificando;
    }

  } else if (fase == Fase::Fin) {
    if (millis() - tLed >= 3000) {   // tras el aviso vuelve a Listo
      leds(true, false, false);
      fase = Fase::Listo;
    }
  }
}
