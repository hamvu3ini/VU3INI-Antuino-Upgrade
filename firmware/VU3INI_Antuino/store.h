#pragma once
#include "config.h"

#define CAL_POINTS 15
enum CalSource : uint8_t { CAL_IMPORTED = 0, CAL_OPEN = 1, CAL_OPEN_SHORT = 2 };

struct Calibration {
  uint8_t  magic;
  int32_t  xtalHz;
  uint16_t open10[CAL_POINTS];   // detector level with RF IN open, in 0.1 mV
  uint8_t  source;               // CalSource
  uint16_t scale;                // dB trim in 1/1000, 1000 = none
  uint8_t  dualLo;               // 1 = reject image signals in PWR mode
};
extern Calibration cal;

void     storeLoad(uint16_t vcc10);   // imports the factory calibration on first start
void     storeSaveCalibration();
void     storeSaveSettings();
uint32_t calPointHz(uint8_t index);
uint16_t openLevel10(uint32_t hz);    // interpolated between calibration points
