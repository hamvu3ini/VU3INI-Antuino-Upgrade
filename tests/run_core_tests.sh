#!/bin/bash
set -e; cd "$(dirname "$0")"
mcs -nostdlib -noconfig -langversion:7 -main:CoreTests -out:/tmp/coretests.exe -r:"$REFASM/mscorlib.dll" -r:"$REFASM/System.dll" -r:"$REFASM/System.Core.dll" -r:"$REFASM/System.Drawing.dll" -r:"$REFASM/System.Windows.Forms.dll" ../app/src/Core/*.cs ../app/src/UI/*.cs CoreTests.cs
mono /tmp/coretests.exe ../firmware/build/VU3INI_Antuino.hex
