# RackTide Swap 1.0.2

Demo window images are included in `Screenshots/`. They reconstruct the native window from its source layout using fictional data; see the included README for provenance.

Standalone MelonLoader mod for Data Center 1.1.12b. No RackPilot or gregCore dependency. The game interface is English.

Aim at a switch or its rack and press **F8**. A rack opens a list of its switches; choose the unit to replace. Choose an owned spare or buy a replacement of the same model, review the source, service life and price, then click **Replace switch**. Escape or F8 cancels the window. Save through the game menu to keep a completed replacement.

- **Owned spare:** a working switch of exactly the same model, port layout and catalog item, loose on the floor. Remove the spare's cables and SFP modules first. The spare is consumed only after replacement verification; its existing EOL and failure countdown transfer to the installed switch. Storage shelves, trolleys and held units must be unloaded first.
- **Buy replacement:** the model's current catalog price is charged through the game's `Player.UpdateCoin`, subject to its unlock requirement and available balance. Catalog service life applies. The shop cart is untouched.
- The installed switch keeps its network ID, rack position, label, cable anchors, SFP modules, per-port VLAN policies and LACP membership. The mod uses the same native `NetworkSwitch.RepairDevice` replacement operation as the game's technician, with explicit payment or spare consumption. It does not create replacement cables.
- Select whether the replacement should be on or off. Already assigned technician jobs and co-op sessions are excluded. Routers and firewalls are outside this first version's scope.
- A preview expires after 60 seconds. Live model, ports, cables, mount, VLAN policies, LACP and spare availability are checked again before applying. Failed replacement attempts restore wear/power/VLAN state and refund a purchase; the spare is retained. Before/after/error journals are under `UserData/QuickSwap/changes`.
- Idle work is one key check per frame. Model/inventory scans run only when opening the dialog; there is no background topology scan, timer reset or auto-purchase.

Install `QuickSwap.dll` under the game's `Mods` directory with the game closed, then restart. `Install.ps1` performs this copy and backs up an older QuickSwap DLL if present. It does not replace RackPilot or other mods.

Change the hotkey under `[QuickSwap]` in `UserData/MelonPreferences.cfg` with the game closed. Default: `Key = "F8"` (MelonLoader's enum preference format).

Build: `dotnet build QuickSwap.csproj -c Release`. Unit checks: `dotnet run --project tests/Checks.csproj -c Release`.

Validation: Release build succeeds with zero warnings; 29 automatic eligibility, lifetime, payment, consumption and rollback checks pass. Fifteen native integration checks pass on a separate saved-game copy, including a paid Off replacement, an owned-spare replacement of a broken switch, exact payment, both EOL countdowns, spare consumption, port/module/VLAN/LACP preservation and native saving. The saved replacement was reloaded successfully. The English dialog, review/apply buttons and Escape cancellation were exercised in the running game. Validation details are included under `validation/`.
