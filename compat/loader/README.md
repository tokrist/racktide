# Data Center 1.2.1 / Unity 6000.6 loader compatibility

The game now uses IL2CPP metadata 108. MelonLoader 0.7.3 bundles Cpp2IL pre-release.21, which stops before any RackTide mod can load. Updating only a mod DLL cannot repair this failure.

Download `RackTide-Loader-Compatibility-1.2.1-r1.zip` and its adjacent `Sources.zip` from the [GitHub release](https://github.com/tokrist/racktide/releases/tag/cableflow-v3.1.2). Extract the binary kit outside the game. With Data Center closed, run `./Install.ps1 -GameRoot '<folder containing Data Center.exe>'` in PowerShell. Use `-ValidateOnly` to check the kit and existing loader without changes. The installer requires MelonLoader 0.7.3, verifies all thirteen binaries, backs up affected files, retires old bindings/plugins and requests regeneration. Start through Steam; the first launch takes longer. Backups are under `UserData/RackTide/backups/loader-repair-*`. Restore their MelonLoader directories and `UserData/Loader.cfg` with the game closed to undo this repair. It does not update the native bootstrap or install RackTide mods.

This temporary compatibility build uses these upstream sources:

| Component | Pinned source |
|---|---|
| MelonLoader managed loader and generator | [v0.7.3](https://github.com/LavaGang/MelonLoader/tree/v0.7.3) |
| Il2CppInterop, including Unity 6.6 native structures and hook fixes | [0d422e3](https://github.com/BepInEx/Il2CppInterop/tree/0d422e3339dc68af78ed8c34361f551bf91717b7) |
| Cpp2IL development.1772, official Windows CI binary | [e57e5d5](https://github.com/SamboyCoding/Cpp2IL/tree/e57e5d5f1ccf7e59ee8e6ef90c4d267a2ab84d5b) / [CI run](https://github.com/SamboyCoding/Cpp2IL/actions/runs/46156842681) |
| AsmResolver | 6.0.1, restored by NuGet |

Extract clean copies of the pinned source archives. `Apply-UpstreamCompatibility.ps1` fails if a patch does not match exactly. It preserves MelonLoader's System.Version configuration ABI, adapts the AsmResolver reader API, pins the supported dumper and rebuilds the managed loader's assembly verifier against the same dependency versions. The game binary, metadata and saves are never patched.

```powershell
./scripts/Build-LoaderCompatibility.ps1 -GameRoot '<game>' -MelonLoaderSource '<clean v0.7.3>' -InteropSource '<clean 0d422e3>' -Cpp2ILPath '<official CI Cpp2IL.exe>'
```

The script requires .NET SDK 8 and local licensed interop references, and validates the dumper SHA-256. It produces an ignored `artifacts/loader-compat-*/kit` with an explicit file allowlist, licenses and SHA-256 provenance. `scripts/Package-LoaderCompatibility.ps1` produces binary and corresponding-source ZIPs from that kit and the pinned original source archives. Upstream projects emit their own existing compiler warnings. No game reference DLL is copied into the kit. Keep these source archives, licenses and adaptation/build scripts with any redistributed loader kit; Il2CppInterop is LGPL-3.0-only and recipients may modify/rebuild/replace it under that license. Cpp2IL, AsmResolver, AssetRipper.Primitives and TerraFX retain their included MIT notices. This is a temporary compatibility build, not an official MelonLoader release or a normal Workshop mod update.

With the game closed, back up `MelonLoader/net6`, `MelonLoader/Il2CppAssemblies`, `MelonLoader/Dependencies/Il2CppAssemblyGenerator` and `UserData/Loader.cfg`. Copy the kit's managed DLLs to `MelonLoader/net6`; put `Il2CppAssemblyGenerator.dll` under its existing dependency directory and `Cpp2IL.exe` under that directory's `Cpp2IL`. Move the previous Cpp2IL `Plugins` directory into the backup: its old plugins target the previous dumper. Set `DumperVersion` in generator `Config.cfg` to `2022.1.0-development.1772` and clear `GameAssemblyHash` once to regenerate. Do not copy `provenance.json` or license files into Mods. Start through Steam.

The metadata preflight rejects corrupt, truncated or newer unsupported headers and rejects Unity engine families newer than 6000.6 before executing the dumper. It returns a failed generator result so MelonLoader skips game-dependent mods for that session and Unity can continue. Generator stdin is closed and execution has a two-minute limit, preventing an invisible “press Enter” wait. Unexpected managed loader startup exceptions are logged without rethrowing into Unity. RackTide's own optional native features also stop individually after an exception and remove their own partial hooks.

Generation also repairs failed managed `GUIUtility.GetControlID(int, FocusType, Rect)` and `HasKeyFocus(int)` unstripping stubs. It restores the private managed call counter and optional focus callback, forwarding allocation and keyboard focus to the existing native wrappers, matching the Unity base-library implementation. Working overloads are left alone. This prevents per-frame Hotbar/Uplink errors on the new game. Portable checks execute a generated fixture to verify forwarding, return values, the counter and idempotence.

Generic component wrappers that call `Il2CppObjectBase.Cast<T>()` also regain the required base-class constraint on `T`. This repairs CLR verification failures in the stripped `Component.GetComponentInChildren<T>(bool)` wrapper, including Cart Item Stacker's trolley layout. The runtime Cast constraint is retained, and fixture checks verify execution, invalid type rejection and idempotence.

Console 0.3.3 includes an optional, checksum-scoped hook for Real Switches 1.4.4. The new game has serialized asset header version 23; the known mod parser accepted only 22. The hook accepts exactly those two versions while retaining all existing structure, bounds and geometry hash checks. All four chassis passed an offline parse and their expected geometry hashes, then native registration succeeded for its 13 shop products/save types 4–42. No third-party mod DLL is rewritten.

Live validation on an isolated copy of the user's old save: normal startup, a usable main menu in loader safe mode, complete network loading, Console inventory (60 racks / 301 entries), CableFlow capture (300 devices / 573 cables), and native saving all succeeded. The final full-network load logged no errors. All 133 original save-related files and the original file set were unchanged, and the temporary QA helper/configuration were removed afterwards. Portable checks and all three native mod builds passed. These checks cover the tested game/build, not arbitrary future native crashes.

To test the fallback without changing game metadata, create an empty `UserData/RackTide/loader-safe-mode` file before launch. The log must show safe mode, no mods should initialize, and the main menu should remain usable. Close the game and remove the marker before the normal startup test. This covers managed startup/metadata failures; it cannot protect against every third-party native crash or a broken Unity executable. Restore the backed-up loader when replacing this build with an official compatible release.

