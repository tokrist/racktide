# RackTide CableFlow 3.5.2

Rebuilt for Data Center 1.2.1. Its Unity 6000.6 loader prerequisite is documented in [loader compatibility](https://github.com/tokrist/racktide/tree/main/compat/loader). A failed optional native planner hook stops CableFlow for that session and removes its own hooks while leaving the game and Console running.

The planner is hosted inside Console → Cabling. RackTide Console 0.3 or newer is required.

CableFlow plans and builds physical game cables using existing wiring as a reference. It supports servers, rack switches, distribution switches, routers, firewalls, patch panels and customer/Internet panels. MelonLoader and Console 0.3+ are required; original RackAutoCable, AutoSfp and IPAM are not required.

## Use

1. Load a single-player saved game and open **Console → Cabling**, or press **F9** to select it in the same managed Console window. The Designer Room has its own isolated, free cabling context. `RackTide.CableFlow.PlannerKey` changes the key; F8 remains available to Swap.
2. Select a rack on the **Workspace** map, expand a device and choose **Choose port on panel**. Sockets follow the prefab's actual rows and spacing, including modded switches. Choose source and destination sockets, choose a preset or medium/color/role, then **Add connection**. Occupied and already drafted ports are disabled. Drag to pan, wheel to zoom, or use the keyboard controls.
3. To copy an existing pattern, select its rack and choose **Use as wiring reference**, then select another rack and **Copy wiring here**. Review the distribution peers or remap a peer by selecting its rack and compatible switch. Network equipment must have matching port layouts; server generations and counts may differ when the hardware family and ports match. Select an overhead piece on the same map to zoom into its numbered lanes. **Esc** clears the overhead selection and restores the previous map view. Empty SFP cages can receive compatible modules when the reviewed plan requires them.
4. Review the cable routes, ports and new modules. Rejected connections remain in the table: **Edit cable** changes the compatible cable type, preset, color or role without selecting the ports again. It is also available in the draft's **Connections** dialog. Editing rechecks the route, modules and total while keeping the other connections and explicit waypoints. The maximum total stays beside **Apply wiring** below the table. Use a row's trash icon to remove that planned connection and update the total. **Apply wiring** rechecks the physical inventory. Preview expires after 90 seconds; changed equipment or policies require a new preview.
5. Save in the game to persist completed cabling.

For example, if servers in rack 2 connect to two switches in rack 1, copying rack 2 to rack 4 proposes the matching switches in rack 3. **Matching neighbour** requires a unique rack at the same relative position and compatible switches at matching heights. Click a switch card to override it. Other remote peers keep their original selection. Review the switch names and available ports before applying.

Existing wires are retained. Matching rows reproduce the reference cable colours and route through corresponding rack guides where available. Each new connection reserves a distinct compatible port. Unsupported layouts, occupied ports, missing modules, insufficient funds or unavailable routes stop the operation.

### Hooks above customers and racks

Select an overhead piece in **Workspace**. **Hooks** shows the attachment points on a customer bar or rack support. **Lanes** shows the clip rows on the same piece. A and B label the two banks of a double support. Lines between matching points are selectable crossings. Translucent outlines show the approximate rack footprints from their centers and cable guides. Hover a point or line to see both ends and the names of the racks with access, including both racks at a shared drop.

Click a line to set a two-way crossing rule. Each end still has to allow the cable. Removing the crossing rule leaves both hook rules intact. Automatic routing tries permitted aligned crossings first when the racks face each other.

Select a numbered point to set its cable media, traffic class and role. **Inherit rule** removes just this override. A hook otherwise uses its lane rule when available, then the piece default. Changes affect new plans only. FC reservations do not enable unsupported SAN connections.

In **Edit route**, the preview shows the actual start and end hook numbers. Choose a **Start hook** or **End hook** to pin either end independently. **Auto** releases that end. Automatic routing prefers straight descents through the rack's own eligible hooks. An existing cable to a neighboring rack's hook does not make it an eligible drop. **Automatic route** clears both pins and intermediate waypoints. Exact routes use only the marked holders.

### Rack server shortcut

With Console 1.2.2, tap **F7** to open Console or aim at a rack with empty hands and hold **F7** for two seconds to add missing server cables. Holding the key again leaves existing connections in place. Use **F10** to toggle connections. If AutoLabels uses F7, change its `PreviewKey` or set a different `ConsoleKey` under `[RackPilot]` in `UserData/MelonPreferences.cfg`.

The saved **Order** control selects top-to-bottom or bottom-to-top switch-port allocation for new server links, rack copies and F10. Existing cables remain in place. **Rescan** refreshes equipment, modules, colors and manually changed cable routes without reloading the save.

Select a rack in Console and use **Connect servers** to review missing server connections. **Disconnect servers** reviews removal of local server-to-switch cables, without a refund; installed modules remain. Both leave switch uplinks and external connections intact. Primary and Backup server links follow separate vertical hook columns, learned as a pair from existing separated wiring or chosen from the rack geometry. If the rack lacks a separate backup guide, review an explicit holder route instead.

Server commands read only the selected rack's native equipment and guide hooks. Applying rechecks that same rack's fresh snapshot; occupancy, modules, movement, rules and funds are still validated. Completed wiring does not wait for a whole-room map refresh. The Cabling map refreshes when visible; the game shortcut does not open it. Runtime timing diagnostics distinguish rack capture, planning, validation, native commit and main-loop intervals from CableFlow's own work.

In the game, aim at a rack within 6 metres and press **F10** once. It fills missing server links, or disconnects local server cables when no missing links remain. The action runs once per press and uses saved Primary/Backup presets for each medium. It requires one or two compatible access switches in that rack; ambiguous racks require explicit port selection. `RackTide.CableFlow.ServerRackKey` changes the key; `None` disables the shortcut. It must differ from `PlannerKey`. The configured key also appears in the game's lower-right interaction hints when aiming at a rack, centred inside the native outlined keycap. J is unchanged. Put down any cable reel before running the action. Co-op remains read-only. Put down held items before automatic wiring.

## Map routes and cable presets

Multi-floor saves have a **Floor** filter on the shared map. Rack and overhead views, height choices and Fit view follow the selected floor; endpoint selection survives floor changes. Vertical risers remain route geometry and do not become floor-height evidence.

Choose **Choose route** beside a draft connection, or **Edit route** in a preview. Drag the map to pan and use the wheel to zoom. Filter overhead or endpoint-rack hooks and height to distinguish stacked lanes. Mark actual holders in travel order; undo, remove or move the points earlier as needed. **Automatic between waypoints** finds permitted paths through all selected points. **Follow marked holders exactly** uses that complete holder sequence, including in an empty network without reference cables. It is an explicit manual route, not a fallback when automatic discovery fails. Review the final path and price before applying. Missing points or prohibited sections fail validation.

If an automatic route fails, the marker identifies the first blocked holder on a path to the destination or next waypoint. Check the named lane or section rule. The planner favors paths with fewer restrictions and prefers a straight continuation at a junction when tied. A dashed segment marks the conflict. Only a complete, permitted route can be applied.

**Cable presets** stores named medium/color pairs in `UserData/RackTide/CableFlow/cable-presets.json`. Create, edit or remove presets there, then choose one when adding a connection. Initial defaults follow this scheme; saved custom presets are preserved:

| Preset | Medium | Color |
| --- | --- | --- |
| CAT6E Primary | UTP | `#1450FF` |
| CAT6E Backup | UTP | `#0A0A0A` |
| FIBER Primary | Fibre | `#00FF00` |
| FIBER Backup | Fibre | `#00C2FF` |
| QSFP Primary | QFibre | `#FF00D4` |
| QSFP Backup | QFibre | `#FFC300` |
| FC Primary | FC | `#00FF00` |
| FC Secondary | FC | `#00C2FF` |

Primary and Backup are routing roles: the planner keeps them on matching reserved lanes, or shared lanes. Templates infer the role from an unambiguous medium/color preset; custom connections choose it explicitly. Legacy default presets acquire their named role on upgrade. Conflicting presets with the same medium/color require an explicit choice. These roles do not prove that a link is logically redundant. Distribution peer, port, cable count and network configuration determine the physical and logical topology. Existing cables are not recolored by preset edits.

### SAN racks

Storage switches, storage boxes and inserted HBA cards appear with their physical ports. **SAN wiring** previews missing local links; **Disconnect SAN** removes reviewed box/HBA-to-storage-switch cables while retaining network uplinks and storage assignments. Aim at a SAN rack and press **Alt+F10** to connect missing SAN links or disconnect them when already fully wired. `RackTide.CableFlow.SanRackKey` accepts another key/modifier combination or `None`.

The automatic SAN pattern uses exactly two local storage switches (upper fabric A, lower fabric B). It connects the rack's storage boxes from the lowest free port on each switch and its HBA cards from the highest free port. When switch ports are limited, it gives each unwired device one connection before allocating a second fabric link, keeps existing wires, and reports what remains unwired. Run **Disconnect SAN** to remove a reduced plan. The game uses its type-1 Fibre reel for FC, which the planner quotes separately from Ethernet. All automatic SAN links use **FC**, on the rack's right frame as viewed from the physical cable face. The inner/left column is **Primary** and the outer/right column is **Secondary**. Secondary retains the existing Backup routing role. FC presets are independent of optical Ethernet Fibre presets. Upgrade defaults copy the previous SAN colors. Automatic and manual SAN routes currently stay inside one rack. Rack copying supports different server/HBA counts and reuses the demonstrated SAN pattern.

### Preview a route

Open **Connections → Route** for a draft or **Review wiring → Edit route** for a planned connection. The colored line follows the planner's actual holders. The numbered lane buttons follow the cable from A to B. Select one to zoom to that section. **Fit** brings the full route back into view.

In **Automatic between waypoints**, add, remove, reorder or undo points to recalculate the path. **Automatic route** clears the points. **Use route** keeps your choice for review. Closing the editor discards the edits. Only **Apply wiring** builds the reviewed cables.

### When a route fails

For a customer wall panel, choose the panel and switch ports in either order and review the connection. Automatic routing first tries the known path. If it finds a gap or a lane reserved for another cable, it can connect the short bar above the panel to the first facing overhead up to 2 m ahead, follow adjoining right-angle tray ends and use a short drop to the top of an unwired switch rack. You can leave the waypoints empty. The plan includes the real hooks and cable length.

On racks with lane rules alone, a Customer lane can drop through its own Non-customer support to the switch rack’s top guide. The support still blocks through traffic and manual waypoints. The drop respects the piece’s cable types and Primary or Backup role. Once any drop on that rack has a hook override, each hook must allow the customer cable through its own or inherited rule. If none qualifies, the plan stops.

At a T-junction, you can reserve the side branch for non-customer cables and keep separate Primary and Backup lanes straight through the junction. The two lane ends must face each other on the same line and level, no more than 2 m apart. CableFlow checks the rules on both sides and won't skip an intervening hook. A waypoint on a blocked branch still needs to be moved or removed.

In **Review wiring**, choose **Show on map**. Green follows the reachable part of the automatic path. An orange marker identifies a restriction. Check the named lane, cable type, Customer setting, Primary or Backup role and rack side. A red marker shows a missing entry or a break in the path. Use **Edit rule** in the review or on the map to open the exact lane override or inherited piece default. **Save and recheck** checks every connection again. Existing cables remain in place. **Fit** shows the wider layout and **Focus issue** returns to the marker.

If a rack lacks a known connection to the overhead, check the physical guides and tray joins. Choose **Follow marked holders exactly**, mark the real holders in order and select **Use route** to review the new path. This works without a starter cable. Manual paths still have to obey lane rules. The highlighted trace is only a diagnostic and cannot be applied as a cable.

## Overhead rules

Overhead pieces appear as thin lines on the overview. Select a piece to inspect its hooks or clip lanes. You can also reserve hooks on an empty customer bar before assigning the panel. Support-frame ConnectorLine chains remain routing joins and are not counted as parallel clip lanes; numbering follows the physical piece when it is rotated. The overview height filter is restored when you press Esc. Click a parallel line or its Lane button to set a rule for that lane. **Piece default** applies to lanes without an override; **Use piece default** removes a lane override. The height filter separates stacked trays. Names appear on hover rather than covering the overview. Choose allowed **UTP**, **Fibre**, **QFibre** media and **All cables**, **Customer** or **Non-customer**, then save. Unconfigured sections initially permit all categories; unchecking every medium or both classes blocks new planned cables on that section. Rules affect future plans and do not remove existing cables. Routing checks each lane's real anchors, including exact manual routes. Short transitions connect a support frame to its own real clip lanes; reserved lanes cannot be bypassed along the frame. Specific lane rules override the piece default. **Racks on this side only** reserves a lane for the endpoint rack nearest that overhead piece on the same side of its centreline, including when the piece is rotated. This keeps mirrored four-lane banks beside their respective rack rows. Each lane also selects Shared, Primary or Backup. Lane colors use both medium and role from saved presets: green/cyan for Fibre, pink/amber for QFibre by default. Shared or ambiguous rules show exact observed cable colors; unused shared lanes remain neutral. Shared permits any cable role; reserved lanes reject unclassified or mismatched cables. Preset role and medium/color travel with custom connections and copied template previews.

**Customer** means a cable with a physical customer wall-panel endpoint. A server assignment or customer VLAN does not change an internal cable into a customer wall lead. Internet panel leads are internal for this classification.

The media, traffic and role filters below the map only change the preview. **Allowed** means every selected combination passes both hooks and the crossing rule. **Restricted** means some combinations pass. **Blocked** means none pass. **Via lanes** means a lane override requires a path through a permitted clip lane. These indicators describe the direct crossing. The full route still needs compatible ports and an accessible path.

Rules persist in `UserData/RackTide/CableFlow/overhead-rules.json`. Section IDs are derived from scene, physical section name and position. Hook rules follow physical anchor IDs. Crossing rules use the IDs of both anchors in a stable order. Lane IDs include all the anchors in the row. Moving or replacing a section may leave an unmatched rule. The UI lists unmatched saved rules for review. With clip-lane overrides, support-frame chains serve entry/exit transitions and cannot substitute for the reserved bank. For a tray with lane overrides, inter-rack routes must pass through a permitted clip lane. On an unrestricted tray the two facing hooks can form a direct crossing. A demonstrated top-of-rack direct entry is retained when copying a reference. Automatic routes use actual holder anchors, same-section collinear neighbors, touching joins, proven cable paths and short demonstrated rack-to-rail transitions. A prohibited or disconnected automatic route fails rather than inventing a straight cable. The map can explicitly define a complete physical route for new layouts.

## Execution and compatibility

For UI development, place individual whitelisted planner files in `UserData/RackTide/CableFlow/web/`. Matching local files override embedded assets; absent files use the packaged version. Keep local overrides compatible with the installed planner when upgrading.

Unity reads and writes run on the game thread. Inventory capture is requested by the planner, sliced to a nominal 1 ms frame budget; there are no recurring scene-wide scans. Three native topology scalars are checked at most four times a second to invalidate stale captures after a late save restore or a cable/device count change. An open workspace requests the next sliced capture. Pure graph searches and hashing run on a worker. Spatial indexes limit segment/riser searches to nearby real holders; server-only plans use a rack-hook graph. Each capture caches repeated parent/section metadata, while placement still validates fresh endpoints and holders. Applying inserts at most one module or cable per frame. A single native call can exceed that budget, which must be measured in live validation.

The quote includes compatible modules and a 5% cable-length allowance. Completed cable length is charged at the captured game reel price, capped by the reviewed quote. Modules are charged after confirmed insertion. `wiring-*.jsonl` records operations locally. **Stop** cancels remaining work; completed wires and purchased modules remain. Failures are not retried automatically, because a native call may already have changed game state.

The Console hosts the planner under `http://127.0.0.1:8178/cableflow/`, with the same loopback Host/Origin checks and a separate mutation token. No second listener or standalone browser window is opened. Its theme follows Console, and switching Console pages retains the draft and map cameras. Overview and overhead maps support drag, wheel zoom, keyboard pan/zoom and Fit view.

The original DLL name `RackAutoCable.Fix.dll` is retained for upgrade compatibility. If original RackAutoCable is installed, its J handler is disabled by default to avoid two competing cable builders. Set `RackTide.CableFlow.EnableLegacyRackAutoCable=true` in MelonLoader preferences to keep it; the previous sliced insertion/performance fix then remains active. CableFlow itself does not need that mod.

Designer cabling edits only the designer mount, charges no money and registers created cables for native template save/clear. Save the designer configuration to persist it. Co-op remains read-only for automatic placement. Firewall, router, VLAN and LACP configuration are not edited by this planner; installed game/native automation handles those separately. CableFlow copies physical cable count and layout, not arbitrary network configuration.

## Verification

Portable planner checks cover overhead restrictions, automatic and exact manual routes, saved-trace recovery, preset validation, reservations, compatible module pricing, fingerprints, distribution peers and parallel templates. Native Release compilation passes. The earlier CableFlow 2.0 Data Center 1.1.12b live test captured 299 devices, 551 existing cables and 22,052 physical hooks, built 18 new cables and inserted four SFP modules. An isolated save/reload retained the first 17 cables, their exact colors and inserted modules. Blocking an overhead section prevented all four affected uplinks. Native preset create/edit/delete persisted correctly. All 133 original save-file hashes were unchanged. Browser tests verified waypoint editing, pan/zoom, preset editing and no console errors on fictional and real snapshots.

Automatic discovery can reject a physically disconnected or unobserved layout; use the explicit map mode to supply its real holders. Co-op placement and every third-party prefab have not been validated; co-op writes remain disabled. A single native call can still take time, so no fixed frame-time guarantee is made.
