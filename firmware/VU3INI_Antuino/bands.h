#pragma once
#include <Arduino.h>

struct Band {
  char     name[5];
  uint16_t lowKHz;      // kHz, or 10 kHz units for 2 m and 70 cm, see bandHz()
  uint16_t highKHz;
  uint16_t centreKHz;
  uint8_t  span;        // index into the span list
};
#define BAND_COUNT 13
void     bandGet(uint8_t index, Band *out);
uint32_t bandHz(uint8_t index, uint16_t raw);
int8_t   bandOf(uint32_t hz);     // -1 when outside every band
