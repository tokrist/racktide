# Contributing

Use the issue forms for reproducible bugs and feature proposals. State the affected mod, its version, game version, MelonLoader version and relevant other mods. Include steps and the smallest useful excerpt of `MelonLoader/Latest.log`; remove personal paths and never include tokens, browser profiles or an entire game installation.

## Required metadata

Maintainers must check labels, type and scope tags when opening or triaging an issue or pull request. Fill any gaps before review or closure, including on imported and reopened work. Keep existing labels that still apply.

| Field | What to set |
| --- | --- |
| Labels | Choose a category such as `bug`, `enhancement`, `maintenance`, `documentation`, `dependencies` or `question`. Add relevant context such as `compatibility` or `native-test`. A status like `needs-triage` alone is insufficient. |
| Type | Set the GitHub issue **Type** to **Bug**, **Feature** or **Task**. The report forms supply the initial type. For pull requests, use the category label to describe the change. |
| Scope tags | Apply a GitHub label for each affected mod (`mod:console`, `mod:swap`, `mod:cableflow`). Tag shared work with `area:workshop`, `area:docs` or `github_actions` as appropriate. |

For example, a CableFlow routing defect needs **Bug**, `bug` and `mod:cableflow`. A request for a new routing option needs **Feature**, `enhancement` and `mod:cableflow`. Contributors without triage access should select the affected mod in the form so maintainers can apply the tags.

Every release also needs a Git tag for its reviewed commit. Verify the tag and version against the [release procedure](https://github.com/tokrist/racktide/blob/main/docs/RELEASING.md). Preserve published tags during metadata cleanup.

## Development setup

- .NET SDK 8, Node.js 24 and PowerShell 7.
- For native builds: an owned Data Center installation with MelonLoader-generated interop assemblies.
- `./scripts/Test.ps1 -PortableOnly` runs the game-independent C# checks and JavaScript checks.
- `./scripts/Test.ps1 -GameRoot <path>` additionally compiles all three mods and checks CableFlow against the installed RackAutoCable binary.
- `./scripts/Build.ps1 -GameRoot <path>` makes separate release ZIPs and Workshop content folders under ignored `artifacts/`.

Interop assemblies and third-party mod DLLs must never be committed. CI runs portable tests and compiles the window helper. Full game builds and native checks happen locally against licensed game files; record that distinction in PRs and releases.

## Changes

Keep Console and Swap independently installable. CableFlow 3 requires Console 0.3+ and is hosted in its Cabling workspace. Preserve the legacy DLL names, namespaces and preference/data paths unless an explicit migration is supplied. Do not add recurring scene-wide searches or main-thread JSON encoding to Console. Native UI setters can have side effects: inspect their behavior before using them for read-only validation.

Fixes should describe the trigger, observed result and intended result. Add a regression check when it can catch the bug meaningfully. Run checks appropriate to the changed code. For game writes, test on a backed-up save and restore temporary assignments, policies, power and payment state.

Submit a focused pull request with validation evidence and known limitations. Update `CHANGELOG.md`, the affected mod version and `mods.json` together. Maintainers review before merge; the CI token has read-only repository permissions.

## Dependabot updates

Review the changed versions and pinned commits on GitHub. RackTide schedules a squash for same-repository Dependabot PRs targeting `main`. GitHub waits for approval from `@tokrist`, an up-to-date branch and all required checks. A changed diff can require another review. Leave Dependabot rebasing enabled so the remaining updates can catch up after a merge.

The [auto-merge workflow](.github/workflows/dependabot-merge.yml) uses only PR metadata from GitHub. Keep checkouts, PR code and dependencies out of this write-enabled job. The [CodeQL workflow](.github/workflows/codeql.yml) runs separately on pull requests, pushes to `main` and a weekly schedule. Use advanced setup for these scans. GitHub's default setup skips Dependabot updates and blocks uploads from custom CodeQL workflows.

## Release versions

Console's SAN update uses version **1.2.0**, with follow-up fixes numbered **1.2.1**, **1.2.2** and so on. Its first major release is already established; keep new Console versions on the 1.x line. CableFlow and Swap have independent version numbers. Preserve published release tags and checksums when preparing the next release.
