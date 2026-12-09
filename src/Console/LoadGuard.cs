using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using Unity.Entities;

namespace RackPilot;

// Some game loads race ECS subscene baking. Defer the original call until its
// actual PacketSpawner prefab exists; never synthesize entities or alter save data.
static class LoadGuard
{
    sealed record Request(WaypointInitializationSystem System, NetworkSaveData Data,
        Il2CppSystem.Collections.Generic.List<RackPosition> Positions, int Version);
    static Request? pending;
    static long nextCheck;
    static bool compatibilityDisabled;
    public static bool Waiting => pending != null;
    public static string Status { get; private set; } = "Idle";

    public static void Install(HarmonyLib.Harmony harmony) => harmony.Patch(
        AccessTools.Method(typeof(WaypointInitializationSystem), nameof(WaypointInitializationSystem.LoadNetworkState)),
        prefix: new HarmonyMethod(AccessTools.Method(typeof(LoadGuard), nameof(BeforeLoad))));

    static bool Ready(WaypointInitializationSystem system)
    {
        var world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) { Status = "Waiting for the ECS world"; return false; }
        var nativeReady = system.IsReadyForNetworkLoad();
        var query = world.EntityManager.CreateEntityQuery(new EntityQueryDesc {
            All = new Il2CppStructArray<ComponentType>(new[] {
                ComponentType.ReadOnly(Il2CppType.Of<PacketSpawnerComponent>()) }),
            Options = EntityQueryOptions.IncludePrefab
        });
        try { var count = query.CalculateEntityCount(); Status = $"Game readiness: {nativeReady}; PacketSpawner components: {count}"; return nativeReady && count > 0; }
        finally { query.Dispose(); }
    }

    static bool BeforeLoad(WaypointInitializationSystem __instance, NetworkSaveData __0,
        Il2CppSystem.Collections.Generic.List<RackPosition> __1, int __2)
    {
        GameBridge.CableMedia.ResetPending();
        GameBridge.InventoryCache.ResetForLoad();
        if (compatibilityDisabled) return true;
        try { if (Ready(__instance)) { pending = null; return true; } }
        catch (Exception ex)
        {
            compatibilityDisabled = true; pending = null;
            Status = "Readiness API unavailable; using the game's native loader";
            MelonLogger.Warning("Network load guard disabled for this session: " + ex.Message);
            return true;
        }
        var positions = new Il2CppSystem.Collections.Generic.List<RackPosition>();
        if (__1 != null) foreach (var position in __1) positions.Add(position);
        pending = new(__instance, __0, positions, __2);
        nextCheck = Environment.TickCount64 + 250;
        MelonLogger.Msg("Deferred network load until the game PacketSpawner prefab is ready.");
        return false;
    }

    public static void Tick()
    {
        var request = pending;
        if (request == null || Environment.TickCount64 < nextCheck) return;
        nextCheck = Environment.TickCount64 + 250;
        try
        {
            if (WaypointInitializationSystem.Instance == null || WaypointInitializationSystem.Instance.Pointer != request.System.Pointer) { pending = null; return; }
            try { if (!Ready(request.System)) return; }
            catch (Exception ex)
            {
                compatibilityDisabled = true;
                Status = "Readiness API unavailable; using the game's native loader";
                MelonLogger.Warning("Network load guard disabled for this session: " + ex.Message);
            }
            pending = null;
            request.System.LoadNetworkState(request.Data, request.Positions, request.Version);
            MelonLogger.Msg("Resumed network load after PacketSpawner became ready.");
        }
        catch (Exception ex) { pending = null; MelonLogger.Error("Deferred network load: " + ex.Message); }
    }
}
