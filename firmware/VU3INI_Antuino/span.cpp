#include "config.h"

static const uint32_t SPANS[SPAN_COUNT] PROGMEM = {
  25000000, 10000000, 5000000, 1000000, 500000, 100000, 50000, 10000, 5000
};

uint32_t spanHz(uint8_t index) { return pgm_read_dword(&SPANS[index]); }

// First frequency and step of a 101-point plot. The window slides so it never runs below the
// lowest frequency or across the change to harmonic mode at 150 MHz.
void sweepWindow(uint32_t centre, uint32_t span, uint32_t *first, uint32_t *step) {
  uint32_t low = centre < HARMONIC_HZ ? FREQ_MIN : HARMONIC_HZ;
  uint32_t high = centre < HARMONIC_HZ ? HARMONIC_HZ - 1 : FREQ_MAX;
  uint32_t half = span / 2;
  if (centre < low + half) *first = low;
  else if (centre + half > high) *first = high - span;
  else *first = centre - half;
  *step = span / 100;
}
