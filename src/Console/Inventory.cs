using Il2Cpp;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace RackPilot;

public static partial class GameBridge
{
    sealed record Endpoint(string Id, int Port, CableLink Link);

    // Sample existing cable anchors during the sliced inventory capture. Device-local
    // coordinates keep the panel independent of rack rotation and of CableFlow.
    static PortSocket? ReadSocket(NetworkSwitch sw, CableLink? link)
    {
        if (link == null) return null;
        try
        {
            if (link.typeOfLink == CableLink.TypeOfLink.None) return null;
            var local = sw.transform.InverseTransformPoint(link.transform.position);
            if (!float.IsFinite(local.x) || !float.IsFinite(local.y) || !float.IsFinite(local.z)) return null;
            var cage = link.isSFPPort || link.isFibrePort || link.insertedSFP != null || link.sfpTypeInserted >= 0;
            var kind = !cage ? "RJ45" : link.sfpTypeSupported == 1 ? "QSFP" : "SFP";
            // Avoid tiny transform jitter changing the configuration stamp.
            return new(MathF.Round(local.x, 4), MathF.Round(local.y, 4), MathF.Round(local.z, 4), kind);
        }
        catch (Exception) { return null; } // A missing modded anchor must not disable VLAN editing.
    }
    static readonly Dictionary<int, (string Color, DateTime Until)> Colors = new();
    static Func<Rack, string>? stockRackCode;
    static bool rackCodeResolved;

