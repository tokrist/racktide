using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using NativeRouters = Il2CppSystem.Collections.Generic.IEnumerable<Il2Cpp.Router>;

namespace RackPilot;

internal static class RouterWrites
{
    static NativeRouters? active;
    static int ownerThread;
    static bool installed;

    public static void Install(HarmonyLib.Harmony harmony)
    {
        var method = typeof(NetworkMap).GetMethod(nameof(NetworkMap.GetAllRouters), BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMethodException("The native router enumeration API is unavailable.");
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(RouterWrites), nameof(Enumerate)));
        installed = true;
    }
    public static void Stop() { installed = false; active = null; ownerThread = 0; }
    static bool Enumerate(ref NativeRouters __result)
    {
        if (active == null || ownerThread != Environment.CurrentManagedThreadId) return true;
        __result = active; return false;
    }
    static long Identity(Router router) => router.Pointer.ToInt64();
    static List<Router> Routers()
    {
        var map = NetworkMap.instance ?? throw new InvalidOperationException("The network is not loaded.");
        var result = new List<Router>();
        var iterator = map.GetAllRouters().GetEnumerator();
        var cursor = iterator.Cast<Il2CppSystem.Collections.IEnumerator>();
        try { while (cursor.MoveNext()) { var router = iterator.Current; if (router != null) result.Add(router); } }
        finally { iterator.Cast<Il2CppSystem.IDisposable>().Dispose(); }
        return result;
    }
    static RouterTransactions.State Capture(Router router)
    {
        if (router == null || router.ownedSubnets == null || router.routes == null)
            throw new InvalidOperationException("Router configuration is unavailable. No changes applied.");
        var subnets = new List<RouterTransactions.Subnet>(); var routes = new List<RouterTransactions.Route>();
        foreach (var s in router.ownedSubnets)
        { if (s == null) throw new InvalidOperationException("Router contains a missing subnet."); subnets.Add(new(s.vlanId, s.subnetCidr)); }
        foreach (var r in router.routes)
        { if (r == null) throw new InvalidOperationException("Router contains a missing translation."); routes.Add(new(r.routeId, r.sourceVlanId, r.sourceIp, r.targetVlanId, r.targetIp)); }
        return new(router.asn, router.nextRouteId, subnets.ToArray(), routes.ToArray());
    }
    static void Restore(Router router, RouterTransactions.State state)
    {
        var subnets = new Il2CppSystem.Collections.Generic.List<Router.OwnedSubnet>();
        foreach (var s in state.Subnets) subnets.Add(new() { vlanId = s.Vlan, subnetCidr = s.Cidr });
        var routes = new Il2CppSystem.Collections.Generic.List<Router.RouteEntry>();
        foreach (var r in state.Routes) routes.Add(new() { routeId = r.Id, sourceVlanId = r.SourceVlan, sourceIp = r.SourceIp, targetVlanId = r.TargetVlan, targetIp = r.TargetIp });
        router.ApplyConfigSnapshot(state.Asn, subnets, routes, state.NextId);
    }
    static IDisposable Enter(IReadOnlyList<Router> routers)
    {
        if (!installed || active != null) throw new InvalidOperationException("Safe ASN translation writes are unavailable for this session.");
        var list = new Il2CppSystem.Collections.Generic.List<Router>();
        foreach (var router in routers) list.Add(router);
        active = list.Cast<NativeRouters>(); ownerThread = Environment.CurrentManagedThreadId;
        return new Scope();
    }
    sealed class Scope : IDisposable
    { public void Dispose() { active = null; ownerThread = 0; } }

    public sealed class Reviewed
    {
        readonly RouterTransactions.Prepared<Router> plan;
        readonly RouterTransactions.Edit edit;
        public object Summary { get; }
        internal Reviewed(RouterTransactions.Prepared<Router> plan, RouterTransactions.Edit edit)
        {
            this.plan = plan; this.edit = edit;
            Summary = new { asn = plan.Asn, routers = plan.Members.Select(m => m.Node.switchId).ToArray(),
                message = "One change per unique router. Matching translations are removed from ASN peers by the game." };
        }
        public void Apply(Router target)
        {
            if (!installed) throw new InvalidOperationException("Safe ASN translation writes are unavailable for this session.");
            plan.Apply(Routers(), target, Identity, r => r.asn, Capture, Enter, router =>
            {
                if (edit.Operation is "router.route.edit" or "router.route.delete") router.RemoveRoute(edit.RouteId);
                if (edit.Operation is "router.route.add" or "router.route.edit")
                {
                    var value = edit.Value!;
                    router.AddRoute(value.SourceVlan, value.SourceIp, value.TargetVlan, value.TargetIp);
                }
            }, Restore, () => WaypointInitializationSystem.Instance.RequestRouteEvaluation());
        }
    }
    public static Reviewed Review(Router router, string operation, int routeId, GameBridge.RouteRow? route)
    {
        if (!installed) throw new InvalidOperationException("Safe ASN translation writes are unavailable for this session.");
        var value = route == null ? null : new RouterTransactions.Route(-1, route.SourceVlan,
            string.IsNullOrEmpty(route.SourceIp) ? null : route.SourceIp, route.TargetVlan,
            string.IsNullOrEmpty(route.TargetIp) ? null : route.TargetIp);
        var edit = new RouterTransactions.Edit(operation, routeId, value);
        return new(RouterTransactions.Review(Routers(), router, Identity, r => r.asn, Capture, edit), edit);
    }
}
