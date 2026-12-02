# Troubleshooting

## A subscribed mod does not load

Steam downloading an item does not itself install a MelonLoader DLL. With the game closed, locate the downloaded item's `Mods` directory and merge it into the directory containing `Data Center.exe`, or use your existing compatible Workshop sync tool. Keep one copy of each DLL. See [Installation](Installation.md).

Inspect `MelonLoader/Latest.log` for the mod's loaded version. Console uses `RackPilot.dll`, Swap uses `QuickSwap.dll`, and CableFlow uses `RackAutoCable.Fix.dll`; these names are retained for compatibility.

## Console is disconnected or shows an old interface

Start the game through Steam, load a save and allow capture to complete. Console listens at `http://127.0.0.1:8178/`; CableFlow 3 requires Console 0.3+ and opens in its **Cabling** workspace. Restart the game after replacing a DLL.

Console's optional `UserData/RackPilot/web/` overrides take precedence over embedded files. Its installer updates known overrides and backs up prior files. With the game closed, remove an obsolete override to return to the embedded version. Preserve your policies and journals.

## CableFlow cannot find a route

Choose a captured endpoint and free compatible ports. Confirm distribution peers when copying a rack. Check each overhead lane's medium, Customer/Non-customer category and Shared/Primary/Backup reservation. A blocked or disconnected section is rejected, rather than replaced by an invented straight cable.

Use **Choose route** to mark actual holders. Automatic mode visits your ordered waypoints. **Follow marked holders exactly** requires the complete physical holder sequence. Review route, modules and price, then apply before the 90-second preview expires. Changed equipment or policies require a new preview.

Customer overhead classification means a physical customer wall-panel lead. Server ownership or VLAN membership does not make an internal link a Customer cable.

## Two cable builders respond to the same action

CableFlow 3 requires Console and does not require the original RackAutoCable or AutoSfp. When upgrading, unsubscribe from the original RackAutoCable item and remove `RackAutoCable.dll` with the game closed. Keep `RackAutoCable.Fix.dll`. The optional legacy J handler is disabled by default when the original mod is present. Use **Console → Cabling** or F9 for the workspace.

## A change disappears after restart

RackTide applies changes to the running game. Save in the game to persist them. Journals record operations; they are not complete save backups. Stop cancels remaining CableFlow operations and retains completed cables and purchased modules.

## A power or network edit is unavailable

Passive equipment cannot be powered. Broken devices cannot start. Co-op writes are disabled; CableFlow also disables placement in the designer room. CableFlow edits physical wiring; use the game or Console for firewall, router and VLAN configuration.

## Reporting a problem

Use [the issue form](https://github.com/tokrist/racktide/issues/new/choose). Include the affected mod/version, game version, MelonLoader version, relevant other mods, reproduction steps and a short relevant log excerpt. Remove personal paths. Do not upload complete saves, game folders, browser profiles, authentication data or tokens. See [Security](https://github.com/tokrist/racktide/blob/main/SECURITY.md) for private vulnerability reporting.
