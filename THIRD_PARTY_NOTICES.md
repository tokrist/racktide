# Third-party notices

Console includes the Microsoft WebView2 SDK controls and loader. Their license and notices are appended in the Console package. The WebView2 Runtime is installed separately. Referenced dependencies are not relicensed by this project. The separately named Loader Compatibility supplement contains modified MelonLoader (Apache-2.0), Il2CppInterop (LGPL-3.0-only), Cpp2IL (MIT) and their listed dependencies, with original licenses, provenance, corresponding source archives and adaptation/build scripts. It contains no game assemblies, Steam binaries or third-party mod DLLs. See [loader compatibility](https://github.com/tokrist/racktide/tree/main/compat/loader).

| Dependency | Use | Distribution |
| --- | --- | --- |
| Data Center / Waseku | Native game API and generated interop references | Supplied by the player's game installation; never bundled. |
| MelonLoader / LavaGang | Mod host | Installed separately; [project](https://github.com/LavaGang/MelonLoader). |
| Harmony / Andreas Pardeike and contributors | Runtime compatibility hooks | Supplied by MelonLoader; [project](https://github.com/pardeike/Harmony). |
| RackAutoCable | CableFlow patch target | Installed separately from its [Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3842083995); original binary not bundled. |
| Mono.Cecil | CableFlow development-time signature checks | NuGet package, MIT; [project](https://github.com/jbevain/cecil). Not needed at runtime. |
| Steamworks / Valve | Optional maintainer publishing tool | Uses the locally installed Steam API DLL. No Steam binary or credential is distributed. |

The RackTide mark was created for this project using OpenAI's built-in image generation tool. Its prompt and source asset are in `assets/brand/BRAND.md`.
