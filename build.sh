#!/bin/bash
# Builds firmware, app, installer and zip. "./build.sh" raises the last version number, "./build.sh same" keeps it.
# REFASM is the v4.6 folder of https://github.com/mono/reference-assemblies. Building against it, not against
# Mono's own libraries, keeps out functions that Windows does not have. ApiCheck then confirms it.
# Needs: avr-gcc 7.3, mono-mcs, mingw-w64 windres, nsis, zip. CORE and GLCD as for firmware/build.sh.
set -eu
: "${REFASM:?path to the .NET Framework 4.6 reference assemblies}"
cd "$(dirname "$0")"; ROOT=$PWD
if [ "${1:-}" != same ]; then awk -F. '{print $1"."$2"."$3+1}' VERSION > VERSION.new; mv VERSION.new VERSION; fi
V=$(cat VERSION); NAME="VU3INI Antuino Upgrade"
echo "namespace Vu3ini.Antuino.Core { internal static class BuildVersion { public const string App = \"$V\"; } }" > app/src/Core/BuildVersion.cs
firmware/build.sh
[ "$(sed -n 's/.*FW_VERSION *"\(.*\)".*/\1/p' firmware/VU3INI_Antuino/config.h)" = "$(sed -n 's/.*FirmwareVersion = "\(.*\)";.*/\1/p' app/src/Core/AppInfo.cs)" ] || { echo "Firmware versions differ"; exit 1; }
rm -rf out; STAGE="$ROOT/out/stage"; mkdir -p "$STAGE"/{tools,firmware,driver,licences,source}
W=${V//./,},0
cat > out/app.rc <<R
1 ICON "../installer/app.ico"
1 24 "../installer/app.manifest"
1 VERSIONINFO
FILEVERSION $W
PRODUCTVERSION $W
BEGIN
 BLOCK "StringFileInfo" BEGIN BLOCK "040904B0" BEGIN
  VALUE "CompanyName", "VU3INI"
  VALUE "FileDescription", "$NAME"
  VALUE "FileVersion", "$V"
  VALUE "ProductName", "$NAME"
  VALUE "ProductVersion", "$V"
  VALUE "LegalCopyright", "Sasanka Boruah VU3INI, GNU GPL v3"
 END END
 BLOCK "VarFileInfo" BEGIN VALUE "Translation", 0x409, 1200 END
END
R
(cd out && x86_64-w64-mingw32-windres --preprocessor=gcc --preprocessor-arg=-E --preprocessor-arg=-xc --preprocessor-arg=-DRC_INVOKED -O res -o app.res app.rc)
mcs -nostdlib -noconfig -langversion:7 -optimize+ -warn:4 -target:winexe -platform:x64 -win32res:out/app.res -out:"$STAGE/$NAME.exe" -r:"$REFASM/mscorlib.dll" -r:"$REFASM/System.dll" -r:"$REFASM/System.Core.dll" -r:"$REFASM/System.Drawing.dll" -r:"$REFASM/System.Windows.Forms.dll" app/src/Core/*.cs app/src/UI/*.cs
tests/api_check.sh "$STAGE/$NAME.exe"
cp installer/app.config "$STAGE/$NAME.exe.config"
cp third_party/avrdude/* "$STAGE/tools/"; cp third_party/driver/* "$STAGE/driver/"; cp firmware/build/VU3INI_Antuino.hex "$STAGE/firmware/"
cp firmware/VU3INI_Antuino/LICENSE "$STAGE/licences/GPL-3.0.txt"; cp /usr/share/common-licenses/GPL-2 "$STAGE/licences/GPL-2.0 (AVRDUDE).txt"; cp /usr/share/common-licenses/LGPL-2.1 "$STAGE/licences/LGPL-2.1 (GLCD and Arduino libraries).txt"
echo "The CH340 USB driver in the driver folder is by WCH (wch.cn), unchanged and signed by Microsoft. It is free to use with their chips." > "$STAGE/licences/CH340 driver.txt"
sed 's/$/\r/' "docs/User guide.txt" > "$STAGE/User guide.txt"
tar --exclude=out --exclude=build --exclude=__pycache__ --exclude=.pytest_cache --exclude='*.so' --exclude=antuino_sim --exclude=driver --exclude=third_party/avrdude -cf - VERSION build.sh app firmware installer docs tests third_party | tar -xf - -C "$STAGE/source"
mkdir -p out/zip; FILE="VU3INI_Antuino_Upgrade_Setup_v$V"
makensis -V2 -WX -DVERSION="$V" -DSTAGE="$STAGE" -DOUTPUT="$ROOT/out/zip/$FILE.exe" installer/setup.nsi
cp "$STAGE/User guide.txt" "out/zip/Read me first.txt"
[ -f docs/vu3ini-test-report.md ] && cp docs/vu3ini-test-report.md out/zip/ || true
(cd out/zip && sha256sum "$FILE.exe" > "$FILE.sha256.txt" && zip -q -X -9 "../$FILE.zip" *)
ls -la out/*.zip out/zip
