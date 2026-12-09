using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Preferences;
using UnityEngine;
using RackTide.Runtime;

[assembly: MelonInfo(typeof(RackAutoCableFix.Mod), "RackTide CableFlow", "3.1.2", "tokrist")]
[assembly: MelonGame("Waseku", "Data Center")]
[assembly: MelonAdditionalDependencies("RackPilot")]

namespace RackAutoCableFix;

public sealed class Mod : MelonMod
{
    readonly FeatureSafety plannerSafety = new("CableFlow planner", message => MelonLogger.Warning(message));
    HarmonyLib.Harmony? plannerHooks;
    static Type target = null!;
    static FieldInfo queue = null!, sfpsDone = null!, holding = null!;
    static FieldInfo portA = null!, portB = null!, sfpA = null!, sfpB = null!;
    static MethodInfo insert = null!;
    static FieldInfo cheapest = null!;
    static ConditionalWeakTable<object, Run> runs = new();
    static bool committing;
    static bool preparing;
    static Catalog? catalog;
    static HarmonyLib.Harmony? legacyHarmony;

    sealed class Catalog
    {
        public readonly Dictionary<int, float> ModulePrices = new();
        public readonly Dictionary<int, float> CablePrices = new();
        public readonly List<SfpChoice> Choices = new();
    }

    sealed class Run
    {
        public object? Identity;
        public OnePerFrame<(CableLink Port, int Type)> Modules = new();
        public Action<CableLink, int, Player> Insert = null!;
        public int Planned;
        public double LargestStep;
    }

