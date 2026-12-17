#pragma once
#include "config.h"

enum CalResult : uint8_t { CALR_OK = 0, CALR_WEAK, CALR_MISMATCH, CALR_NEEDS_OPEN };
typedef void (*CalProgress)(uint8_t point, uint16_t level10);

void      meterUpdateSupply();        // refreshes the supply reading, call now and then
uint16_t  meterSupply10();            // 5 V rail in 0.1 mV
uint16_t  meterLevel10();             // averaged detector level in 0.1 mV
int16_t   meterValue(uint32_t hz);    // SWR mode: return loss, other modes: dBm. Both x100
uint16_t  swrFromLoss(int16_t loss100);   // SWR x100
bool      meterInterference();        // SWR mode: true when outside signals disturb the reading
CalResult calibrateOpen(CalProgress progress);
CalResult calibrateShort(CalProgress progress);
