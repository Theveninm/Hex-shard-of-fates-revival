#!/usr/bin/env bash
# Assembles the release archive HexRevival-<version>.zip:
#   HexRevival.exe (launcher), HexRevival-Uninstall.exe (uninstaller, built next to the launcher), mod/ (official BepInEx 5.4.23.2 + HexRevival.dll), notices, SHA256SUMS.txt.
# Usage: tools/package.sh <version> <HexRevival.dll> <HexRevival.exe> [<localization folder>]
#   <localization folder>: community translations (hex_carddata_<lang>.xlf, hex_uidata_<lang>.xml), kept out of the
#   repository (they hold the game's texts); copied to BepInEx/plugins/HexRevival/Localization, which the mod loads
#   after the game's Data/Localization (Plugin.cs, Main.GetExtraLocalizationFolders).
set -e
V="$1"; DLL="$2"; EXE="$3"; L10N="$4"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="$(mktemp -d)"; D="$WORK/HexRevival-$V"
mkdir -p "$D/mod/BepInEx/plugins/HexRevival"
BEPINEX_URL="https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.2/BepInEx_win_x86_5.4.23.2.zip"
curl -sSL "$BEPINEX_URL" -o "$WORK/bepinex.zip"
unzip -q "$WORK/bepinex.zip" -d "$D/mod"
rm -f "$D/mod/changelog.txt"
cp "$DLL" "$D/mod/BepInEx/plugins/HexRevival/HexRevival.dll"
if [ -n "$L10N" ]; then
  mkdir -p "$D/mod/BepInEx/plugins/HexRevival/Localization"
  cp "$L10N"/hex_carddata_*.xlf "$L10N"/hex_uidata_*.xml "$D/mod/BepInEx/plugins/HexRevival/Localization/"
fi
cp "$EXE" "$D/HexRevival.exe"
cp "$(dirname "$EXE")/HexRevival-Uninstall.exe" "$D/HexRevival-Uninstall.exe"
cp "$ROOT/README.md" "$ROOT/THIRD-PARTY.md" "$D/"; cp "$ROOT/LICENSE" "$D/LICENSE.txt"
(cd "$D" && find . -type f ! -name SHA256SUMS.txt | sort | xargs sha256sum > SHA256SUMS.txt)
(cd "$WORK" && zip -qr9 "$ROOT/HexRevival-$V.zip" "HexRevival-$V")
rm -rf "$WORK"
echo "OK -> HexRevival-$V.zip"
