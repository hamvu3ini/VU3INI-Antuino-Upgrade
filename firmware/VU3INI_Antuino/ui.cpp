#include "ui.h"
#include "bands.h"
#include "input.h"
#include "meter.h"
#include "store.h"
#include "synth.h"
#include <glcd.h>
#include <fonts/SystemFont5x7.h>

#define FONT_HEADER       6
#define FIRST_CHAR        32
#define CHAR_W            6
#define LIVE_MS           250
#define SLOW_CHECK_MS     2500     // supply voltage and interference
#define PLOT_POINTS       101
#define PLOT_X            24
#define PLOT_TOP          12
#define PLOT_HEIGHT       50
#define GRID_COLS         4
#define GRID_ROW_H        13
#define GRID_TOP          11
#define CELL_BACK         BAND_COUNT
#define METER_W           100

enum Screen : uint8_t { HOME, BANDS, PLOT };
enum Field : uint8_t { F_MHZ, F_KHZ, F_HZ, F_SWR, F_PWR, F_SNA, F_SPAN, F_BAND, F_PLOT, FIELD_COUNT };

struct Box { uint8_t x, y, w, h; };
static const Box BOXES[FIELD_COUNT] PROGMEM = {
  {18, 25, 19, 11}, {42, 25, 19, 11}, {66, 25, 19, 11},
  {0, 38, 22, 11}, {24, 38, 22, 11}, {48, 38, 22, 11},
  {0, 52, 58, 11}, {60, 52, 28, 11}, {92, 40, 35, 22}
};

static Screen screen = HOME;
static uint8_t focus = F_MHZ;
static bool editing = false;
static uint8_t cell = 0;
static uint8_t cursor = 0;
static uint32_t plotFirst, plotStep;
static int16_t plotValue[PLOT_POINTS];
static uint32_t lastLive = 0, lastSlow = 0;
static bool noisy = false;

// ---- drawing helpers ----

static void text(uint8_t x, uint8_t y, const __FlashStringHelper *s) {
  GLCD.CursorToXY(x, y);
  GLCD.Puts_P((PGM_P)s);
}

static void textRam(uint8_t x, uint8_t y, char *s) { GLCD.DrawString(s, x, y); }

static void bigText(uint8_t x, uint8_t y, PGM_P s) {
  char c;
  while ((c = pgm_read_byte(s++))) {
    const uint8_t *glyph = System5x7 + FONT_HEADER + (c - FIRST_CHAR) * 5;
    for (uint8_t i = 0; i < 5; i++) {
      uint8_t bits = pgm_read_byte(glyph + i);
      for (uint8_t j = 0; j < 7; j++)
        if (bits & (1 << j)) GLCD.FillRect(x + i * 2, y + j * 2, 1, 1, BLACK);
    }
    x += CHAR_W * 2;
  }
}

static void titleBar(const __FlashStringHelper *s) {
  GLCD.ClearScreen();
  text(1, 1, s);
  GLCD.InvertRect(0, 0, 127, 8);
}

// Right-aligned number in a field of `width` characters, with `decimals` digits after the point.
static char *number(char *out, int32_t v, uint8_t width, uint8_t decimals) {
  bool negative = v < 0;
  if (negative) v = -v;
  out[width] = 0;
  uint8_t digits = 0;
  bool afterPoint = false;
  for (int8_t i = width - 1; i >= 0; i--) {
    if (decimals && digits == decimals) {
      out[i] = '.';
      decimals = 0;
      afterPoint = true;
      continue;
    }
    if (v || digits == 0 || decimals || afterPoint) {
      afterPoint = false;
      out[i] = '0' + v % 10;
      v /= 10;
      digits++;
    } else if (negative) {
      out[i] = '-';
      negative = false;
    } else out[i] = ' ';
  }
  return out;
}

// "145.000.000", always 11 characters so the digits stay under their boxes
static void frequencyText(uint32_t hz, char *out) {
  number(out, hz / 1000000UL, 3, 0);
  uint32_t rest = hz % 1000000UL;
  out[3] = out[7] = '.';
  for (int8_t i = 10; i > 3; i--) {
    if (i == 7) continue;
    out[i] = '0' + rest % 10;
    rest /= 10;
  }
  out[11] = 0;
}

static void spanText(char *out) {
  uint32_t khz = spanHz(settings.span) / 1000;
  bool mega = khz >= 1000;
  number(out, mega ? khz / 1000 : khz, 3, 0);
  out[3] = mega ? 'M' : 'K';
  out[4] = 0;
}

// ---- home screen ----

