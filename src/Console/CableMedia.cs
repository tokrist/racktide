using System.Text.Json;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;

namespace RackPilot;

public static partial class GameBridge
{
    public static class CableMedia
    {
        public sealed record Entry(string Medium, string Source);
        static Dictionary<string, Entry> known = new();
        static readonly Dictionary<int, string> pending = new();
        static bool dirty;
        static string FilePath => Path.Combine(DataDirectory, "cable-media.json");
        public static void ResetPending() => pending.Clear();
        static string Key(LinkRow link) => Domain.CableIdentity(link.Id, link.Source, link.SourcePort, link.Target, link.TargetPort);
        public static void Install(HarmonyLib.Harmony harmony)
        {
            if (File.Exists(FilePath))
            {
                try { known = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath), Mod.Json) ?? new(); }
                catch (Exception ex) { MelonLogger.Warning("Cable media history: " + ex.Message); }
            }
            harmony.Patch(AccessTools.Method(typeof(CablePositions), "GenerateFinalPath"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(CableMedia), nameof(BeforeFinalize))),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(CableMedia), nameof(AfterFinalize))));
            harmony.Patch(AccessTools.Method(typeof(CablePositions), "RemovePosition"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(CableMedia), nameof(Removed))));
            harmony.Patch(AccessTools.Method(typeof(CablePositions), "AssignNewPosition"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(CableMedia), nameof(PositionAssigned))));
        }
        static void PositionAssigned(bool __3) { if (__3) InventoryCache.Invalidate(); }
        static void BeforeFinalize(out string? __state)
        {
            __state = null;
            try
            {
                var system = WaypointInitializationSystem.Instance; var player = PlayerManager.instance;
                if (system == null || system.isLoading || !system.HasCompletedPostLoadEvaluation || LoadGuard.Waiting || player == null || (int)player.objectInHand != 6) return;
                var held = player.objectInHandGO;
                var reel = held != null && held.Length > 0 && held[0] != null ? held[0].GetComponent<CableSpinner>() : null;
                if (reel != null) __state = Domain.CableMedium(reel.cableType);
            }
            catch (Exception ex) { MelonLogger.Warning("Cable type capture: " + ex.Message); }
        }
        static void AfterFinalize(int __0, string? __state)
        {
            if (__state != null) pending[__0] = __state;
            InventoryCache.Invalidate();
        }
        static void Removed(int __0)
        {
            var system = WaypointInitializationSystem.Instance;
            if (system == null || system.isLoading || !system.HasCompletedPostLoadEvaluation || LoadGuard.Waiting) return;
            pending.Remove(__0);
            foreach (var key in known.Keys.Where(k => k.StartsWith(__0 + "|", StringComparison.Ordinal)).ToArray()) { known.Remove(key); dirty = true; }
            InventoryCache.Invalidate();
        }
        public static LinkRow Resolve(LinkRow link)
        {
            var key = Key(link);
            if (pending.Remove(link.Id, out var fromReel)) { known[key] = new(fromReel, "reel"); dirty = true; }
            // Actual reel types and explicit records take precedence over endpoint-based inference.
            if (known.TryGetValue(key, out var record) && record.Source is "user" or "reel") return link with { Media = record.Medium, MediaSource = record.Source };
            if (link.Media != "Unknown")
            {
                var entry = new Entry(link.Media, "game");
                if (!known.TryGetValue(key, out var old) || old != entry) { known[key] = entry; dirty = true; }
                return link;
            }
            return known.TryGetValue(key, out record) ? link with { Media = record.Medium, MediaSource = record.Source } : link with { MediaSource = "missing" };
        }
        public static void Flush()
        {
            if (!dirty) return;
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(known, Mod.Json)); File.Move(temp, FilePath, true); dirty = false;
        }
        public static void Set(LinkRow link, string medium)
        {
            var key = Key(link); known.TryGetValue(key, out var old);
            try
            {
                if (medium == "automatic") known.Remove(key); else known[key] = new(medium, "user");
                dirty = true; Flush(); InventoryCache.Invalidate();
            }
            catch { if (old == null) known.Remove(key); else known[key] = old; throw; }
        }
    }
    static object CableMediaPreview(JsonElement body)
    {
        RequireWrite(); var state = (State)Snapshot(); var id = Number(body, "cableId");
        var link = state.Links.FirstOrDefault(l => l.Id == id) ?? throw new ArgumentException("The cable no longer exists.");
        var medium = Text(body, "medium");
        if (medium is not ("UTP" or "Fibre" or "QFibre" or "FC" or "automatic")) throw new ArgumentException("Select UTP, Fibre, QFibre, FC, or automatic detection.");
        return Remember(state.Stamp, new { type = "rule", title = "Record cable type", device = "Cable #" + id,
            before = new { link.Id, link.Media, link.MediaSource }, after = new { medium, note = "RackPilot record only; the physical cable and game rules are unchanged." } }, () => CableMedia.Set(link, medium));
    }
}
