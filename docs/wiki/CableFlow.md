# CableFlow

Plan physical cables, choose their route and colors, then build the reviewed connections. Open the planner with **Console → Cabling** (requires Console 0.3+) or press **F9** after loading a save.

## Plan the connections

Choose **Copy rack wiring**, then click the reference and target racks on the floor plan. Select a distribution-switch card to remap it by choosing its rack and compatible switch. For **Custom connections**, select a rack, click a source port, then a destination port. Pick a color preset and add the connection. Drag the canvas to pan; use the wheel or zoom controls to magnify it. Existing wires stay in place. Review validates the chosen ports and routes before anything is built.

![CableFlow wiring planner](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/20-cableflow-planner.jpg)

## Choose the route

Drag and zoom the map. Mark ordered holder waypoints for automatic routing, or use **Follow marked holders exactly** to supply the complete path.

![Map route editor with ordered waypoints](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/22-cableflow-route-editor.jpg)

## Colors and overheads

Save named UTP, Fibre and QFibre color presets. Each overhead section can allow or block cable media and Customer/Internal leads. Customer means a physical cable from a customer wall panel.

![Cable color presets](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/24-cableflow-presets.jpg)

![Overhead cable permissions](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/23-cableflow-overhead.jpg)

## Review and build

Check paths, modules and maximum price, then choose **Apply wiring**. **Stop** cancels the remaining work. Save in the game to keep completed cables. Placement is single-player only.

![Wiring preview with ports, media, colors and cost](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/21-cableflow-wiring-preview.jpg)

## Upgrading from 1.x

Remove the old `RackAutoCable.dll` and unsubscribe from the original RackAutoCable item. Keep `RackAutoCable.Fix.dll`; it is CableFlow's filename. CableFlow 3 requires Console 0.3 or newer. The planner is part of the Console window.

[Install](Installation.md) · [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340673) · [Technical reference](https://github.com/tokrist/racktide/blob/main/src/CableFlow/README.md)
