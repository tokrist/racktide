# Screenshots

Console images render the actual web application with fictional fixture data. Swap images reconstruct the native IMGUI window in HTML from src/Swap/Mod.cs. CableFlow images 20–24 capture its unchanged 2.0 web application: wiring setup, preview, route editor, overhead rules and color presets. All names, devices, prices and cabling in these fixtures are fictional. No player saves or workstation inventory are included. Images use the repository MIT license.

## CableFlow 2.0

Run `node assets/screenshots/fixture/cableflow-server.mjs`, then open `http://127.0.0.1:8193/stage`. The screenshot stage embeds the original files from `src/CableFlow/Planner/Web` at 1440 × 1100. The loopback server supplies only fictional data and rejects game-write endpoints. It never connects to a running game. Close it with Ctrl+C.

Set reference R101, target R105, source R105-U47-SW #01, destination R001-U43-SW #01 and QSFP Primary. Capture the wiring controls. Review rack wiring and scroll to the preview. Open the first route editor, clear waypoints, then select holders (0, 3.60), (9.60, 3.60), (9.60, 2.57), all at Y=2.80. Select North overhead · Primary for permissions, and FIBER Primary for presets.

Captures are JPEGs, clipped to their complete UI panels: 1440×710, 1440×602, route dialog 1200×900, 1440×650 and 1440×570. The optional `/export` form saves only the five cataloged JPEG filenames under ignored `artifacts/cableflow-captures`; it accepts no arbitrary path. The pictures are UI demonstrations, not native integration-test evidence.

Images 18–19 are archived Console-based cabling illustrations from before CableFlow 2.0. They remain in the package filename allowlist so existing release ZIPs stay valid, but are retired from the current website and Workshop gallery.

## Console and Swap

Run `node assets/screenshots/fixture/prepare.mjs`, then `node assets/screenshots/fixture/server.mjs`. Open `http://127.0.0.1:8191`; `/swap.html` shows the Swap reconstruction. The original fixture uses a 1280-pixel viewport and dark mode. `DEMO_SNAPSHOT` selects a frozen fixture, and `DEMO_PORT` changes its loopback port.

## Packaging and Workshop

`gallery.json` lists package-allowed files. Optional `galleryFiles` selects the currently published previews, while `retiredGalleryFiles` names only previously cataloged images to remove. The publisher removes those named previews, re-queries their changed indices, then uploads and verifies the selected images. It preserves unrelated previews and the main logo. Existing release ZIPs are never replaced when gallery media changes.
