#pragma once
#include "config.h"

void uiBegin();                  // splash screen, then the calibration menu if the knob is held
void uiLoop();
void uiRefresh();                // redraw after a change made over USB
void uiJumpToBand(uint8_t band);
