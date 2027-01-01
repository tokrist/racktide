# Changelog

## Swap 1.0.4

- Fixed a `Method unstripping failed` error that could disable Swap for the rest of the session when F8 opened the rack list or switch window on Unity 6000.6.

## CableFlow 3.5.2

- Automatic routes stay on the endpoint rack's own eligible hooks, even when an existing cable connects to a neighboring rack's hook. Customer Backup respects the rack's hook reservations ([#69](https://github.com/tokrist/racktide/issues/69#issuecomment-8266629623)).
- The hook map shows translucent rack outlines using the captured positions and cable guides.
- Route previews show the actual start and end hook numbers, including automatic and exact routes.

## CableFlow 3.5.1

- Select an aligned pair of facing hooks to reserve the crossing for a cable medium, traffic class or role. The same rule applies in both directions. Each hook keeps its own policy.
- Rack names, alternating bands and dividers mark each side of the aisle. Hovering a hook or line highlights both ends and all racks served by the pair.
- Filter crossings by cable to see allowed, restricted and blocked paths. Trays that require clip lanes have a separate indicator.

## CableFlow 3.5.0

- Inspect numbered customer and rack hooks separately from clip lanes. Each hook can override the inherited cable media, traffic class and role ([#69](https://github.com/tokrist/racktide/issues/69)).
- Automatic routes prefer aligned rack drops. Pin either endpoint in **Edit route** to choose a physical hook while leaving the rest of the route automatic.

## CableFlow 3.4.3

- Customer cables can leave an explicitly allowed lane through its support frame to reach the switch rack. The piece's Non-customer default still applies to through traffic. Wide right-angle junctions no longer require a detour to the opposite tray ([#53](https://github.com/tokrist/racktide/issues/53#issuecomment-7969406295)).
- Use **Edit rule** in a rejected wiring review or route preview to open the blocking lane or piece default and recheck the route after saving.

## CableFlow 3.4.2

- Fixed misleading route warnings at T-junctions ([#53](https://github.com/tokrist/racktide/issues/53#issuecomment-7965810424), [#62](https://github.com/tokrist/racktide/issues/62#issuecomment-7965673875)). Preview and review identify the blocked through lane and its effective rule even when an old cable provides a shortcut down a restricted branch. The marker shows where the permitted path stops.

## CableFlow 3.4.1

- Fixed customer leads at T-junctions ([#53](https://github.com/tokrist/racktide/issues/53#issuecomment-7958225715), [#62](https://github.com/tokrist/racktide/issues/62#issuecomment-7958553876)). Primary and Backup cables can continue straight on their own lanes when the side branch is closed to customers. The preview and wiring plan still honor explicit waypoints and blocked lanes.
- Fixed a customer routing error reported in [#53](https://github.com/tokrist/racktide/issues/53#issuecomment-7955183915). When a Primary cable already crosses a corner, the Backup preview and wiring plan can now follow a separate allowed lane around that corner. Explicit waypoints and lane restrictions still apply.

## CableFlow 3.4.0

- Added live cable paths to the route editor (#62). Automatic routes show the planned holders in the cable color. Select a lane in the route sequence to zoom in. Adding, undoing, removing or reordering waypoints recalculates the preview without building a cable or replacing the review.

## CableFlow 3.3.4

- Fixed #53 for customer wall panels. Automatic routing can now reach the facing overhead, follow adjoining tray corners and descend to a switch rack's top guide without a starter cable. Both directions use the existing cable and lane rules.
- Customer cables compare entry points on the same tray to avoid doubling back. If a panel's own wall bar blocks a cable, the review shows the restriction instead of using a neighboring panel.

## Console 1.2.5

- Large topologies now load rack by rack as you pan and zoom. Fit view shows selectable racks and highlights their neighbors. Zoom in to inspect bundles, individual cables and live rates. The Console skips repeated downloads of unchanged inventories.
- Staggered rooms such as the DMZ no longer add blank rows in the main hall. The floor plan separates distant rooms on each floor.

## Console 1.2.4

- **VLAN ports** uses the actual socket rows and spacing of switches, including modded devices. Select ports directly on the panel in the workspace or the device dialog. Ports with missing or overlapping anchors stay available in a separate list.

## CableFlow 3.3.3

- Fixed #53. Lane rules on a separate nearby overhead run no longer force a detour through that run.
- **Show on map** in a rejected wiring review highlights the reachable path and the affected holder or port. The review distinguishes missing connections from restrictions on cable type, customer leads, role and rack side.

## Console 1.2.3

- Console shows **Open RackTide Console** with the configured shortcut (default **F7**) alongside the game's bottom-right keyboard hints.

## Console 1.2.2

- Press **F7** to open or hide Console over the game. Switch between **In game** and **Window** in the top bar. The selection persists across sessions. Switching keeps the current page and CableFlow draft.
- The Windows helper follows the game window and stops polling while hidden. It uses .NET 8 Desktop Runtime and WebView2.

## CableFlow 3.3.2

- Hold the Console shortcut (default **F7**) for two seconds to connect missing server cables in the rack under the crosshair. This requires Console 1.2.2. **F10** still toggles connections.

- Copy a server rack wired to neighbouring switches onto another matching rack pair (#49). Review the suggested switches, change them if needed and check compatible port capacity before applying. Matching rows retain their cable colours and physical guides.

## CableFlow 3.3.1

- Connect multiple storage boxes automatically in one SAN rack. When ports are limited, connect each device once before adding a second fabric link. Preview the reduced plan and retain existing cables.

## Console 1.2.1 / CableFlow 3.3.0

- Enable isolated Designer Room cabling with free placement, real designer cable registration and room-change validation. Exclude the designer rack/equipment from Console's live data-centre inventory; identify it by its native mount rather than its label.
- Separate FC from optical Ethernet Fibre in capture, presets, cable editing and topology. Route automatic box/HBA SAN links on the right frame, with Primary on the inner/left column and Secondary on the outer/right column. Preserve existing Ethernet presets and their colors.
- Reject automatic cabling while holding an item, including mismatched native hand flags used by inventory mods. Recheck before each native write and restore transient cable-placement state before yielding.
- Plan SAN shortcuts/previews from the selected rack, cache its fabric guide choices, batch floor-plan paint to animation frames and defer live rack DOM changes during dragging.
- Register newly placed cables with the game's waypoint system before restoring transient placement state. This restores routing, packet spawners and save persistence for cables placed with F10 or the Console planner.

## Console 1.2.0

- Use the 1.2.x series for the Console SAN update, following the established first major release. Subsequent fixes in this series increment the patch number.
- Accept 1.2.x snapshots in the Console UI and show the same version in its footer. The snapshot contract and data paths remain compatible; the already published 0.3.5 release is retained below.

## Console 0.3.5 / CableFlow 3.2.0

- Add CableFlow Rescan for manual route, color and module changes, plus whitelisted local UI overrides under `UserData/RackTide/CableFlow/web/` (#41).
- Persist the top-to-bottom or bottom-to-top server wiring order; rack copying and F10 follow it without rearranging existing cables (#42).
- Separate stacked rack floors in Console and CableFlow, retain per-floor cameras and static wall patch-panel connections. Infer floors from horizontal tray pieces, excluding vertical risers and support connectors from ceiling averages (#43).
- Add SAN storage/HBA inventory, power, capacity and assignment controls, local SAN rack planning and the configurable Alt+F10 shortcut (#44). Preserve separate fabric guides and the normal cable previews, costs and native endpoint validation.
- Treat HBA cards as server attachments when copying racks with different server counts. Copy SAN server patterns from the last free storage-switch port down; unused/new HBA cards do not block Ethernet copying.
- Make SAN assignment batches verify the complete resulting allocation and restore the exact original map after native errors, clamping or refresh failures. Detect/report incomplete rollback, including null and originally over-capacity maps. Permit partial reductions of unreachable allocations without permitting growth.

## CableFlow 3.1.3

- Render the configured rack shortcut using an inactive native hint clone with its own text and the game's outlined keycap. Centre and fit multi-character keys such as F10 inside the border. Disable the native action resolver before activation; it cannot resolve mod-created actions reliably on the tested game. Stop failed hint creation once instead of recreating and discarding input assets every five seconds.
- Capture only the selected rack, its equipment and actual local hooks for server connection/disconnection. Revalidate the same rack boundary before applying, including port occupancy, modules, holder movement, rules and funds. Local cable paths that leave the captured rack cannot become proven routing shortcuts.
- Complete a wiring operation as soon as its native writes are confirmed. Refresh the full map on demand in the visible workspace instead of making a finished operation wait for another whole-room capture.
- Yield between native port reads, including large and modded switches, and request unsorted scene anchors before sorting the detached snapshot. Expose rack capture, validation, commit and work-slice timings plus main-loop interval counters that allocate nothing on normal frames for diagnosing intermittent hitches.

## Console 0.3.4

- Guard Console translation writes against duplicate native router references in the same ASN. A thread-bound enumeration scope retains all ASNs for route calculations and exposes each physical router once; normal game-window enumeration and registry keys are unchanged. Native AddRoute/RemoveRoute still perform propagation.
- Snapshot and verify every unique affected peer, including raw null/empty fields, subnet/rule order and route-ID allocators. Reject stale peer membership/configuration after review. Attempt all peer restores after partial native or postcondition failures, verify rollback and report any incomplete restoration.
- Show affected ASN peers in the translation review. Preserve existing duplicate rule tables, the game's first-match peer deletion behavior and local-only ASN-zero/subnet operations. Blank IP arguments use the native game-window null representation.
- Add portable fault-injection/alias regression checks. An isolated Data Center 1.2.1 save reproduced the native alias bug and verified guarded add/edit/delete, other/zero ASNs, stale reviews, whole-group rollback, incomplete-rollback reporting and changed/restored save reloads. The temporary helper was removed and all 133 production save-related files remained unchanged.

## Console 0.3.3 / CableFlow 3.1.2 / Swap 1.0.3

- Rebuild for Data Center 1.2.1 / Unity 6000.6.10 and metadata 108. Add a reproducible, pinned local loader compatibility build with metadata preflight, bounded non-interactive generation and safe managed startup failure. See `compat/loader/README.md`; the loader repair is separate from Workshop mod DLLs.
- Isolate optional Console hooks and CableFlow/Swap callbacks so a changed native API disables the affected feature once and rolls back its hooks instead of repeatedly failing during game startup. Avoid a full assembly type scan when checking for legacy RackAutoCable.
- Give the native rack shortcut hint its own InputActionAsset, required by Unity's InputActionReference.
- Restore stripped managed GUI forwarding/focus methods and a missing generic component constraint in generated Unity bindings. Hotbar/Uplink and Cart Item Stacker can use the updated wrappers without changing their DLLs.
- Add a checksum-scoped compatibility hook for Real Switches 1.4.4's serialized-asset version check. Accept versions 22 and 23 while keeping its bounds, layout and geometry-hash verification; newer mod releases are untouched.

- Connect the real clip lanes to their own overhead support-frame entry points. Automatic routing can enter reserved lanes without traveling along a prohibited frame bypass; medium, role, customer and rack-side rules still apply.
- Keep Primary and Backup server cables on separate vertical hook columns. Learn separated guide pairs from existing racks, with physical geometry as a fallback for new and modded racks. Report racks without a separate backup guide instead of silently sharing one.
- Default copper server presets use blue `#1450FF` and black `#0A0A0A`. Saved custom presets remain editable. Show the configured in-game rack shortcut beside Connect/Disconnect servers and in the native interaction hint list when aiming at a rack.
- Use spatial lookups for proven cable segments and rack risers, a smaller graph for local server connections, cached parent/section metadata during native capture and indexed movement validation during placement. Reuse valid captures when the rack shortcut plans a connection; applying and disconnecting still capture fresh state.
- Clarify the post-placement refresh status and clear a stale busy error once the operation finishes. Console's footer and API now use the same release version.

## Console 0.3.2 / CableFlow 3.1.1

- Give the rack floor plan a taller responsive viewport, with existing pan, zoom and Fit view controls.
- Keep rejected connections in the wiring review, including a wrong-medium request with no priced cable. Edit cable changes its compatible medium, preset, color and Shared/Primary/Backup role without choosing the ports again. Draft connections can be edited too.
- Recheck the route, modules and total after an edit or removal while preserving the other connections and explicit waypoints. Incompatible reference cables are cleared on a medium change; actual port, routing and overhead-policy checks still apply.

## CableFlow 3.1.0

- Pick sockets on the device's physical front panel, with actual rows and bank spacing captured from the prefab. Includes occupied ports, module cages, zoom and pan; modded devices use their real anchors instead of a fixed port-count layout.
- Short connections between neighboring network devices on the same rack face no longer detour down the rack's side hooks. Route search retains the best complete destination score.
- Reuse unchanged captures and holder graphs between previews; direct rack links avoid constructing the overhead graph. Applying still captures and validates fresh game state.
- Remove individual planned connections with a trash icon. The recalculated maximum total and Apply button remain below the scrollable review table.
- Connect or disconnect a rack's local server cables from the Console inspector. The configurable F10 shortcut fills missing server links in the aimed rack, or removes them when fully wired. Preserves uplinks, uses saved Primary/Backup cable presets and stops rather than guessing between more than two compatible access switches. J is unchanged.

## Unreleased — release tooling

- The native publisher verifies existing Workshop dependencies before adding them. DuplicateRequest is accepted only for the expected parent/child receipt followed by a fresh dependency confirmation; other failures remain fatal. A `dependencies` command reconciles catalog requirements without uploading content. Game mod versions and packages are unchanged.

## CableFlow 3.0.2

- Wait for Console's stable post-load inventory before capturing, and invalidate detached snapshots when native network identity/counts change, so a late saved-network restore cannot leave the empty room on screen. Concurrent Console views keep polling when another capture is already in progress.
- Count real clip lanes separately from support-frame ConnectorLine anchors: the twelve-clip overhead no longer appears as fourteen lanes. Routing keeps the connector anchors. Piece-local coordinates stabilize numbering on rotated pieces; existing real-lane policy IDs remain unchanged. Other prefabs retain their actual lane counts.
- Prevent support-frame shortcuts around reserved clip lanes and reject looped detours. Preserve demonstrated direct overhead entries from top-of-rack ports.
- Reserve lanes for nearby racks on their own side of the overhead centreline. Automatic and exact routes enforce the same bank selection, including rotated placements.
- Resolve lane colors from medium and Primary/Backup preset together, preserving green/cyan Fibre and pink/amber QSFP. Shared lanes show captured wire colors; selection keeps those colors visible.

## Console 0.3.1 / CableFlow 3.0.1

- Overhead pieces use thin lines instead of filled tray rectangles. Inspecting a piece shows all its numbered lanes, including outside rows at different heights; line and number targets are easier to click.
- Mouse interaction no longer leaves the browser's white map focus frame. Keyboard navigation retains a theme-colored focus indicator.
- Rack power counts sit beside the name and scene, keeping the U rails aligned for empty and populated racks.

## Console 0.3.0 / CableFlow 3.0.0

- CableFlow requires Console and opens in its Cabling workspace, sharing the window, loopback host and theme. Switching pages preserves drafts; F9 selects Cabling.
- A unified physical workspace for racks, wiring and overhead pieces, with numbered lane inspection and Escape back navigation. Rack copying and port connections share the inspector; no separate Copy/Custom modes. Includes cable-style and wiring-review dialogs. The Cabling canvas fits the window without page scrolling; only equipment/section lists scroll.
- Overhead maps hide crowded section labels, show names on hover and filter stacked sections by height. Selection highlights and focuses real overhead geometry. Parallel lanes have independent media and Customer/Internal rules, inherited from the piece default unless overridden; automatic and exact routes enforce them. Primary/Backup lane reservations follow preset roles, including pink Primary and orange Backup QSFP defaults.
- Topology adds expandable rack summaries, a searchable rack navigator, readable initial rack focus, an all-device view and a compact multi-row layout. Zoomed-out bandwidth labels stay hidden until inspection; all physical cable IDs and backup connections remain.


- Allow same-host top-level Console landing-page navigation without weakening API Host/Origin checks or mutation tokens.

## CableFlow 2.0.0 — 2026-12-02

- Adds an independent physical wiring planner at loopback port 8179 (default F9, configurable without conflicting with Swap's F8). Rack templates retain explicit distribution peers, cable colors, compatible media and parallel cable counts; individual connections can also be planned from a reference cable.
- Copies server wiring by hardware family rather than requiring identical generations or server counts. Existing connections are retained.
- Adds per-section overhead policies for UTP, Fibre, QFibre, customer wall leads and internal cables. Customer classification applies only to physical customer-panel endpoints. Routes use actual hooks and existing proven paths, with no free-space fallback through prohibited sections.
- Adds a draggable, zoomable route dialog with holder-height filtering, ordered waypoints and exact manual routes for networks without reference cabling. Automatic routing fills paths between the required points; exact routing follows only the deliberately marked real holders. Both check overhead policies.
- Adds editable, persistent cable presets: CAT6E Primary/Backup, FIBER Primary/Backup and QSFP Primary/Backup. Manual connections can select medium and color without a reference cable, including compatible copper modules in empty SFP cages.
- Recovers saved cable geometry from native load events on a worker, recognizes physical overhead pieces, and learns short rack-to-rail transitions without recurring scene scans.
- Previews ports, routes, module purchases and a maximum cost. Applying rechecks the captured wiring and policies, inserts at most one module or cable per frame, and journals completed and uncertain operations locally. Initial live validation built 18 cables and inserted four SFP modules on an isolated save; the first 17 cables and their modules/colors survived save/reload. Production save hashes remained unchanged.
- No longer requires the original RackAutoCable mod. Its J input is disabled by default when present; an opt-in preference retains the previous compatibility patch.

## Console 0.2.12 — 2026-12-02

- Makes the rack floor plan draggable, with wheel/button zoom and Fit view. A drag starting on a rack moves the view without activating the rack; stationary clicks still open its drawing.
- Keeps each scene's view during automatic refresh, rack search and navigation. Adds arrow-key panning, +/- zoom, Home reset and visibility adjustment for keyboard-focused racks. Physical rack positions stay unchanged.
- Releases pointer captures and resize observers when a view is rebuilt or removed. No native game polling or write behavior changes.

## Demo gallery — 2026-12-02

- Adds 17 fictional demo images, reproducible loopback-only fixtures and image provenance notes. The matching images are bundled under `Screenshots/` in each mod package and covered by its manifest hashes.
- Adds a Workshop gallery command that replaces images by original filename, preserving unrelated previews, the main logo and item metadata. It requires a logged-on Steam client and verifies the submitted gallery.
- Swap 1.0.2 and CableFlow 1.0.2 package their respective demo images; runtime behavior is unchanged.
- Preserves validation of older packages without screenshots while restricting new media to the reviewed filename catalog.
## Console interface — 2026-12-02

- Makes the rack On/Off badges operate native power controls without opening device details. The remaining card text opens its details; controls use separate native buttons.
- Replaces the theme dropdown with a slide switch. A new profile follows the Windows color scheme; manual light/dark choices keep the existing saved preference across restarts.
- Removes Export JSON from the interface and shortens the rack lifetime legend. Physical network route nodes without a single VLAN show Trunk; explicit VLAN translations remain visible.
- Reworks Network rules and VLAN ports into device selection and focused detail panes. Router subnet/translation tabs, searchable device lists, inline port selection and staged VLAN policy editing reduce repeated panels while retaining table filters and preview-before-apply.

## Security — 2026-12-02

- Console 0.2.11 restricts navigation hashes to known pages and dispatches renderers explicitly, preventing inherited object property names from selecting a function.
- The loopback UI preview server returns a fixed error response instead of exception details. Regression checks cover prototype navigation names and malformed HTTP requests.

## Unreleased

### Console 0.2.11

- Routes obstructed physical cable connections around device faces and unrelated rack outlines using cached orthogonal paths. Both physical endpoints and redundant cables are retained.
- Uses one orthogonal cable style for clear and obstructed connections, including dragging and expanded individual lanes. Dragging remains responsive and routes are recalculated when a device is released.
- Keeps cable hover details next to the pointer with a fixed readable size at every zoom level, flipping inside the visible canvas at its edges. Keyboard focus anchors the same tooltip to the selected cable.
- Fit view includes routed detours. When manually overlapping devices leave no clear route, endpoint stubs and a message identify the need for more space.
- Prevents stale logical network records from recreating removed or replaced equipment as phantom Unknown switches. Physical inventory remains authoritative, including powered-off devices; referenced external and patch-panel endpoints retain their fallback records.

## Console update — 2026-12-02

### Console 0.2.10

- Keeps bandwidth summaries separate in dense fan-outs, including when every preferred label position is occupied. Displaced summaries have a subtle leader; summaries render above all cable strokes.
- Identifies ToR switches from direct server connections in the same rack. Transit switches, unused network leaves and uncabled spare switches remain outside rack outlines.
- Keeps rack anchors fixed during collision correction and prevents unrelated network nodes from entering rack groups. Fit view includes displaced labels.
- Adds fictional dense, redundant, uneven-branch and mesh regression networks; layout rules do not depend on a particular save's device names or IDs.

## Maintenance — 2026-12-02

- Prepares GitHub-hosted, Release-triggered SteamCMD publication behind an explicitly enabled, main-only Steam authentication environment. The local scheduled task was removed; cloud authentication/upload remain pending owner setup.

- Adds a local Steam-client publisher that synchronizes stable, reviewed GitHub releases to the existing three Workshop items, with package verification, independent success receipts, retry support and downgrade protection.
- Adds an optional Windows scheduled-task installer. The frozen worker uses the existing Steam session without storing account credentials or exposing a public CI runner, and never executes downloaded package content.
- Restricts GitHub release uploads to checksum-listed catalog packages, excluding stale ZIPs left by earlier builds.
- Allows building selected mods while reusing verified, byte-identical release ZIPs for unchanged mod versions.

## First RackTide release — 2026-12-01

### Console 0.2.9

- Publishes the former RackPilot console under RackTide, preserving existing preferences, journals, policies and DLL names.
- Adds a shared logo, favicon, executable icon and managed browser-window/taskbar identity.
- Filters subnet-reserved candidates before invoking the game's duplicate-IP validator. The validator itself emits a notification for a reserved gateway, even when automatic allocation proceeds to another address.
- Keeps the current customer selected when editing an assigned server. New assignments start with an empty customer field.
- Supports native power controls for servers, switches, routers and firewalls in General details and device-table status cells. Topology shows power icons; only On pulses.

### Swap 1.0.1

- Publishes QuickSwap as RackTide Swap. The F8 shortcut, existing preferences, journals and native replacement operation are retained.

### CableFlow 1.0.1

- Publishes RackAutoCable Fix as RackTide CableFlow. The original RackAutoCable mod remains a required separate dependency.

### Maintenance

- Adds a shared source repository, issue forms, pull-request template, code ownership, automated portable checks, dependency updates, build/package scripts, release instructions and third-party notices.
