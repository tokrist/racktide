# RackTide CableFlow 3.0.0

The planner is hosted inside Console → Cabling. RackTide Console 0.3 or newer is required.

CableFlow plans and builds physical game cables using existing wiring as a reference. It supports servers, rack switches, distribution switches, routers, firewalls, patch panels and customer/Internet panels. MelonLoader and Console 0.3+ are required; original RackAutoCable, AutoSfp and IPAM are not required.

## Use

1. Load a single-player saved game and open **Console → Cabling**, or press **F9** to select it in the same managed Console window. `RackTide.CableFlow.PlannerKey` changes the key; F8 remains available to Swap.
2. In **Copy rack wiring**, click a reference rack and then a target rack on the interactive floor plan. Select a distribution-switch card, then its rack and a compatible switch to remap that peer. Review the copied wiring. Network equipment must have matching port layouts; server generations and counts may differ when the hardware family and server ports match.
3. In **Custom connections**, select a rack or external panel on the canvas, then click the source and destination physical ports in the inspector. Occupied and already drafted ports are disabled. Pick a named preset or medium/color, then **Add connection**. Drag the canvas to pan, wheel to zoom, or use its keyboard controls. Empty SFP cages can receive compatible Fibre or copper modules when the reviewed plan requires them.
4. Review the cable routes, ports, new modules and maximum price. **Apply wiring** rechecks the physical inventory. Preview expires after 90 seconds; changed equipment or policies require a new preview.
5. Save in the game to persist completed cabling.

Existing wires are retained. A template reuses its explicit remote distribution peers, rather than silently selecting the closest switch. Parallel reference connections reserve distinct free ports. Unsupported layouts, occupied ports, missing modules, insufficient funds or unavailable overhead routes stop the operation.

## Map routes and cable presets

Choose **Choose route** beside a draft connection, or **Edit route** in a preview. Drag the map to pan and use the wheel to zoom. Filter overhead or endpoint-rack hooks and height to distinguish stacked lanes. Mark actual holders in travel order; undo, remove or move the points earlier as needed. **Automatic between waypoints** finds permitted paths through all selected points. **Follow marked holders exactly** uses that complete holder sequence, including in an empty network without reference cables. It is an explicit manual route, not a fallback when automatic discovery fails. Review the final path and price before applying. Missing points or prohibited sections fail validation.

**Cable presets** stores named medium/color pairs in `UserData/RackTide/CableFlow/cable-presets.json`. Create, edit or remove presets there, then choose one when adding a connection. Initial defaults follow this scheme:

| Preset | Medium | Color |
| --- | --- | --- |
| CAT6E Primary | UTP | `#FF0000` |
| CAT6E Backup | UTP | `#0000FF` |
| FIBER Primary | Fibre | `#00FF00` |
| FIBER Backup | Fibre | `#00C2FF` |
| QSFP Primary | QFibre | `#FF00D4` |
| QSFP Backup | QFibre | `#FFC300` |

Primary and Backup are style names, not claims that a link is logically redundant. Distribution peer, port, cable count and network configuration determine the physical and logical topology. Existing cables are not recolored by preset edits.

## Overhead rules

Select a physical overhead section from the map or searchable list. Enable the allowed **UTP**, **Fibre**, **QFibre**, **Customer** and **Internal** categories, then save. Unconfigured sections initially permit all categories; unchecking every medium or both classes blocks new planned cables on that section. Rules affect future plans and do not remove existing cables.

**Customer** means a cable with a physical customer wall-panel endpoint. A server assignment or customer VLAN does not change an internal cable into a customer wall lead. Internet panel leads are internal for this classification.

Rules persist in `UserData/RackTide/CableFlow/overhead-rules.json`. Section IDs are derived from scene, physical section name and position; moving or replacing a section may leave an unmatched rule. The UI lists unmatched saved rules for review. Automatic routes use actual holder anchors, same-section collinear neighbors, touching joins, proven cable paths and short demonstrated rack-to-rail transitions. A prohibited or disconnected automatic route fails rather than inventing a straight cable. The map can explicitly define a complete physical route for new layouts.

## Execution and compatibility

Unity reads and writes run on the game thread. Inventory capture is requested by the planner, sliced to a nominal 1 ms frame budget; there are no recurring scene-wide scans. Pure graph searches and hashing run on a worker. Applying inserts at most one module or cable per frame. A single native call can exceed that budget, which must be measured in live validation.

The quote includes compatible modules and a 5% cable-length allowance. Completed cable length is charged at the captured game reel price, capped by the reviewed quote. Modules are charged after confirmed insertion. `wiring-*.jsonl` records operations locally. **Stop** cancels remaining work; completed wires and purchased modules remain. Failures are not retried automatically, because a native call may already have changed game state.

The Console hosts the planner under `http://127.0.0.1:8178/cableflow/`, with the same loopback Host/Origin checks and a separate mutation token. No second listener or standalone browser window is opened. Its theme follows Console, and switching Console pages retains the draft and map cameras. Overview and overhead maps support drag, wheel zoom, keyboard pan/zoom and Fit view.

The original DLL name `RackAutoCable.Fix.dll` is retained for upgrade compatibility. If original RackAutoCable is installed, its J handler is disabled by default to avoid two competing cable builders. Set `RackTide.CableFlow.EnableLegacyRackAutoCable=true` in MelonLoader preferences to keep it; the previous sliced insertion/performance fix then remains active. CableFlow itself does not need that mod.

Co-op and the designer room are read-only for automatic placement. Firewall, router, VLAN and LACP configuration are not edited by this planner; installed game/native automation handles those separately. CableFlow copies physical cable count and layout, not arbitrary network configuration.

## Verification

Portable planner checks cover overhead restrictions, automatic and exact manual routes, saved-trace recovery, preset validation, reservations, compatible module pricing, fingerprints, distribution peers and parallel templates. Native Release compilation passes. The initial Data Center 1.1.12b live test captured 299 devices, 551 existing cables and 22,052 physical hooks, built 18 new cables and inserted four SFP modules. An isolated save/reload retained the first 17 cables, their exact colors and inserted modules. Blocking an overhead section prevented all four affected uplinks. Native preset create/edit/delete persisted correctly. All 133 original save-file hashes were unchanged. Browser tests verified waypoint editing, pan/zoom, preset editing and no console errors on fictional and real snapshots.

Automatic discovery can reject a physically disconnected or unobserved layout; use the explicit map mode to supply its real holders. Co-op placement, the designer room and every third-party prefab have not been validated; co-op/designer writes remain disabled. A single native call can still take time, so no fixed frame-time guarantee is made.
