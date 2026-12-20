namespace RackAutoCableFix.Wiring;

// A pair is a short, demonstrated lateral run, not a general distribution
// uplink. Express both the neighbour and its cable in the server rack's frame.
internal static class RackPairs
{
    static V3 Project(V3 point, RackInfo from, RackInfo to)
    {
        var angle = (to.Yaw - from.Yaw) * Math.PI / 180;
        var dx = point.X - from.Position.X;
        var dz = point.Z - from.Position.Z;
        return new(to.Position.X + dx * Math.Cos(angle) + dz * Math.Sin(angle),
            to.Position.Y + point.Y - from.Position.Y,
            to.Position.Z + dz * Math.Cos(angle) - dx * Math.Sin(angle));
    }

    static readonly RackInfo Origin = new("", "", new(0, 0, 0));
    static bool Adjacent(WorldInfo world, RackInfo server, RackInfo peer)
    {
        var delta = Project(peer.Position, server, Origin);
        if (Math.Abs(delta.X) is < .35 or > 1.25 || Math.Abs(delta.Y) >= .05 || Math.Abs(delta.Z) >= .08
            || Math.Abs(Math.IEEERemainder(server.Yaw - peer.Yaw, 360)) >= 1) return false;
        foreach (var rack in world.Racks)
        {
            if (rack.Id == server.Id || rack.Id == peer.Id) continue;
            var p = Project(rack.Position, server, Origin);
            if (p.X / delta.X is > 0 and < 1 && Math.Abs(p.Y) < .05 && Math.Abs(p.Z) < .08) return false;
        }
        return true;
    }

    static bool Matches(WorldInfo world, RackInfo from, RackInfo peer, RackInfo to, RackInfo other) =>
        other.Id != from.Id && Project(peer.Position, from, to).Distance(other.Position) < .065 &&
        Adjacent(world, from, peer) && Adjacent(world, to, other);

    public static Dictionary<string, string> Suggest(WorldInfo world, string source, string target)
    {
        var result = new Dictionary<string, string>();
        var racks = world.Racks.ToDictionary(r => r.Id);
        if (source == target || !racks.TryGetValue(source, out var from) || !racks.TryGetValue(target, out var to)) return result;
        var devices = world.Devices.ToDictionary(d => d.Id);
        var ports = world.Ports.ToDictionary(p => p.Id);
        var candidates = new HashSet<string>();
        foreach (var wire in world.Wires)
        {
            var a = devices[ports[wire.A].DeviceId];
            var b = devices[ports[wire.B].DeviceId];
            if (b.Kind == "server") (a, b) = (b, a);
            if (a.RackId == source && a.Kind == "server" && b.Kind == "switch" && b.RackId != source) candidates.Add(b.Id);
        }
        foreach (var id in candidates)
        {
            var original = devices[id];
            if (original.RackId == null || !racks.TryGetValue(original.RackId, out var peer)) continue;
            var neighbours = world.Racks.Where(r => Matches(world, from, peer, to, r)).Take(2).ToArray();
            if (neighbours.Length != 1) continue;
            var neighbour = neighbours[0];
            var position = Project(original.Position, peer, neighbour);
            var switches = world.Devices.Where(d => d.RackId == neighbour.Id && d.Kind == original.Kind &&
                d.Model == original.Model && d.Position.Distance(position) < .02).ToArray();
            if (switches.Length != 1) continue;
            var replacement = switches[0];
            var layout = world.Ports.Where(p => p.DeviceId == replacement.Id).ToDictionary(p => p.Index);
            if (!world.Ports.Where(p => p.DeviceId == id).All(p => layout.TryGetValue(p.Index, out var other) &&
                p.Family == other.Family && (p.Family >= 0 || p.Medium == other.Medium))) continue;
            result[id] = replacement.Id;
        }
        return result;
    }

    public static string[]? Translate(WorldInfo world, ExistingWire reference, PortInfo a, PortInfo b,
        DeviceInfo da, DeviceInfo db, IReadOnlyDictionary<string, HolderInfo> holders, ILookup<string, HolderInfo> rackHooks)
    {
        bool switchFirst = da.Kind == "switch";
        if (switchFirst) (a, b, da, db) = (b, a, db, da);
        if (da.Kind != "server" || db.Kind != "switch" || da.RackId == db.RackId ||
            reference.Holders.Length == 0 || reference.Holders.Length > 64) return null;
        var first = world.Ports.First(p => p.Id == reference.A);
        var last = world.Ports.First(p => p.Id == reference.B);
        var source = world.Devices.First(d => d.Id == first.DeviceId);
        var remote = world.Devices.First(d => d.Id == last.DeviceId);
        bool reverse = source.Kind == "switch";
        if (reverse) (source, remote, first, last) = (remote, source, last, first);
        if (source.Kind != "server" || remote.Kind != "switch" || remote.Model != db.Model) return null;
        RackInfo? Rack(DeviceInfo device) => world.Racks.FirstOrDefault(r => r.Id == device.RackId);
        var from = Rack(source); var peer = Rack(remote); var to = Rack(da); var other = Rack(db);
        if (from == null || peer == null || to == null || other == null || !Matches(world, from, peer, to, other) ||
            Project(first.Position, from, to).Distance(a.Position) > .035 ||
            Math.Abs(Project(last.Position, peer, other).Y - b.Position.Y) > .04) return null;

        var mapped = new List<string>();
        foreach (var key in reference.Holders)
        {
            if (!holders.TryGetValue(key, out var old) || old.RackId != from.Id && old.RackId != peer.Id) return null;
            var local = old.RackId == from.Id;
            var dest = local ? to : other;
            var position = Project(old.Position, local ? from : peer, dest);
            var matches = rackHooks[dest.Id].Where(h => h.Connector == old.Connector && h.Position.Distance(position) < .009).Take(2).ToArray();
            if (matches.Length != 1 || mapped.Contains(matches[0].Id)) return null;
            mapped.Add(matches[0].Id);
        }
        if (reverse != switchFirst) mapped.Reverse();
        return mapped.ToArray();
    }
}
