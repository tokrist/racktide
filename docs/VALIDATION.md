# Compatibility and validation

## Swap 1.0.4

On Data Center 1.2.1 (Unity 6000.6.10f1, MelonLoader 0.7.3), the Workshop build of Swap 1.0.3 displayed the aim reminder but disabled itself when drawing the first button. We reproduced the failure with freshly generated IMGUI bindings at `GetControlID` and with partially repaired bindings at `HasKeyFocus`. The native build check follows the compiled Swap calls into IMGUI and rejects both paths even on machines where the loader repairs them.

Swap 1.0.4 passed the portable checks, native build and in-game tests with all three binding sets (fresh, partially repaired and locally repaired). A muted, headless game loaded a separate save copy for each run. The test harness drove the mod's GUI callbacks with layout, repaint and simulated mouse events. It verified the rack list, switch selection, disabled buttons, right-click, release outside a button, review, back, cancel and close. A confirmed replacement charged the catalog price once, preserved switch configuration and returned control to the player. Original saves and volume settings were unchanged.

The headless test did not check the physical F8 key or visual appearance. The optional legacy RackAutoCable signature check was skipped because the original DLL was absent.

## CableFlow 3.5.2

The [Customer Backup follow-up](https://github.com/tokrist/racktide/issues/69#issuecomment-8266629623) passed 338 planner checks, the portable suite and a native build for Data Center 1.2.1. The optional signature check for the original RackAutoCable DLL was skipped because that DLL was absent.

The muted, isolated game loaded a copy of the [reporter's earlier save](https://github.com/tokrist/racktide/issues/53#issuecomment-7969406295) with all 92 rules from the new report. The game recognized every rule. The Console test checked rack outlines, keyboard selection and the actual hook labels in both directions. The 24 route previews covered port 4 of the customer panel and port 8 of both stacked switches. Customer Backup used A4, including with panel hook 5 pinned. Primary used A5. Backup rejected a pin on A5 or the neighboring rack's A7.

The in-game test built an automatic Backup from panel port 4 and a Primary from free port 1 to separate switches. Both switches were initially off. After powering them on in the copy, saving, exiting and reloading, both cables were active with all 21 planned holders per cable. All 486 curve points matched. The other 556 cables retained their endpoints, paths, media, speeds and colors. The rules file remained byte-for-byte identical.

## CableFlow 3.5.1

The [cross-aisle follow-up](https://github.com/tokrist/racktide/issues/69#issuecomment-8197728797) passed 332 planner checks, the portable suite and a native build. The optional signature check for the original RackAutoCable DLL was skipped because that mod was absent.

The isolated, muted game used a copy of the [reporter's earlier save](https://github.com/tokrist/racktide/issues/53#issuecomment-7969406295) and all 77 original rules. One existing cable was disconnected only in the copy to free compatible ports on two facing rack pairs. All 12 aligned pairs on those racks passed live preview in both directions. The in-game test built one automatic crossing (A6–B6) and one chosen in the route editor (A11–B11). After saving, exiting and reloading, both were registered and active in both directions. All 200 curve points matched. The other 555 cables retained their endpoints, paths, media, speeds and colors.

The Console test checked all 37 crossing targets on one support, the shared A21 hook, lane-controlled trays, the six-hook customer bar and keyboard navigation. A temporary Primary-only rule blocked a Backup crossing in both directions and identified the correct rule. Removing the override restored the original rules file byte for byte before building either cable.

## CableFlow 3.5.0

The [hook selection change](https://github.com/tokrist/racktide/issues/69) passed 318 planner checks and a native build against Data Center 1.2.1 with MelonLoader 0.7.3. The separate legacy RackAutoCable signature check was skipped because the original DLL was absent.

The headless game test used an isolated copy of the reporter's [earlier save and 77 rules](https://github.com/tokrist/racktide/issues/53#issuecomment-7969406295). The later layout shown in #69 was available only as screenshots. The test applied two customer-to-switch routes, one automatic and one with a pinned hook. After saving, quitting and reloading, both retained their 20 planned anchors and became active when the two switches were powered on. The 556 existing cables retained their endpoints, paths, media, speeds and colors.

The Console test set a temporary FC-only rule on a customer hook. A pinned UTP preview identified that hook as the blocker. Automatic routing found another hook. The override survived a page reload and clearing it restored the original rules file byte for byte. Cross-aisle routing was tested in the planner only. The save lacked a free compatible port pair for that live case.

## CableFlow 3.3.1

The local suite passes 550 checks and builds without warnings or errors against Data Center 1.2.1 / Unity 6000.6.10f1 with the MelonLoader 0.7.3 compatibility build. The new planner cases cover multiple boxes, occupied ports, constrained fabrics and a repeated shortcut on a reduced rack plan.

The native test used a disposable save and a Designer Room rack with fifteen eight-port storage boxes and two sixteen-port storage switches. The Console review and apply flow built thirty complete SAN links at zero cable cost. Each box received one green Primary and one cyan Backup cable, and each switch retained one free port. Pressing Alt+F10 again reported the capacity limit and retained all thirty native cable IDs.

After a full restart, the named save retained the native rack template with seventeen devices and thirty wires. Deploying it into an empty rack restored both colors, the route waypoint counts and the free port on each switch. This fixture had no HBA server. The game was closed, the temporary helper was removed and all 133 original save-related files matched their pre-test checksums.

## Console 1.2.1 / CableFlow 3.3.0

The local suite passes 544 checks and all native builds have zero warnings/errors against Data Center 1.2.1. New detached cases cover FC-only editing, preserving saved preset colors, idempotent FC preset migration, right-side fabric separation for box/HBA links, rotated and mirrored cable faces, missing Secondary guides, rejecting direct-route bypasses and the designer snapshot/zero-cost distinction. A pointer-event test exercises 100 drag moves with one queued animation-frame paint, the final camera position and teardown cancellation.

A disposable copy of the complete current save was checked on Windows x64, Data Center 1.2.1 / Unity 6000.6.10f1 with the compatibility loader and the existing mod set:

- Console exposed 60 normal racks and excluded the native designer mount and its equipment. The designer Cabling context exposed only its own rack and hooks. Stock right-frame geometry kept all five Primary FC links on the inner column and all five Secondary links on the separate outer column. Fresh capture confirmed ten complete FC cables, their two colors and no Ethernet module purchases.
- Native designer configuration capture retained six mounted devices and ten SAN cables. Saving the disposable game, quitting and loading that named copy retained the configuration and cable count. A subsequent combined configuration captured fourteen cables (ten FC, two server Ethernet links and two switch links). Native Clear configuration removed the created cables; returning to the normal room retained exactly the original 476 captured cable IDs.
- A blue, 321-metre type-1 fibre reel kept the same native identity, length and held state after a real F10 press and blocked API actions. An actual held object also blocked wiring when both the enum and object count were deliberately inconsistent. No cable ID was allocated. After successful automatic writes, transient active/completed cable state was restored while the allocator advanced normally.
- Real F10 presses connected the two blue/black Ethernet server links, then removed only those two while preserving the ten SAN and two switch cables. A warm rack action took 220 ms including fresh apply validation; its native commit was 28 ms. Ten-link SAN commits measured 74–109 ms, with separate validation measurements of 173–189 ms. These are elapsed phases on the tested save, not a frame-time guarantee.
- The native catalogue has three reel types. SAN uses the type-1 Fibre reel; the planner keeps FC endpoints distinct and quotes the same native reel price. A four-medium overhead rule saved successfully. Upgrade defaults remain in memory until an explicit preset edit, so merely loading the planner does not rewrite preset files.
- A separate, checksum-scoped local AutoLACP repair updated its two obsolete SyncDeviceConfig calls to the current explicit peersOnly=false argument. The affected managed method compiled in the running process, and a real two-cable switch pair created a native LACP group with zero errors. Each new Ethernet cable registered once. This third-party binary is absent from RackTide source and packages; these checks do not prove that every game or other-mod frame spike has disappeared.
- The rendered 60-rack floor plan panned by the requested pointer delta and retained its camera through live updates. The detached pointer test verifies animation-frame coalescing; no browser FPS benchmark is claimed. Browser connector access was unavailable, so the existing local Console window was checked with native UI automation.
- The final native replay logged no errors. All 133 original save-file hashes and the file set stayed unchanged. The game was closed and the temporary isolation helper/configuration removed. Test saves, raw captures and the local third-party repair are not published.

Early private fixture attempts needed corrected designer-shop references, rack instantiation and native item parenting/IDs. Those setup failures preceded the final replay and are not counted as successful mod tests. Co-op remains read-only. Logical SAN storage allocation/throughput was not exercised with the empty-disk designer fixture.

The cable persistence regression was retested on a separate copy of the current single-player save. The initial #47 patch failed on the first newly placed cable because IL2CPP returned a null wrapper for the missing cable. The corrected patch uses the game waypoint registry's membership check.

- F10 disconnected and rebuilt 12 server links in one rack. The Console planner's review and apply flow rebuilt another 12 in a second rack. Each new link registered once.
- After a named save, full game exit and reload, all 24 new cables retained their native IDs, endpoints and waypoint counts. The CableFlow rescan found all 12 blue and all 12 black cables. The full set of 668 native cable IDs matched the pre-reload save.
- All 12 tested servers returned to 12,000 IOPS each, matching their baseline. The persistence replay covered Ethernet server links. The 133 original save-related files matched their pre-test checksums, and the temporary test helper was removed.

## Console 0.3.5 / CableFlow 3.2.0 / PRs 41–44

The combined portable suite passes 529 checks: 63 release-contract, 35 Workshop dependency, 157 Console C#, 12 loader compatibility, 51 Console JavaScript, 26 CableFlow JavaScript, 29 Swap, 11 CableFlow compatibility and 145 wiring checks. All three native mod builds, the window helper and the Workshop publisher build with zero warnings/errors against Data Center 1.2.1 / Unity 6000.6.10f1. An original RackAutoCable DLL was not installed, so its optional legacy signature comparison was skipped.

- Regression fixtures cover ordered rack copying with unequal HBA counts, copying a SAN server pattern from the last free switch ports down, target-only unused HBAs, both server orders and the unchanged Ethernet path. Multi-floor fixtures retain 3.4 m and 8.4 m floors while excluding a dense vertical riser and support connectors, including legacy snapshots without section metadata.
- Ten detached SAN transaction scenarios cover successful batches, partial native failure, clamping, unrelated-map changes, refresh failure, throwing or silently incomplete restoration, raw null maps, pre-existing over-capacity state and a changed precondition. Reducing an unreachable allocation is allowed; increasing it remains rejected.
- Native checks used an isolated copy of the complete production save and a temporary, local-only storage-box/two-switch fixture. A removable QA hook threw after the second real native allocation write. Normal and originally over-capacity assignment maps returned exactly to their original contents; error journals confirmed complete rollback. A successful two-entry release and a partial reduction of an unreachable allocation also passed. Null-map and incomplete-restore paths were checked with portable fault injection, not by corrupting native game state.
- Eight native SAN cables were previewed, built on separate fabric guides and removed by their exact reviewed IDs. Twelve Ethernet server cables were then previewed with bottom-up ordering, built and removed. The final room capture retained all 464 original cable IDs. Existing HBA-equipped servers were absent from this save; HBA rack-copy variations therefore use detached regression fixtures.
- The temporary helper, fault hook and isolated configuration were removed after the game exited. Production save-file hashes and the file set were checked separately before publication; QA saves, snapshots, journals, helper code and native dependencies are excluded from release archives.

## Console 0.3.4 / issue 36

The Console check executable passes 135 assertions, including 36 new game-independent ASN transaction checks: native-identity aliases (including separate managed wrappers), both add directions, edit/delete, existing duplicate tables, different/nonpositive ASNs, stale peer membership/configuration, raw null/empty fields, allocator corruption/overflow, partial native failures, postcondition failures and incomplete rollback. The full portable suite and all three native builds pass with zero build warnings/errors.

Read-only inspection of the installed Data Center 1.2.1 binary supports the enumeration/propagation model and confirms that native snapshot restoration clamps allocators to at least one; such corrupt pre-write counters are rejected instead of promising an exact rollback.

Native validation used Console runtime commit `edda4c38cae72381af03cc7c44fb0c57478eb6ed`, Data Center 1.2.1 / Unity 6000.6.10f1, the MelonLoader 0.7.3 compatibility build and an isolated copy of the complete production save. Two real routers were tested. A test-only additional registry key for one peer made a direct, unscoped native AddRoute produce one target entry and two peer entries; Console's native write produced exactly one entry per physical router. The control called the same native method as the game window; it was not a manual game-window edit. The temporary key was removed before persistence tests.

- Both add directions, explicit CIDRs, edit and opposite-peer deletion passed independent native observations. Deleting a seeded duplicate retained the native first-match propagation behavior and the remaining duplicate.
- In a separate round with the two routers in different ASNs, the active native scope retained both identities while only the selected router's configuration changed. ASN zero stayed local. The three-router arrangement is covered by the portable model; the native fixture had two routers.
- A removable managed QA hook threw immediately after actual native propagation. All peers' raw null/empty fields, subnet/rule order and allocators returned exactly to their pre-write state. Another one-shot hook prevented one peer restore; the other peer still restored, the failure was explicitly reported as incomplete, and independent QA recovery restored the fixture afterward. The native verification-mismatch branch is covered by portable fault injection rather than a separate native corruption hook.
- A changed peer allocator and changed ASN membership invalidated reviews without rewinding the newer state. Adding a registry alias for an unchanged physical peer after review remained valid and propagated once.
- Changed and restored copies saved and reloaded through the native save system with matching native router tables and allocators. Successful add/delete kept the native monotonic counters; failed transactions restored their captured counters. Raw before/after/error journals remain private.
- All 133 original save-related hashes and the file set stayed unchanged. Temporary aliases, hooks, helper DLL and config were removed. The final native run had no error or disabled-feature logs. Initial helper-only loading/observer setup errors were corrected before this clean run and are retained privately as diagnostics.

The [issue 36 native procedure](NATIVE-NETWORK-VALIDATION.md#issue-36-asn-aliases-and-transaction-rollback) remains the repeatable gate after future game changes.

## Workshop dependency publisher

Thirty-five additional portable checks exercise existing and missing dependencies, repeated reconciliation, a racing DuplicateRequest, receipt identity, genuine Steam errors, query failures and unconfirmed results. Two live `dependencies ... cableflow` runs against the existing CableFlow/Console pair returned `AlreadyPresent`, `verified=true` and `contentUploaded=false`. The dependency query requests fresh child IDs, validates its query handle/result count and fails closed if its bounded child buffer fills. No content was re-uploaded, item created or game state changed by this native check. The add/race/error branches use deterministic test callbacks rather than changing live Workshop requirements.

## Game runtime validation

Tested runtime baseline: Windows x64, Data Center 1.1.12b, MelonLoader 0.7.3, .NET SDK 8, Chrome/Edge for Console.

| Area | Evidence before public branding |
| --- | --- |
| Console portable logic | 72 C# checks and 34 JavaScript tests passed. |
| Console customer links | Five actual wall connections, including two to an off switch; one node per customer; 47 rack labels and reversed floor-plan row order verified. |
| Console power | Server, switch, router and firewall idempotent requests verified on 0.2.9. An isolated switch completed a native power cycle; original states were restored and server assignments stayed unchanged. |
| Console assignment editor | Current customer IDs 0 and 2 retained; unassigned server blank; optional IP blank, checked in the live browser. |
| Console duplicate notification | Reproduced on 0.2.8 with automatic search. On 0.2.9, automatic preview and a real IP change/restore completed without the false notification. Another server's occupied address was rejected; every server's IP, customer, application and power state matched the initial snapshot afterward. |
| Swap | 29 portable checks and 15 earlier native checks; paid and owned-spare replacements, wear/power/payment rollback and cable/module/VLAN/LACP preservation; saved result reloaded. |
| CableFlow | 11 portable checks and 3 installed-target signature checks. Earlier native cabling test completed 12 cables without freezing, confirmed by the player. |

Portable CI and compilation do not establish native game behavior. The final rebranded local build passed 149 checks (72 Console C#, 34 JavaScript, 29 Swap, 14 CableFlow including three installed-target checks) and all three native builds had zero warnings/errors. The new mark appeared in the live Console page, window title bar and Windows taskbar. No user save or operation journal is published.

The rebranded window helper also passed the isolated ownership test: its browser stayed open while the fixture process ran and closed when that process exited, with helper exit code 0.

## Console 0.2.10 topology layout

- Eight seeded fictional dense networks cover redundant paths, incomplete uplinks, mixed server counts, terminal transit switches and uncabled equipment. Additional cases cover uneven branches, meshes and equipment without rack placement. No save-specific names or IDs are used by the layout rules.
- Tests enforce non-overlapping device/group rectangles, containment of every rack member, preservation of physical cable endpoints and deterministic placement after input shuffling. Only switches with direct server connections in the same rack are included in ToR outlines.
- A browser check of a 119-node, 12-rack fixture measured 68 bandwidth summaries with zero summary/summary or summary/device/header overlaps. Keyboard cable expansion showed its detail tooltip and hid the corresponding summary. No browser errors were reported.
- A read-only cached game snapshot was also rendered in the isolated preview: 123 visible nodes, 230 physical cables, 10 rack outlines and 32 bundle summaries. Geometry/browser checks found no device/group or summary collisions; the transit-only rack had no outline. No native power, assignment or network-rule changes were made.
- The complete portable suite passed (72 Console C#, 38 JavaScript, 29 Swap, 11 CableFlow checks), and Console compiled against licensed local references with zero warnings/errors.

These geometry checks concern rectangles and labels, not crossing-free routing: a dense physical mesh can still contain crossing cable strokes. The existing camera and manual dragging remain available.

## Console 0.2.11 interface checks

- An isolated loopback fixture verified rack switch power off/on and restoration without opening a device dialog, absence of Export JSON, theme persistence after reload, router subnet/translation selection, inline port selection, automatic server VLAN following and policy preview/cancel. No real game state was written. Browser error log was empty.
- Portable theme checks cover system changes before an override, saved light/dark choices and invalid saved values. Route-label checks retain explicit translation values while displaying Trunk for network nodes without a single VLAN.
- Code scanning alerts for dynamic navigation dispatch and preview exception disclosure were fixed in source and the main-branch scan reported zero open alerts.

## Known limits

- Console firewall and router translation writes passed the disposable-save check described below. Router subnet add/delete, co-op writes and other game/mod combinations still require separate native verification.
- Some legacy cables lack both module and reel metadata. Console reports that uncertainty rather than inventing a medium.
- Co-op writes, unattended DHCP, IPv6 and native Mac/Linux support are outside this release.
- One indivisible native game call can exceed the capture frame target; sliced capture does not guarantee every game's frame time.

## Console 0.2.12 floor-plan interaction

- An isolated browser fixture verified dragging from a rack and from the background without activating a rack, ordinary click and keyboard activation, wheel/button zoom, arrow-key panning and Home/Fit view reset. Wheel zoom kept the page's scroll position unchanged.
- The panned/zoomed view survived a rack search and a fixture power update that rebuilt the page. A cached 58-rack snapshot plus a fictional second hall verified that each scene retained its own view across page navigation. No game state was written and the browser error log was empty.
- The complete local suite passed (47 Workshop, 76 Console C#, 48 JavaScript, 29 Swap and 14 CableFlow checks), with zero warnings/errors in all native mod, helper and publisher builds. The floor-plan interaction itself was checked in the browser; native game-write behavior was unchanged.

## Console 0.2.11 native network writes

On 2026-12-02, the released Console 0.2.11 passed [the disposable-save procedure](NATIVE-NETWORK-VALIDATION.md) for issue [#4](https://github.com/tokrist/racktide/issues/4). A copy of the latest save ran in a separate save directory, with separate Console policy/media data and journals. All 133 original save files retained their SHA-256 hashes and no original save files were added or removed. The temporary test helper was removed after the game exited.

- Firewall add/edit/delete were applied through the normal single-use preview/apply API. Direct native `filterRules` inspection confirmed every field and propagation to both members of the existing firewall cluster. Restoration through the second member restored both rule lists.
- Router translation add/edit/delete were applied through the same API. Direct native `routes`, `ownedSubnets`, `asn` and `nextRouteId` inspection confirmed propagation to both routers in the same ASN. Deletion through the second router restored the original translations and subnets. The native route-ID allocator advanced monotonically from 2 to 4; it was not reset or reused.
- The changed configuration was saved, removed from memory, and reloaded: the saved test rule and translation returned on both peers. A separate restored save was then loaded after the changed-save control; both original configurations returned.
- All eight applies returned success without an audit warning. Eight before/after journal pairs recorded the expected changes, with zero apply-error journals. Independent native observations agreed with the journal snapshots.
- The complete local check run also passed: 47 Workshop checks, 76 Console C# checks, 48 JavaScript tests, 29 Swap checks and 14 CableFlow checks (including three installed-target checks). All three native mod builds, the window helper and the Workshop publisher compiled with zero warnings/errors.

Compatibility recorded for this run: Windows 11 x64; Data Center 1.1.12b (Steam build 25869593); Unity 6000.4.12f1; MelonLoader 0.7.3; Console 0.2.11 at `875e924d413ead88e33e5d758cab57e1ae53586d`. Installed network-related mods included Real Switches 1.4.4, Next-Gen Hardware 1.1.0, gregMod.RealisticModules 1.3.2-dev and AutoLACP 1.0.1. This was the existing modded runtime, not an unmodded-game compatibility claim.

An initial private test-helper attempt called the native loader while the main-menu scene was still active and raised a null-reference error. Loading through the game's Continue action initialized the scene correctly before the network tests. This setup error preceded all eight reviewed writes; it was not suppressed or counted as a passing test. No test save, raw journal, game binary or workstation capture is published.

## Console 0.3.0 / CableFlow 3.0.0

The Console-hosted Cabling workspace was checked with fictional browser fixtures and a disposable copy of a Data Center 1.1.12b save on Windows with MelonLoader 0.7.3. Console and CableFlow compiled with zero warnings/errors; portable checks cover lane identity, parallel alternatives, medium/class restrictions, exact-route enforcement, Primary/Backup reservations, preset migration and conflicting color roles.

- The native capture contained 299 device records, 551 physical cables and 22,052 holders. The new lane model identified 3,624 longitudinal rows. Ninety lanes observed in existing cable paths were used to validate saved media/class/role policies; every saved lane key still matched after a save reload.
- A reviewed plan built one red UTP cable between a previously free server and switch port through the hosted API. A fresh independent capture found the new connection and cable count 552. Saving, quitting, restarting and loading the named disposable save retained the cable, its medium/color and all 90 lane rules without orphaned rules. No production save was used as the write target.
- All 133 original save-file hashes and the file count were unchanged after the session. The temporary save-isolation helper and its configuration were removed. Test saves, traces, journals and player inventory are not published.
- Browser checks covered the shared rack/overhead map, source/destination physical ports, rack-reference copying and distribution peers, style and review dialogs, numbered lane selection, Primary/Backup presets, pan/zoom and Escape back navigation. The page and iframe had no vertical overflow at 1440 × 1000 and 1280 × 800; list panes scroll independently. The native workspace also rendered the full 60-rack snapshot without browser errors.
- The large topology retained every physical cable ID while collapsing servers by rack. Its initial core view used a readable scale; searching and focusing a rack centred its group without removing backup connections. Expanding servers and the full-device view remain available.
- Cross-origin Console and CableFlow API reads returned HTTP 403. A CableFlow mutation without its session token returned HTTP 409. Same-host top-level navigation to the Console HTML landing page worked; its navigation exception does not apply to APIs, assets or mutations.

The physical wiring engine retains the earlier CableFlow 2.0 module-purchase/save-reload evidence above. This release's additional native placement check used an existing compatible copper port pair; it did not repeat every module-purchase scenario. Co-op/designer writes remain disabled. A per-lane role is a routing reservation, not proof of logical network redundancy. Automatic classification of an existing cable needs an unambiguous medium/color preset; shared and unobserved lanes are not silently assigned a guessed Primary/Backup role.

## Console 0.3.1 / CableFlow 3.0.1

Six additional map regression checks cover outside lane visibility, first/last endpoint selection across zoom levels, nearest parallel lanes, point projections and centreline hit testing. All 311 portable checks passed; native builds completed with zero warnings/errors.

An isolated browser replay of a current capture verified thin overhead centrelines without tray rectangles, selection of Lane 1 and Lane 13 by their map labels, all lanes of the selected piece despite differing anchor heights, and Escape restoring the overview height and selection. Mouse focus had no white outline; keyboard focus used the theme accent. A separate fictional fixture with empty, powered and broken-device racks placed all three U rails at the same vertical coordinate. The browser reported no console errors. These checks do not apply wiring or modify a game save; native compilation is separate from loading the updated DLLs in the running game.


## CableFlow 3.0.2

Portable regression checks cover twelve clip rows plus two support connector chains, unchanged identities, rotated piece-local numbering, fifteen-lane prefabs, all four Fibre/QSFP preset colors, rack-side reservations, exact-route enforcement, frame bypass prevention, demonstrated top-of-rack direct entry and rejection of looped detours. Native builds completed with zero warnings/errors.

A read-only capture from Data Center 1.1.12b with MelonLoader 0.7.3 contained 299 devices and 551 existing cables. All 119 matching overhead pieces exported twelve real clip lanes. A backed-up local policy import applied the mirrored rack banks and central customer pairs to 1,428 lanes; fifteen obsolete connector-chain policies were removed and no saved rules were unmatched. These player-specific policies and captures are not included in packages. Four offline plans on that native geometry retained the exact pink/amber QSFP and green/cyan Fibre styles, traversed their permitted real lanes and contained no repeated anchors. No new physical cables were applied to the production save during these checks.

## Console 0.3.3 / CableFlow 3.1.2 / Swap 1.0.3

Windows x64, Data Center 1.2.1 (Steam build 27229790), Unity 6000.6.10f1, metadata 108 and the pinned MelonLoader 0.7.3 compatibility build were tested. Portable checks and all three native builds passed. Loader fixtures exercise repaired GUI allocation/focus forwarding, generic component constraints and repeat application. The original Real Switches 1.4.4 binary passed the checksum-scoped asset-header compatibility check; all four chassis retained their geometry hashes and all thirteen products/save types registered.

An isolated copy of the complete original save loaded and saved successfully: Console reported 60 racks / 301 entries; CableFlow captured 300 physical devices / 573 cables. The final full-network load logged no errors. Loader safe mode reached a usable main menu with mods skipped. All 133 original save-related hashes and the file set stayed unchanged; the QA helper and configuration were removed. The F10 hint now owns an InputActionAsset, but its appearance after manually aiming at a rack has not been reverified on this game build. These checks cover managed startup failures on the tested build, not arbitrary future native crashes.

## CableFlow 3.1.3

On Windows x64 with Data Center 1.2.1 / Unity 6000.6.10f1 and the pinned loader compatibility build, 439 portable checks and all native mod/helper/publisher builds passed with zero warnings/errors. The new checks cover rack snapshot boundaries, unchanged server port/color/role reservations, local occupancy invalidation, foreign-hook path rejection, retained capture scope when removing a review row and main-loop timing diagnostics.

A disposable copy of the current 60-rack save was used for physical writes. A full capture contained 330 devices, 40,291 holders and 634 cables. Without first capturing the room map, a six-server rack produced twelve reviewed links: six blue Primary and six black Backup cables on separate local guide columns. A fresh scoped validation and native placement completed all twelve; the measured preview, validation and commit phases were 476 ms, 220 ms and 271 ms respectively (967 ms combined; excludes a user's review time). A second earlier run measured 407/212/326 ms. The reviewed IDs were then disconnected in 1,345 ms. A subsequent full capture retained exactly the original set of 634 cable IDs. These are measurements of this modded save, not a universal timing guarantee.

The native key-hint prefab was observed while aiming at a rack; disabling its action resolver removed the ArgumentNullException and its repeated five-second recreation. The game's own border sprite was enabled. The follow-up centres and auto-fits F10 in the border instead of allowing the three characters to protrude. The final 2560 × 1440 native screenshot confirmed that all three F10 characters fit inside the same outlined keycap as the stock hints.

Main-loop diagnostics distinguish CableFlow's own work from the time between game updates. Slow game updates also occurred with the previous CableFlow update below 0.02 ms. Full room capture still takes seconds and indivisible native calls can exceed the nominal slice budget; this release does not claim that every hitch in the modded game has been eliminated. Two direct-EXE visual-test launches exited cleanly before loading a save; starting through Steam kept the same build running.

All 133 original save-related hashes and the file set stayed unchanged. The temporary save-isolation helper and its configuration were removed. Test saves, profiles, journals and captures remain private and are excluded from packages.
