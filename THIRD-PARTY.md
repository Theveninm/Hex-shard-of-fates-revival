# Third-party components

The `mod` folder contains, unmodified, the official **BepInEx 5.4.23.2 (Windows x86)** release:
https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2

| Component | License | Files |
|---|---|---|
| BepInEx | LGPL-2.1 | `mod/BepInEx/core/BepInEx*.dll` |
| Unity Doorstop | LGPL-2.1 | `mod/winhttp.dll`, `mod/doorstop_config.ini` |
| HarmonyX | MIT | `mod/BepInEx/core/0Harmony*.dll`, `HarmonyXInterop.dll` |
| MonoMod | MIT | `mod/BepInEx/core/MonoMod.*.dll` |
| Mono.Cecil | MIT | `mod/BepInEx/core/Mono.Cecil*.dll` |

`mod/BepInEx/plugins/HexRevival/HexRevival.dll` and `HexRevival.exe` are built from this repository's source.

`mod/BepInEx/plugins/HexRevival/Localization/hex_carddata_zh.xlf` and `hex_uidata_zh.xml`: simplified Chinese
translation of the cards and interface by **yangbowen** (community translation, machine-assisted, terminology from the
game's official Chinese texts), with link and icon markup repaired by `tools/l10n_fix.py`. They replace the game's
incomplete Chinese files only while the mod is installed; the game's own files are not modified.

`HexRevival.dll` embeds the Discord logo (its top bar button opening the Discord server), drawn from the
[Simple Icons](https://simpleicons.org) path (CC0-1.0). The logo is a trademark of Discord Inc., used to link to a
Discord server as its brand guidelines allow.
