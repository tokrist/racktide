# Maintaining the documentation

The website and Wiki are projections of the same versioned sources. Edit `docs/wiki/<Mod>.md` for concise illustrated guides and `src/<Mod>/README.md` for technical references, `docs/INSTALLATION.md` for setup, `docs/wiki/` for the landing page and troubleshooting, and the existing contributor/release guides for maintainer instructions. Versions come from `mods.json`.

`scripts/Build-Docs.ps1` produces eight Jekyll articles and matching Wiki pages under a new `artifacts/docs` directory. It rewrites internal guide links for each destination and sends other repository references to GitHub. `docs/site/` contains the shared website layout, stylesheet and screenshot viewer. Screenshots open in a modal gallery with previous/next buttons, arrow-key navigation and Escape to close. No game data, credentials, analytics, external fonts or runtime service are involved.

The **Documentation** workflow builds the static site and deploys it to `https://tokrist.github.io/racktide/` from main. All actions are pinned to commits. Only the deployment job has Pages write and OIDC permissions. Feature branches can build through workflow dispatch but cannot deploy. A failed build retains the previous site.

The GitHub Wiki is a separate Git repository. Create its first page in GitHub once, then clone and publish with your existing Git Credential Manager sign-in:

```powershell
git clone https://github.com/tokrist/racktide.wiki.git ../racktide-wiki
./scripts/Publish-DocsWiki.ps1 -WikiRoot ../racktide-wiki
```

Publish only reviewed sources. The script requires a clean checkout of the exact Wiki remote, pulls without rewriting history, changes only the generated page names and pushes a normal commit. Other Wiki pages are retained. The Wiki is refreshed explicitly; no extra token is stored for automatic Wiki writes. After a guide change is merged, rerun the publisher. Pages updates automatically.
