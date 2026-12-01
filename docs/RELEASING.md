# Release procedure

1. Update the changed mod's version, `mods.json`, relevant README and changelog. Keep unrelated mod versions unchanged.
2. Run portable checks, full compilation and CableFlow signature checks against a current owned game installation. Record game and MelonLoader versions.
3. Back up the current save and run affected native checks. Verify any temporary address/customer/power/VLAN/payment/spare changes are restored. Record limitations in `docs/VALIDATION.md`; do not turn an untested preview into a claim of a successful native write.
4. Run `scripts/Build.ps1`. Review the generated ZIP file lists, `SHA256SUMS.txt` and Workshop payloads. Runtime packages use an explicit allowlist; game references and third-party mods never ship.
5. Commit reviewed source and publish separate ZIP assets on GitHub with `scripts/Publish-GitHubRelease.ps1 -Tag <tag> -NotesFile <notes>`. It requires a clean working tree, a successful Checks workflow for the source commit and matching package checksums. It uploads assets to a draft before publishing. Include all mod versions and compatibility notes. Authentication uses an existing local credential or GH_TOKEN without storing it in this repository.
6. The installed [Workshop synchronizer](WORKSHOP_SYNC.md) picks up the stable GitHub release within five minutes while the publishing machine and Steam are available. Supply `-GameRoot` to the release script for immediate synchronization. It uploads the actual verified release ZIPs to the existing IDs, skips completed uploads and resumes partial failures. First-time item creation remains a separate explicit maintainer operation. CableFlow retains the original RackAutoCable dependency.
7. Check the actual GitHub release assets, CI run and all three Workshop pages. Accept any Steam Workshop legal agreement manually if Steam requires it; automation does not accept agreements.

The same generated logo/ICO is used by Console's web page, helper EXE and owned browser window. `scripts/BrandAssets` converts the source PNG to ICO without changing the design. Run it only when the brand source changes and commit the exported assets.

## CI scope

Public CI runs portable C#/JavaScript checks and compiles the Windows helper with its icon. It cannot compile the game-dependent mods without licensed local interop assemblies. Native release checks remain a separate local gate; never upload those assemblies as CI artifacts or run untrusted pull-request code on a game workstation.
