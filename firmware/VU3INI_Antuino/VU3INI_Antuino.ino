// VU3INI Antuino Upgrade firmware. See config.h for credits and licence.
#include <glcd.h>
#include <Wire.h>
#include <EEPROM.h>
#include "config.h"
#include "input.h"
#include "meter.h"
#include "remote.h"
#include "store.h"
#include "ui.h"

void setup() {
  remoteBegin();
  Wire.begin();
  analogReference(DEFAULT);
  inputBegin();
  meterUpdateSupply();
  storeLoad(meterSupply10());
  uiBegin();
  Serial.println(F("ID,VU3INI-ANTUINO," FW_VERSION));
}

void loop() {
  remotePoll();
  uiLoop();
}
