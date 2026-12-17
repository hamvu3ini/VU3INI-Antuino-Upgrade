#!/bin/bash
# Builds the firmware with the same flags as the Arduino IDE (Arduino Nano, ATmega328P, 16 MHz).
# Needs avr-gcc, the Arduino AVR core 1.8.6 in $CORE and the GLCD library in $GLCD.
set -eu
cd "$(dirname "$0")"
: "${CORE:?path to ArduinoCore-avr}" "${GLCD:?path to the glcd library}"
OUT=build; rm -rf $OUT; mkdir $OUT
F="-mmcu=atmega328p -DF_CPU=16000000L -DARDUINO=10819 -DARDUINO_AVR_NANO -DARDUINO_ARCH_AVR -Os -g -ffunction-sections -fdata-sections -flto"
I="-IVU3INI_Antuino -I$CORE/cores/arduino -I$CORE/variants/eightanaloginputs -I$CORE/libraries/Wire/src -I$CORE/libraries/EEPROM/src -I$GLCD"
CXX="avr-g++ $F -fpermissive -fno-exceptions -fno-threadsafe-statics -std=gnu++11 $I"
for f in VU3INI_Antuino/*.cpp; do $CXX -Wall -Wextra -c "$f" -o "$OUT/sketch_$(basename "$f").o"; done
$CXX -Wall -x c++ -include Arduino.h -c VU3INI_Antuino/VU3INI_Antuino.ino -o $OUT/main.o
for f in $GLCD/*.cpp $CORE/cores/arduino/*.cpp $CORE/libraries/Wire/src/*.cpp; do $CXX -w -c "$f" -o "$OUT/lib_$(basename "$f").o"; done
for f in $CORE/cores/arduino/*.c $CORE/libraries/Wire/src/utility/*.c; do avr-gcc $F -fno-fat-lto-objects -w -std=gnu11 $I -I$CORE/libraries/Wire/src -c "$f" -o "$OUT/lib_$(basename "$f").o"; done
for f in $CORE/cores/arduino/*.S; do avr-gcc $F -x assembler-with-cpp $I -c "$f" -o "$OUT/lib_$(basename "$f").o"; done
avr-gcc $F -fuse-linker-plugin -Wl,--gc-sections -o $OUT/fw.elf $OUT/*.o -lm
avr-objcopy -O ihex -R .eeprom $OUT/fw.elf $OUT/VU3INI_Antuino.hex
avr-size $OUT/fw.elf
SIZE=$(avr-size $OUT/fw.elf | awk 'NR==2{print $1+$2}')
[ "$SIZE" -le 30720 ] || { echo "Too large for the Nano: $SIZE"; exit 1; }
