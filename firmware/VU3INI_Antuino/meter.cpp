#include "meter.h"
#include "store.h"
#include "synth.h"

#define SAMPLES             32
#define SUPPLY_SAMPLES      64
#define BANDGAP_10          11000UL    // 1.1 V in 0.1 mV
#define UNITS_PER_DB        250        // 25 mV per dB, in 0.1 mV
#define REFERENCE_HZ        20000000UL
#define REFERENCE_DBM100    (-2300)    // level at the detector with RF IN open, from v2.1
#define MAX_LOSS100         5000
#define MAX_SWR100          9990
#define INTERFERENCE_UNITS  (10 * UNITS_PER_DB)   // background within 10 dB of the reading
#define CAL_REPEATS         4
#define WEAKEST_OPEN        10000      // 1 V, a working detector reads well above this
#define WEAKEST_OPEN_UHF    6000
#define OPEN_SHORT_LIMIT    (5 * UNITS_PER_DB)

static uint16_t supply10 = 0;

static uint16_t adcRead(uint8_t channel) {
  ADMUX = _BV(REFS0) | channel;
  ADCSRA |= _BV(ADSC);
  while (ADCSRA & _BV(ADSC)) ;
  return ADC;
}

void meterUpdateSupply() {
  adcRead(ADC_BANDGAP);
  delay(3);                            // the reference needs time to settle on the ADC input
  uint16_t sum = 0;
  for (uint8_t i = 0; i < SUPPLY_SAMPLES; i++) sum += adcRead(ADC_BANDGAP);
  adcRead(ADC_DETECTOR);
  uint16_t now = BANDGAP_10 * 1024UL * SUPPLY_SAMPLES / sum;
  // follow real changes at once, smooth out the last digit
  uint16_t gap = now > supply10 ? now - supply10 : supply10 - now;
  supply10 = gap > 1000 ? now : supply10 + ((int16_t)(now - supply10)) / 4;
}

uint16_t meterSupply10() { return supply10; }

uint16_t meterLevel10() {
  adcRead(ADC_DETECTOR);
  uint16_t sum = 0;
  for (uint8_t i = 0; i < SAMPLES; i++) sum += adcRead(ADC_DETECTOR);
  return (uint32_t)sum * supply10 / (1024UL * SAMPLES);
}

static int16_t toCentiDb(int16_t units) {
  return (int32_t)units * 100 / UNITS_PER_DB * cal.scale / 1000;
}

int16_t meterValue(uint32_t hz) {
  synthTune(hz, settings.mode, false);
  uint16_t level = meterLevel10();
  if (settings.mode == MODE_SWR) {
    int16_t loss = toCentiDb((int16_t)(openLevel10(hz) - level));
    return constrain(loss, 0, MAX_LOSS100);
  }
  if (settings.mode == MODE_PWR && cal.dualLo && synthHasOtherSide(hz)) {
    synthTune(hz, settings.mode, true);       // a true signal shows on both sides, an image on one
    uint16_t other = meterLevel10();
    if (other < level) level = other;
  }
  return REFERENCE_DBM100 + toCentiDb((int16_t)(level - openLevel10(REFERENCE_HZ)));
}

uint16_t swrFromLoss(int16_t loss100) {
  float g = exp(loss100 * -0.00115129255f);   // 10^(-dB/20)
  if (g > 0.98f) return MAX_SWR100;
  return 100.0f * (1.0f + g) / (1.0f - g) + 0.5f;
}

bool meterInterference() {
  if (settings.mode != MODE_SWR) return false;
  uint16_t with = meterLevel10();
  synthSource(false);
  uint16_t without = meterLevel10();
  synthSource(true);
  return without + INTERFERENCE_UNITS > with && without > WEAKEST_OPEN_UHF;
}

static CalResult measurePoints(uint16_t *level, CalProgress progress) {
  CalResult result = CALR_OK;
  meterUpdateSupply();
  for (uint8_t i = 0; i < CAL_POINTS; i++) {
    uint32_t hz = calPointHz(i), sum = 0;
    synthTune(hz, MODE_SWR, false);
    delay(SETTLE_MS * 2);
    for (uint8_t n = 0; n < CAL_REPEATS; n++) sum += meterLevel10();
    level[i] = sum / CAL_REPEATS;
    if (level[i] < (hz < HARMONIC_HZ ? WEAKEST_OPEN : WEAKEST_OPEN_UHF)) result = CALR_WEAK;
    progress(i, level[i]);
  }
  synthForget();
  return result;
}

CalResult calibrateOpen(CalProgress progress) {
  uint16_t level[CAL_POINTS];
  CalResult r = measurePoints(level, progress);
  if (r != CALR_OK) return r;
  memcpy(cal.open10, level, sizeof(level));
  cal.source = CAL_OPEN;
  storeSaveCalibration();
  return CALR_OK;
}

// Open and short reflect everything, but bridge leakage pushes them in opposite directions.
// The mean of the two amplitudes cancels most of it.
CalResult calibrateShort(CalProgress progress) {
  if (cal.source != CAL_OPEN) return CALR_NEEDS_OPEN;
  uint16_t level[CAL_POINTS];
  CalResult r = measurePoints(level, progress);
  if (r != CALR_OK) return r;
  for (uint8_t i = 0; i < CAL_POINTS; i++) {
    int16_t diff = level[i] - cal.open10[i];
    if (abs(diff) > OPEN_SHORT_LIMIT) return CALR_MISMATCH;
  }
  for (uint8_t i = 0; i < CAL_POINTS; i++) {
    int16_t diff = level[i] - cal.open10[i];
    float amplitude = exp(diff * (0.115129255f / UNITS_PER_DB));
    cal.open10[i] += (int16_t)(8.68588964f * UNITS_PER_DB * log((1.0f + amplitude) / 2.0f));
  }
  cal.source = CAL_OPEN_SHORT;
  storeSaveCalibration();
  return CALR_OK;
}
