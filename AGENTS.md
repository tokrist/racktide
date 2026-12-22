# RackTide development instructions

- Public source belongs here. Never commit game/Steam/mod dependency DLLs, saves, logs, browser profiles, tokens, dumps or workstation-specific test captures.
- Keep Console and Swap independently installable. CableFlow 3 requires Console 0.3 or newer and is hosted in its Cabling workspace. DLL names and user-data paths preserve compatibility with RackPilot, QuickSwap and RackAutoCable Fix.
- Read `CONTRIBUTING.md` and the affected mod's README before changing runtime behavior.
- Run `scripts/Test.ps1 -PortableOnly`; use `-GameRoot` for a native build when licensed local references are available. Do not claim a native test ran merely because compilation or portable checks passed.
- Unity calls run on the game thread. Keep recurring capture work sliced and avoid new scene-wide scans.
- Native duplicate-IP validation shows notifications. Filter occupied, ineligible and reserved candidates before calling it; do not hide genuine notifications globally.
- Preserve temporary test state and restore it. Do not publish, merge or operate the game unless the user has authorized that scope.
- Update the relevant version, `mods.json` and changelog for releases. Package only explicit runtime allowlists.
- Follow the required metadata rules in `CONTRIBUTING.md`. Check the issue Type, category labels and mod or area tags at triage. Apply category and scope labels to PRs, including bot-created PRs, and verify the release tag for every release.
