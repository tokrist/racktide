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
