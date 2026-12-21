# Console

Racks, topology and network management in a local web window. Opens with the game at `http://127.0.0.1:8178/`.

## Racks and topology

See rack positions, equipment, IP addresses, power and remaining life. The taller floor plan supports drag, zoom and Fit view. The topology starts around the network core; use Focus rack to inspect a rack at a readable scale, expand its servers or open the all-device view. Drag to pan and hover over a cable for type and bandwidth. CableFlow 3 adds the integrated Cabling workspace for port connections, rack copies and overhead-lane rules.

![Rack overview](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/01-console-racks.jpg)

![Physical topology](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/02-console-topology.jpg)

## Devices and IP addresses

Filter and sort columns, switch equipment on or off, and open a device for details. Choose a customer and leave the IP field empty for the first free eligible address, or enter an address yourself. Review before applying; save in the game to keep changes.

![Device list](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/03-console-devices.jpg)

![IP assignment](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/07-console-ip-assignment.jpg)

## Network rules and VLANs

Review firewall rules, router translations and switch port policies. Automatic server access ports follow the assigned server's VLAN. Manual policies take precedence.

![Network rules](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/10-console-network-rules.jpg)

Select a socket on the **VLAN ports** panel to inspect its connection. Ctrl adds individual ports and Shift selects a range by port number. On wide switches, scroll sideways to reach the last sockets.

![Switch panel and VLAN policy](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/12-console-vlan-port-selection.jpg)

[Install](Installation.md) · [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340077) · [Technical reference](https://github.com/tokrist/racktide/blob/main/src/Console/README.md)

## Integrated cabling

Install CableFlow 3 to connect physical ports, copy a rack's wiring or configure overhead lanes in the Console window. Racks and overhead pieces share a draggable, zoomable workspace; Esc leaves overhead inspection.

![Integrated Cabling workspace with CableFlow installed](https://raw.githubusercontent.com/tokrist/racktide/main/assets/screenshots/console/30-console-cabling.jpg)
