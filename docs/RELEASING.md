# Release procedure

1. Update the changed mod's version, `mods.json`, relevant README and changelog. Keep unrelated mod versions unchanged.
2. Run portable checks, full compilation and CableFlow signature checks against a current owned game installation. Record game and MelonLoader versions.
3. Back up the current save and run affected native checks. Verify any temporary address/customer/power/VLAN/payment/spare changes are restored. Record limitations in `docs/VALIDATION.md`; do not turn an untested preview into a claim of a successful native write.
4. Run `scripts/Build.ps1`. Review the generated ZIP file lists, `SHA256SUMS.txt` and Workshop payloads. Runtime packages use an explicit allowlist; game references and third-party mods never ship.
5. Commit reviewed source and publish separate ZIP assets on GitHub with `scripts/Publish-GitHubRelease.ps1 -Tag <tag> -NotesFile <notes>`. It requires a clean working tree, a successful Checks workflow for the source commit and matching package checksums. It uploads assets to a draft before publishing. Include all mod versions and compatibility notes. Authentication uses an existing local credential or GH_TOKEN without storing it in this repository.
6. Once configured/enabled, the [GitHub-hosted Workshop workflow](WORKSHOP_SYNC.md) responds to a stable GitHub Release and uploads the verified ZIPs to existing IDs using SteamCMD. The owner must configure its protected Steam session secrets first; a dry run does not prove authenticated publication. No local Windows poller is required. An explicit one-off local publisher remains available. First-time item creation is a separate maintainer operation. Review Workshop descriptions and dependency metadata when requirements change; CableFlow 3.0 requires Console 0.3 or newer. After the cloud content update finishes, use the native publisher to refresh the description and add Console Workshop item 3849340077 as a required dependency. SteamCMD content updates preserve metadata and do not add dependencies.
7. Check the actual GitHub release assets, CI run and all three Workshop pages. Accept any Steam Workshop legal agreement manually if Steam requires it; automation does not accept agreements.

The same generated logo/ICO is used by Console's web page, helper EXE and owned browser window. `scripts/BrandAssets` converts the source PNG to ICO without changing the design. Run it only when the brand source changes and commit the exported assets.

The native publisher queries dependencies afresh before adding them and verifies each newly added pair afterward. A DuplicateRequest receipt is accepted only for that exact pair with a fresh confirmation. Dependency-only reconciliation is available as `WorkshopPublisher dependencies <game-root> <repo-root> cableflow`; it does not upload content or create an item. If dependency verification fails after a content submission, inspect/reconcile the existing item rather than recreating it or automatically uploading the same package again. Publisher-only fixes do not require new mod versions or replacement release ZIPs.

## Demo galleries

Source images and their provenance live in `assets/screenshots/`. After reviewing the gallery and ensuring the desktop Steam client is logged on, build `scripts/WorkshopPublisher/WorkshopPublisher.csproj` and run `WorkshopPublisher gallery <game-root> <repo-root> <console|swap|cableflow>` for each existing item. It matches original filenames before replacing/adding previews and verifies the result. It never removes unrelated images or replaces the main logo. SteamCMD updates package contents; this native command manages additional gallery images separately. The `check` command reports actual Steam login state without writing.

## CI scope

Public CI runs portable C#/JavaScript checks and compiles the Windows helper with its icon. It cannot compile the game-dependent mods without licensed local interop assemblies. Native release checks remain a separate local gate; never upload those assemblies as CI artifacts or run untrusted pull-request code on a game workstation.
