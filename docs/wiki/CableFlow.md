# CableFlow

Plan physical cables, choose their route and colors, then build the reviewed connections. Open the planner with **F9** or `http://127.0.0.1:8179/` after loading a save.

## Plan the connections

Copy a rack's wiring or choose endpoint/port pairs. Confirm the distribution switches, cable count and free ports. Existing wires stay in place.

## Choose the route

Drag and zoom the map. Mark ordered holder waypoints for automatic routing, or use **Follow marked holders exactly** to supply the complete path.

## Colors and overheads

Save named UTP, Fibre and QFibre color presets. Each overhead section can allow or block cable media and Customer/Internal leads. Customer means a physical cable from a customer wall panel.

## Review and build

Check paths, modules and maximum price, then choose **Apply wiring**. **Stop** cancels the remaining work. Save in the game to keep completed cables. Placement is single-player only.

## Before and after

![Network before cabling](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/18-cableflow-before.jpg)

![Network after cabling](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/19-cableflow-after.jpg)

## Upgrading from 1.x

Remove the old `RackAutoCable.dll` and unsubscribe from the original RackAutoCable item. Keep `RackAutoCable.Fix.dll`; it is CableFlow's filename. Version 2.0 works independently.

[Install](Installation.md) · [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340673) · [Technical reference](https://github.com/tokrist/racktide/blob/main/src/CableFlow/README.md)
