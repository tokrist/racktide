using System.Diagnostics;
using System.Text.Json;
using System.Collections.Concurrent;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace RackPilot;

public static partial class GameBridge
{
    static string captureStage = "idle";
    public static class InventoryCache
    {
        sealed record ItemRef(int Index, UsableObject Item, Server? Server, NetworkSwitch? Switch, SanDevice? San, bool Mounted);
        sealed record RackRef(Rack Item, RackRow Row);
        sealed record CustomerRef(CustomerBase Item, string Signature);
        sealed record PortRef(NetworkSwitch Item, PortRow Row);
        sealed record NetworkRef(NetworkSwitch Item, string Signature);
        sealed record Capture(State State, ItemRef[] Items, RackRef[] Racks, CustomerRef[] Customers, PortRef[] Ports, NetworkRef[] Networks, string AccessStamp = "");
        sealed record Slice(long At, double Ms, string Stage);
        static State Empty() => new(false, "", "", new(), new(), new(), new(), new(), new(), new());
        static State current = Empty();
        sealed record Encoded(long Version, byte[] Bytes);
        static Encoded json = new(0, JsonSerializer.SerializeToUtf8Bytes(current, Mod.Json));
        static long generation, apiReads, captures, liveCycles, revision, buildRevision, captureSlices, cancelledCaptures;
        static double lastFullMs, maxFullMs, lastSliceMs, maxSliceMs, lastCaptureSliceMs, maxCaptureSliceMs, buildWorkMs;
        static readonly ConcurrentQueue<Slice> recentSlices = new();
        static bool dirty = true;
        static IntPtr world;
        static int deviceCount, cableCount, vlanCount;
        static long nextCycle, nextCapture;
        static string accessStamp = "";
        static ItemRef[] items = Array.Empty<ItemRef>();
        static RackRef[] racks = Array.Empty<RackRef>();
        static CustomerRef[] customers = Array.Empty<CustomerRef>();
        static PortRef[] ports = Array.Empty<PortRef>();
        static NetworkRef[] networks = Array.Empty<NetworkRef>();
        static Dictionary<string, Server> servers = new();
        static List<DeviceRow>? rows;
        static List<LinkRow>? links;
        static int itemIndex, linkIndex, rackIndex, customerIndex, portIndex, networkIndex;
        static IEnumerator<int>? build;
        static Capture? prepared;
        static Task<Capture>? stamped;
        public static bool Stable => current.Ready && !dirty && build == null && stamped == null;
        public static long Revision => revision;
        public static long PublishedVersion => Volatile.Read(ref json).Version;
        public static byte[] ReadJson() { Interlocked.Increment(ref apiReads); return Volatile.Read(ref json).Bytes; }
        public static object Performance() => new { snapshotRequests = Interlocked.Read(ref apiReads), fullCaptures = captures,
            liveCycles, lastFullCaptureMs = Math.Round(lastFullMs, 3), maxFullCaptureMs = Math.Round(maxFullMs, 3),
            lastLiveSliceMs = Math.Round(lastSliceMs, 3), maxLiveSliceMs = Math.Round(maxSliceMs, 3),
            captureSlices, lastCaptureSliceMs = Math.Round(lastCaptureSliceMs, 3), maxCaptureSliceMs = Math.Round(maxCaptureSliceMs, 3),
            captureBudgetMs = 1.0, captureInProgress = build != null || stamped != null, captureStage, cancelledCaptures,
            sceneSearches = InventoryRegistry.Searches, recentCaptureSlices = recentSlices.ToArray(),
            liveBudgetMs = 1.0, snapshotBytes = Volatile.Read(ref json).Bytes.Length, dirty, inventoryItems = items.Length, portPolicy = PortPolicy.Performance() };
        static void Publish(State state)
        {
            current = state;
            var version = Interlocked.Increment(ref generation);
            _ = Task.Run(() => {
                try
                {
                    var encoded = new Encoded(version, JsonSerializer.SerializeToUtf8Bytes(state, Mod.Json));
                    // Report only a fully encoded version to polling clients. An older
                    // background encoder must never overwrite a newer snapshot.
                    while (Interlocked.Read(ref generation) == version)
                    {
                        var previous = Volatile.Read(ref json);
                        if (previous.Version >= version || Interlocked.CompareExchange(ref json, encoded, previous) == previous) break;
                    }
                }
                catch (Exception ex) { MelonLogger.Warning("Snapshot encoding: " + ex.Message); }
            });
        }
        public static void Invalidate() { dirty = true; revision++; nextCapture = Environment.TickCount64 + 350; }
        public static void PublishPower(string id, bool on, bool broken = false)
        {
            Invalidate();
            var status = broken ? "broken" : on ? "on" : "off";
            if (!current.Ready || !current.Devices.Any(d => d.Id == id && d.Status != status)) return;
            var devices = current.Devices.Select(d => { if (d.Id != id) return d;var copy = d.Copy();copy.Status = status;return copy; }).ToList();
            Publish(current with { Devices = devices, CapturedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Stamp = Guard.Hash(new { current.Stamp, id, on, revision }) });
        }
        static void CancelBuild()
        {
            if (build != null || stamped != null) cancelledCaptures++;
            build?.Dispose(); build = null; prepared = null; stamped = null; rows = null; links = null;
        }
        public static void ResetForLoad()
        {
            CancelBuild(); InventoryRegistry.Reset(); world = IntPtr.Zero; accessStamp = ""; Invalidate();
        }
        static void ColorChanged(UsableObject __instance) { if (__instance != null) Colors.Remove(__instance.GetInstanceID()); Invalidate(); }
        static void ServerPowerChanged(Server __instance) { if (__instance != null && Placed(__instance)) PublishPower(__instance.ServerID, __instance.isOn, __instance.isBroken); }
        static void NetworkPowerChanged(NetworkSwitch __instance) { if (__instance != null && Placed(__instance)) PublishPower(__instance.switchId, __instance.isOn, __instance.isBroken); }
        static void SanPowerChanged(SanDevice __instance) { if (__instance != null && Placed(__instance)) PublishPower("object:" + __instance.GetInstanceID(), __instance.isOn); }
        static double SanLoadGbps(int cableId) { try { return Math.Round(SanNetwork.GetCableLoadGbit(cableId), 6); } catch { return 0; } }
        public static void InstallRackEvents(HarmonyLib.Harmony harmony)
        {
            InventoryRegistry.Install(harmony);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Server), "PowerButton"), postfix: new HarmonyMethod(AccessTools.Method(typeof(InventoryCache), nameof(ServerPowerChanged))));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NetworkSwitch), "PowerButton"), postfix: new HarmonyMethod(AccessTools.Method(typeof(InventoryCache), nameof(NetworkPowerChanged))));
            var sanPower = AccessTools.DeclaredMethod(typeof(SanDevice), "PowerButton");
            if (sanPower != null) harmony.Patch(sanPower, postfix: new HarmonyMethod(AccessTools.Method(typeof(InventoryCache), nameof(SanPowerChanged))));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(UsableObject), "ApplyCustomColorFromSaveValue"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(InventoryCache), nameof(ColorChanged))));
        }
        public static IEnumerable<PortPolicy.Access> AutomaticAccess()
        {
            foreach (var p in ports)
            {
                var row = p.Row;
                if (row.ExpectedVlan.HasValue && row.ServerId != null && row.Automatic && p.Item != null && servers.TryGetValue(row.ServerId, out var server) && server != null)
                {
                    var nativePorts = p.Item.cableLinkSwitchPorts;
                    var cable = nativePorts != null && row.Port < nativePorts.Length ? nativePorts[row.Port]?.cableIDsOnLink : null;
                    if (cable != row.CableId) { Invalidate(); yield break; }
                    yield return new(p.Item, row.Port, server, row.ExpectedVlan.Value);
                }
            }
        }
        static string CustomerSignature(CustomerBase cb)
        {
            var id = cb.customerID;
            if (id < 0 || cb.customerItem == null) return id.ToString();
            var parts = new List<string> { id.ToString(), cb.customerItem.customerName };
            if (cb.subnetsPerApp != null) foreach (var p in cb.subnetsPerApp)
                parts.Add(p.Key + ":" + p.Value + ":" + (cb.vlanIdsPerApp != null && cb.vlanIdsPerApp.ContainsKey(p.Key) ? cb.vlanIdsPerApp[p.Key] : -1));
            if (cb.cableLinks != null) foreach (var link in cb.cableLinks)
                parts.Add(link == null ? "empty" : link.switchID + ":" + link.cableIDsOnLink + ":" + link.connectionSpeed + ":" + link.sfpTypeInserted);
            return string.Join("|", parts);
        }

        static string NetworkSignature(NetworkSwitch sw)
        {
            var rt = sw.TryCast<Router>(); var fw = sw.TryCast<Firewall>();
            var parts = new List<object>();
            if (rt != null)
            {
                parts.Add(rt.asn);
                if (rt.ownedSubnets != null) foreach (var x in rt.ownedSubnets) if (x != null) parts.Add(new SubnetRow(x.vlanId, x.subnetCidr));
                if (rt.routes != null) foreach (var x in rt.routes) if (x != null) parts.Add(new RouteRow(x.routeId, x.sourceVlanId, x.sourceIp ?? "", x.targetVlanId, x.targetIp ?? ""));
            }
            if (fw != null)
            {
                parts.Add(fw.clusterIP ?? "");
                if (fw.filterRules != null) for (var i = 0; i < fw.filterRules.Count; i++)
                { var x = fw.filterRules[i]; if (x != null) parts.Add(new RuleRow(i, x.portIndex, x.sourceIpCidr ?? "", x.destIpCidr ?? "", x.networkPort, x.protocol.ToString(), x.bidirectional, x.allow)); }
            }
            return Guard.Hash(parts);
        }


        static IEnumerable<int> BuildSteps(Action<Capture> completed)
        {
            State? state = null;
            foreach (var step in CaptureSnapshotSteps(s => state = s)) yield return step;
            if (state == null) throw new InvalidOperationException("Inventory capture did not complete.");
            if (!state.Ready) { completed(new(state, Array.Empty<ItemRef>(), Array.Empty<RackRef>(), Array.Empty<CustomerRef>(), Array.Empty<PortRef>(), Array.Empty<NetworkRef>())); yield break; }
            captureStage = "native references";
            var byHandle = state.Devices.Select((d, i) => (d, i)).Where(x => x.d.Handle != 0).ToDictionary(x => x.d.Handle);
            var itemRefs = new List<ItemRef>(); var switches = new Dictionary<string, NetworkSwitch>(); var networkRefs = new List<NetworkRef>();
            foreach (var native in InventoryRegistry.Items)
            {
                var item = native.Native;
                if (item != null && byHandle.TryGetValue(item.GetInstanceID(), out var row))
                {
                    itemRefs.Add(new(row.i, item, native.Server, native.Switch, native.San, item.currentRackPosition != null));
                    if (native.Switch != null)
                    {
                        switches[row.d.Id] = native.Switch;
                        if (row.d.Kind is "router" or "firewall") networkRefs.Add(new(native.Switch, NetworkSignature(native.Switch)));
                    }
                }
                yield return 0;
            }
            var byRack = state.Racks.ToDictionary(r => r.Id); var rackRefs = new List<RackRef>();
            foreach (var rack in InventoryRegistry.Racks) { if (rack != null && byRack.TryGetValue(rack.GetInstanceID(), out var row)) rackRefs.Add(new(rack, row)); yield return 0; }
            var customerRefs = new List<CustomerRef>();
            foreach (var cb in InventoryRegistry.Customers) { if (cb != null && Placed(cb)) customerRefs.Add(new(cb, CustomerSignature(cb))); yield return 0; }
            var portRefs = new List<PortRef>();
            foreach (var port in state.Ports) { if (switches.TryGetValue(port.DeviceId, out var sw)) portRefs.Add(new(sw, port)); yield return 0; }
            completed(new(state, itemRefs.ToArray(), rackRefs.ToArray(), customerRefs.ToArray(), portRefs.ToArray(), networkRefs.ToArray()));
        }
        static Capture Stamp(Capture capture) => capture with { State = capture.State with { Stamp = ConfigurationStamp(capture.State) }, AccessStamp = AccessPolicyStamp(capture.State) };
        static void Complete(Capture capture, double workMs)
        {
            if (current.Stamp != capture.State.Stamp) revision++;
            items = capture.Items; racks = capture.Racks; customers = capture.Customers; ports = capture.Ports; networks = capture.Networks;
            servers = items.Where(x => x.Server != null && x.Mounted).ToDictionary(x => capture.State.Devices[x.Index].Id, x => x.Server!);
            rows = null; links = null; dirty = false; nextCycle = Environment.TickCount64 + 750;
            if (capture.AccessStamp != accessStamp) { accessStamp = capture.AccessStamp; PortPolicy.RequestCheck(); }
            lastFullMs = workMs; maxFullMs = Math.Max(maxFullMs, workMs); captures++; captureStage = "idle";
            Publish(capture.State);
        }
        public static State CaptureNow()
        {
            CancelBuild(); var timer = Stopwatch.StartNew(); Capture? capture = null;
            using (var steps = BuildSteps(c => capture = c).GetEnumerator()) while (steps.MoveNext()) { }
            if (capture == null) throw new InvalidOperationException("Inventory capture did not complete.");
            Complete(Stamp(capture), timer.Elapsed.TotalMilliseconds); return current;
        }
        static void TickCapture()
        {
            if ((build != null || stamped != null) && buildRevision != revision) CancelBuild();
            if (stamped != null)
            {
                if (!stamped.IsCompleted) return;
                var capture = stamped.GetAwaiter().GetResult(); stamped = null; Complete(capture, buildWorkMs); return;
            }
            if (build == null)
            {
                if (Environment.TickCount64 < nextCapture) return;
                buildRevision = revision; buildWorkMs = 0; prepared = null; build = BuildSteps(c => prepared = c).GetEnumerator();
            }
            var timer = Stopwatch.StartNew();
            var done = FrameBudget.Advance(build, () => timer.Elapsed.TotalMilliseconds);
            lastCaptureSliceMs = timer.Elapsed.TotalMilliseconds; buildWorkMs += lastCaptureSliceMs;
            maxCaptureSliceMs = Math.Max(maxCaptureSliceMs, lastCaptureSliceMs); captureSlices++;
            recentSlices.Enqueue(new(Environment.TickCount64, Math.Round(lastCaptureSliceMs, 3), captureStage));
            while (recentSlices.Count > 64) recentSlices.TryDequeue(out _);
            if (done)
            {
                build.Dispose(); build = null;
                if (prepared == null) throw new InvalidOperationException("Inventory capture did not complete.");
                var capture = prepared; prepared = null; captureStage = "configuration hash";
                stamped = Task.Run(() => Stamp(capture));
            }
        }
        public static void Tick()
        {
            try
            {
                var map = NetworkMap.instance; var system = WaypointInitializationSystem.Instance;
                if (LoadGuard.Waiting || map == null || system == null || system.isLoading || !system.HasCompletedPostLoadEvaluation)
                {
                    if (current.Ready || build != null || stamped != null) { CancelBuild(); Publish(Empty()); items = Array.Empty<ItemRef>(); dirty = true; }
                    return;
                }
                var pointer = map.Pointer; var deviceTotal = map.devices?.Count ?? 0; var cableTotal = map.cableConnections?.Count ?? 0; var vlanTotal = map.usedVlanIDs?.Count ?? 0;
                if (pointer != world || deviceTotal != deviceCount || cableTotal != cableCount || vlanTotal != vlanCount)
                {
                    if (pointer != world) { InventoryRegistry.Reset(); accessStamp = ""; }
                    world = pointer; deviceCount = deviceTotal; cableCount = cableTotal; vlanCount = vlanTotal; Invalidate();
                }
                if (!current.Ready || dirty || build != null || stamped != null) { TickCapture(); return; }
                if (Environment.TickCount64 >= nextCycle) TickLive();
            }
            catch (Exception ex) { CancelBuild(); dirty = true; revision++; nextCapture = Environment.TickCount64 + 2000; MelonLogger.Warning("Inventory update: " + ex); }
        }
        static void TickLive()
        {
                var map = NetworkMap.instance; var system = WaypointInitializationSystem.Instance;
                if (map == null || system == null) return;
                var timer = Stopwatch.StartNew();
                if (rows == null)
                {
                    rows = current.Devices.Select(d => d.Copy()).ToList(); links = current.Links.ToList();
                    itemIndex = linkIndex = rackIndex = customerIndex = portIndex = networkIndex = 0;
                }
                var steps = 0;
                while (steps++ < 32 && timer.Elapsed.TotalMilliseconds < 1.0)
                {
                    if (itemIndex < items.Length)
                    {
                        var entry = items[itemIndex++]; var item = entry.Item;
                        if (item == null) { Invalidate(); break; }
                        var row = rows[entry.Index]; var mounted = item.currentRackPosition != null;
                        if (mounted != entry.Mounted || item.rackPositionUID != row.SavedMountUid || Name(row.Id, item) != row.Name) { Invalidate(); break; }
                        if (mounted)
                        {
                            var p = item.transform.position;
                            if (Math.Abs(p.x - row.WorldX) > .003 || Math.Abs(p.y - row.WorldY) > .003 || Math.Abs(p.z - row.WorldZ) > .003) { Invalidate(); break; }
                        }
                        var server = entry.Server; var sw = entry.Switch;
                        if (server != null)
                        {
                            var ip = string.IsNullOrEmpty(server.IP) || server.IP == "0.0.0.0" ? "" : server.IP;
                            var status = server.isBroken ? "broken" : server.isOn ? "on" : "off";
                            if (ip != row.Ip || server.GetCustomerID() != row.CustomerId || server.appID != row.AppId || status != row.Status) { Invalidate(); break; }
                            row.RemainingSeconds = server.eolTime;
                            row.LifetimeStatus = Domain.Lifetime(row.RemainingSeconds, row.RatedSeconds, server.isBroken);
                        }
                        else if (sw != null)
                        {
                            var status = sw.isBroken ? "broken" : sw.isOn ? "on" : "off";
                            if (status != row.Status) { Invalidate(); break; }
                            row.RemainingSeconds = sw.eolTime;
                            row.LifetimeStatus = Domain.Lifetime(row.RemainingSeconds, row.RatedSeconds, sw.isBroken);
                        }
                        else if (entry.San != null)
                        {
                            var status = entry.San.isOn ? "on" : "off";
                            if (status != row.Status) { Invalidate(); break; }
                        }
                    }
                    else if (linkIndex < links!.Count)
                    {
                        var link = links[linkIndex++];
                        if (!link.Physical)
                        {
                            if (map.cableConnections == null || !map.cableConnections.ContainsKey(link.Id)) { Invalidate(); break; }
                            var ends = map.cableConnections[link.Id];
                            if (ends.Item1 != link.Source || ends.Item2 != link.Target) { Invalidate(); break; }
                        }
                        else if (CablePositions.instance?.rawLinkTransforms == null || !CablePositions.instance.rawLinkTransforms.ContainsKey(link.Id)) { Invalidate(); break; }
                        links[linkIndex - 1] = link with { CurrentGbps = system.cables != null && system.cables.ContainsKey(link.Id) ? Domain.Gbps(system.GetCableCurrentSpeed(link.Id)) : link.IsSan ? SanLoadGbps(link.Id) : 0 };
                    }
                    else if (portIndex < ports.Length)
                    {
                        var p = ports[portIndex++];
                        if (p.Item == null || p.Row.Port >= p.Item.PortCount) { Invalidate(); break; }
                        var policy = PortPolicy.Read(p.Item, p.Row.Port);
                        var cl = p.Item.cableLinkSwitchPorts != null && p.Row.Port < p.Item.cableLinkSwitchPorts.Length ? p.Item.cableLinkSwitchPorts[p.Row.Port] : null;
                        var cable = cl != null && cl.cableIDsOnLink > 0 ? (int?)cl.cableIDsOnLink : null;
                        if (policy.Mode != p.Row.Mode || !policy.Vlans.SequenceEqual(p.Row.Vlans) || cable != p.Row.CableId) { Invalidate(); break; }
                    }
                    else if (networkIndex < networks.Length)
                    {
                        var n = networks[networkIndex++];
                        if (n.Item == null || NetworkSignature(n.Item) != n.Signature) { Invalidate(); break; }
                    }
                    else if (rackIndex < racks.Length)
                    {
                        var r = racks[rackIndex++]; if (r.Item == null) { Invalidate(); break; }
                        var p = r.Item.transform.position;
                        if (RackName(r.Item) != r.Row.Name || Math.Abs(p.x - r.Row.X) > .003 || Math.Abs(p.z - r.Row.Z) > .003) { Invalidate(); break; }
                    }
                    else if (customerIndex < customers.Length)
                    {
                        var c = customers[customerIndex++];
                        if (c.Item == null || CustomerSignature(c.Item) != c.Signature) { Invalidate(); break; }
                    }
                    else
                    {
                        Publish(current with { Devices = rows, Links = links!, CapturedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                            Paused = MainGameManager.instance?.isGamePaused ?? false, ReadOnly = IsReadOnly,
                            ReadOnlyReason = IsReadOnly ? "Co-op session: read-only." : null, PolicyError = PortPolicy.LastError });
                        rows = null; links = null; liveCycles++; nextCycle = Environment.TickCount64 + 750;
                        break;
                    }
                }
                lastSliceMs = timer.Elapsed.TotalMilliseconds; maxSliceMs = Math.Max(maxSliceMs, lastSliceMs);
        }
    }
}
