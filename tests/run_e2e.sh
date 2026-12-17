#!/bin/bash
# The real window, real avrdude and real Nano bootloader against the simulated Antuino.
# Usage: run_e2e.sh <backup folder with flash_1.hex and eeprom_1.hex> <folder of Linux avrdude>
MAIN="${3:-E2E}"   # or Faults
set -eu; cd "$(dirname "$0")"; B="$1"; A="$2"; W=$(mktemp -d); export W
mkdir -p "$W/app/tools" "$W/app/firmware" "$W/অসম home" "$W/shots"
cp "$A/bin/avrdude" "$A/etc/avrdude.conf" "$W/app/tools/"; cp ../firmware/build/VU3INI_Antuino.hex "$W/app/firmware/"
mcs -nostdlib -noconfig -langversion:7 -main:$MAIN -out:"$W/app/e2e.exe" -r:"$REFASM/mscorlib.dll" -r:"$REFASM/System.dll" -r:"$REFASM/System.Core.dll" -r:"$REFASM/System.Drawing.dll" -r:"$REFASM/System.Windows.Forms.dll" ../app/src/Core/*.cs ../app/src/UI/*.cs $MAIN.cs
python3 - "$B/eeprom_1.hex" "$W/ee.bin" <<'P'
import sys
m=bytearray(b'\xff'*1024)
for l in open(sys.argv[1]):
    r=bytes.fromhex(l.strip()[1:]); m[r[1]<<8|r[2]:(r[1]<<8|r[2])+r[0]]=r[4:4+r[0]] if r[3]==0 else b''
open(sys.argv[2],'wb').write(m)
P
: > "$W/control"
IMAGE="$B/flash_1.hex"
[ $MAIN = E2E ] || IMAGE="${BOOT:?bootloader hex for the foreign device}"
( printf 'hex %s\neeprom %s\nboot 30720\nreset\nsaveflash %s\nsaveeeprom %s\nserve /dev/ttyANT\n' "$IMAGE" "$W/ee.bin" "$W/flash0" "$W/ee0"; exec tail -n +1 -f "$W/control" ) | sim/antuino_sim > "$W/sim.log" 2>&1 &
sleep 2; cat "$W/sim.log"
[ -n "${DISPLAY:-}" ] || { Xvfb :77 -screen 0 1280x800x24 >/dev/null 2>&1 & export DISPLAY=:77; sleep 2; }
set +e
if [ $MAIN = Faults ]; then HOME="$W/অসম home" XDG_DOCUMENTS_DIR= LANG=C.UTF-8 LD_PRELOAD="$PWD/sim/modemlines.so" timeout 300 mono "$W/app/e2e.exe" /dev/ttyANT "$W/control"; R=$?; pkill -f "tail -n +1 -f $W/control"; exit $R; fi
HOME="$W/অসম home" XDG_DOCUMENTS_DIR= LANG=C.UTF-8 LD_PRELOAD="$PWD/sim/modemlines.so" timeout 560 mono "$W/app/e2e.exe" "$W/shots" "$W/control" /dev/ttyANT "$B"; R=$?
printf 'saveflash %s\nsaveeeprom %s\nstatus\nquit\n' "$W/flash1" "$W/ee1" >> "$W/control"; sleep 3
cmp "$W/flash0" "$W/flash1" && echo "ok    flash is back to the original, byte for byte, bootloader included"
cmp "$W/ee0" "$W/ee1" && echo "ok    calibration memory is back to the original, byte for byte"
tail -3 "$W/sim.log"; echo "$W"; find "$W/অসম home" -type f | head -20; pkill -f "tail -n +1 -f $W/control"; exit $R
