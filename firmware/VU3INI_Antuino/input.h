#pragma once
#include <Arduino.h>

void   inputBegin();
int8_t inputTurns();      // knob clicks since the last call, clockwise positive
bool   inputPressed();    // true once for each press
bool   inputHeld();       // button is down now
void   inputClear();
