// VU3INI Antuino Upgrade firmware
// Based on Antuino v2.1 by Ashhar Farhan VU2ESE (GPL), https://github.com/afarhan/antuinov2.1
// Changes (C) 2026 Sasanka Boruah VU3INI. Licensed under the GNU GPL v3, see LICENSE.
#pragma once
#include <Arduino.h>

#define FW_VERSION      "3.0.0"
#define FW_SHORT        "v3.0"
#define SERIAL_BAUD     57600
#define SPLASH_MS       1500

// Pins, as wired on the v2.1 board
#define PIN_ENC_A       A3
#define PIN_ENC_B       A1
#define PIN_BUTTON      A2
#define ADC_DETECTOR    6      // A6, AD8307 output
#define ADC_BANDGAP     14     // internal 1.1 V reference

// Radio constants
#define IF_HZ           24993000UL
#define FREQ_MIN        20000UL
#define FREQ_MAX        499999999UL
#define LO_SWITCH_HZ    50000000UL   // below: LO above the signal, at or over: LO below it
#define HARMONIC_HZ     150000000UL  // at or over: third harmonic
#define SETTLE_MS       15
#define DETECTOR_UV_DB  25000UL      // AD8307 slope, 25 mV per dB

enum Mode : uint8_t { MODE_SWR = 0, MODE_PWR = 1, MODE_SNA = 2, MODE_COUNT = 3 };

struct Settings {
  uint32_t freq;
  uint8_t  span;
  uint8_t  mode;
};
extern Settings settings;

#define SPAN_COUNT 9
uint32_t spanHz(uint8_t index);
void sweepWindow(uint32_t centre, uint32_t span, uint32_t *first, uint32_t *step);