    static string? StockRackCode(Rack rack)
    {
        try
        {
            if (!rackCodeResolved)
            {
                rackCodeResolved = true;
                // Optional, read-only integration with the label provider already installed in the game.
                var provider = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AutoLabels")?.GetType("AutoLabels.RackDevices");
                stockRackCode = provider?.GetMethod("RackLabel", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.CreateDelegate<Func<Rack, string>>();
            }
            return stockRackCode?.Invoke(rack);
        }
        catch (Exception ex) { stockRackCode = null; MelonLoader.MelonLogger.Warning("Optional rack labels: " + ex.Message); return null; }
    }

    static string RackName(Rack rack)
    {
        var mount = rack.rackMount;
        if (!string.IsNullOrWhiteSpace(mount?.labelText)) return mount.labelText;
        var code = StockRackCode(rack);
        return !string.IsNullOrWhiteSpace(code) ? code : "Rack " + (mount?.uid ?? rack.GetInstanceID());
    }

    static bool IsReadOnly => CoopSession.Instance != null && CoopSession.Instance.IsActive;
    static void RequireWrite()
    {
        RequireWorld();
        if (IsReadOnly) throw new InvalidOperationException("Co-op sessions are read-only. Network changes are available in single-player.");
    }

    static int? ServerVlan(Server server, string? candidateIp = null, int? customerId = null)
    {
        var ip = candidateIp ?? server.IP;
        var customer = customerId ?? server.GetCustomerID();
        if (string.IsNullOrEmpty(ip) || ip == "0.0.0.0" || customer < 0 || NetworkMap.instance == null) return null;
        var vlan = NetworkMap.instance.GetVlanForIp(ip, customer, out _);
        return vlan is >= Domain.MinVlan and <= Domain.MaxVlan ? vlan : null;
    }

    static string? MaterialColor(Material? material) => material == null ? null : material.HasProperty("_BaseColor")
        ? ColorUtility.ToHtmlStringRGB(material.GetColor("_BaseColor")) : material.HasProperty("_Color") ? ColorUtility.ToHtmlStringRGB(material.GetColor("_Color")) : null;

    static string? MediumName(string name)
    {
        name = name.ToLowerInvariant();
        if (name.Contains("qfibre") || name.Contains("qfiber") || name.Contains("quad") || name.Contains("qsfp")) return "QFibre";
        if (name.Contains("fibre") || name.Contains("fiber") || name.Contains("fabric")) return "Fibre";
        if (name.Contains("utp") || name.Contains("copper") || name.Contains("rj45")) return "UTP";
        return null;
    }

    static string Medium(IEnumerable<Endpoint>? endpoints, int cableId)
    {
        var list = endpoints?.ToArray() ?? Array.Empty<Endpoint>();
        if(list.Any(x=>x.Link.typeOfLink is CableLink.TypeOfLink.StorageBox or CableLink.TypeOfLink.StorageSwitch or CableLink.TypeOfLink.HBA))return "FC";
        // isSFPPort can become false after a module is inserted. Native module types:
        // 0 = RJ45, 2 = optical SFP, 3 = QSFP (1 is a cage capability, not a module).
        var moduleMedia = list.Select(x => Domain.SfpMedium(x.Link.insertedSFP?.sfpType ?? x.Link.sfpTypeInserted)).Where(x => x != null).Distinct().ToArray();
        if (moduleMedia.Length == 1) return moduleMedia[0]!;
        if (moduleMedia.Length > 1) return "Unknown";
        if (list.Any(x => x.Link.isFibrePort)) return "Fibre";
        var material = CablePositions.instance?.GetCableMaterial(cableId);
        var named = MediumName(material?.name ?? "");
        if (named != null) return named;
        // Save files retain cable color but can lose module metadata after workshop changes.
        // Match only an unambiguous native reel material; never derive medium from capacity.
        var color = MaterialColor(material); var matches = new HashSet<string>();
        var prefabs = MainGameManager.instance?.cableSpinnerPrefab;
        if (color != null && prefabs != null) foreach (var prefab in prefabs)
        {
            var reel = prefab?.GetComponent<CableSpinner>();
            if (reel == null) continue;
            var label = MediumName(reel.name) ?? MediumName(reel.shopItemSO?.itemName ?? "");
            if (label != null && (MaterialColor(reel.cableMaterial) == color || reel.rgbColor?.TrimStart('#').ToUpperInvariant() == color)) matches.Add(label);
        }
        if (matches.Count == 1) return matches.First();
        return list.Length > 0 && list.All(x => !x.Link.isSFPPort && !x.Link.isFibrePort) ? "UTP" : "Unknown";
    }

    static DeviceRow SanInfo(UsableObject item, DeviceRow row)
    {
        try
        {
            var san = item.TryCast<SanDevice>();
            if (san == null) return row;
            row.Status = san.isOn ? "on" : "off";
            var d = new List<string>();
            static string Tb(double gb) => gb >= 1000 ? (gb / 1000).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " TB" : gb.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
            var box = item.TryCast<StorageBox>();
            if (box != null)
            {
                var slots = box.diskSlots?.Length ?? 0;
                d.Add($"Disks: {box.diskCount} / {slots}");
                var sizes = box.diskSizes;
                if (sizes != null && sizes.Count > 0)
                {
                    var list = new List<int>(); for (var i = 0; i < sizes.Count; i++) list.Add(sizes[i]);
                    d.Add("Disk sizes: " + string.Join(", ", list.GroupBy(x => x).OrderByDescending(g => g.Key).Select(g => Tb(g.Key) + " x" + g.Count())));
                }
                d.Add("Raw capacity: " + Tb(box.rawCapacityGB));
                d.Add("Usable capacity: " + Tb(box.usableCapacityGB) + (box.IsProtected ? " (N+2 protected)" : " (no protection)"));
                long total = 0; var entries = new List<(string Key, long Value)>();
                var map = box.assignedGB;
                if (map != null) foreach (var e in map) { total += e.Value; entries.Add((e.Key, e.Value)); }
                var assigned = entries.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key + ": " + Tb(e.Value)).ToList();
                d.Add("Assigned: " + Tb(total) + (assigned.Count > 0 ? " — " + string.Join(", ", assigned) : ""));
                try { row.San = SanBox(box); } catch (Exception ex) { MelonLoader.MelonLogger.Warning("RackPilot SAN servers: " + ex.Message); }
            }
            var sw = item.TryCast<StorageSwitch>();
            if (sw != null)
            {
                d.Add($"Used ports: {sw.GetUsedPortCount()} / {sw.sanPorts?.Length ?? 0}");
                d.Add("Throughput: " + sw.GetThroughputGbit().ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " Gbit/s");
            }
            if (!string.IsNullOrWhiteSpace(san.deviceId)) d.Add("Device ID: " + san.deviceId);
            row.Details = d;
        }
        catch (Exception ex) { MelonLoader.MelonLogger.Warning("RackPilot SAN info: " + ex.Message); }
        return row;
    }

    static readonly HashSet<int> sanSkipLogged = new();
    static void SanSkip(UsableObject item)
    {
        if (sanSkipLogged.Add(item.GetInstanceID())) MelonLoader.MelonLogger.Msg($"RackPilot: SAN device without rack position: {item.name} uid={item.rackPositionUID}");
    }

