# GitHub release to Steam Workshop

## GitHub-hosted publication

The `Steam Workshop` workflow uploads packages on GitHub's Windows machines. The owner enables publication with Steam authentication and the `WORKSHOP_CLOUD_ENABLED` variable. The desktop release command handles gallery previews separately.

A stable `release: published` event dispatches the same workflow on protected `main`. The publishing job is restricted to that branch and the `steam-workshop` environment. It checks out trusted main, verifies the tag is an ancestor of main with successful main-branch CI (push or manual dispatch at the exact source commit), downloads the release ZIPs, verifies SHA-256 and package manifests/allowlists, then uses Valve's official SteamCMD to update the three fixed IDs. It never uses item ID zero or executes downloaded package scripts/DLLs.

The dispatcher needs `actions: write` to start the main-branch workflow; publishing has read-only repository access. Steam secrets are passed only to the upload step. There is no self-hosted runner, local poller, inbound webhook server or Steam password in source code.

### Automatic gallery updates

On each main push, Pages deploys the current demo JPEGs and a manifest containing the commit, mod versions, filenames, sizes and SHA-256 digests. The stable release command checks this deployment and waits up to 32 minutes for a successful, matching package upload. Dry runs, login probes and runs from earlier releases cannot authorize a gallery write.

Keep the Workshop owner signed in to desktop Steam. The Windows command uses [Steam's additional preview API](https://partner.steamgames.com/doc/api/ISteamUGC#UpdateItemPreviewFile) through Data Center's installed Steam library. For a secondary Steam library, pass `-GameRoot` or set `DATACENTER_GAME_ROOT`. No local SteamCMD login, background service or scheduled task is required.

Run `./scripts/Sync-WorkshopGallery.ps1` from a main checkout to compare Pages with all three Workshop galleries without publishing. For a release created on GitHub or a failed sync, run `./scripts/Sync-WorkshopGallery.ps1 -Tag <tag> -Publish` once the package workflow succeeds. The latest stable tag, checkout and main must still point to the same commit. If main has advanced, use the next reviewed release. A failed gallery check leaves the published release in place.

The script validates every active JPEG before any upload, skips identical previews and checks the resulting Steam CDN files. It leaves unrelated previews, cover logos and package contents alone. Automatic sync never removes previews. Handle intentional retirements with the reviewed native `gallery` command.

### Authentication and activation

1. Use a fresh, separate local SteamCMD directory to sign in as the **owner of the three Workshop items**, completing Steam Guard normally. Do not copy the desktop Steam client's general configuration.
2. Verify `steamcmd +login <username> +quit` works using that authorized session without another password/Guard prompt. Keep Steam Guard enabled.
3. In the repository's [steam-workshop environment](https://github.com/tokrist/racktide/settings/environments), add environment secrets `STEAM_USERNAME` and `STEAM_CONFIG_VDF_BASE64`. The latter is the base64 encoding of that separate SteamCMD directory's `config/config.vdf`. It contains authentication material: enter it directly in GitHub Secrets, never chat, issues, commits, screenshots or artifacts.
4. Restrict the environment's deployment branch to `main`. Enable repository Actions variable `WORKSHOP_CLOUD_ENABLED=true` only after authentication is configured.
5. From [Steam Workshop Actions](https://github.com/tokrist/racktide/actions/workflows/workshop.yml), choose **Run workflow**, branch `main` and the latest stable release tag. Keep the default settings for package validation. Select `check_login` for a Steam sign-in test. This takes precedence over `dry_run` and never issues a Workshop update. The test signs in with the publishing account and may interrupt another Steam session.

| dry_run | check_login | Operation |
|---|---|---|
| true | false | Validate packages without Steam |
| either | true | Validate packages and test the saved Steam login |
| false | false | Publish the verified packages to the three existing items |

Stable release events select the last row automatically. The publisher logs in once for the whole batch and verifies a receipt for each item. A missing console line alone cannot block a successful upload. The sign-in test accepts a fresh Steam account logon acknowledgement or the SteamCMD user-info confirmation. A failed or inconclusive test displays only a diagnostic category. If the session is rejected, repeat steps 1–3 and rerun the sign-in test before publishing.

To base64-encode **your separate SteamCMD session** locally, use PowerShell and keep the result private:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes('C:/your-separate-steamcmd/config/config.vdf')) | Set-Clipboard
```

Paste directly into the environment secret, then clear the clipboard. The workflow does not need your password or TOTP seed. Steam can expire/revoke the session or request another Guard approval; repeat the separate SteamCMD authorization and replace the secret if that happens. Do not disable 2FA to make a run pass.

SteamCMD/session files exist only in the ephemeral runner's work directory, then are removed. Raw authentication output/configuration is not printed or uploaded. All three SteamCMD success receipts are required before reporting success. Failed/uncertain publication can be retried against the fixed IDs; a changelog entry can repeat, but another item cannot be created. Cloud runs are serialized and currently resubmit all three packages rather than persisting the local worker's per-mod receipt state.

GitHub UI or maintainer-token releases trigger normally. GitHub suppresses most events generated by `GITHUB_TOKEN`; a release created using that token must explicitly dispatch `workshop.yml` on main with the tag. `workflow_dispatch` is an allowed exception.

## Release contract

- Stable, published release in `tokrist/racktide`, tag on reviewed main with successful main-branch **Checks** (push or manual dispatch at the exact source commit). Drafts/prereleases are excluded.
- One `RackTide-Console-X.Y.Z.zip`, one `RackTide-Swap-X.Y.Z.zip`, one `RackTide-CableFlow-X.Y.Z.zip`, and corresponding `SHA256SUMS.txt`.
- Existing item IDs in trusted `mods.json`. Cloud uploads refresh the reviewed `docs/workshop/` descriptions, including loader prerequisites. Title, visibility, galleries and dependencies are retained. The standalone VDF helper preserves descriptions unless explicitly supplied.
- Optional Loader Compatibility binary/source ZIPs use a separate checksum file and remain GitHub-only; they are not installed into Workshop mod payloads.
- Bump changed package versions. Reuse unchanged ZIPs byte-for-byte; `Build.ps1 -Mod console` builds only Console and verifies/reuses the other existing release ZIPs. Keep previous ZIPs/checksums under `artifacts/release/` or restore them from GitHub. `-Rebuild` applies only to selected mods.

Local package-only dry run:

```powershell
./scripts/Publish-WorkshopCloud.ps1 -Tag '<stable-release-tag>' -ValidateOnly
```

This verifies the release and creates three update-only VDFs without Steam authentication, installation or upload. Live cloud publication must be tested separately after the owner configures authentication.

## Optional manual local publisher

The earlier five-minute Windows task was removed from the maintainer's machine because it opened console windows. It is not required by the cloud workflow and should remain uninstalled unless deliberately opted into again.

For an explicit one-off upload using the existing local Steam login:

```powershell
dotnet build ./scripts/WorkshopPublisher/WorkshopPublisher.csproj -c Release
./scripts/Sync-WorkshopRelease.ps1 -GameRoot 'D:/Steam/steamapps/common/Data Center'
```

The optional legacy installer is `Install-WorkshopSync.ps1`; `-Uninstall` stops/removes its task and records disabled status while retaining receipts. Do not install it for GitHub-hosted publication. Local receipts/logs under ignored `artifacts/workshop-sync/` are not uploaded to GitHub; that optional publisher retains its per-mod resume/downgrade checks.

References: [Valve Workshop/SteamCMD](https://partner.steamgames.com/doc/features/workshop/implementation), [authorized SteamCMD sessions](https://game.ci/docs/github/deployment/steam/#4-setup-steam-authentication), [GitHub token event exceptions](https://docs.github.com/en/actions/concepts/security/github_token#when-github_token-triggers-workflow-runs).

CableFlow 3 requires Console 0.3+. SteamCMD retains existing dependency metadata. A maintainer must set the Console dependency with the native publisher when upgrading from CableFlow 2; later content-only releases retain it.

To reconcile the trusted catalog's dependency metadata separately, run `dotnet ./scripts/WorkshopPublisher/bin/Release/net8.0/WorkshopPublisher.dll dependencies <game-root> <repo-root> cableflow`. Existing exact pairs are confirmed through a fresh Steam query and skipped. Missing pairs are added once and verified; a DuplicateRequest is accepted only for the expected pair with a fresh confirmation. This command never creates an item or uploads package contents. Steam query failures and other dependency errors remain failures. The cloud SteamCMD path is unchanged.
