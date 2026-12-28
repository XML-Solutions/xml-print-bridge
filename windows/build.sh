#!/usr/bin/env bash
# Builds the Windows installer on Linux. Needs a .NET SDK 8+, Wine, ImageMagick, librsvg, unzip and Node.
# Set XML_PRINT_TEST_LABEL to a PDF outside this repository to replace the generic test label.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); repo=$(dirname "$here")
cache=${XML_PRINT_BUILD_CACHE:-$HOME/.cache/xml-print-bridge-build}
work=$here/build; stage=$work/stage; app=$stage/app
version=$(node -p "require('$repo/package.json').version")
export WINEPREFIX=$cache/wine WINEDEBUG=-all WINEDLLOVERRIDES="winemenubuilder.exe=d" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false

NODE=26.15.1; SUMATRA=3.6.1; INNO=7.1.1
fetch() { # url sha256 file
  [ -f "$cache/$3" ] || { curl -fsSL "$1" -o "$cache/$3.part"; mv "$cache/$3.part" "$cache/$3"; }
  echo "$2  $cache/$3" | sha256sum -c --quiet
}
mkdir -p "$cache"; rm -rf "$work"; mkdir -p "$app/node" "$app/sumatra" "$app/bridge" "$app/licenses"
. "$here/checksums.sh"
fetch "https://nodejs.org/dist/v$NODE/node-v$NODE-win-x64.zip" "$NODE_SHA" "node-$NODE.zip"
fetch "https://www.sumatrapdfreader.org/dl/rel/$SUMATRA/SumatraPDF-$SUMATRA-64.zip" "$SUMATRA_SHA" "sumatra-$SUMATRA.zip"
fetch "https://raw.githubusercontent.com/sumatrapdfreader/sumatrapdf/${SUMATRA}rel/COPYING" "$COPYING_SHA" "sumatra-$SUMATRA-COPYING"
fetch "https://github.com/jrsoftware/issrc/releases/download/is-${INNO//./_}/innosetup-$INNO-x64.exe" "$INNO_SHA" "inno-$INNO.exe"

unzip -qjo "$cache/node-$NODE.zip" "*/node.exe" -d "$app/node"
unzip -qjo "$cache/node-$NODE.zip" "node-v$NODE-win-x64/LICENSE" -d "$work" && mv "$work/LICENSE" "$app/licenses/node.txt"
unzip -qjo "$cache/sumatra-$SUMATRA.zip" -d "$work/sumatra" && mv "$work"/sumatra/SumatraPDF*.exe "$app/sumatra/SumatraPDF.exe"
cp "$cache/sumatra-$SUMATRA-COPYING" "$app/licenses/sumatrapdf-GPLv3.txt"
cp "$repo/LICENSE" "$app/licenses/xml-print-bridge.txt"
printf 'SumatraPDF %s is included unmodified under the GPLv3.\r\nSource code: https://github.com/sumatrapdfreader/sumatrapdf/tree/%srel\r\n' \
  "$SUMATRA" "$SUMATRA" > "$app/licenses/sumatrapdf-source.txt"
cp -r "$repo/src" "$repo/package.json" "$app/bridge/"
mkdir "$app/preview"; cp "$here"/preview/{package.json,package-lock.json,render.mjs} "$app/preview/"
npm ci --prefix "$app/preview" --omit=dev --ignore-scripts --no-audit --no-fund --silent
pdfium=$app/preview/node_modules/@hyzyla/pdfium
cat "$pdfium/LICENSE.md" "$pdfium/THIRD_PARTY_NOTICES.md" > "$app/licenses/pdfium.txt"
if [ -n "${XML_PRINT_TEST_LABEL:-}" ]; then
  [ "$(head -c 5 "$XML_PRINT_TEST_LABEL")" = "%PDF-" ] || { echo "XML_PRINT_TEST_LABEL is not a PDF" >&2; exit 1; }
  install -m 644 "$XML_PRINT_TEST_LABEL" "$app/etiqueta-prueba.pdf"
else
  node "$here/make-test-label.mjs" "$app/etiqueta-prueba.pdf"
fi
for size in 256 64 48 40 32 24 20 16; do rsvg-convert -w $size -h $size "$here/assets/icon.svg" -o "$work/icon-$size.png"; done
magick "$work"/icon-{256,64,48,40,32,24,20,16}.png "$stage/icon.ico"
rsvg-convert -h 78 "$here/assets/logo.svg" -o "$stage/logo.png"
mkdir "$app/fonts"; cp "$here"/assets/fonts/*.ttf "$app/fonts/"; cp "$here"/assets/fonts/*-OFL.txt "$app/licenses/"
"${DOTNET:-dotnet}" build "$here/tray" -c Release -v quiet --nologo -p:Version="$version" -p:IconFile="$stage/icon.ico" -p:LogoFile="$stage/logo.png" \
  -p:BaseIntermediateOutputPath="$work/obj/" -p:OutputPath="$work/tray/"
cp "$work/tray/XmlPrintBridge.exe" "$app/"

run() { if [ -n "${DISPLAY:-}" ]; then "$@"; else xvfb-run -a "$@"; fi; }
iscc="$WINEPREFIX/drive_c/inno-$INNO/ISCC.exe"
[ -f "$iscc" ] || run wine "$cache/inno-$INNO.exe" /VERYSILENT /SUPPRESSMSGBOXES /CURRENTUSER /NOICONS "/DIR=C:\\inno-$INNO"
run wine "$iscc" /Q "/DVersion=$version" "/DStage=Z:${stage//\//\\}" "/DOut=Z:${work//\//\\}" "Z:${here//\//\\}\\installer.iss"
sha256sum "$work/XML-Print-Bridge-Setup-$version.exe"
