# GitHub release to Steam Workshop

The maintainer's Windows machine checks `tokrist/racktide` every five minutes and after Windows logon. Publishing a stable GitHub Release updates the three existing Workshop items from its ZIP assets. A missed release is picked up when the machine and Steam are available again. The game itself does not need to be open, and the synchronizer does not install files into the game or change saves.

This uses the existing signed-in Steam client through Valve's native UGC API. No Steam password, Steam Guard seed or GitHub token is stored by the synchronizer. It is not a GitHub-hosted or self-hosted Actions runner. It never checks out branches or executes scripts/DLLs downloaded from a release.

## Install on the publishing machine

Needs Windows, .NET SDK/runtime 8, the owned Data Center installation and Steam signed into the Workshop items' owning account. Run from a reviewed RackTide checkout:

```powershell
./scripts/Install-WorkshopSync.ps1 -GameRoot 'D:/Steam/steamapps/common/Data Center'
```

The installer freezes copies of the trusted worker, local item catalog, descriptions and uploader under ignored `artifacts/workshop-sync/workers/`. The scheduled task uses the normal interactive Windows account without a stored password or administrator privileges. It starts immediately, at logon and every five minutes. Updating a repository branch cannot change the installed worker; rerun the installer after reviewing synchronizer changes. It uses Windows' built-in PowerShell, independent of Codex's bundled runtime, with `RemoteSigned` for that process only. Machine and user execution-policy settings are not changed; downloaded scripts are never run.

Status and receipts stay under `artifacts/workshop-sync/`:

- `status.json`: last result or actionable failure.
- `state.json`: successful uploads by mod, version, ZIP SHA-256, item ID and release tag.
- `*-last-upload.log`: most recent native uploader output for that mod, overwritten rather than accumulated.
- `installation.json`: worker location and scheduled task name.

Inspect or remove the task:

```powershell
Get-ScheduledTaskInfo -TaskName 'RackTide Workshop Sync'
Get-Content ./artifacts/workshop-sync/status.json
./scripts/Install-WorkshopSync.ps1 -Uninstall
```

Removal retains receipts and local files. Steam must be available in the logged-in user session; an unavailable client/network causes a visible failed status and a retry on the next scheduled check. If Steam requests a Workshop agreement, the account owner must accept it manually before retrying. No agreement is accepted by automation.

## Release contract

1. Publish a stable, non-draft release in `tokrist/racktide`. Its tag must resolve to a commit on `main` with a successful **push-to-main Checks** workflow. A successful PR run alone is insufficient.
2. Attach one `RackTide-Console-X.Y.Z.zip`, one `RackTide-Swap-X.Y.Z.zip`, one `RackTide-CableFlow-X.Y.Z.zip`, and the matching `SHA256SUMS.txt` produced by `Build.ps1`.
3. Keep the existing IDs in the trusted local `mods.json`. Automatic synchronization refuses ID zero and never calls `CreateItem`.
4. Bump a mod's version whenever its ZIP bytes change. Unchanged mod packages may be reused across releases. Downgrades and replacement bytes under an already published version are rejected; publish a new version instead.

For a Console-only update, bump Console's version and run `Build.ps1 -Mod console` (plus `-GameRoot`). The other two ZIPs are reused byte-for-byte after checking the previous `SHA256SUMS.txt`. Keep the prior published ZIPs/checksums under `artifacts/release/`, or restore them from GitHub first. `-Rebuild` applies only to selected mods. Omitting `-Mod` rebuilds all three, so all changed packages need version bumps.

Each ZIP's release checksum and GitHub asset digest (when supplied) are verified, followed by its internal manifest hashes and exact runtime file allowlist. Extra/missing files, duplicate paths, ZIP traversal, symbolic links, oversized archives and mismatched mod identity/version are rejected. All packages are preflighted before the first upload. Package `Install.ps1` and mod DLLs are uploaded as data, never executed by the synchronizer.

Successful uploads are recorded separately. If the second item fails after the first succeeds, the next attempt skips the completed first item. The fixed Workshop ID makes retries update the same item, including when a network timeout left the final outcome uncertain; an uncertain outcome can repeat a changelog entry, but cannot create another item. A local file lock prevents scheduled and manual runs from overlapping.

## Manual check or immediate synchronization

```powershell
# Validates/downloads the release but does not connect to Steam or upload.
./scripts/Sync-WorkshopRelease.ps1 -GameRoot 'D:/Steam/steamapps/common/Data Center' -ValidateOnly

# Update from the latest stable release, or choose -Tag explicitly.
dotnet build ./scripts/WorkshopPublisher/WorkshopPublisher.csproj -c Release
./scripts/Sync-WorkshopRelease.ps1 -GameRoot 'D:/Steam/steamapps/common/Data Center'

# The canonical release script can synchronize immediately after publishing.
./scripts/Publish-GitHubRelease.ps1 -Tag '<tag>' -NotesFile '<notes>' -GameRoot 'D:/Steam/steamapps/common/Data Center'
```

Without `-GameRoot`, `Publish-GitHubRelease.ps1` publishes GitHub only; the installed task picks it up automatically. Prereleases are never synchronized. Only checksum-listed assets are uploaded by the release script, so stale ZIPs from earlier local builds cannot leak into a new release.

References: [Valve Workshop implementation](https://partner.steamgames.com/doc/features/workshop/implementation), [ISteamUGC updates](https://partner.steamgames.com/doc/api/ISteamUGC), [GitHub commit comparison](https://docs.github.com/en/rest/commits/commits#compare-two-commits).
