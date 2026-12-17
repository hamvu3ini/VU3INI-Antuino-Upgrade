#include "bands.h"

// The last two bands do not fit 16 bits in kHz, so they are stored in units of 10 kHz.
#define FIRST_WIDE_BAND 11

static const Band BANDS[BAND_COUNT] PROGMEM = {
  {"160m", 1800, 2000, 1900, 4},
  {"80m",  3500, 3900, 3700, 4},
  {"60m",  5350, 5370, 5360, 5},
  {"40m",  7000, 7300, 7150, 4},
  {"30m", 10100, 10150, 10125, 5},
  {"20m", 14000, 14350, 14175, 4},
  {"17m", 18068, 18168, 18118, 4},
  {"15m", 21000, 21450, 21225, 4},
  {"12m", 24890, 24990, 24940, 5},
  {"10m", 28000, 29700, 28850, 2},
  {"6m",  50000, 54000, 52000, 2},
  {"2m",  14400, 14800, 14600, 2},
  {"70cm", 43000, 44000, 43500, 1},
};

void bandGet(uint8_t index, Band *out) { memcpy_P(out, &BANDS[index], sizeof(Band)); }

uint32_t bandHz(uint8_t index, uint16_t raw) {
  return raw * (index >= FIRST_WIDE_BAND ? 10000UL : 1000UL);
}

int8_t bandOf(uint32_t hz) {
  Band b;
  for (uint8_t i = 0; i < BAND_COUNT; i++) {
    bandGet(i, &b);
    if (hz >= bandHz(i, b.lowKHz) && hz <= bandHz(i, b.highKHz)) return i;
  }
  return -1;
}
