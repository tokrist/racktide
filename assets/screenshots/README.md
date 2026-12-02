# Screenshots

Console images render the actual web application with fictional data. Swap images reconstruct the native IMGUI window in HTML from `src/Swap/Mod.cs`. CableFlow images 25–29 capture the Console-hosted 3.0 workspace, port inspector, lane rules, wiring review and typed/color/role presets. Console image 30 shows the same optional CableFlow integration. All names, devices, prices and cabling are fictional. No player saves or workstation inventory are included. Images use the repository MIT license.

## CableFlow 3.0

Run `node assets/screenshots/fixture/cableflow-server.mjs`, then open `http://127.0.0.1:8193/#cabling`. The loopback server serves the repository Console and CableFlow web assets with fictional data and rejects native-game writes. The `/export` form accepts only cataloged JPEG filenames under ignored `artifacts/cableflow-captures`; it accepts no arbitrary path.

The 1440 × 1000 captures also formed part of responsive checks at 1440 × 1000 and 1280 × 800. Select R101 as a wiring reference, then copy to R105. Select R105's server port 1 and switch port 2 for the port inspector. Inspect North overhead and choose a numbered lane for the lane image. Select QSFP Primary to show the preset medium, role and hex color. Review a copied plan for its endpoints, roles, routes, modules and cost. These UI demonstrations are separate from native integration-test evidence.

Images 20–24 archive the earlier CableFlow 2.0 planner; image 22 remains a valid view of the holder route editor. Images 18–19 archive older Console-based cabling illustrations. Archived names remain in the package allowlist so previously published ZIPs stay valid; superseded images are retired from the current galleries. Existing release ZIPs are never replaced when gallery media changes.

## Console and Swap

Run `node assets/screenshots/fixture/prepare.mjs`, then `node assets/screenshots/fixture/server.mjs`. Open `http://127.0.0.1:8191`; `/swap.html` shows the Swap reconstruction. The original fixture uses a 1280-pixel viewport and dark mode. `DEMO_SNAPSHOT` selects a frozen fixture, and `DEMO_PORT` changes its loopback port.

## Packaging and Workshop

`gallery.json` lists package-allowed files. `galleryFiles` selects current previews; `retiredGalleryFiles` names only previously cataloged images to remove. The publisher removes those named previews, re-queries their changed indices, then uploads and verifies the selected images. It preserves unrelated previews and the main logo.