    static string DeviceColor(UsableObject item, string kind)
    {
        var handle = item.GetInstanceID();
        if (Colors.TryGetValue(handle, out var cached) && cached.Until > DateTime.UtcNow) return cached.Color;
        var result = kind == "server" ? "#d7dee5" : "#d5e0e9";
        float score = 0;
        foreach (var renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            var name = renderer.name.ToLowerInvariant();
            if (new[] { "screen", "button", "led", "logo", "sfp", "outline", "cable" }.Any(name.Contains)) continue;
            if (renderer.sharedMaterials == null) continue;
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                var materialName = material.name.ToLowerInvariant();
                if (new[] { "led", "screen", "button", "emission", "cable" }.Any(materialName.Contains)) continue;
                Color color;
                if (material.HasProperty("_BaseColor")) color = material.GetColor("_BaseColor");
                else if (material.HasProperty("_Color")) color = material.GetColor("_Color");
                else continue;
                Color.RGBToHSV(color, out _, out var saturation, out var value);
                var weight = saturation * Math.Min(1, value);
                if (materialName.Contains("brushedaluminium") && new[] { "blue", "yellow", "green", "purple", "red" }.Any(materialName.Contains)) weight += 2;
                if (weight <= score || saturation < .18 || value < .16) continue;
                score = weight; result = "#" + ColorUtility.ToHtmlStringRGB(color);
            }
        }
        // Stock fronts can be texture-colored instead of material-tinted. Their native model names carry the palette.
        if (score < .18 && kind == "server")
        {
            var name = item.name.ToLowerInvariant();
            if (name.Contains("yellow")) result = "#e5bf51";
            else if (name.Contains("blue")) result = "#5899d0";
            else if (name.Contains("red")) result = "#cc6a6b";
            else if (name.Contains("green")) result = "#70a880";
        }
        Colors[handle] = (result, DateTime.UtcNow.AddSeconds(15));
        return result;
    }

    static DeviceRow Device(UsableObject item, string id, string kind, List<RackRow> racks, IReadOnlyList<Domain.Mount> mounts)
    {
        var p = item.transform.position;
        var row = new DeviceRow { Id = id, Handle = item.GetInstanceID(), Name = Name(id, item), Kind = kind,
            Height = Math.Max(1, item.sizeInU), Model = string.IsNullOrWhiteSpace(item.shopItemSO?.itemName) ? item.name.Replace("(Clone)", "") : item.shopItemSO.itemName,
            Color = DeviceColor(item, kind), SavedMountUid = item.rackPositionUID, WorldX = p.x, WorldY = p.y, WorldZ = p.z };
        var reference = item.currentRackPosition;
        if (reference == null && item.rackPositionUID <= 0) return row;
        var placement = Domain.ResolvePlacement(new(p.x, p.y, p.z), item.rackPositionUID, reference?.rackPosGlobalUID, mounts);
        if (placement.Mount == null) { row.PlacementIssue = "No matching rack mount."; return row; }
        row.RackId = placement.Mount.RackId; row.Slot = placement.Mount.Index;
        row.PlacementSource = placement.Source; row.PlacementIssue = placement.Issue;
        var rack = racks.First(x => x.Id == row.RackId);
        var covered = rack.Slots.Select((s, i) => new { Slot = s, Index = i }).Where(x => x.Slot.Index >= row.Slot && x.Slot.Index < row.Slot + row.Height).ToArray();
        if (covered.Length != row.Height) row.PlacementIssue = "Device extends outside the rack's mount range.";
        row.Row = covered.Length > 0 ? covered.Min(x => x.Index) : -1;
        row.U = rack.Slots.Count - row.Row - row.Height + 1;
        return row;
    }

    public static object Snapshot() => InventoryCache.CaptureNow();

    static IEnumerable<int> CaptureSnapshotSteps(Action<State> completed)
    {
        var racks = new List<RackRow>(); var devices = new List<DeviceRow>(); var customers = new List<CustomerRow>();
        var routers = new List<RouterRow>(); var firewalls = new List<FirewallRow>(); var ports = new List<PortRow>(); var links = new List<LinkRow>();
        var map = NetworkMap.instance;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        var paused = MainGameManager.instance?.isGamePaused ?? false;
        State Result(string stamp, bool ready, List<VlanRow>? vlans = null) => new(ready, stamp, scene, racks, devices, customers, routers, firewalls, ports, links)
        { Paused = paused, ReadOnly = IsReadOnly, ReadOnlyReason = IsReadOnly ? "Co-op session: read-only." : null, Vlans = vlans ?? new(), AutoAccessVlan = PortPolicy.Enabled, PolicyError = PortPolicy.LastError, ManagedAccessPorts = ports.Count(p => p.Automatic && p.ExpectedVlan.HasValue) };
        var system = WaypointInitializationSystem.Instance;
        // Loading creates partially initialized native devices. Do not query their fields or
        // lazy network caches until the game's post-load evaluation has completed.
        if (LoadGuard.Waiting || map == null || system == null || system.isLoading || !system.HasCompletedPostLoadEvaluation) { completed(Result("", false)); yield break; }
        captureStage = "scene bootstrap";
        foreach (var step in InventoryRegistry.Seed()) yield return step;
        var registryItems = InventoryRegistry.Items.Where(x=>x.Native!=null&&
            (x.Native.currentRackPosition?.rack==null||!InventoryRegistry.IsDesignerRack(x.Native.currentRackPosition.rack))).ToArray(); yield return 0;
        captureStage = "rack mounts";
        var nativeRacks = InventoryRegistry.Racks.Where(r=>Placed(r)&&!InventoryRegistry.IsDesignerRack(r)).OrderBy(r => r.gameObject.scene.name).ThenBy(r => Math.Round(r.transform.position.z, 2)).ThenBy(r => r.transform.position.x).ToArray();
        var mounts = new List<Domain.Mount>();
        for (var n = 0; n < nativeRacks.Length; n++)
        {
            var r = nativeRacks[n]; var slots = new List<SlotRow>();
            if (r.positions != null) foreach (var slot in r.positions)
            {
                if (slot == null) continue;
                var p = slot.transform.position;
                var used = r.isPositionUsed != null && slot.positionIndex >= 0 && slot.positionIndex < r.isPositionUsed.Length && r.isPositionUsed[slot.positionIndex] != 0;
                slots.Add(new(slot.positionIndex, slot.rackPosGlobalUID, p.y, used) { X = p.x, Z = p.z });
                mounts.Add(new(r.GetInstanceID(), slot.positionIndex, slot.rackPosGlobalUID, new(p.x, p.y, p.z)));
                yield return 0;
            }
            racks.Add(new(r.GetInstanceID(), RackName(r), r.gameObject.scene.name, Math.Round(r.transform.position.x, 3), Math.Round(r.transform.position.z, 3), slots.OrderByDescending(x => x.Y).ToList()));
            yield return 0;
        }
        captureStage = "servers";
        foreach (var s in registryItems.Where(x => x.Server != null).Select(x => x.Server!))
        {
            if (s == null || !Placed(s) || string.IsNullOrWhiteSpace(s.ServerID) || (!s.hasInitialized && s.currentRackPosition == null)) { yield return 0; continue; }
            var row = Device(s, s.ServerID, "server", racks, mounts);
            row.Ip = string.IsNullOrEmpty(s.IP) || s.IP == "0.0.0.0" ? "" : s.IP;
            row.CustomerId = s.GetCustomerID(); row.ServerType = s.serverType; row.AppId = s.appID;
            row.Status = s.isBroken ? "broken" : s.isOn ? "on" : "off";
            row.RemainingSeconds = s.eolTime; row.RatedSeconds = (int)Math.Round((s.shopItemSO?.eol ?? 0) * 3600);
            row.LifetimeStatus = Domain.Lifetime(row.RemainingSeconds, row.RatedSeconds, s.isBroken); row.Vlan = ServerVlan(s);
            try { var hba = s.insertedHBA; if (hba != null) row.Details = new() { "HBA: " + (hba.ports?.Length ?? 0) + " ports (local ports 101+)" }; } catch { }
            devices.Add(row); yield return 0;
        }
        captureStage = "switches";
        var nativeSwitches = registryItems.Where(x => x.Switch != null).Select(x => x.Switch!).Where(x => x != null && Placed(x) && x.currentRackPosition != null && !string.IsNullOrWhiteSpace(x.switchId)).ToArray();
        foreach (var sw in nativeSwitches)
        {
            var rt = sw.TryCast<Router>(); var fw = sw.TryCast<Firewall>();
            var row = Device(sw, sw.switchId, rt != null ? "router" : fw != null ? "firewall" : "switch", racks, mounts);
            row.Status = sw.isBroken ? "broken" : sw.isOn ? "on" : "off";
            row.RemainingSeconds = sw.eolTime; row.RatedSeconds = (int)Math.Round((sw.shopItemSO?.eol ?? 0) * 3600);
            row.LifetimeStatus = Domain.Lifetime(row.RemainingSeconds, row.RatedSeconds, sw.isBroken); devices.Add(row);
            if (rt != null)
            {
                var subs = new List<SubnetRow>(); var routes = new List<RouteRow>();
                if (rt.ownedSubnets != null) foreach (var x in rt.ownedSubnets) { if (x != null) subs.Add(new(x.vlanId, x.subnetCidr)); yield return 0; }
                if (rt.routes != null) foreach (var x in rt.routes) { if (x != null) routes.Add(new(x.routeId, x.sourceVlanId, x.sourceIp ?? "", x.targetVlanId, x.targetIp ?? "")); yield return 0; }
                routers.Add(new(sw.switchId, row.Name, rt.asn, subs, routes));
            }
            if (fw != null)
            {
                var rules = new List<RuleRow>();
                if (fw.filterRules != null) for (var i = 0; i < fw.filterRules.Count; i++)
                { var x = fw.filterRules[i]; if (x != null) rules.Add(new(i, x.portIndex, x.sourceIpCidr ?? "", x.destIpCidr ?? "", x.networkPort, x.protocol.ToString(), x.bidirectional, x.allow)); yield return 0; }
                firewalls.Add(new(sw.switchId, row.Name, fw.clusterIP ?? "", rules));
            }
            yield return 0;
        }
        captureStage = "equipment";
        var handles = devices.Select(x => x.Handle).ToHashSet();
        foreach (var entry in registryItems)
        {
            var item = entry.Native;
            if (item != null && Placed(item) && item.currentRackPosition != null && entry.Server == null && entry.Switch == null && !handles.Contains(item.GetInstanceID())) devices.Add(SanInfo(item, Device(item, "object:" + item.GetInstanceID(), item.TryCast<PatchPanel>() != null ? "patchpanel" : "equipment", racks, mounts)));
            else if (item != null && Placed(item) && item.currentRackPosition == null && item.TryCast<SanDevice>() != null && !handles.Contains(item.GetInstanceID())) SanSkip(item);
            yield return 0;
        }
        foreach (var group in devices.Where(x => x.RackId.HasValue).GroupBy(x => x.RackId))
        {
            var list = group.ToArray();
            for (var i = 0; i < list.Length; i++) for (var j = i + 1; j < list.Length; j++)
                if (Domain.Overlap(list[i].Row, list[i].Height, list[j].Row, list[j].Height))
                { list[i].PlacementConflict = list[j].PlacementConflict = true; }
            yield return 0;
        }
        captureStage = "customers";
        var vlanNames = new Dictionary<int, List<string>>();
        void Vlan(int id, string name) { if (id < 1 || id > 4094) return; if (!vlanNames.TryGetValue(id, out var names)) vlanNames[id] = names = new(); if (!names.Contains(name)) names.Add(name); }
        foreach (var cb in InventoryRegistry.Customers.Where(Placed).Where(x => x.customerID >= 0 && x.customerItem != null).OrderBy(x => x.customerID))
        {
            var scopes = new List<ScopeRow>();
            var name = cb.customerItem.customerName ?? $"Customer {cb.customerID}";
            if (cb.subnetsPerApp != null) foreach (var entry in cb.subnetsPerApp)
            {
                var app = entry.Key; var vlan = cb.vlanIdsPerApp != null && cb.vlanIdsPerApp.ContainsKey(app) ? cb.vlanIdsPerApp[app] : -1;
                var type = cb.appIdToServerType != null && cb.appIdToServerType.ContainsKey(app) ? cb.appIdToServerType[app] : -1;
                scopes.Add(new(app, vlan, entry.Value, type, cb.usableIpsPerApp != null && cb.usableIpsPerApp.ContainsKey(app) ? cb.usableIpsPerApp[app].Length : 0));
                Vlan(vlan, name + " / " + Family(type)); yield return 0;
            }
            customers.Add(new(cb.customerID, name, scopes.OrderBy(x => x.AppId).ToList())); yield return 0;
        }
        foreach (var rt in routers) foreach (var s in rt.Subnets) Vlan(s.Vlan, s.Cidr);
        if (map.usedVlanIDs != null) foreach (var id in map.usedVlanIDs) Vlan(id, "");
        captureStage = "cable endpoints";
        var endpoints = new Dictionary<int, List<Endpoint>>();
        void AddEndpoint(string id, int port, CableLink? link)
        {
            if (link == null || link.cableIDsOnLink <= 0 || string.IsNullOrWhiteSpace(id)) return;
            if (!endpoints.TryGetValue(link.cableIDsOnLink, out var list)) endpoints[link.cableIDsOnLink] = list = new();
            if (!list.Any(x => x.Link.GetInstanceID() == link.GetInstanceID())) list.Add(new(id, port, link));
        }
        foreach (var sw in nativeSwitches)
        {
            var nativePorts = sw.cableLinkSwitchPorts;
            if (nativePorts != null) for (var i = 0; i < nativePorts.Length; i++) { AddEndpoint(sw.switchId, i, nativePorts[i]); yield return 0; }
        }
        foreach (var native in registryItems)
        {
            var server = native.Server;
            if (server == null || !Placed(server) || string.IsNullOrWhiteSpace(server.ServerID)) continue;
            var nativePorts = server.cablelinks;
            if (nativePorts != null) for (var i = 0; i < nativePorts.Length; i++) { AddEndpoint(server.ServerID, i, nativePorts[i]); yield return 0; }
        }
        var sanCables = new HashSet<int>();
        foreach (var native in registryItems)
        {
            var san = native.Native == null ? null : native.Native.TryCast<SanDevice>();
            if (san == null || !Placed(san)) continue;
            var sanPorts = san.sanPorts;
            if (sanPorts != null) for (var i = 0; i < sanPorts.Length; i++) { AddEndpoint("object:" + san.GetInstanceID(), i, sanPorts[i]); if (sanPorts[i] != null && sanPorts[i].cableIDsOnLink > 0) sanCables.Add(sanPorts[i].cableIDsOnLink); yield return 0; }
        }
        foreach (var native in registryItems)
        {
            var server = native.Server;
            if (server == null || !Placed(server) || string.IsNullOrWhiteSpace(server.ServerID)) continue;
            HBACard? hba = null; try { hba = server.insertedHBA; } catch { }
            var hbaPorts = hba?.ports;
            if (hbaPorts != null) for (var i = 0; i < hbaPorts.Length; i++) { AddEndpoint(server.ServerID, 100 + i, hbaPorts[i]); if (hbaPorts[i] != null && hbaPorts[i].cableIDsOnLink > 0) sanCables.Add(hbaPorts[i].cableIDsOnLink); yield return 0; }
        }
        // Customer wall sockets are physical endpoints too. The active network
        // omits their cable when the far switch is off, so never use it as the
        // only source of customer-to-switch connections.
        var physicalCustomers = new Dictionary<string, DeviceRow>(StringComparer.Ordinal);
        foreach (var cb in InventoryRegistry.Customers)
        {
            if (cb == null || !Placed(cb) || cb.customerID < 0 || cb.customerItem == null) continue;
            var nativePorts = cb.cableLinks;
            if (nativePorts == null) continue;
            for (var i = 0; i < nativePorts.Length; i++)
            {
                var link = nativePorts[i];
                if (link != null && link.cableIDsOnLink > 0)
                {
                    // Base sockets deliberately leave switchID empty. Use the
                    // game's own read-only ID function, including its locale
                    // and coordinate formatting, instead of guessing an ID.
                    var endpointId = map.GenerateDeviceName(CableLink.TypeOfLink.Base, link.transform.position);
                    if (!string.IsNullOrWhiteSpace(endpointId))
                    {
                        AddEndpoint(endpointId, i, link);
                        physicalCustomers[endpointId] = new DeviceRow { Id = endpointId, Name = cb.customerItem.customerName ?? $"Customer {cb.customerID}",
                            Kind = map.IsInternetDevice(endpointId) ? "internet" : "customer", CustomerId = cb.customerID };
                    }
                }
                yield return 0;
            }
        }
        captureStage = "cables";
        var cableIds = endpoints.Keys.ToHashSet();
        if (map.cableConnections != null) foreach (var entry in map.cableConnections) cableIds.Add(entry.Key);
        var cablePositions = CablePositions.instance;
        foreach (var id in cableIds.OrderBy(id => id))
        {
            endpoints.TryGetValue(id, out var ends);
            string? activeSource = null, activeTarget = null;
            if (map.cableConnections != null && map.cableConnections.ContainsKey(id))
            { var active = map.cableConnections[id]; activeSource = active.Item1; activeTarget = active.Item2; }
            var pair = Domain.ResolveCableEnds(ends?.Select(e => new Domain.CableEnd(e.Id, e.Port)) ?? Enumerable.Empty<Domain.CableEnd>(), activeSource, activeTarget);
            if (pair == null) { yield return 0; continue; }
            double speed = 0, current = 0, length = 0;
            if (system?.cables != null && system.cables.ContainsKey(id))
            {
                var cable = system.cables[id]; speed = cable.MaxSpeed;
                if (cable.Waypoints != null) length = CablePositions.GetPathLength(cable.Waypoints);
                current = system.GetCableCurrentSpeed(id);
            }
            if (sanCables.Contains(id) && ends != null && ends.Count > 0)
            {
                try
                {
                    var g = ends.Min(e => SanNetwork.GetLinkSpeedGbit(e.Link));
                    if (g > 0) speed = g / 5.0;
                    current = SanNetwork.GetCableLoadGbit(id) / 5.0;
                }
                catch { }
            }
            if (speed <= 0 && ends?.Count > 0) speed = ends.Min(e => e.Link.connectionSpeed);
            if (length <= 0 && cablePositions != null)
            { var path = cablePositions.GetCablePositions(id); if (path != null && path.Count > 1) length = CablePositions.GetPathLength(path); }
            var lag = map.GetLACPGroupForCable(id);
            links.Add(CableMedia.Resolve(new(id, pair.Source.DeviceId, pair.Target.DeviceId, speed) { Physical = pair.Physical, SourcePort = pair.Source.Port, TargetPort = pair.Target.Port,
                Media = Medium(ends, id), Connector = ends?.Any(x => x.Link.isSFPPort || x.Link.insertedSFP != null) == true ? "SFP" : "",
                SpeedGbps = Domain.Gbps(speed), CurrentGbps = Domain.Gbps(current), LengthMeters = Math.Round(length, 2), LacpGroup = lag?.groupId, IsSan = sanCables.Contains(id) })); yield return 0;
        }
        var ids = devices.Select(x => x.Id).ToHashSet();
        foreach (var customerPort in physicalCustomers.Values)
        { if (ids.Add(customerPort.Id)) devices.Add(customerPort); yield return 0; }
        var referencedIds = links.SelectMany(x => new[] { x.Source, x.Target }).ToHashSet(StringComparer.Ordinal);
        if (map.devices != null) foreach (var entry in map.devices)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || ids.Contains(entry.Key)) continue;
            var kind = Domain.NetworkFallbackKind(
                map.IsInternetDevice(entry.Key),
                entry.Value.Type == CableLink.TypeOfLink.Base,
                entry.Value.Type == CableLink.TypeOfLink.PatchPanel || map.IsPatchPanelPort(entry.Key),
                entry.Value.Type.ToString());
            if (!Domain.IncludeNetworkFallback(kind, referencedIds.Contains(entry.Key))) { yield return 0; continue; }
            ids.Add(entry.Key);
            var name = kind == "customer" ? customers.FirstOrDefault(x => x.Id == entry.Value.CustomerID)?.Name : null;
            devices.Add(new DeviceRow { Id = entry.Key, Name = name ?? Name(entry.Key), Kind = kind, CustomerId = entry.Value.CustomerID }); yield return 0;
        }
        foreach (var refId in referencedIds)
        {
            if (string.IsNullOrWhiteSpace(refId) || ids.Contains(refId) || !map.IsPatchPanelPort(refId)) continue;
            ids.Add(refId);
            devices.Add(new DeviceRow { Id = refId, Name = Name(refId), Kind = "patchpanel" }); yield return 0;
        }
        links.RemoveAll(x => !ids.Contains(x.Source) || !ids.Contains(x.Target));
        captureStage = "port policies";
        foreach (var sw in nativeSwitches) for (var index = 0; index < sw.PortCount; index++)
        {
            var cl = sw.cableLinkSwitchPorts != null && index < sw.cableLinkSwitchPorts.Length ? sw.cableLinkSwitchPorts[index] : null;
            var cableId = cl != null && cl.cableIDsOnLink > 0 ? (int?)cl.cableIDsOnLink : null;
            var cable = cableId.HasValue ? links.FirstOrDefault(x => x.Id == cableId) : null;
            var peer = cable == null ? null : cable.Source == sw.switchId ? cable.Target : cable.Source;
            var peerPort = cable == null ? null : cable.Source == sw.switchId ? cable.TargetPort : cable.SourcePort;
            if (peer != null && map.IsPatchPanelPort(peer))
            {
                var resolved = map.ResolveThroughPatchPanel(peer, sw.switchId);
                if (!string.IsNullOrEmpty(resolved))
                {
                    var far = links.FirstOrDefault(x => x.Id != cable!.Id && ((x.Source == peer && x.Target == resolved) || (x.Target == peer && x.Source == resolved)));
                    peer = resolved;
                    peerPort = far == null ? null : far.Source == resolved ? far.SourcePort : far.TargetPort;
                }
            }
            var server = devices.FirstOrDefault(x => x.Id == peer && x.Kind == "server");
            var policy = PortPolicy.Read(sw, index);
            ports.Add(new(sw.switchId, index, policy.Mode == "deny" ? policy.Vlans.ToList() : new()) { Mode = policy.Mode, Vlans = policy.Vlans,
                Socket = ReadSocket(sw, cl), DeniedCount = policy.DeniedCount, CableId = cableId, PeerId = peer, PeerPort = peerPort,
                Role = server != null ? "access" : cable != null ? "uplink" : "unused", ServerId = server?.Id, ExpectedVlan = server?.Vlan,
                Automatic = server != null && PortPolicy.IsAutomatic(sw.switchId, index), Media = cable?.Media ?? "Unknown", SpeedGbps = cable?.SpeedGbps ?? (cl != null ? Domain.Gbps(cl.connectionSpeed) : 0) }); yield return 0;
        }
        CableMedia.Flush();
        devices = devices.OrderBy(x => x.Id).ToList(); links = links.OrderBy(x => x.Id).ToList();
        routers = routers.OrderBy(x => x.Id).ToList(); firewalls = firewalls.OrderBy(x => x.Id).ToList();
        ports = ports.OrderBy(x => x.DeviceId).ThenBy(x => x.Port).ToList();
        var ready = system != null && !system.isLoading && system.HasCompletedPostLoadEvaluation;
        completed(Result("", ready, vlanNames.OrderBy(x => x.Key).Select(x => new VlanRow(x.Key, string.Join("; ", x.Value.Where(v => !string.IsNullOrWhiteSpace(v))))).ToList()));
    }

    // Only detached managed DTOs are hashed; automatic captures perform this work off Unity's thread.
    static string ConfigurationStamp(State state) => Guard.Hash(new { racks = state.Racks,
        devices = state.Devices.Select(x => new { x.Id, x.Name, x.Model, x.Color, x.RackId, x.Row, x.Height, x.PlacementIssue, x.PlacementConflict, x.Ip, x.CustomerId, x.ServerType, x.AppId, x.Status, x.Vlan,
            Details = x.Details?.Where(line => !line.StartsWith("Throughput:", StringComparison.Ordinal)).ToArray(), x.San }),
        customers = state.Customers, routers = state.Routers, firewalls = state.Firewalls, ports = state.Ports,
        links = state.Links.Select(x => new { x.Id, x.Source, x.Target, x.SourcePort, x.TargetPort, x.SpeedGbps, x.Media, x.LacpGroup }) });
    static string AccessPolicyStamp(State state) => Guard.Hash(state.Ports.Select(p => new { p.DeviceId, p.Port, p.ServerId, p.ExpectedVlan, p.Automatic, p.CableId }));

    public static object Diagnostics()
    {
      if (LoadGuard.Waiting) return new { waiting = true, status = LoadGuard.Status };
      RequireWorld();
      var cableIds = new List<int>();
      if (NetworkMap.instance.cableConnections != null) foreach (var pair in NetworkMap.instance.cableConnections) cableIds.Add(pair.Key);
      return new {
        serverAddresses = UObj.FindObjectsOfType<Server>(true).Where(Placed).Select(s => new { id = s.ServerID, ip = s.IP, on = s.isOn,
            active = s.gameObject.activeInHierarchy, racked = s.currentRackPosition != null,
            duplicateExcludingSelf = !string.IsNullOrWhiteSpace(s.IP) && s.IP != "0.0.0.0" && NetworkMap.instance.IsIpAddressDuplicate(s.IP, s) }).ToArray(),
        devices = UObj.FindObjectsOfType<UsableObject>().Where(Placed).Where(x => x.currentRackPosition != null).Select(x => new {
            name = x.name, handle = x.GetInstanceID(), uid = x.rackPositionUID, reference = x.currentRackPosition?.rackPosGlobalUID, index = x.currentRackPosition?.positionIndex,
            x = x.transform.position.x, y = x.transform.position.y, z = x.transform.position.z, height = x.sizeInU,
            mountX = x.currentRackPosition?.transform.position.x, mountY = x.currentRackPosition?.transform.position.y, mountZ = x.currentRackPosition?.transform.position.z }).ToArray(),
        modules = UObj.FindObjectsOfType<SFPModule>().Where(Placed).Select(x => new { name = x.name, shop = x.shopItemSO?.itemName, x.speed, x.sfpType, cable = x.link?.cableIDsOnLink }).ToArray(),
        endpoints = UObj.FindObjectsOfType<CableLink>().Where(Placed).Where(x => x.cableIDsOnLink > 0).Select(x => new { name = x.name, cable = x.cableIDsOnLink, x.switchID, x.CustomerID, type = x.typeOfLink.ToString(), x.isFibrePort, x.isSFPPort, x.sfpTypeInserted, x.sfpTypeSupported, x.connectionSpeed, module = x.insertedSFP?.name, moduleType = x.insertedSFP?.sfpType }).ToArray(),
        customerPorts = InventoryRegistry.Customers.Where(Placed).Where(cb => cb.customerID >= 0 && cb.customerItem != null).Select(cb => new { customerId = cb.customerID, name = cb.customerItem?.customerName,
            ports = cb.cableLinks?.Select((link, index) => link == null ? null : new { port = index, id = NetworkMap.instance.GenerateDeviceName(CableLink.TypeOfLink.Base, link.transform.position), cable = link.cableIDsOnLink }).ToArray() }).ToArray(),
        cableMaterials = cableIds.Select(id => new { id, name = CablePositions.instance?.GetCableMaterial(id)?.name, color = MaterialColor(CablePositions.instance?.GetCableMaterial(id)) }).ToArray(),
        reels = MainGameManager.instance.cableSpinnerPrefab.Select(p => p.GetComponent<CableSpinner>()).Where(x => x != null).Select(x => new { name = x.name, x.cableType, x.rgbColor, material = x.cableMaterial?.name, color = MaterialColor(x.cableMaterial) }).ToArray(),
        materials = UObj.FindObjectsOfType<Server>().Where(Placed).GroupBy(x => x.name).Select(g => g.First()).Select(x => new { name = x.name,
            renderers = x.GetComponentsInChildren<Renderer>(true).Select(r => new { name = r.name, materials = r.sharedMaterials?.Select(m => new { name = m?.name, color = m != null && m.HasProperty("_BaseColor") ? ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor")) : m != null && m.HasProperty("_Color") ? ColorUtility.ToHtmlStringRGB(m.GetColor("_Color")) : null }).ToArray() }).ToArray() }).ToArray()
      };
    }
}