    public override void OnInitializeMelon()
    {
        plannerHooks = new HarmonyLib.Harmony(HarmonyInstance.Id + ".planner");
        plannerSafety.Run(() => { Wiring.WiringObserved.Install(plannerHooks); Wiring.WiringService.Initialize(); }, StopPlanner);
        // The Console-hosted planner does not require legacy RackAutoCable.
        // Its compatibility fix remains active if the owner kept that mod.
        // Avoid Harmony's scene-wide assembly type scan. Some optional generated
        // Unity assemblies contain stripped types on new game versions.
        target = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "RackAutoCable")?.GetType("RackAutoCable.Main", false)!;
        if (target == null) return;
        legacyHarmony=new HarmonyLib.Harmony(HarmonyInstance.Id+".legacy");
        var legacy = MelonPreferences.CreateCategory("RackTide.CableFlow").CreateEntry("EnableLegacyRackAutoCable", false,
            "Keep the original J rack-cabling action alongside the new planner");
        if (!legacy.Value)
        {
            legacyHarmony.Patch(AccessTools.Method(target,"OnUpdate"),new HarmonyMethod(AccessTools.Method(typeof(Mod),nameof(DisableLegacy))));
            MelonLogger.Msg("Legacy RackAutoCable input is disabled. Use Console > Cabling (F9).");
            return;
        }
        try
        {
            target = AccessTools.TypeByName("RackAutoCable.Main") ?? throw new InvalidOperationException("RackAutoCable is not installed.");
            FieldInfo Field(string name) => AccessTools.Field(target, name) ?? throw new MissingFieldException(target.FullName, name);
            queue = Field("_queue"); sfpsDone = Field("_sfpsDone"); holding = Field("_holding");
            cheapest = Field("_cheapestSfpPref");
            var job = target.GetNestedType("Job", BindingFlags.NonPublic) ?? throw new MissingMemberException("RackAutoCable.Job");
            FieldInfo JobField(string name) => job.GetField(name) ?? throw new MissingFieldException(job.FullName, name);
            portA = JobField("A"); portB = JobField("B"); sfpA = JobField("SfpA"); sfpB = JobField("SfpB");
            insert = AccessTools.Method(target, "InsertSfp", new[] { typeof(CableLink), typeof(int), typeof(Player) }) ?? throw new MissingMethodException("RackAutoCable.InsertSfp");
            if (queue.FieldType.GetGenericTypeDefinition() != typeof(Queue<>) || sfpsDone.FieldType != typeof(bool))
                throw new InvalidOperationException("Unsupported RackAutoCable queue layout.");
            Patch("Step", nameof(BeforeStep), nameof(AfterStep));
            Patch("Prepare", nameof(BeforePrepare), nameof(AfterPrepare));
            Patch("SfpPrice", nameof(BeforeSfpPrice), null);
            Patch("PricePerMetre", nameof(BeforeCablePrice), null);
            Patch("PickSfpType", nameof(BeforePickSfp), null);
            Patch("Commit", nameof(BeforeCommit), nameof(AfterCommit));
            Patch("CancelHold", nameof(BeforeCancel), null);
            Patch("OnUpdate", nameof(BeforeTimed), nameof(AfterUpdate));
            MelonLogger.Msg("RackAutoCable scans the shop once per plan and inserts at most one SFP per frame. Native cable placement is retained.");
        }
        catch (Exception ex)
        {
            legacyHarmony.UnpatchSelf();
            MelonLogger.Error("RackAutoCable fix was not activated: " + ex.Message);
        }
    }

    static Catalog CurrentCatalog()
    {
        if (catalog != null) return catalog;
        var result = new Catalog();
        var manager = MainGameManager.instance ?? throw new InvalidOperationException("The game item catalog is unavailable.");
        // The original SfpPrice does this scene-wide search separately for every
        // prefab ID, including empty IDs in sparse modded prefab arrays.
        var items = Resources.FindObjectsOfTypeAll<ShopItemSO>();
        foreach (var item in items)
        {
            if (item == null) continue;
            var kind = (int)item.itemType;
            if (kind == 8) Lowest(result.ModulePrices, item.itemID, item.price);
            else if (kind == 9)
            {
                var prefab = manager.GetSfpBoxPrefab(item.itemID);
                var box = prefab != null ? prefab.GetComponent<SFPBox>() : null;
                if (box != null)
                {
                    var count = box.sfpPositions?.Length ?? 0;
                    Lowest(result.ModulePrices, box.sfpBoxType, count > 0 ? (float)item.price / count : item.price);
                }
            }
            else if (kind == 6)
            {
                var prefab = manager.GetCableSpinnerPrefab(item.itemID);
                var reel = prefab != null ? prefab.GetComponent<CableSpinner>() : null;
                if (reel != null && reel.cableLenght > 0) Lowest(result.CablePrices, reel.cableType, item.price / reel.cableLenght);
            }
        }
        foreach (var entry in result.ModulePrices.OrderBy(e => e.Key))
        {
            // Match the native selectable prefab array, without probing its holes.
            if (entry.Key < 0 || entry.Key >= (manager.sfpPrefabs?.Length ?? 0)) continue;
            var prefab = manager.GetSfpPrefab(entry.Key);
            var module = prefab != null ? prefab.GetComponent<SFPModule>() : null;
            if (module != null) result.Choices.Add(new(entry.Key, module.speed, entry.Value));
        }
        catalog = result;
        return result;
    }

    static void Lowest(Dictionary<int, float> values, int id, float price)
    {
        if (price >= 0 && (!values.TryGetValue(id, out var old) || price < old)) values[id] = price;
    }

    static bool BeforeSfpPrice(int type, Dictionary<int, float> cache, ref float __result)
    {
        if (!preparing) return true;
        __result = CurrentCatalog().ModulePrices.GetValueOrDefault(type, -1);cache[type] = __result;return false;
    }
    static bool BeforeCablePrice(int cableType, Dictionary<int, float> cache, ref float __result)
    {
        if (!preparing) return true;
        __result = CurrentCatalog().CablePrices.GetValueOrDefault(cableType, -1);cache[cableType] = __result;return false;
    }
    static bool BeforePickSfp(object __instance, int supported, float wantedSpeed, Dictionary<int, float> prices, ref int __result)
    {
        if (!preparing) return true;
        var current = CurrentCatalog();
        foreach (var entry in current.ModulePrices) prices[entry.Key] = entry.Value;
        __result = SfpSelection.Pick(current.Choices, supported, wantedSpeed, ((MelonPreferences_Entry<bool>)cheapest.GetValue(__instance)!).Value);
        return false;
    }

    void Patch(string name, string? prefix, string? postfix)
    {
        var method = AccessTools.Method(target, name) ?? throw new MissingMethodException(target.FullName, name);
        HarmonyMethod? Hook(string? hook) => hook == null ? null : new HarmonyMethod(AccessTools.Method(typeof(Mod), hook));
        legacyHarmony!.Patch(method, Hook(prefix), Hook(postfix), finalizer: Hook(name == "Prepare" ? nameof(FinalizePrepare) : name == "Commit" ? nameof(FinalizeCommit) : null));
    }

    static bool BeforeStep(object __instance, out long __state)
    {
        __state = Stopwatch.GetTimestamp();
        var pm = PlayerManager.instance;
        if (pm == null || pm.playerClass == null || CablePositions.instance == null) return true;
        if (pm.isGamePaused || !pm.enabledPlayerMovement) return false;
        try
        {
            var current = queue.GetValue(__instance);
            if (current == null) return true;
            var run = runs.GetValue(__instance, _ => new Run());
            if (!ReferenceEquals(run.Identity, current))
            {
                run.Identity = current; run.Modules.Clear(); run.LargestStep = 0;
                run.Insert = (Action<CableLink, int, Player>)insert.CreateDelegate(typeof(Action<CableLink, int, Player>), __instance);
                if (!(bool)sfpsDone.GetValue(__instance)!)
                    foreach (var job in (IEnumerable)current)
                    {
                        void Add(FieldInfo port, FieldInfo type)
                        {
                            var moduleType = (int)type.GetValue(job)!;
                            if (moduleType >= 0 && port.GetValue(job) is CableLink link) run.Modules.Add((link, moduleType));
                        }
                        Add(portA, sfpA); Add(portB, sfpB);
                    }
                run.Planned = run.Modules.Count;
                MelonLogger.Msg($"RackAutoCable queued {run.Planned} SFP insertions across separate frames.");
            }
            if ((bool)sfpsDone.GetValue(__instance)!) return true;
            run.Modules.RunOne(module =>
            {
                var at = Stopwatch.GetTimestamp();
                MelonLogger.Msg($"Inserting SFP {run.Planned - run.Modules.Count}/{run.Planned}, type {module.Type}.");
                run.Insert(module.Port, module.Type, pm.playerClass);
                var ms = Elapsed(at);run.LargestStep = Math.Max(run.LargestStep, ms);
                if (ms > 8) MelonLogger.Warning($"SFP native insertion took {ms:0.0} ms.");
            });
            if (run.Modules.Count == 0)
            {
                sfpsDone.SetValue(__instance, true);
                MelonLogger.Msg($"SFP preparation completed; {run.Planned} planned module(s), largest insertion {run.LargestStep:0.0} ms. Starting cable placement next frame.");
            }
            return false;
        }
        catch (Exception ex)
        {
            queue.SetValue(__instance, null);
            runs.Remove(__instance);
            MelonLogger.Error("Stopped RackAutoCable after an SFP preparation error: " + ex);
            return false;
        }
    }

    static double Elapsed(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
    static bool DisableLegacy() => false;
    static void BeforeTimed(out long __state) => __state = Stopwatch.GetTimestamp();
    static void BeforePrepare(out long __state) { __state = Stopwatch.GetTimestamp();preparing = true;catalog = null; }
    static void AfterPrepare(bool __result, long __state) { preparing = false;catalog = null;MelonLogger.Msg($"RackAutoCable planning: {Elapsed(__state):0.0} ms; hold started: {__result}."); }
    static void AfterStep(long __state) { var ms = Elapsed(__state); if (ms > 12) MelonLogger.Warning($"RackAutoCable frame step: {ms:0.0} ms."); }
    static void AfterUpdate(long __state) { var ms = Elapsed(__state); if (ms > 20) MelonLogger.Warning($"RackAutoCable total update: {ms:0.0} ms."); }
    static void BeforeCommit() { committing = true; MelonLogger.Msg("RackAutoCable hold completed; committing the prepared plan."); }
    static void AfterCommit() => committing = false;
    static Exception? FinalizePrepare(Exception? __exception) { preparing = false;catalog = null;return __exception; }
    static Exception? FinalizeCommit(Exception? __exception) { committing = false;return __exception; }
    static void BeforeCancel(object __instance)
    {
        if (!committing && (bool)holding.GetValue(__instance)!) MelonLogger.Msg("RackAutoCable hold cancelled before commit (key released, aim changed or game paused).");
    }
    void StopPlanner(){try{Wiring.WiringService.Stop();}finally{plannerHooks?.UnpatchSelf();}}
    public override void OnUpdate() => plannerSafety.Run(Wiring.WiringService.Tick, StopPlanner);
    public override void OnGUI() => plannerSafety.Run(Wiring.WiringService.Gui, StopPlanner);
    public override void OnDeinitializeMelon() { StopPlanner();legacyHarmony?.UnpatchSelf(); }
    public override void OnSceneWasUnloaded(int buildIndex, string sceneName) { runs = new();catalog = null;preparing = committing = false;plannerSafety.Run(() => { Wiring.WiringService.Reset(); Wiring.WiringObserved.Cables.Clear(); }, StopPlanner); }
}
