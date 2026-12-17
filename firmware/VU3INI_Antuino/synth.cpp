// Si5351a control, after the v2.1 driver. CLK0 = RF OUT, CLK1 = SWR bridge, CLK2 = receiver LO.
#include "synth.h"
#include "store.h"
#include <Wire.h>

#define SI_ADDR         0x60
#define REG_CLK0        16
#define REG_PLL_A       26
#define REG_PLL_B       34
#define REG_MS0         42
#define REG_PLL_RESET   177
#define CLK_OFF         0x80
#define CLK_ON          0x4F
#define SRC_PLL_B       0x20
#define PLL_MAX_HZ      900000000UL
#define DENOMINATOR     1048575UL
#define DIV4_ABOVE_HZ   150000000UL

enum Clock : uint8_t { CLK_RF_OUT = 0, CLK_BRIDGE = 1, CLK_LO = 2 };

static uint32_t tunedHz = 0;
static uint8_t tunedMode = 0xFF;
static bool tunedSide = false;

static void writeReg(uint8_t reg, uint8_t value) {
  Wire.beginTransmission(SI_ADDR);
  Wire.write(reg);
  Wire.write(value);
  Wire.endTransmission();
}

static void writeParams(uint8_t base, uint32_t p1, uint32_t p2, uint32_t p3, uint8_t extra) {
  writeReg(base + 0, p3 >> 8);
  writeReg(base + 1, p3);
  writeReg(base + 2, ((p1 >> 16) & 0x03) | extra);
  writeReg(base + 3, p1 >> 8);
  writeReg(base + 4, p1);
  writeReg(base + 5, ((p3 >> 12) & 0xF0) | ((p2 >> 16) & 0x0F));
  writeReg(base + 6, p2 >> 8);
  writeReg(base + 7, p2);
}

static void clockOff(Clock clk) { writeReg(REG_CLK0 + clk, CLK_OFF); }

static void clockSet(Clock clk, uint32_t hz) {
  uint8_t rDiv = 0;
  while (hz < 1000000UL) {          // the multisynth cannot divide below about 500 kHz by itself
    hz <<= 1;
    rDiv += 0x10;
  }
  uint32_t divider = hz > DIV4_ABOVE_HZ ? 4 : (PLL_MAX_HZ / hz) & ~1UL;
  uint32_t pll = divider * hz;
  uint32_t xtal = cal.xtalHz;
  uint32_t mult = pll / xtal;
  uint32_t num = (float)(pll % xtal) * DENOMINATOR / xtal;
  uint32_t whole = 128 * num / DENOMINATOR;
  writeParams(clk == CLK_LO ? REG_PLL_B : REG_PLL_A,
              128 * mult + whole - 512, 128 * num - DENOMINATOR * whole, DENOMINATOR, 0);
  if (divider == 4) writeParams(REG_MS0 + 8 * clk, 0, 0, 1, 0x0C);   // AN619 divide-by-4 mode
  else writeParams(REG_MS0 + 8 * clk, 128 * divider - 512, 0, 1, rDiv);
  writeReg(REG_PLL_RESET, 0xA0);
  writeReg(REG_CLK0 + clk, CLK_ON | (clk == CLK_LO ? SRC_PLL_B : 0));
}

bool synthHasOtherSide(uint32_t hz) { return hz >= LO_SWITCH_HZ && hz < HARMONIC_HZ; }

void synthForget() { tunedMode = 0xFF; }

void synthTune(uint32_t hz, uint8_t mode, bool otherSide) {
  if (hz < FREQ_MIN) hz = FREQ_MIN;
  if (hz == tunedHz && mode == tunedMode && otherSide == tunedSide) return;

  uint32_t source = hz, lo;
  if (hz < LO_SWITCH_HZ) lo = hz + IF_HZ;
  else if (hz < HARMONIC_HZ) lo = otherSide ? hz + IF_HZ : hz - IF_HZ;
  else {
    source = hz / 3;
    lo = source - IF_HZ / 3;
  }
  if (mode != tunedMode) {
    if (mode != MODE_SWR) clockOff(CLK_BRIDGE);
    if (mode != MODE_SNA) clockOff(CLK_RF_OUT);
  }
  clockSet(CLK_LO, lo);
  if (mode == MODE_SWR) clockSet(CLK_BRIDGE, source);
  if (mode == MODE_SNA) clockSet(CLK_RF_OUT, source);
  tunedHz = hz;
  tunedMode = mode;
  tunedSide = otherSide;
  delay(SETTLE_MS);
}

void synthSource(bool on) {
  writeReg(REG_CLK0 + CLK_BRIDGE, on ? CLK_ON : CLK_OFF);
  delay(SETTLE_MS);
}
