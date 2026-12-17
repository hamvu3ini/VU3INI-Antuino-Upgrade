#include "store.h"
#include <EEPROM.h>

// Bytes 0 to 63 belong to the original v2.1 firmware. They are read once and never written,
// so going back to v2.1 keeps its own calibration.
#define OLD_XTAL        0
#define OLD_FREQ        4
#define OLD_OPEN_HF     8
#define OLD_OPEN_VHF    12
#define OLD_OPEN_UHF    16
#define CAL_ADDR        64
#define SETTINGS_ADDR   128
#define CAL_MAGIC       0xA3
#define XTAL_NOMINAL    27000000L
#define XTAL_TOLERANCE  100000L

Calibration cal;
Settings settings;

static const uint32_t CAL_HZ[CAL_POINTS] PROGMEM = {
  1900000, 3600000, 7100000, 10120000, 14170000, 18110000, 21200000, 24940000,
  28500000, 49000000, 52000000, 100000000, 145000000, 220000000, 435000000
};
#define FIRST_HARMONIC_POINT 13

uint32_t calPointHz(uint8_t index) { return pgm_read_dword(&CAL_HZ[index]); }

static uint8_t checksum(const uint8_t *p, uint8_t n) {
  uint8_t crc = 0x5A;
  while (n--) {
    crc ^= *p++;
    for (uint8_t i = 0; i < 8; i++) crc = (crc & 0x80) ? (crc << 1) ^ 0x07 : crc << 1;
  }
  return crc;
}

static bool loadBlock(uint16_t addr, void *data, uint8_t n) {
  uint8_t *p = (uint8_t *)data;
  for (uint8_t i = 0; i < n; i++) p[i] = EEPROM.read(addr + i);
  return EEPROM.read(addr + n) == checksum(p, n);
}

static void saveBlock(uint16_t addr, const void *data, uint8_t n) {
  const uint8_t *p = (const uint8_t *)data;
  for (uint8_t i = 0; i < n; i++) EEPROM.update(addr + i, p[i]);
  EEPROM.update(addr + n, checksum(p, n));
}

static bool xtalValid(int32_t hz) {
  return hz > XTAL_NOMINAL - XTAL_TOLERANCE && hz < XTAL_NOMINAL + XTAL_TOLERANCE;
}

static uint16_t oldOpen10(uint8_t addr, int16_t fallback, uint16_t vcc10) {
  int16_t v;
  EEPROM.get(addr, v);
  if (v < 30 || v > 200) v = fallback;
  return (uint32_t)(v * 5 + 2) * vcc10 / 1024;   // v2.1 stored ADC counts / 5
}

static void importFactory(uint16_t vcc10) {
  uint16_t hf = oldOpen10(OLD_OPEN_HF, 96, vcc10);
  uint16_t vhf = oldOpen10(OLD_OPEN_VHF, 96, vcc10);
  uint16_t uhf = oldOpen10(OLD_OPEN_UHF, 68, vcc10);
  cal.magic = CAL_MAGIC;
  EEPROM.get(OLD_XTAL, cal.xtalHz);
  if (!xtalValid(cal.xtalHz)) cal.xtalHz = XTAL_NOMINAL;
  for (uint8_t i = 0; i < CAL_POINTS; i++) {
    uint32_t f = calPointHz(i);
    cal.open10[i] = f < 60000000UL ? hf : f < HARMONIC_HZ ? vhf : uhf;
  }
  cal.source = CAL_IMPORTED;
  cal.scale = 1000;
  cal.dualLo = 1;
}

void storeSaveCalibration() { saveBlock(CAL_ADDR, &cal, sizeof(cal)); }
void storeSaveSettings() { saveBlock(SETTINGS_ADDR, &settings, sizeof(settings)); }

void storeLoad(uint16_t vcc10) {
  bool ok = loadBlock(CAL_ADDR, &cal, sizeof(cal)) && cal.magic == CAL_MAGIC
            && xtalValid(cal.xtalHz) && cal.scale >= 800 && cal.scale <= 1250;
  if (!ok) {
    importFactory(vcc10);
    storeSaveCalibration();
  }
  ok = loadBlock(SETTINGS_ADDR, &settings, sizeof(settings));
  if (!ok) {
    EEPROM.get(OLD_FREQ, settings.freq);
    settings.span = 4;
    settings.mode = MODE_SWR;
  }
  if (settings.freq < FREQ_MIN || settings.freq > FREQ_MAX) settings.freq = 14175000UL;
  if (settings.span >= SPAN_COUNT) settings.span = 0;
  if (settings.mode >= MODE_COUNT) settings.mode = MODE_SWR;
}

uint16_t openLevel10(uint32_t hz) {
  uint8_t lo = hz < HARMONIC_HZ ? 0 : FIRST_HARMONIC_POINT;
  uint8_t hi = hz < HARMONIC_HZ ? FIRST_HARMONIC_POINT - 1 : CAL_POINTS - 1;
  if (hz <= calPointHz(lo)) return cal.open10[lo];
  for (uint8_t i = lo; i < hi; i++) {
    uint32_t f1 = calPointHz(i), f2 = calPointHz(i + 1);
    if (hz <= f2) {
      float t = (float)(hz - f1) / (float)(f2 - f1);
      return cal.open10[i] + (int16_t)(t * ((int16_t)cal.open10[i + 1] - (int16_t)cal.open10[i]));
    }
  }
  return cal.open10[hi];
}
