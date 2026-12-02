# Demo screenshots

The gallery contains 17 images: 12 Console views, 3 Swap window reconstructions and 2 CableFlow before/after illustrations. Names, IP addresses, customers, traffic, prices and inventory are fictional. No player saves or workstation captures are included. Images use the repository MIT license.

Console images render the actual web application with frozen fixture data. The topology canvas is enlarged for readable full-page capture. Swap images reconstruct the native IMGUI window in HTML from `src/Swap/Mod.cs`; they are not native game captures. CableFlow has no UI, so its cabling example is shown through Console. These are demonstrations, not performance or integration-test evidence.

## Reproduce

With Node.js 24, run `node assets/screenshots/fixture/prepare.mjs`, then `node assets/screenshots/fixture/server.mjs`. Open http://127.0.0.1:8191. The server binds to loopback and rejects all apply/write endpoints. Screenshots use a 1280-pixel-wide viewport and dark mode. Open `/swap.html` for the Swap reconstruction.

For cabling examples set `DEMO_SNAPSHOT=cabling-before.json` or `cabling-after.json` before starting the server; optionally choose another `DEMO_PORT`. Stop with Ctrl+C. The source fixture keeps real game APIs disconnected.

## Packaging and Workshop

`gallery.json` is the explicit per-mod filename allowlist. Build.ps1 includes only the selected mod's images and README under `Screenshots/`, covered by the package manifest hashes. Existing packages without screenshots remain valid. The Workshop gallery publisher updates matching original filenames and preserves unrelated gallery assets and the main logo.