static void drawField(uint8_t f) {
  Box b;
  char s[12];
  memcpy_P(&b, &BOXES[f], sizeof(b));
  GLCD.FillRect(b.x, b.y, b.w, b.h, WHITE);
  if (f <= F_HZ) {
    frequencyText(settings.freq, s);
    s[f * 4 + 3] = 0;
    textRam(b.x + 2, b.y + 2, s + f * 4);
  } else if (f == F_SPAN) {
    text(b.x + 2, b.y + 2, F("SPAN "));
    spanText(s);
    textRam(b.x + 32, b.y + 2, s);
  } else {
    const __FlashStringHelper *label = f == F_SWR ? F("SWR") : f == F_PWR ? F("PWR")
        : f == F_SNA ? F("SNA") : f == F_BAND ? F("BAND") : F("PLOT");
    uint8_t pad = f == F_PLOT ? 6 : 2;
    text(b.x + pad, b.y + (f == F_PLOT ? 8 : 2), label);
    if (f == F_PLOT) GLCD.DrawRect(b.x + 2, b.y + 2, b.w - 4, b.h - 4);
  }
  bool active = f >= F_SWR && f <= F_SNA && f - F_SWR == settings.mode;
  if (f == focus) GLCD.DrawRect(b.x, b.y, b.w, b.h);
  if (active || (f == focus && editing)) GLCD.InvertRect(b.x + 1, b.y + 1, b.w - 2, b.h - 2);
}

static void drawFrequency() {
  Band b;
  for (uint8_t f = F_MHZ; f <= F_HZ; f++) drawField(f);
  GLCD.FillRect(100, 25, 27, 11, WHITE);
  int8_t i = bandOf(settings.freq);
  if (i >= 0) {
    bandGet(i, &b);
    textRam(101, 27, b.name);
  }
}

static void drawReading() {
  char s[8];
  int16_t value = meterValue(settings.freq);
  uint16_t bar;
  if (settings.mode == MODE_SWR) {
    uint16_t swr = swrFromLoss(value);
    text(0, 10, F("SWR"));
    textRam(18, 10, number(s, swr, 6, 2));
    text(60, 10, F("RL"));
    textRam(72, 10, number(s, value / 10, 5, 1));
    text(104, 10, F("dB"));
    bar = (swr - 100) / 4;                     // full scale at SWR 5
  } else {
    if (settings.mode == MODE_PWR) text(0, 10, F("PWR"));
    else text(0, 10, F("SNA"));
    textRam(24, 10, number(s, value / 10, 6, 1));
    text(66, 10, F("dBm"));
    bar = value < -10000 ? 0 : (value + 10000) / 100;
  }
  if (bar > METER_W - 4) bar = METER_W - 4;
  GLCD.DrawRect(0, 19, METER_W, 5);
  GLCD.FillRect(2, 21, METER_W - 4, 1, WHITE);
  if (bar) GLCD.FillRect(2, 21, bar, 1, BLACK);
  if (noisy) text(104, 18, F("QRM"));
  else if (cal.source == CAL_IMPORTED) text(104, 18, F("CAL"));
  else text(104, 18, F("   "));
}

static void drawHome() {
  titleBar(F("Antuino VU3INI " FW_SHORT));
  drawFrequency();
  text(38, 27, F("."));
  text(62, 27, F("."));
  for (uint8_t f = F_SWR; f < FIELD_COUNT; f++) drawField(f);
  lastLive = 0;
}

static void goHome() {
  screen = HOME;
  editing = false;
  inputClear();
  drawHome();
}

// ---- band buttons ----

static void drawCell(uint8_t i) {
  Band b;
  uint8_t x = (i % GRID_COLS) * 32, y = GRID_TOP + (i / GRID_COLS) * GRID_ROW_H;
  GLCD.FillRect(x, y, 30, 11, WHITE);
  GLCD.DrawRoundRect(x, y, 30, 11, 2);
  if (i == CELL_BACK) text(x + 4, y + 2, F("BACK"));
  else {
    bandGet(i, &b);
    textRam(x + 4, y + 2, b.name);
  }
  if (i == cell) GLCD.InvertRect(x + 1, y + 1, 28, 9);
}

static void openBands() {
  screen = BANDS;
  inputClear();
  int8_t here = bandOf(settings.freq);
  cell = here < 0 ? 0 : here;
  titleBar(F("Turn, press to jump"));
  for (uint8_t i = 0; i <= CELL_BACK; i++) drawCell(i);
}

void uiJumpToBand(uint8_t i) {
  Band b;
  bandGet(i, &b);
  settings.freq = bandHz(i, b.centreKHz);
  settings.span = b.span;
}

static void loopBands() {
  int8_t turns = inputTurns();
  if (turns) {
    uint8_t old = cell;
    cell = constrain((int16_t)cell + turns, 0, CELL_BACK);
    if (cell != old) {
      drawCell(old);
      drawCell(cell);
    }
  }
  if (inputPressed()) {
    if (cell != CELL_BACK) {
      uiJumpToBand(cell);
      storeSaveSettings();
      focus = F_PLOT;
    }
    goHome();
  }
}

