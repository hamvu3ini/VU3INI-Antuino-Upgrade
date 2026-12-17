#!/bin/bash
# Stops the build when the program uses anything the real .NET Framework 4.6 does not have.
set -eu
W=$(mktemp -d); C=$(find /usr/lib/mono/gac -name Mono.Cecil.dll | head -1); cp "$C" "$W/"
mcs -out:"$W/ApiCheck.exe" -r:"$C" -r:System.Core.dll "$(dirname "$0")/ApiCheck.cs"
mono "$W/ApiCheck.exe" "$1" "$REFASM"
