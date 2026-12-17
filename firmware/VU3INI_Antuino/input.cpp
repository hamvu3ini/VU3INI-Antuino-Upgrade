// Knob and button run from the pin change interrupt, so no click is lost while measuring.
#include "input.h"
#include "config.h"

#define DEBOUNCE_MS      60
#define STEPS_PER_CLICK  4
#define REST_STATE       3      // both contacts open, the knob sits in a click

static volatile int8_t steps = 0;
static volatile bool pressed = false;
static volatile uint8_t lastState = REST_STATE;
static volatile uint16_t lastEdge = 0;
static volatile bool lastButton = true;

static inline uint8_t encoderState() {
  return (digitalRead(PIN_ENC_A) ? 1 : 0) | (digitalRead(PIN_ENC_B) ? 2 : 0);
}

ISR(PCINT1_vect) {
  // index = previous state * 4 + new state, same direction as v2.1
  static const int8_t MOVE[16] PROGMEM = { 0, 1, -1, 0, -1, 0, 0, 1, 1, 0, 0, -1, 0, -1, 1, 0 };
  uint8_t now = encoderState();
  steps += (int8_t)pgm_read_byte(&MOVE[lastState * 4 + now]);
  lastState = now;
  if (now == REST_STATE) steps = (steps + (steps < 0 ? -2 : 2)) / STEPS_PER_CLICK * STEPS_PER_CLICK;

  bool button = digitalRead(PIN_BUTTON);
  if (button != lastButton) {
    uint16_t t = millis();
    if (!button && (uint16_t)(t - lastEdge) > DEBOUNCE_MS) pressed = true;
    lastEdge = t;
    lastButton = button;
  }
}

void inputBegin() {
  pinMode(PIN_ENC_A, INPUT_PULLUP);
  pinMode(PIN_ENC_B, INPUT_PULLUP);
  pinMode(PIN_BUTTON, INPUT_PULLUP);
  delay(2);
  lastState = encoderState();
  lastButton = digitalRead(PIN_BUTTON);
  PCMSK1 |= _BV(PCINT9) | _BV(PCINT10) | _BV(PCINT11);   // A1, A2, A3
  PCICR |= _BV(PCIE1);
}

int8_t inputTurns() {
  noInterrupts();
  int8_t clicks = steps / STEPS_PER_CLICK;
  steps -= clicks * STEPS_PER_CLICK;
  interrupts();
  return clicks;
}

bool inputPressed() {
  noInterrupts();
  bool p = pressed;
  pressed = false;
  interrupts();
  return p;
}

bool inputHeld() { return !digitalRead(PIN_BUTTON); }

void inputClear() {
  noInterrupts();
  steps = 0;
  pressed = false;
  interrupts();
}
