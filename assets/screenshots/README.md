# Screenshots

The live galleries show Console 1.2.4 and CableFlow 3.3.3 running in a browser with fictional data. The Swap 1.0.3 examples use an HTML reconstruction of the native IMGUI window in `src/Swap/Mod.cs`. All images use the repository MIT license.

## Console and Swap

Run `node assets/screenshots/fixture/prepare.mjs`, then `node assets/screenshots/fixture/server.mjs`. Open `http://127.0.0.1:8191` for Console or `/swap.html` for Swap. The fixture labels the page Demo and rejects changes to the game. Use dark mode and a desktop viewport around 1440 pixels wide. Capture the full page for long tables and racks.

Use **All devices** for the topology. In Devices, filter Type to System X and RISC. Open the first server, keep Aurora Media selected and preview 10.20.0.5. The VLAN panel example uses a 16-copper, four-optical switch with socket positions supplied in the demo data. For new switch models, supply fictional device-local coordinates before capturing the panel.

## CableFlow

Run `node assets/screenshots/fixture/cableflow-server.mjs` and open `http://127.0.0.1:8193/#cabling` at 1560 × 1050. This prepares a demo copy of Console and serves the current CableFlow interface. All plans and rules are local to the fixture.

- Select R101 as a wiring reference, expand its first switch and open **Choose port on panel**. Hover over port 18 to see its capacity.
- Choose **North overhead · West** and select lane 10. Under **Cable presets**, select QSFP Primary.
- Copy R101 wiring to R105 and review the six connections. Open the first route for the waypoint map. Close both dialogs and choose **Fit view** to show the planned connections.

## Packaging and Workshop

`gallery.json` lists approved package files. Where present, `galleryFiles` selects current previews and `retiredGalleryFiles` identifies historical previews. CableFlow images 18–21 and 23–24 remain in the archive for package compatibility. The current gallery uses 22 and 25–29. Existing release ZIPs stay unchanged when gallery media is refreshed.

Publish previews with the Workshop publisher's `gallery` command. It keeps the main logo and unrelated previews. Verify the public image contents as well as the filenames after uploading.
