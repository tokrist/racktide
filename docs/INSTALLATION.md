# Installation and upgrades

RackTide currently targets Windows x64, Data Center 1.1.12b and MelonLoader 0.7.3. Mac/Linux native builds have not been verified.

## GitHub downloads

Close Data Center. Extract the chosen release ZIP into the directory containing `Data Center.exe`. It contains a `Mods` directory; merge it with the existing one. Console includes its managed window helper under `Mods/RackPilot/` and needs .NET 8 plus Chrome or Edge. Do not put its helper DLL directly into the top-level `Mods` directory.

## Workshop

Subscribe to the desired item. MelonLoader mods need installation into the game's `Mods` directory; Steam's download alone places content under `Data Center_Data/StreamingAssets/Mods/workshop_<id>` on the tested game build. Merge the downloaded item's `Mods` directory into the game root, or use a compatible Workshop-to-MelonLoader sync tool you already maintain. RackTide does not require gregCore or silently install a loader/sync plugin.

Legacy CableFlow 1.x requires the original RackAutoCable mod. CableFlow 2.0 is a standalone planner and does not require it. When upgrading to 2.0, unsubscribe from the old RackAutoCable item and remove only `RackAutoCable.dll` from `Mods` with the game closed. Keep `RackAutoCable.Fix.dll`, the compatibility filename of CableFlow itself. Remove a temporary `RackAutoCable.Fix.dll.nosync` marker after installing the stable 2.0 package so a compatible Workshop sync tool can update it normally. Do not install AutoSfp as a RackTide dependency.

CableFlow 3 requires **RackTide Console 0.3 or newer**. Subscribe to and install both items. Use **Console → Cabling**; F9 selects that workspace. Console and Swap still work on their own.

## Updating

Close the game before replacing a DLL. The public names are RackTide Console, Swap and CableFlow; the compatibility filenames remain `RackPilot.dll`, `QuickSwap.dll` and `RackAutoCable.Fix.dll`. Replace existing copies and keep only one copy of each. Preserve `UserData/RackPilot/` and `UserData/QuickSwap/` for preferences, policies and journals.

Console web overrides under `UserData/RackPilot/web/` take precedence over embedded files. Its installer updates the known override assets and backs up prior files. If installing by hand and an old UI persists, remove only those overrides with the game closed to return to the embedded UI.

Start the game through Steam and load a save. Direct executable launch has produced a Steam license error on the tested installation. Game changes persist only after saving in the game.

## Removing a mod

With the game closed, remove its DLL. Console's helper is under `Mods/RackPilot/`; it can also be removed. Removing a mod does not undo configuration already stored in your save. If using a Workshop sync tool, unsubscribe or disable that tool's managed copy as well so it does not restore the DLL.
