using System.Security.Cryptography;
using System.Text.Json;
using Il2Cpp;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace RackPilot;

public static partial class GameBridge
{
    public static string DataDirectory = "";
    static readonly Dictionary<string, Pending> Plans = new();
    sealed record Pending(DateTime Expires, string Stamp, Action Run, object Summary);
    static readonly string[] Families = { "System X", "RISC", "Mainframe", "GPU" };

    public sealed class DeviceRow
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public int Handle { get; set; }
        public int? RackId { get; set; }
        public int Slot { get; set; } = -1;
        public int Height { get; set; }
        public int Row { get; set; }
        public int U { get; set; }
        public string Ip { get; set; } = "";
        public int CustomerId { get; set; } = -1;
        public int ServerType { get; set; } = -1;
        public int AppId { get; set; } = -1;
        public string Status { get; set; } = "unknown";
        public string Model { get; set; } = "";
        public string Color { get; set; } = "#d8dee5";
        public int RemainingSeconds { get; set; } = -1;
        public int RatedSeconds { get; set; }
        public string LifetimeStatus { get; set; } = "unknown";
        public int? Vlan { get; set; }
        public int SavedMountUid { get; set; }
        public string PlacementSource { get; set; } = "unmounted";
        public string? PlacementIssue { get; set; }
        public bool PlacementConflict { get; set; }
        public double WorldX { get; set; }
        public double WorldY { get; set; }
        public double WorldZ { get; set; }
        public List<string>? Details { get; set; }
        public SanBoxRow? San { get; set; }
        public DeviceRow Copy() => (DeviceRow)MemberwiseClone();
    }
    public sealed record SlotRow(int Index, int Uid, double Y, bool Used) { public double X { get; init; } public double Z { get; init; } }
    public sealed record RackRow(int Id, string Name, string Scene, double X, double Z, List<SlotRow> Slots);
    public sealed record ScopeRow(int AppId, int Vlan, string Cidr, int ServerType, int Capacity);
    public sealed record CustomerRow(int Id, string Name, List<ScopeRow> Scopes);
    public sealed record SubnetRow(int Vlan, string Cidr);
    public sealed record RouteRow(int Id, int SourceVlan, string SourceIp, int TargetVlan, string TargetIp);
    public sealed record RouterRow(string Id, string Name, int Asn, List<SubnetRow> Subnets, List<RouteRow> Routes);
    public sealed record RuleRow(int Index, int Port, string Source, string Destination, int NetworkPort, string Protocol, bool Bidirectional, bool Allow);
    public sealed record FirewallRow(string Id, string Name, string ClusterIp, List<RuleRow> Rules);
    public sealed record PortSocket(float X, float Y, float Z, string Kind);
    public sealed record PortRow(string DeviceId, int Port, List<int> DeniedVlans)
    {
        public PortSocket? Socket { get; init; }
        public string Mode { get; init; } = "deny";
        public int[] Vlans { get; init; } = Array.Empty<int>();
        public int DeniedCount { get; init; }
        public string Role { get; init; } = "unused";
        public int? CableId { get; init; }
        public string? PeerId { get; init; }
        public int? PeerPort { get; init; }
        public string? ServerId { get; init; }
        public int? ExpectedVlan { get; init; }
        public bool Automatic { get; init; }
        public string Media { get; init; } = "Unknown";
        public double SpeedGbps { get; init; }
    }
    public sealed record LinkRow(int Id, string Source, string Target, double Speed)
    {
        public bool Physical { get; init; }
        public int? SourcePort { get; init; }
        public int? TargetPort { get; init; }
        public string Media { get; init; } = "Unknown";
        public double SpeedGbps { get; init; }
        public double CurrentGbps { get; init; }
        public string Connector { get; init; } = "";
        public string MediaSource { get; init; } = "game";
        public double LengthMeters { get; init; }
        public int? LacpGroup { get; init; }
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsSan { get; init; }
    }
    public sealed record VlanRow(int Id, string Name);
    public sealed record State(bool Ready, string Stamp, string Scene, List<RackRow> Racks, List<DeviceRow> Devices,
        List<CustomerRow> Customers, List<RouterRow> Routers, List<FirewallRow> Firewalls, List<PortRow> Ports, List<LinkRow> Links)
    {
        public string Version { get; init; } = Mod.Version;
        public long CapturedAt { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public bool Paused { get; init; }
        public bool ReadOnly { get; init; }
        public string? ReadOnlyReason { get; init; }
        public List<VlanRow> Vlans { get; init; } = new();
        public bool AutoAccessVlan { get; init; } = true;
        public string? PolicyError { get; init; }
        public int ManagedAccessPorts { get; init; }
    }

    public static bool RackHasSanSwitch(int rackInstanceId)
    {
        foreach (var item in InventoryRegistry.Items)
            if (item.San != null && Placed(item.Native) && item.Native.TryCast<StorageSwitch>() != null && item.Native.currentRackPosition?.rack?.GetInstanceID() == rackInstanceId)
                return true;
        return false;
    }
    static bool Placed(Component component) => component != null && component.gameObject.scene.IsValid()
        && component.gameObject.scene.isLoaded;
    static string Name(string id, Component? fallback = null)
    {
        var interact = fallback?.TryCast<Interact>();
        if (!string.IsNullOrWhiteSpace(interact?.labelText)) return interact.labelText;
        var value = string.IsNullOrWhiteSpace(id) ? null : NetworkMap.instance?.GetDisplayName(id);
        return string.IsNullOrWhiteSpace(value) ? (fallback?.name ?? id).Replace("(Clone)", "").Trim() : value;
    }
    static string Family(int type) => type >= 0 && type < Families.Length ? Families[type] : $"Type {type}";
    static void RequireWorld()
    {
        if (NetworkMap.instance == null || WaypointInitializationSystem.Instance == null || WaypointInitializationSystem.Instance.isLoading || !WaypointInitializationSystem.Instance.HasCompletedPostLoadEvaluation)
            throw new InvalidOperationException("Load a saved game. RackPilot reconnects automatically.");
    }

    static string Text(JsonElement b, string key) => b.TryGetProperty(key, out var x) ? x.GetString()?.Trim() ?? "" : "";
    static int Number(JsonElement b, string key) => b.TryGetProperty(key, out var x) && x.TryGetInt32(out var n) ? n : throw new ArgumentException($"Missing number: {key}");
    static bool Boolean(JsonElement b, string key) => b.TryGetProperty(key, out var x) && x.ValueKind == JsonValueKind.True;
    static T Need<T>(T? value) where T : class => value ?? throw new InvalidOperationException("The device no longer exists. Wait for the next update.");
    static Server Server(string id) => Need(UObj.FindObjectsOfType<Server>().FirstOrDefault(s => s.ServerID == id));
    static Router Router(string id) => Need(UObj.FindObjectsOfType<Router>().FirstOrDefault(s => s.switchId == id));
    static Firewall Firewall(string id) => Need(UObj.FindObjectsOfType<Firewall>().FirstOrDefault(s => s.switchId == id));
    static CustomerBase Customer(int id) => Need(UObj.FindObjectsOfType<CustomerBase>().FirstOrDefault(s => s.customerID == id));

    sealed record Allocation(string ServerId, int CustomerId, string Ip, int AppId, int Vlan, bool Routed, string Subnet, List<object> Path, List<int> Ports, int Skipped);
    static Allocation FindAllocation(string serverId, int customerId, string requestedIp = "")
    {
        RequireWorld();
        var server = Server(serverId); var customer = Customer(customerId); var map = NetworkMap.instance;
        if (server.currentRackPosition == null) throw new InvalidOperationException("Place the server in a rack first.");
        var candidates = new HashSet<string>();
        if (customer.usableIpsPerApp != null)
            foreach (var pair in customer.usableIpsPerApp)
                if (customer.appIdToServerType != null && customer.appIdToServerType.ContainsKey(pair.Key) && customer.appIdToServerType[pair.Key] == server.serverType)
                    foreach (var ip in pair.Value) candidates.Add(ip);
        if (customer.routedSubnets != null)
            foreach (var pair in customer.routedSubnets)
                if (pair.Value?.Item2 != null) foreach (var ip in pair.Value.Item2) candidates.Add(ip);
        requestedIp = string.IsNullOrWhiteSpace(requestedIp) ? "" : Domain.CanonicalIp(requestedIp);
        var occupied = Domain.OccupiedAddresses(InventoryRegistry.Items.Select(x => x.Server).Where(s => s != null && Placed(s) && (requestedIp == "" || s.ServerID != serverId)).Select(s => s!.IP));
        if (requestedIp != "")
        {
            if (!candidates.Contains(requestedIp)) throw new InvalidOperationException("This address is not in an eligible customer subnet for this server.");
            if (occupied.Contains(Guard.Ip(requestedIp))) throw new InvalidOperationException("This IP address is already assigned to another server, including powered-off servers.");
            candidates = new HashSet<string> { requestedIp };
        }
        var paths = map.FindAllShortestPathsFromCustomer(customerId, server.ServerID);
        if (paths == null || paths.Count == 0) throw new InvalidOperationException("No physical path from the customer to the server. Check cables and powered devices.");
        var system = WaypointInitializationSystem.Instance;
        var lookup = system.cachedCablePairLookup;
        if (lookup == null || lookup.Count == 0 || system.cablePairLookupDirty)
            throw new InvalidOperationException("The game is recalculating the network. Try again in a few seconds.");
        var requiredPorts = new List<int>();
        var defaults = MainGameManager.defaultPortsPerServerType;
        if (defaults == null || server.serverType < 0 || server.serverType >= defaults.Length || defaults[server.serverType] == null)
            throw new InvalidOperationException("Application ports are unavailable for this hardware family. Allocation stopped.");
        foreach (var p in defaults[server.serverType]) requiredPorts.Add(p);
        if (requiredPorts.Count == 0) throw new InvalidOperationException("Application port list is empty; firewall checks cannot run.");
        var skipped = 0;
        var validIps = candidates.Select(ip => { try { return (Ip: ip, Value: (uint?)Guard.Ip(ip)); } catch { return (Ip: ip, Value: (uint?)null); } })
            .Where(x => x.Value.HasValue).OrderBy(x => x.Value).Select(x => x.Ip);
        foreach (var ip in validIps)
        {
            if (occupied.Contains(Guard.Ip(ip)) || !customer.IsIPPresent(ip) || customer.GetServerTypeForIP(ip) != server.serverType) { skipped++; continue; }
            var subnet = map.GetSubnetForIp(ip, customerId);
            if (string.IsNullOrEmpty(subnet) || !map.IsIpInsideSubnetExcludingReserved(ip, subnet, out var reserved) || reserved) { skipped++; continue; }
            // The native duplicate check displays a notification for reserved
            // gateway/network addresses. Filter those candidates before calling it.
            if (map.IsIpAddressDuplicate(ip, server)) { skipped++; continue; }
            var app = customer.GetAppIDForIP(ip);
            if (customer.vlanIdsPerApp == null || !customer.vlanIdsPerApp.ContainsKey(app)) { skipped++; continue; }
            var vlan = customer.vlanIdsPerApp[app];
            string source = "";
            if (customer.usableIpsPerApp != null && customer.usableIpsPerApp.ContainsKey(app) && customer.usableIpsPerApp[app].Length > 0) source = customer.usableIpsPerApp[app][0];
            if (string.IsNullOrEmpty(source)) { skipped++; continue; }
            var sourceSubnet = customer.subnetsPerApp != null && customer.subnetsPerApp.ContainsKey(app) ? customer.subnetsPerApp[app] : "";
            foreach (var path in paths)
            {
                if (!map.IsVlanAllowedOnRouteSegmented(path, vlan, ip, lookup)
                    && !map.IsVlanAllowedOnRouteSegmented(VlanCheckPath(path, serverId, ip, customerId), vlan, ip, lookup)) continue;
                var passes = true;
                foreach (var port in requiredPorts)
                    if (!map.IsTrafficAllowedOnRouteForPort(path, source, ip, port, Il2Cpp.Firewall.Protocol.Both, lookup, sourceSubnet)) { passes = false; break; }
                if (!passes) continue;
                var steps = new List<object>(); var currentVlan = vlan;
                foreach (var node in path)
                {
                    var sw = map.GetSwitchById(node);
                    var router = sw?.TryCast<Router>();
                    var before = currentVlan;
                    if (router != null) currentVlan = map.TryTranslateVlanAtRouter(router, currentVlan, ip);
                    var target = node == serverId ? server : null;
                    steps.Add(new { id = node, name = Name(node), incomingVlan = before, outgoingVlan = currentVlan,
                        status = target != null ? target.isBroken ? "broken" : target.isOn ? "on" : "off" : sw != null ? sw.isBroken ? "broken" : sw.isOn ? "on" : "off" : "unknown",
                        remainingSeconds = target != null ? target.eolTime : sw != null ? sw.eolTime : -1,
                        ratedSeconds = (int)Math.Round((target?.shopItemSO?.eol ?? sw?.shopItemSO?.eol ?? 0) * 3600), observedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
                }
                map.GetVlanForIp(ip, customerId, out var routed);
                return new(serverId, customerId, ip, app, vlan, routed, subnet, steps, requiredPorts, skipped);
            }
            skipped++;
        }
        throw new InvalidOperationException($"No usable address for {Family(server.serverType)}. Checked address availability, physical paths, VLAN translations and firewall rules. Candidates checked: {skipped}.");
    }

    public static object AllocatePreview(JsonElement body)
    {
        var requestedIp = Text(body, "ip");
        var allocation = FindAllocation(Text(body, "serverId"), Number(body, "customerId"), requestedIp);
        var before = (State)Snapshot();
        var summary = new { type = "allocation", title = "Assign customer and IP", allocation,
            before = new { Server(allocation.ServerId).IP, customerId = Server(allocation.ServerId).GetCustomerID() } };
        return Remember(before.Stamp, summary, () =>
        {
            var fresh = FindAllocation(allocation.ServerId, allocation.CustomerId, requestedIp);
            if (fresh.Ip != allocation.Ip) throw new InvalidOperationException("The first free address changed. Create a new preview.");
            var server = Server(allocation.ServerId); var oldIp = server.IP; var oldCustomer = server.GetCustomerID(); var oldApp = server.appID;
            Action? restorePorts = null;
            try
            {
                WriteNativeAssignment(server, allocation.CustomerId, allocation.Ip, allocation.AppId);
                restorePorts = PortPolicy.ApplyForServer(server);
                if (server.IP != allocation.Ip || server.GetCustomerID() != allocation.CustomerId || server.appID != allocation.AppId)
                    throw new InvalidOperationException("The game did not accept the assignment.");
            }
            catch { restorePorts?.Invoke(); WriteNativeAssignment(server, oldCustomer, oldIp, oldApp); throw; }
        });
    }

    static object Remember(string stamp, object summary, Action run)
    {
        foreach (var key in Plans.Where(x => x.Value.Expires < DateTime.UtcNow).Select(x => x.Key).ToArray()) Plans.Remove(key);
        if (Plans.Count > 64) throw new InvalidOperationException("Too many previews. Wait one minute.");
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        Plans[ticket] = new(DateTime.UtcNow.AddSeconds(60), stamp, run, summary);
        return new { ticket, expiresIn = 60, summary };
    }

    public static object Apply(JsonElement body)
    {
        RequireWrite();
        var ticket = Text(body, "ticket");
        if (!Plans.Remove(ticket, out var plan) || plan.Expires < DateTime.UtcNow) throw new InvalidOperationException("Preview expired. Create a new one.");
        var before = (State)Snapshot();
        if (before.Stamp != plan.Stamp) throw new InvalidOperationException("Game configuration changed. Review the change again.");
        var auditDir = Path.Combine(DataDirectory, "changes"); Directory.CreateDirectory(auditDir);
        var prefix = Path.Combine(auditDir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + ticket[..8]);
        File.WriteAllText(prefix + ".before.json", JsonSerializer.Serialize(new { utc = DateTime.UtcNow, plan.Summary, state = before }, Mod.Json));
        try
        {
            plan.Run();
            WaypointInitializationSystem.Instance.RequestRouteEvaluation();
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(prefix + ".error.json", JsonSerializer.Serialize(new { error = ex.Message, state = Snapshot() }, Mod.Json)); } catch { }
            throw;
        }
        string? auditWarning = null;
        try { File.WriteAllText(prefix + ".after.json", JsonSerializer.Serialize(new { utc = DateTime.UtcNow, state = Snapshot() }, Mod.Json)); }
        catch (Exception ex) { auditWarning = "The change was applied, but its final audit snapshot could not be written: " + ex.Message; }
        return new { ok = true, message = "Applied to the game. Save from the game menu to keep the change." + (auditWarning == null ? "" : " " + auditWarning), auditWarning };
    }

    public static object ChangePreview(JsonElement body)
    {
        RequireWorld();
        if (Text(body, "operation") == "cable.media") return CableMediaPreview(body);
        if (Text(body, "operation") == "port.policy") return PortPolicyPreview(body);
        if (Text(body, "operation") == "server.unassign") return UnassignPreview(body);
        var state = (State)Snapshot();
        var id = Text(body, "deviceId"); var operation = Text(body, "operation");
        Action apply; object? before = null; object? after = null; object? routerScope = null;
        if (operation.StartsWith("firewall."))
        {
            var fw = Firewall(id); var index = body.TryGetProperty("index", out var idx) ? idx.GetInt32() : -1;
            if (operation is not ("firewall.add" or "firewall.edit" or "firewall.delete")) throw new ArgumentException("Unknown firewall operation.");
            if (operation != "firewall.add")
            {
                if (index < 0 || fw.filterRules == null || index >= fw.filterRules.Count) throw new ArgumentException("Invalid rule index.");
                before = state.Firewalls.First(x => x.Id == id).Rules.First(x => x.Index == index);
            }
            RuleRow? rule = null;
            if (operation != "firewall.delete")
            {
                var port = Guard.Range(Number(body, "port"), -1, fw.PortCount - 1, "Physical port (zero-based, -1 = all)");
                var netport = Guard.Range(Number(body, "networkPort"), 0, 65535, "Network port");
                var proto = Text(body, "protocol");
                if (!Enum.TryParse<Il2Cpp.Firewall.Protocol>(proto, out var parsed) || !Enum.IsDefined(typeof(Il2Cpp.Firewall.Protocol), parsed)) throw new ArgumentException("Invalid protocol.");
                rule = new(index, port, Guard.Cidr(Text(body, "source"), true), Guard.Cidr(Text(body, "destination"), true), netport, proto, Boolean(body, "bidirectional"), Boolean(body, "allow"));
                after = rule;
            }
            apply = () =>
            {
                var target = Firewall(id);
                var backup = new Il2CppSystem.Collections.Generic.List<Il2Cpp.Firewall.FilterRule>();
                if (target.filterRules != null) foreach (var r in target.filterRules)
                    backup.Add(new Il2Cpp.Firewall.FilterRule { portIndex = r.portIndex, sourceIpCidr = r.sourceIpCidr, destIpCidr = r.destIpCidr, networkPort = r.networkPort, protocol = r.protocol, bidirectional = r.bidirectional, allow = r.allow });
                try
                {
                    if (operation == "firewall.delete") target.filterRules!.RemoveAt(index);
                    else if (operation == "firewall.add")
                        target.AddRule(rule!.Port, rule.Source, rule.Destination, rule.NetworkPort, Enum.Parse<Il2Cpp.Firewall.Protocol>(rule.Protocol), rule.Bidirectional, rule.Allow);
                    else
                    {
                        var r = target.filterRules![index];
                        r.portIndex = rule!.Port; r.sourceIpCidr = rule.Source; r.destIpCidr = rule.Destination; r.networkPort = rule.NetworkPort;
                        r.protocol = Enum.Parse<Il2Cpp.Firewall.Protocol>(rule.Protocol); r.bidirectional = rule.Bidirectional; r.allow = rule.Allow;
                    }
                    target.BroadcastRulesToCluster();
                    if (operation != "firewall.delete")
                    {
                        var found = false;
                        if (target.filterRules != null) foreach (var r in target.filterRules)
                            if (r.portIndex == rule!.Port && r.sourceIpCidr == rule.Source && r.destIpCidr == rule.Destination
                                && r.networkPort == rule.NetworkPort && r.protocol.ToString() == rule.Protocol && r.bidirectional == rule.Bidirectional && r.allow == rule.Allow) found = true;
                        if (!found) throw new InvalidOperationException("The game did not accept the firewall rule.");
                    }
                }
                catch { target.filterRules = backup; target.BroadcastRulesToCluster(); throw; }
            };
        }
        else if (operation.StartsWith("router."))
        {
            var router = Router(id);
            var row = state.Routers.First(x => x.Id == id);
            var routeId = body.TryGetProperty("routeId", out var rid) ? rid.GetInt32() : -1;
            if (operation is not ("router.route.add" or "router.route.delete" or "router.route.edit" or "router.subnet.add" or "router.subnet.delete")) throw new ArgumentException("Unknown router operation.");
            RouteRow? route = null; SubnetRow? subnet = null;
            if (operation is "router.route.delete" or "router.route.edit") before = row.Routes.FirstOrDefault(x => x.Id == routeId) ?? throw new ArgumentException("Route no longer exists.");
            if (operation is "router.route.add" or "router.route.edit")
            {
                route = new(routeId, Guard.Range(Number(body, "sourceVlan"), 1, 4094, "Source VLAN"), Guard.Cidr(Text(body, "sourceIp"), true),
                    Guard.Range(Number(body, "targetVlan"), 1, 4094, "Target VLAN"), Guard.Cidr(Text(body, "targetIp"), true)); after = route;
            }
            if (operation == "router.subnet.add")
            {
                var cidr = Guard.Cidr(Text(body, "cidr"));
                if (!cidr.Contains('/')) throw new ArgumentException("A subnet requires CIDR notation.");
                subnet = new(Guard.Range(Number(body, "vlan"), 1, 4094, "VLAN"), cidr); after = subnet;
                if (row.Subnets.Any(x => x.Vlan == subnet.Vlan)) throw new ArgumentException("This VLAN already has a subnet.");
            }
            var vlanToRemove = operation == "router.subnet.delete" ? Number(body, "vlan") : -1;
            if (operation == "router.subnet.delete")
            {
                before = row.Subnets.FirstOrDefault(x => x.Vlan == vlanToRemove) ?? throw new ArgumentException("Subnet no longer exists.");
                if (row.Routes.Any(x => x.SourceVlan == vlanToRemove || x.TargetVlan == vlanToRemove)) throw new ArgumentException("Remove translations referencing this VLAN first.");
            }
            if (operation.StartsWith("router.route."))
            {
                var reviewed = RouterWrites.Review(router, operation, routeId, route);
                routerScope = reviewed.Summary;
                apply = () => reviewed.Apply(Router(id));
            }
            else apply = () =>
            {
                var target = Router(id);
                var oldSubnets = new Il2CppSystem.Collections.Generic.List<Il2Cpp.Router.OwnedSubnet>();
                foreach (var s in row.Subnets) oldSubnets.Add(new Il2Cpp.Router.OwnedSubnet { vlanId = s.Vlan, subnetCidr = s.Cidr });
                var oldRoutes = new Il2CppSystem.Collections.Generic.List<Il2Cpp.Router.RouteEntry>();
                foreach (var r in row.Routes) oldRoutes.Add(new Il2Cpp.Router.RouteEntry { routeId = r.Id, sourceVlanId = r.SourceVlan, sourceIp = r.SourceIp, targetVlanId = r.TargetVlan, targetIp = r.TargetIp });
                var next = target.nextRouteId;
                try
                {
                    if (operation == "router.subnet.add" && !target.AddSubnet(subnet!.Vlan, subnet.Cidr)) throw new InvalidOperationException("The game rejected the subnet.");
                    if (operation == "router.subnet.delete") target.RemoveSubnet(vlanToRemove);
                }
                catch { target.ApplyConfigSnapshot(row.Asn, oldSubnets, oldRoutes, next); throw; }
            };
        }
        else if (operation == "switch.vlan")
        {
            var sw = Need(UObj.FindObjectsOfType<NetworkSwitch>().FirstOrDefault(s => s.switchId == id));
            var port = Guard.Range(Number(body, "port"), 0, sw.PortCount - 1, "Physical port");
            var vlan = Guard.Range(Number(body, "vlan"), 1, 4094, "VLAN"); var allowed = Boolean(body, "allowed");
            before = new { port, vlan, allowed = sw.IsVlanAllowedOnPort(port, vlan) }; after = new { port, vlan, allowed };
            apply = () =>
            {
                var existing = PortPolicy.Read(sw, port); var values = existing.Vlans.ToHashSet();
                if ((existing.Mode == "allow") == allowed) values.Add(vlan); else values.Remove(vlan);
                PortPolicy.Set(sw, new[] { port }, Domain.MakePolicy(existing.Mode, values), false);
            };
        }
        else throw new ArgumentException("Unknown operation.");
        return Remember(state.Stamp, new { type = "rule", title = operation, device = Name(id), before, after, routerScope }, apply);
    }
}
