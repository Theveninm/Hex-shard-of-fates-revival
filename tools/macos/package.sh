#!/usr/bin/env bash
# Assembles the macOS release archive HexRevival-<version>-macOS.zip, to extract into the game folder (next to Hex.app):
#   official BepInEx 5.4.23.2 for macOS with run_bepinex.sh set up for Hex.app, HexRevival.dll, the uninstaller
#   (Uninstall HEX Revival.command), notices, SHA256SUMS.txt.
# The HexRevival.dll is the same as in the Windows archive (tools/package.sh).
# Usage: tools/macos/package.sh <version> <HexRevival.dll> [<localization folder>]  (see tools/package.sh)
set -e
V="$1"; DLL="$2"; L10N="$3"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
WORK="$(mktemp -d)"; D="$WORK/HexRevival-$V-macOS"
mkdir -p "$D"
"$ROOT/tools/macos/bepinex.sh" "$D"
cp "$DLL" "$D/BepInEx/plugins/HexRevival/HexRevival.dll"
if [ -n "$L10N" ]; then
  mkdir -p "$D/BepInEx/plugins/HexRevival/Localization"
  cp "$L10N"/hex_carddata_*.xlf "$L10N"/hex_uidata_*.xml "$D/BepInEx/plugins/HexRevival/Localization/"
fi
cp "$ROOT/tools/macos/Uninstall HEX Revival.command" "$D/"; chmod +x "$D/Uninstall HEX Revival.command"
cp "$ROOT/README.md" "$ROOT/THIRD-PARTY.md" "$D/"; cp "$ROOT/LICENSE" "$D/LICENSE.txt"
(cd "$D" && find . -type f ! -name SHA256SUMS.txt -print0 | sort -z | xargs -0 shasum -a 256 > SHA256SUMS.txt)
(cd "$D" && zip -qry9 "$ROOT/HexRevival-$V-macOS.zip" .)
rm -rf "$WORK"
echo "OK -> HexRevival-$V-macOS.zip"
