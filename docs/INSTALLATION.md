# Installation and upgrades

RackTide currently targets Windows x64, Data Center 1.2.1 / Unity 6000.6.10 and MelonLoader 0.7.3 with the separate loader compatibility repair. Mac/Linux native builds have not been verified.

## Data Center 1.2.1 loader repair

The stock MelonLoader 0.7.3 generator does not support this game's metadata 108. A mod DLL update cannot fix startup before mods load. Download `RackTide-Loader-Compatibility-1.2.1-r1.zip` from the [release](https://github.com/tokrist/racktide/releases/tag/cableflow-v3.1.2), extract it outside the game and run its `Install.ps1 -GameRoot '<folder containing Data Center.exe>'` in PowerShell with the game closed. It verifies all thirteen binaries and the installed loader version, backs up affected loader files and forces one binding regeneration. Start through Steam afterwards. The first launch takes longer while bindings regenerate.

This temporary compatibility build is separate from the three Workshop items. Do not copy it into Mods or apply it over a newer official loader. See the [source, supported versions and rollback instructions](../compat/loader/README.md). The corresponding source archive and licenses accompany the same release; game assemblies and saves are not included.

## GitHub downloads

Close Data Center. Extract the chosen release ZIP into the directory containing `Data Center.exe`. It contains a `Mods` directory; merge it with the existing one. Console includes its managed window helper under `Mods/RackPilot/` and needs the x64 .NET 8 Desktop Runtime and Microsoft Edge WebView2 Runtime. Press **F7** to open the overlay, then select **Window** if you prefer a separate window. Do not put its helper DLL directly into the top-level `Mods` directory.

## Workshop

Subscribe to the desired item. MelonLoader mods need installation into the game's `Mods` directory; Steam's download alone places content under `Data Center_Data/StreamingAssets/Mods/workshop_<id>` on the tested game build. Merge the downloaded item's `Mods` directory into the game root, or use a compatible Workshop-to-MelonLoader sync tool you already maintain. RackTide does not require gregCore or silently install a loader/sync plugin.

When upgrading from older RackAutoCable versions, unsubscribe from the original RackAutoCable item and remove only `RackAutoCable.dll` with the game closed. Keep `RackAutoCable.Fix.dll`, CableFlow's compatibility filename. Remove temporary `.nosync` markers after installing the stable package so your Workshop sync tool can update it. AutoSfp is not a dependency.

CableFlow 3 requires **RackTide Console 0.3 or newer**. Subscribe to and install both items. Use **Console → Cabling**; F9 selects that workspace. Console and Swap still work on their own.

## Updating

Close the game before replacing a DLL. The public names are RackTide Console, Swap and CableFlow; the compatibility filenames remain `RackPilot.dll`, `QuickSwap.dll` and `RackAutoCable.Fix.dll`. Replace existing copies and keep only one copy of each. Preserve `UserData/RackPilot/` and `UserData/QuickSwap/` for preferences, policies and journals.

Console web overrides under `UserData/RackPilot/web/` take precedence over embedded files. Its installer updates the known override assets and backs up prior files. If installing by hand and an old UI persists, remove only those overrides with the game closed to return to the embedded UI.

Start the game through Steam and load a save. Direct executable launch has produced a Steam license error on the tested installation. Game changes persist only after saving in the game.

## Removing a mod

With the game closed, remove its DLL. Console's helper is under `Mods/RackPilot/`; it can also be removed. Removing a mod does not undo configuration already stored in your save. If using a Workshop sync tool, unsubscribe or disable that tool's managed copy as well so it does not restore the DLL.
