#!/bin/bash
set -e; cd "$(dirname "$0")"
mcs -langversion:7 -main:CoreTests -out:/tmp/coretests.exe -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll ../app/src/Core/*.cs ../app/src/UI/*.cs CoreTests.cs
mono /tmp/coretests.exe ../firmware/build/VU3INI_Antuino.hex
