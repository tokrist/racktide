<p align="center"><img src="assets/brand/racktide.png" alt="RackTide" width="180"></p>

# RackTide

[![Checks](https://github.com/tokrist/racktide/actions/workflows/ci.yml/badge.svg)](https://github.com/tokrist/racktide/actions/workflows/ci.yml)

Three quality-of-life mods for Waseku's **Data Center**. Tested on Windows x64 with Data Center 1.2.1 / Unity 6000.6.10 and the MelonLoader 0.7.3 [compatibility repair](compat/loader/README.md). The stock 0.7.3 generator cannot read this game's metadata; install the separate loader repair once before updating the mods.

| Mod | What it does | Required mods | Steam Workshop |
| --- | --- | --- | --- |
| **RackTide Console** | Live rack drawings, physical topology, EOL, power controls, customer/IP assignments and reviewed network edits in an overlay or separate window. | MelonLoader | [Subscribe](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340077) |
| **RackTide Swap** | Replace a rack-mounted switch using an owned spare or a paid same-model replacement, keeping its cables, modules and configuration. Default hotkey: **F8**. | MelonLoader | [Subscribe](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340577) |
| **RackTide CableFlow** | Physical wiring inside **Console → Cabling**, rack templates, map routes, presets and overhead policies. **F9** selects Cabling. | MelonLoader + Console 0.3+ | [Subscribe](https://steamcommunity.com/sharedfiles/filedetails/?id=3849340673) |

[Website & guides](https://tokrist.github.io/racktide/) · [Wiki](https://github.com/tokrist/racktide/wiki) · [Downloads](https://github.com/tokrist/racktide/releases) · [Installation](docs/INSTALLATION.md) · [Report a bug](https://github.com/tokrist/racktide/issues/new/choose) · [Changelog](CHANGELOG.md)

Console and Swap work independently. CableFlow 3 requires Console 0.3+ and runs in its Cabling workspace. IPAM, gregCore, AutoSfp and the original RackAutoCable are not dependencies. Game changes are tested on isolated save copies.

## Install

1. Install MelonLoader 0.7.3 x64 for Data Center and close the game.
2. Download a RackTide release ZIP. Extract it into the directory containing `Data Center.exe`; merge its `Mods` directory with the existing one.
3. Start Data Center through Steam and load your save. Press **F7** to open Console over the game. Choose **Window** for a separate window. The choice is saved.

Console also needs the x64 .NET 8 Desktop Runtime and Microsoft Edge WebView2 Runtime. It is local-only, English and refreshes automatically. Its light/dark switch follows Windows until overridden and remembers manual choices. It does not expose a server on your LAN or use a cloud service. Game edits apply to the running game; save in the game to persist them.

**Upgrading from RackPilot, QuickSwap or RackAutoCable Fix:** the DLL filenames and preference/data directories stay unchanged: `RackPilot.dll`, `QuickSwap.dll` and `RackAutoCable.Fix.dll`. Replace those files; do not keep an extra renamed copy. Your existing preferences, journals and policies remain available.

## Documentation

- [Console guide](src/Console/README.md)
- [Swap guide](src/Swap/README.md)
- [CableFlow guide](src/CableFlow/README.md)
- [Development and checks](CONTRIBUTING.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Release procedure](docs/RELEASING.md)
- [Automatic Workshop updates from GitHub releases](docs/WORKSHOP_SYNC.md)
- [Compatibility and validation](docs/VALIDATION.md)
- [Security reports](SECURITY.md)
- [Maintaining the website and Wiki](docs/DOCUMENTATION.md)

## Build

Install .NET SDK 8, Node.js 24 and PowerShell 7. A portable test run does not require the game:

```powershell
./scripts/Test.ps1 -PortableOnly
```

Full mod compilation needs your own installed game and generated MelonLoader interop assemblies:

```powershell
./scripts/Test.ps1 -GameRoot 'D:/Steam/steamapps/common/Data Center'
./scripts/Build.ps1 -GameRoot 'D:/Steam/steamapps/common/Data Center'
```

Game, Steam and third-party mod binaries are not included in this repository. Do not upload a complete game folder, save, browser profile or API session token with a bug report.

## License and credits

RackTide's own code and brand assets are MIT-licensed. Data Center belongs to Waseku; Steam belongs to Valve. MelonLoader, Harmony and RackAutoCable remain their authors' projects. RackTide is an independent community project, not an official Waseku or Valve release. See [third-party notices](THIRD_PARTY_NOTICES.md).
