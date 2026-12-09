# Disposable native network validation

Use this procedure after changing Console firewall/router writes or updating the game. Compilation, UI fixtures and cached HTTP snapshots alone cannot establish native propagation or save persistence. Record the Console commit/version, game build, MelonLoader/Unity versions and relevant installed network mods in [VALIDATION.md](VALIDATION.md).

## Isolation and baseline

1. Close the game. Back up the entire production save directory and record its filenames and SHA-256 hashes. Copy the chosen save and its `.meta` and mod sidecar files into a separate test directory. Keep both the changed and restored test saves there.
2. Isolate native saving, loading and autosaving before the game starts. If using a local test helper, guard every save entry point and preserve the native path's trailing directory separator. Give Console a separate copy of its policy/media data and a separate changes directory. Do not rely only on renaming a production save.
3. Load the copied save through the game's normal menu/Continue flow. Wait for the game scene, native network load and Console ready state. Verify the active save path before writing.
4. Record the complete rules on each firewall cluster member and the ASN, owned subnets, translations and route-ID allocator on every router peer. Observe native objects independently of Console's DTOs, on the game thread; a temporary one-shot observer or the native game UI is suitable. Preserve list order and empty/null IP semantics.

## Reviewed writes and persistence

1. Through Console's ordinary preview/apply flow, add a unique firewall rule using test-only addresses. In the 0.2.11 run: all physical ports, `192.0.2.255/32` to `198.51.100.254/32`, TCP port 65534, one-way deny. Confirm every native field on both cluster members.
2. Edit the new rule (the recorded run used UDP port 65533, bidirectional allow). Verify both members again. Do not edit an existing production rule or assume a successful HTTP response proves propagation.
3. Add a unique unused VLAN translation on one ASN peer, then edit its CIDRs. The recorded run used VLAN 4090 to 4089, `192.0.2.0/24` to `198.51.100.0/24`, then `/25` on both sides. Check that the selected VLANs and addresses are unused in the test fixture first. Verify both native peer configurations and the new route IDs.
4. Save the changed test result. Delete the two test entries through reviewed writes and verify the original rule/translation/subnet configuration in memory. Load the changed save again and confirm that the removed test entries return. This distinguishes persisted changes from unchanged in-memory objects.
5. Delete the test rule and translation through the opposite cluster/ASN members. Verify restoration on all peers and save a separate restored result. Load the changed save as a positive control, then load the restored save and verify the original configuration again. Native monotonic route-ID counters may advance; record that separately instead of rewinding them.
6. Check each single-use apply's before/after journals against the independent observations. Require `ok: true`, no audit warning, the expected field changes and no apply-error journal. Keep raw journals and saves private.

## Cleanup and reporting

Exit the game normally. Remove the temporary helper/config before normal play, keeping the test evidence locally. Recheck all production filenames and hashes, including unexpected new files. Report the operations, peer counts, reload controls, journal results and any setup/test errors. Leave untested operations explicit: the 0.2.11 check covered firewall rules and router translations, not native router subnet add/delete or co-op.

## Issue 36: ASN aliases and transaction rollback

Console 0.3.4 additionally requires the following native gate. Portable models and a successful build do not satisfy it; the completed run and its exact native/model coverage are recorded in [VALIDATION.md](VALIDATION.md#console-034--issue-36).

1. In the disposable session, record `NetworkMap.switches` keys grouped by native router pointer. Keep all original keys. If there is no natural alias, a temporary QA helper may add one additional test-only key for a known peer and remove only that added key in `finally`; never mutate the production save/session or ship this helper.
2. With two peers in the same positive ASN, add a unique whole-VLAN translation from each direction through Console. Compare independent native lists/allocators before and after: one new entry per physical peer despite aliases. Repeat with explicit CIDRs. A third router in another ASN remains visible to native route calculations but its configuration must not change.
3. Use the game window outside a Console write as a control: its enumeration is not globally replaced. Record the alias behavior rather than claiming the game's registry has been repaired. Confirm that the Console scope is gone after success and exceptions.
4. Edit and delete through opposite peers. With a deliberately seeded duplicate table in the disposable fixture, deletion removes only the selected entry and the native first content match on each peer; unrelated and remaining duplicate entries stay. Repeat with ASN zero and confirm local-only changes.
5. After review, alter a peer's ASN, rules or allocator, or add/remove a physical peer. Apply must reject before any mutation or rollback. An additional alias for an unchanged physical peer is not a membership change.
6. With a removable QA hook, inject a native failure after one peer receives the new route. Independently compare every affected peer's raw rules/subnets, order, ASN and allocator to its pre-write state. Include null and empty IP fields. Verify all restores are attempted and incomplete restoration is visibly reported if a restore is deliberately made to fail. Remove every fault hook before the persistence tests.
7. Save/reload changed and restored test copies and reconcile Console's before/after/error journals with the native observations. Recheck production hashes/file set and remove the QA helper/configuration. Do not mark the issue's native gate complete before these checks pass.