// ---- plot ----

static uint8_t plotY(int16_t value, uint16_t fullScale) {
  int32_t y;
  if (settings.mode == MODE_SWR) {
    uint16_t swr = swrFromLoss(value);
    y = (int32_t)(swr - 100) * PLOT_HEIGHT / (fullScale - 100);
    if (y > PLOT_HEIGHT) y = PLOT_HEIGHT;
  } else y = constrain(((int32_t)value + 10000) * PLOT_HEIGHT / 10000, 0, PLOT_HEIGHT);
  return PLOT_TOP + PLOT_HEIGHT - y;
}

static void drawCursor() {
  char s[12];
  GLCD.FillRect(0, 0, 127, 10, WHITE);
  frequencyText(plotFirst + plotStep * cursor, s);
  textRam(0, 0, s);
  if (settings.mode == MODE_SWR) textRam(84, 0, number(s, swrFromLoss(plotValue[cursor]), 6, 2));
  else textRam(78, 0, number(s, plotValue[cursor] / 10, 7, 1));
  GLCD.FillRect(PLOT_X + cursor, 8, 0, 2, BLACK);
}

static void drawPlot(uint8_t best) {
  char s[6];
  uint16_t full = swrFromLoss(plotValue[best]) < 250 ? 500 : 1000;
  GLCD.ClearScreen();
  for (uint8_t i = 0; i <= 5; i++) {
    uint8_t y = PLOT_TOP + i * (PLOT_HEIGHT / 5);
    for (uint8_t x = 0; x <= 100; x += 4) GLCD.SetDot(PLOT_X + x, y, BLACK);
  }
  for (uint8_t i = 0; i <= 10; i++)
    for (uint8_t y = 0; y <= PLOT_HEIGHT; y += 4) GLCD.SetDot(PLOT_X + i * 10, PLOT_TOP + y, BLACK);
  if (settings.mode == MODE_SWR) {
    textRam(6, PLOT_TOP, number(s, full / 100, 2, 0));
    textRam(6, PLOT_TOP + PLOT_HEIGHT - 7, number(s, 1, 2, 0));
  } else {
    textRam(0, PLOT_TOP, number(s, 0, 3, 0));
    textRam(0, PLOT_TOP + PLOT_HEIGHT / 2 - 3, number(s, -50, 3, 0));
  }
  for (uint8_t i = 1; i < PLOT_POINTS; i++)
    GLCD.DrawLine(PLOT_X + i - 1, plotY(plotValue[i - 1], full), PLOT_X + i, plotY(plotValue[i], full));
}

static void openPlot() {
  uint8_t best = 0;
  titleBar(F("Measuring..."));
  text(0, 45, F("Press to stop"));
  GLCD.DrawRect(12, 26, 104, 8);
  sweepWindow(settings.freq, spanHz(settings.span), &plotFirst, &plotStep);
  inputClear();
  for (uint8_t i = 0; i < PLOT_POINTS; i++) {
    if (inputPressed()) {
      goHome();
      return;
    }
    plotValue[i] = meterValue(plotFirst + plotStep * i);
    if (plotValue[i] > plotValue[best]) best = i;   // best match in SWR, peak in PWR and SNA
    GLCD.FillRect(14 + i, 28, 0, 3, BLACK);
  }
  screen = PLOT;
  cursor = best;
  drawPlot(best);
  drawCursor();
  inputClear();
}

static void loopPlot() {
  int8_t turns = inputTurns();
  if (turns) {
    cursor = constrain((int16_t)cursor + turns, 0, PLOT_POINTS - 1);
    drawCursor();
  }
  if (inputPressed()) goHome();
}

// ---- home screen actions ----

static void changeFrequency(int8_t turns) {
  int32_t amount = turns;
  if (abs(turns) > 2) amount *= abs(turns);        // faster when the knob is spun
  amount *= focus == F_MHZ ? 1000000L : focus == F_KHZ ? 1000L : 1L;
  int32_t f = (int32_t)settings.freq + amount;
  settings.freq = constrain(f, (int32_t)FREQ_MIN, (int32_t)FREQ_MAX);
  drawFrequency();
}

static void turnHome(int8_t turns) {
  if (!editing) {
    uint8_t old = focus;
    focus = constrain((int16_t)focus + turns, 0, FIELD_COUNT - 1);
    drawField(old);
    drawField(focus);
  } else if (focus == F_SPAN) {
    settings.span = constrain((int16_t)settings.span - turns, 0, SPAN_COUNT - 1);
    drawField(F_SPAN);
  } else changeFrequency(turns);
}

