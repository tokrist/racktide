using HarmonyLib;
using Il2Cpp;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace RackPilot;

public static partial class GameBridge
{
    // Scene searches happen once after loading. Movement and placement reuse these native references.
    static class InventoryRegistry
    {
        internal sealed record Item(UsableObject Native, Server? Server, NetworkSwitch? Switch, SanDevice? San);
        static readonly Dictionary<int, Item> items = new();
        static readonly Dictionary<int, Rack> racks = new();
        static readonly Dictionary<int, CustomerBase> customers = new();
        static bool seeded;
        static ComputerShop[] designerShops = Array.Empty<ComputerShop>();
        public static bool IsDesignerRack(Rack rack) => rack != null && rack.rackMount != null &&
            designerShops.Any(s => s != null && s.IsDesignerRoomMount(rack.rackMount));
        public static long Searches { get; private set; }
        public static Item[] Items => items.Values.ToArray();
        public static Rack[] Racks => racks.Values.ToArray();
        public static CustomerBase[] Customers => customers.Values.ToArray();

        public static void Reset() { seeded = false; designerShops = Array.Empty<ComputerShop>(); items.Clear(); racks.Clear(); customers.Clear(); Colors.Clear(); sanSkipLogged.Clear(); }
        static void TrackItem(UsableObject item)
        {
            if (item == null || !Placed(item)) return;
            var id = item.GetInstanceID();
            if (!items.ContainsKey(id)) items[id] = new(item, item.TryCast<Server>(), item.TryCast<NetworkSwitch>(), item.TryCast<SanDevice>());
        }
        public static IEnumerable<int> Seed()
        {
            if (seeded) yield break;
            Searches++; designerShops = UObj.FindObjectsOfType<ComputerShop>().Where(s=>s!=null&&s.rackMountInTheEditRoom!=null).ToArray(); yield return 0;
            Searches++; var nativeItems = UObj.FindObjectsOfType<UsableObject>(); yield return 0;
            foreach (var item in nativeItems) { TrackItem(item); yield return 0; }
            Searches++; var nativeRacks = UObj.FindObjectsOfType<Rack>(); yield return 0;
            foreach (var rack in nativeRacks) { if (rack != null && Placed(rack)) racks[rack.GetInstanceID()] = rack; yield return 0; }
            Searches++; var nativeCustomers = UObj.FindObjectsOfType<CustomerBase>(); yield return 0;
            foreach (var customer in nativeCustomers) { if (customer != null && Placed(customer)) customers[customer.GetInstanceID()] = customer; yield return 0; }
            seeded = true;
        }
        static void ItemChanged(UsableObject __instance) { TrackItem(__instance); InventoryCache.Invalidate(); }
        static void ItemRemoved(UsableObject __instance) { var id = __instance.GetInstanceID(); items.Remove(id); Colors.Remove(id); InventoryCache.Invalidate(); }
        static void RackChanged(Rack __instance) { if (__instance != null && Placed(__instance)) racks[__instance.GetInstanceID()] = __instance; InventoryCache.Invalidate(); }
        static void RackRemoved(Rack __instance) { racks.Remove(__instance.GetInstanceID()); InventoryCache.Invalidate(); }
        static void CustomerChanged(CustomerBase __instance) { if (__instance != null && Placed(__instance)) customers[__instance.GetInstanceID()] = __instance; InventoryCache.Invalidate(); }
        static void CustomerRemoved(CustomerBase __instance) { customers.Remove(__instance.GetInstanceID()); InventoryCache.Invalidate(); }
        public static void Install(HarmonyLib.Harmony harmony)
        {
            void Patch(Type type, string name, string handler, bool before = false)
            {
                var method = AccessTools.DeclaredMethod(type, name);
                if (method == null) return;
                var hook = new HarmonyMethod(AccessTools.Method(typeof(InventoryRegistry), handler));
                harmony.Patch(method, prefix: before ? hook : null, postfix: before ? null : hook);
            }
            foreach (var type in new[] { typeof(UsableObject), typeof(Server), typeof(NetworkSwitch), typeof(PatchPanel), typeof(SanDevice), typeof(StorageBox), typeof(StorageSwitch) })
            {
                Patch(type, "Awake", nameof(ItemChanged)); Patch(type, "OnDestroy", nameof(ItemRemoved), true);
            }
            Patch(typeof(Server), "ServerInsertedInRack", nameof(ItemChanged));
            Patch(typeof(NetworkSwitch), "SwitchInsertedInRack", nameof(ItemChanged));
            Patch(typeof(PatchPanel), "InsertedInRack", nameof(ItemChanged));
            Patch(typeof(SanDevice), "InsertedInRack", nameof(ItemChanged));
            Patch(typeof(StorageSwitch), "InsertedInRack", nameof(ItemChanged));
            Patch(typeof(Rack), "Awake", nameof(RackChanged)); Patch(typeof(Rack), "OnDestroy", nameof(RackRemoved), true);
            Patch(typeof(CustomerBase), "Awake", nameof(CustomerChanged)); Patch(typeof(CustomerBase), "OnDestroy", nameof(CustomerRemoved), true);
        }
    }
}
