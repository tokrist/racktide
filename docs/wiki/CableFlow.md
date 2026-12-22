# CableFlow

Plan physical cables, choose their route and colors, then build the reviewed connections. Open the planner with **Console → Cabling** (requires Console 0.3+) or press **F9** after loading a save.

## Plan the connections

Select a rack on the workspace map, expand a device and choose **Choose port on panel**. Pick the actual source and destination sockets on their physical front panels; rows and bank spacing come from the prefab, including modded switches. Choose a cable preset and add the connection. To copy a pattern, select the source rack and **Use as wiring reference**, then the destination and **Copy wiring here**. Review the distribution peers before building. Overhead pieces share this map: select a piece to inspect its numbered lanes. Esc clears the selection and returns to the previous view. Drag to pan and use the wheel to zoom. Existing wires stay in place.

![CableFlow wiring planner](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/25-cableflow-console.jpg)

![Physical port selection](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/26-cableflow-ports.jpg)

## Choose the route

For a **customer wall panel**, select the panel and switch ports in either order and choose **Review wiring**. Leave the waypoints empty to find the overhead automatically. No starter cable is needed when the panel bar faces a nearby tray and the run reaches the rack's top guide. If the route stops, choose **Show on map** to check the gap or the lane rule at the marker.

Drag and zoom the map. Mark ordered holder waypoints for automatic routing, or use **Follow marked holders exactly** to supply the complete path.

![Map route editor with ordered waypoints](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/22-cableflow-route-editor.jpg)

## Colors and overheads

Save UTP, Fibre, QFibre and FC presets with a name, color and role. The shared workspace keeps its controls within the window; equipment and policy lists scroll independently. CAT6E defaults to blue for Primary and black for Backup. QSFP uses pink (#FF00D4) for Primary and orange (#FFC300) for Backup. Select an overhead piece to zoom in, then choose its numbered lane. Each lane can allow cable media, Customer/Non-customer leads and Primary/Backup roles. Shared lanes accept either role; a reserved lane accepts only its role. A lane inherits its piece default until overridden. Customer means a physical cable from a customer wall panel.

![Cable color presets](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/29-cableflow-presets.jpg)

![Overhead cable permissions](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/27-cableflow-lanes.jpg)

## Review and build

Check paths and modules; the maximum total stays beside **Apply wiring** below the review table. **Edit cable** changes the type, preset, color or role, even when the connection was rejected. Only types supported by both ports can be selected. Rechecking keeps the endpoints, other connections and marked waypoints; route and overhead rules still apply. Use a row's trash icon to remove that planned connection and update the quote. Drafts also have **Edit cable** in **Connections**. **Stop** cancels the remaining work. Save in the game to keep completed cables. Placement is single-player only.

## Server rack shortcut

In Console, select a rack and choose **Connect servers** or **Disconnect servers**. In the game, aim at a rack within 6 metres and press **F10** once to fill missing server links, or disconnect them when fully wired. Saved Primary/Backup presets supply the colors and media. Copper defaults are blue (`#1450FF`) and black (`#0A0A0A`). The two server links use separate real vertical guides, learned from an existing separated pair where possible. Racks without a second guide require an explicit route. The configured shortcut is shown beside the Console buttons and in the game's lower-right interaction hints when aiming at a rack. One or two compatible access switches are supported; larger ambiguous racks require explicit port selection. Switch uplinks remain connected. Removal has no refund and leaves installed modules in place. Change `RackTide.CableFlow.ServerRackKey` to another key, or `None` to disable it. J is unchanged.

![Wiring preview with ports, media, colors and cost](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/cableflow/28-cableflow-review.jpg)

## Upgrading

Remove the old `RackAutoCable.dll` and unsubscribe from the original RackAutoCable item. Keep `RackAutoCable.Fix.dll`; it is CableFlow's filename. CableFlow 3 requires Console 0.3 or newer. The planner is part of the Console window.

[Install](Installation.md) · [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340673) · [Technical reference](https://github.com/tokrist/racktide/blob/main/src/CableFlow/README.md)
