# Release procedure

Check the [required metadata](../CONTRIBUTING.md) on the PR and linked issues. Every release needs a versioned Git tag for the reviewed commit. Use the leading mod's version, for example `console-v1.2.4` or `cableflow-v3.3.3`. Verify the published tag resolves to that commit. Preserve existing release tags when backfilling issue and PR labels.

1. Update the changed mod's version, `mods.json`, relevant README and changelog. Keep unrelated mod versions unchanged.
2. Run portable checks, full compilation and CableFlow signature checks against a current owned game installation. Record game and MelonLoader versions.
3. Back up the current save and run affected native checks. Verify any temporary address/customer/power/VLAN/payment/spare changes are restored. Record limitations in `docs/VALIDATION.md`; do not turn an untested preview into a claim of a successful native write.
4. Run `scripts/Build.ps1`. Review the generated ZIP file lists, `SHA256SUMS.txt` and Workshop payloads. Runtime packages use an explicit allowlist; game references and third-party mods never ship.
5. Commit reviewed source and publish separate ZIP assets on GitHub with `scripts/Publish-GitHubRelease.ps1 -Tag <tag> -NotesFile <notes>`. It requires a clean working tree, a successful Checks workflow for the source commit and matching package checksums. It uploads assets to a draft before publishing. Include all mod versions and compatibility notes. Authentication uses an existing local credential or GH_TOKEN without storing it in this repository.
6. Once configured/enabled, the [GitHub-hosted Workshop workflow](WORKSHOP_SYNC.md) responds to a stable GitHub Release and uploads the verified ZIPs to existing IDs using SteamCMD. The owner must configure its protected Steam session secrets first; a dry run does not prove authenticated publication. No local Windows poller is required. An explicit one-off local publisher remains available. First-time item creation is a separate maintainer operation. Cloud updates also use the reviewed descriptions from `docs/workshop/`; title, visibility, galleries and dependencies remain unchanged. Review dependency metadata when requirements change; CableFlow 3 requires Console 0.3 or newer. Use the native publisher's dependency command to add/verify Console Workshop item 3849340077 as required; SteamCMD does not add dependencies.
7. Check the actual GitHub release assets, CI run and all three Workshop pages. Accept any Steam Workshop legal agreement manually if Steam requires it; automation does not accept agreements.

The same generated logo/ICO is used by Console's web page, helper EXE and owned browser window. `scripts/BrandAssets` converts the source PNG to ICO without changing the design. Run it only when the brand source changes and commit the exported assets.

For Data Center 1.2.1, the separate Loader Compatibility supplement is built and packaged using `compat/loader/README.md`. Pass its two ZIP names and `LOADER-SHA256SUMS.txt` through `Publish-GitHubRelease.ps1 -AdditionalAsset`. The publisher verifies this complete supplement before creating the release. The mod checksum file still contains exactly the three mod ZIPs; the Workshop uploader ignores the loader assets. Publish the corresponding source archive beside the binary kit, and never include local game reference assemblies.

The native publisher queries dependencies afresh before adding them and verifies each newly added pair afterward. A DuplicateRequest receipt is accepted only for that exact pair with a fresh confirmation. Dependency-only reconciliation is available as `WorkshopPublisher dependencies <game-root> <repo-root> cableflow`; it does not upload content or create an item. If dependency verification fails after a content submission, inspect/reconcile the existing item rather than recreating it or automatically uploading the same package again. Publisher-only fixes do not require new mod versions or replacement release ZIPs.

## Demo galleries

The Documentation workflow captures the demo screens on pull requests and publishes them with Pages on main. The capture uses fictional data and the current Console and CableFlow web interfaces. Keep the Swap HTML example in sync with its native window. See the [capture guide](https://github.com/tokrist/racktide/blob/main/assets/screenshots/README.md).

For stable releases with cloud publication enabled, run `scripts/Publish-GitHubRelease.ps1` from the current main checkout on Windows with the desktop Steam owner signed in. Wait for the Pages deployment before starting. The script publishes the release, waits for the corresponding Workshop package upload, then syncs changed gallery files from that same Pages build. Leave the command running until preview verification completes. GitHub web releases only trigger the cloud package step. Prereleases skip both Workshop steps.

Run `./scripts/Sync-WorkshopGallery.ps1` for a read-only comparison. If a release is already public and the gallery needs a retry, use `./scripts/Sync-WorkshopGallery.ps1 -Tag <tag> -Publish` from the same commit. See [Workshop sync](WORKSHOP_SYNC.md) for requirements and recovery.

## CI scope

Public CI runs portable C#/JavaScript checks and compiles the Windows helper with its icon. It cannot compile the game-dependent mods without licensed local interop assemblies. Native release checks remain a separate local gate; never upload those assemblies as CI artifacts or run untrusted pull-request code on a game workstation.