static void pressHome() {
  if (focus <= F_HZ || focus == F_SPAN) {
    editing = !editing;
    drawField(focus);
    if (!editing) storeSaveSettings();
  } else if (focus <= F_SNA) {
    settings.mode = focus - F_SWR;
    noisy = false;
    storeSaveSettings();
    drawHome();
  } else if (focus == F_BAND) openBands();
  else openPlot();
}

static void loopHome() {
  int8_t turns = inputTurns();
  if (turns) turnHome(turns);
  if (inputPressed()) {
    pressHome();
    return;
  }
  uint32_t now = millis();
  if (now - lastSlow > SLOW_CHECK_MS) {
    lastSlow = now;
    meterUpdateSupply();
    synthTune(settings.freq, settings.mode, false);
    noisy = meterInterference();
  }
  if (now - lastLive > LIVE_MS || !lastLive) {
    lastLive = now;
    drawReading();
  }
}

// ---- calibration at power on ----

static void showProgress(uint8_t point, uint16_t) {
  GLCD.FillRect(8, 40, (point + 1) * 7, 6, BLACK);
}

static bool waitPress() {          // true for a press, false when the knob is turned
  inputClear();
  while (true) {
    if (inputPressed()) return true;
    if (inputTurns()) return false;
  }
}

static bool showResult(CalResult r) {
  titleBar(r == CALR_OK ? F("Saved") : F("Not saved"));
  if (r == CALR_WEAK) text(0, 16, F("Signal too weak.\nIs RF IN empty?"));
  if (r == CALR_MISMATCH) text(0, 16, F("Short is not good"));
  text(0, 45, F("Press to go on"));
  waitPress();
  return r == CALR_OK;
}

static void calibrateLoss() {
  titleBar(F("Step 1: open"));
  text(0, 14, F("Remove everything\nfrom RF IN"));
  text(0, 45, F("Press when ready"));
  if (!waitPress()) return;
  titleBar(F("Measuring open"));
  if (!showResult(calibrateOpen(showProgress))) return;
  titleBar(F("Step 2: short"));
  text(0, 14, F("Fit the short on\nRF IN"));
  text(0, 45, F("Press = go on\nTurn = skip"));
  if (!waitPress()) return;
  titleBar(F("Measuring short"));
  showResult(calibrateShort(showProgress));
}

static void calibrateCrystal() {
  char s[10];
  titleBar(F("RF OUT to 10.000 MHz"));
  text(0, 45, F("Turn to adjust\nPress to save"));
  inputClear();
  while (true) {
    textRam(30, 24, number(s, cal.xtalHz, 8, 0));
    synthForget();
    synthTune(10000000UL, MODE_SNA, false);
    int8_t turns = 0;
    while (!(turns = inputTurns()))
      if (inputPressed()) {
        storeSaveCalibration();
        synthForget();
        return;
      }
    cal.xtalHz = constrain(cal.xtalHz + turns * 10L, 26900001L, 27099999L);
  }
}

// Moves the menu marker. Returns true on a press.
static bool waitPressOrTurn(uint8_t *item) {
  inputClear();
  while (true) {
    if (inputPressed()) return true;
    int8_t turns = inputTurns();
    if (turns) {
      *item = constrain((int16_t)*item + turns, 0, 2);
      return false;
    }
  }
}

static void calibrationMenu() {
  uint8_t item = 0;
  while (inputHeld()) ;
  while (true) {
    titleBar(F("Calibration"));
    text(10, 14, F("SWR, open and short"));
    text(10, 27, F("Crystal frequency"));
    text(10, 40, F("Exit"));
    while (true) {
      GLCD.FillRect(0, 12, 7, 40, WHITE);
      text(1, 14 + item * 13, F(">"));
      if (waitPressOrTurn(&item)) break;
    }
    if (item == 0) calibrateLoss();
    else if (item == 1) calibrateCrystal();
    else return;
  }
}

// ---- entry points ----

static void splash() {
  GLCD.ClearScreen();
  GLCD.DrawRoundRect(0, 0, 127, 63, 4);
  bigText(28, 8, PSTR("VU3INI"));
  text(19, 29, F("Antuino Upgrade"));
  text(49, 42, F(FW_SHORT "  "));
  text(10, 52, F("by Sasanka Boruah"));
  uint32_t start = millis();
  while (millis() - start < SPLASH_MS) ;
}

void uiBegin() {
  bool calibrate = inputHeld();
  GLCD.Init();
  GLCD.SelectFont(System5x7);
  splash();
  if (calibrate) calibrationMenu();
  goHome();
}

void uiRefresh() {
  noisy = false;
  goHome();
}

void uiLoop() {
  if (screen == HOME) loopHome();
  else if (screen == BANDS) loopBands();
  else loopPlot();
}
