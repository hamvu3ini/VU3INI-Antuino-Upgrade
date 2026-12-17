// USB commands, one per line at 57600 baud. The list is in PROTOCOL.md.
#include "remote.h"
#include "config.h"
#include "bands.h"
#include "meter.h"
#include "store.h"
#include "synth.h"
#include "ui.h"

#define LINE_MAX      40
#define SWEEP_MAX     1001

static char line[LINE_MAX];
static uint8_t length = 0;
static bool overflow = false;

static void ok() { Serial.println(F("OK")); }
static void fail(const __FlashStringHelper *why) { Serial.print(F("ERR,")); Serial.println(why); }
static void comma() { Serial.write(','); }

static void calProgress(uint8_t point, uint16_t level10) {
  Serial.print(F("C,")); Serial.print(point); comma();
  Serial.print(calPointHz(point)); comma(); Serial.println(level10);
}

static void sendReading() {
  int16_t value = meterValue(settings.freq);
  bool noisy = meterInterference();
  Serial.print(F("R,")); Serial.print(settings.freq); comma();
  Serial.print(settings.mode); comma(); Serial.print(value); comma();
  Serial.print(settings.mode == MODE_SWR ? swrFromLoss(value) : 0); comma();
  Serial.print(noisy); comma(); Serial.print(meterSupply10() / 10); comma();
  Serial.println(settings.span);
}

static void sendCalibration() {
  Serial.print(F("G,")); Serial.print(cal.source); comma(); Serial.print(cal.xtalHz); comma();
  Serial.print(cal.scale); comma(); Serial.print(cal.dualLo);
  for (uint8_t i = 0; i < CAL_POINTS; i++) { comma(); Serial.print(cal.open10[i]); }
  Serial.println();
}

static void sweep(uint32_t first, uint32_t step, uint16_t count) {
  if (first < FREQ_MIN || count < 2 || count > SWEEP_MAX || step == 0
      || step > (FREQ_MAX - first) / (count - 1)) { fail(F("RANGE")); return; }
  Serial.print(F("S,BEGIN,")); Serial.print(settings.mode); comma(); Serial.println(count);
  for (uint16_t i = 0; i < count; i++) {
    if (Serial.available() && Serial.read() == 'X') { Serial.println(F("S,STOPPED")); return; }
    int16_t value = meterValue(first + step * i);
    Serial.print(F("D,")); Serial.print(i); comma(); Serial.println(value);
  }
  Serial.println(F("S,END"));
}

// Reads a number and steps over the comma after it. Returns false when there is none.
static bool number(char *&p, uint32_t *out) {
  if (*p < '0' || *p > '9') return false;
  *out = strtoul(p, &p, 10);
  if (*p == ',') p++;
  return true;
}

static void calibrate(char what) {
  CalResult r;
  if (what == 'O') r = calibrateOpen(calProgress);
  else if (what == 'S') r = calibrateShort(calProgress);
  else { fail(F("COMMAND")); return; }
  if (r == CALR_OK) ok();
  else if (r == CALR_WEAK) fail(F("WEAK"));
  else if (r == CALR_MISMATCH) fail(F("MISMATCH"));
  else fail(F("OPENFIRST"));
}

// Commands that take one number and change a setting.
static bool change(char command, uint32_t n) {
  switch (command) {
    case 'F': if (n < FREQ_MIN || n > FREQ_MAX) return false; settings.freq = n; break;
    case 'M': if (n >= MODE_COUNT) return false; settings.mode = n; break;
    case 'P': if (n >= SPAN_COUNT) return false; settings.span = n; break;
    case 'B': if (n >= BAND_COUNT) return false; uiJumpToBand(n); break;
    case 'K': if (n < 800 || n > 1250) return false; cal.scale = n; storeSaveCalibration(); return true;
    case 'I': if (n > 1) return false; cal.dualLo = n; storeSaveCalibration(); return true;
    case 'T': if (n < 26900001UL || n > 27099999UL) return false;
              cal.xtalHz = n; storeSaveCalibration(); synthForget(); return true;
    default: return false;
  }
  storeSaveSettings();
  uiRefresh();
  return true;
}

static void execute() {
  char *p = line + 1;
  uint32_t a, b, c;
  switch (line[0]) {
    case '?': Serial.println(F("ID,VU3INI-ANTUINO," FW_VERSION)); return;
    case 'R': sendReading(); return;
    case 'G': sendCalibration(); return;
    case 'C': calibrate(*p); uiRefresh(); return;
    case 'S':
      if (number(p, &a) && number(p, &b) && number(p, &c) && !*p) sweep(a, b, c > 65535UL ? 0 : c);
      else fail(F("NUMBER"));
      return;
    case 'X': ok(); return;
  }
  if (!number(p, &a) || *p) fail(F("COMMAND"));
  else if (change(line[0], a)) ok();
  else fail(F("RANGE"));
}

void remoteBegin() { Serial.begin(SERIAL_BAUD); }

void remotePoll() {
  while (Serial.available()) {
    char c = Serial.read();
    if (c == '\n' || c == '\r') {
      line[length] = 0;
      uint8_t n = length;
      bool tooLong = overflow;
      length = 0;
      overflow = false;
      if (tooLong) fail(F("LONG"));
      else if (n) execute();
    } else if (length < LINE_MAX - 1) line[length++] = c;
    else overflow = true;
  }
}
