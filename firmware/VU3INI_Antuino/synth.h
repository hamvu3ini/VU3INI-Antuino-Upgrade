#pragma once
#include "config.h"

void synthTune(uint32_t hz, uint8_t mode, bool otherSide);  // returns after the detector has settled
void synthSource(bool on);       // switches the SWR source without moving the receiver
void synthForget();              // forces the next synthTune to program the chip
bool synthHasOtherSide(uint32_t hz);
