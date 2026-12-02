# RackTide CableFlow 1.0.2

Demo before/after cabling images are included in `Screenshots/`. They use fictional data rendered through Console; CableFlow has no dashboard of its own.

Local compatibility and performance patch for the installed RackAutoCable 1.5.3 in Data Center 1.1.12b. Requires the original RackAutoCable mod and MelonLoader; no AutoSfp, IPAM or gregCore dependency. The original RackAutoCable DLL is retained.

## Install

Close the game and copy `RackAutoCable.Fix.dll` into `D:\Steam\steamapps\common\Data Center\Mods`. Start the game through Steam, load the latest save, aim at a server in the intended rack and hold J as usual. The existing two-second hold, cancellation, cable routing, color settings, purchasing and cable placement remain controlled by RackAutoCable.

## Changes

RackAutoCable normally searches all loaded shop items for every SFP prefab ID, including empty slots in sparse prefab arrays. The patch reads the shop once per plan, computes the same minimum unit prices for individual modules and boxes, and reuses the purchasable module choices. Speed requirements, compatible module families and the cheapest/fastest preference retain the original selection rules.

The original mod inserts every planned SFP in one update. The patch inserts at most one module per frame and starts the original cable placement after preparation completes. Pausing the game defers pending insertions. An insertion failure stops the queue instead of retrying an operation that may already have charged money. A single native insertion or cable creation can still take longer than one frame's budget.

Diagnostic entries in `MelonLoader/Latest.log` report planning time, hold cancellation/commit, insertion progress and slow native steps. These distinguish a cancelled hold from a failed cable operation. No telemetry leaves the machine.

## Verification

The build and 14 checks cover compatible module selection, sparse IDs, pricing preferences, one insertion per frame, completion without replay, cancellation, failed-operation replay prevention and the installed mod's target signatures. In the live test, six servers were connected to two switches: 12 cables, 15.3 m, 12 SFP modules and $682 charged by the original mod. Native switch ports received cable IDs 89–100. The user confirmed that cabling completed without freezing. Cold planning took 93.5 ms; the largest individual SFP insertion took 2.9 ms. Planning can still cause a short initial frame delay on this machine; native insertion work is spread across frames.

## Remove / build

Close the game and remove `RackAutoCable.Fix.dll` to restore the original RackAutoCable behavior.

Build with .NET SDK 8 against the local MelonLoader / game interop assemblies:

```powershell
dotnet build RackAutoCable.Fix.csproj -c Release
dotnet run --project tests/Checks.csproj -c Release -- 'D:/Steam/steamapps/common/Data Center/Mods/RackAutoCable.dll'
```
