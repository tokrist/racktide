namespace RackAutoCableFix.Wiring;

public sealed partial class HolderGraph
{
    // Keep the physical graph immutable. Only copy lists at new joins.
    void Join(Dictionary<string, List<(string Id, double Cost)>> links, string a, string b)
    {
        var distance = holders[a].Position.Distance(holders[b].Position);
        AddNeighbor(a, b);
        AddNeighbor(b, a);

        void AddNeighbor(string from, string to)
        {
            if (!links.TryGetValue(from, out var neighbors)) links[from] = neighbors = new(edges[from]);
            if (!neighbors.Any(e => e.Id == to)) neighbors.Add((to, distance));
        }
    }

    // Project the port onto the bar to determine which side faces the room,
    // independent of rotation, hook order and prefab name.
    (double X, double Z)? WallNormal(PortInfo port, HolderInfo bar)
    {
        if (bar.Connector || bar.RackId != null || bar.Position.Y <= port.Position.Y ||
            !sectionLanes.TryGetValue(bar.SectionId, out var rows) || rows.Length != 1) return null;
        var points = rows[0].Points;
        if (points.Length < 2 || Math.Abs(points[0].Y - points[^1].Y) > .02) return null;
        var dx = points[^1].X - points[0].X;
        var dz = points[^1].Z - points[0].Z;
        var span = Math.Sqrt(dx * dx + dz * dz);
        if (span is < .05 or > 1.25) return null;
        var px = port.Position.X - points[0].X;
        var pz = port.Position.Z - points[0].Z;
        var offset = (px * dz - pz * dx) / span;
        if (Math.Abs(offset) < .05) return null;
        return (-dz / span * Math.Sign(offset), dx / span * Math.Sign(offset));
    }

    // The short bar above a customer panel faces the first overhead across
    // the aisle. It is a separate piece, even in a fully built room (#53).
    void CustomerLinks(PortInfo a, DeviceInfo da, HolderInfo start, PortInfo b, DeviceInfo db, HolderInfo end,
        Func<string, bool> permitted, Dictionary<string, List<(string Id, double Cost)>> links)
    {
        Entry(a, da, start);
        Entry(b, db, end);
        if (links.Count > 0)
        {
            RackExit(a, da);
            RackExit(b, db);
        }

        void RackExit(PortInfo port, DeviceInfo device)
        {
            // A new switch rack may have no demonstrated descent yet. Only
            // accept a short drop from the overhead frame to its top guide.
            if (device.Kind != "switch" || device.RackId == null || this.hooks.Racks.ContainsKey(device.RackId)) return;
            var hooks = rackHooks[device.RackId].ToArray();
            if (hooks.Length == 0 || hooks.Any(h => edges[h.Id].Any(e => holders[e.Id].RackId == null))) return;
            var top = hooks.Max(h => h.Position.Y);
            var guide = hooks.Where(h => top - h.Position.Y < .02).MinBy(h => h.Position.Distance(port.Position))!;
            var frame = holders.Values.Where(h => h.Connector && h.RackId == null &&
                h.Position.Y > top && h.Position.Distance(guide.Position) <= .75 &&
                Math.Pow(h.Position.X - guide.Position.X, 2) + Math.Pow(h.Position.Z - guide.Position.Z, 2) <= .45 * .45 &&
                edges[h.Id].Any(e => holders[e.Id].SectionId == h.SectionId && laneByHolder.ContainsKey(e.Id)))
                .MinBy(h => h.Position.Distance(guide.Position));
            if (frame != null) Join(links, guide.Id, frame.Id);
        }

        void Entry(PortInfo port, DeviceInfo device, HolderInfo bar)
        {
            if (device.Kind != "customer" || device.RackId != null || WallNormal(port, bar) is not { } normal) return;
            var (nx, nz) = normal;

            // Pick the first physical tray before checking policy. Never skip
            // a blocked piece to reach the next parallel run or another floor.
            var candidates = holders.Values.Where(h => {
                if (h.RackId != null || h.SectionId == bar.SectionId ||
                    Math.Abs(h.Position.Y - bar.Position.Y) > .5) return false;
                var x = h.Position.X - bar.Position.X;
                var z = h.Position.Z - bar.Position.Z;
                return x * nx + z * nz is > .05 and <= 2 && Math.Abs(x * nz - z * nx) <= .55 &&
                    sectionLanes.ContainsKey(h.SectionId);
            }).OrderBy(h => h.Position.Distance(bar.Position)).ThenBy(h => h.Id, StringComparer.Ordinal).ToArray();
            if (candidates.Length == 0) return;
            var entry = candidates[0];
            // The nearest frame can feed a clip behind the panel. Let the
            // shortest path compare entries along this same front edge.
            if (entry.Connector)
            {
                var first = entry;
                var frames = candidates.Where(h => h.Connector && h.SectionId == first.SectionId &&
                    Math.Abs((h.Position.X - first.Position.X) * nx + (h.Position.Z - first.Position.Z) * nz) < .02).ToArray();
                bool Clip(string id) => holders[id].SectionId == first.SectionId && laneByHolder.ContainsKey(id);
                var usable = frames.Where(h => edges[h.Id].Any(e => Clip(e.Id) && permitted(e.Id))).ToArray();
                if (usable.Length > 0)
                {
                    foreach (var frame in usable) Join(links, bar.Id, frame.Id);
                    return;
                }
                // Keep the first blocked clip available for the diagnostic.
                entry = frames.FirstOrDefault(h => edges[h.Id].Any(e => Clip(e.Id))) ?? first;
            }
            Join(links, bar.Id, entry.Id);
        }
    }

    // A customer-enabled clip may feed its own rack drop even when the piece
    // default excludes wall leads. Never make the shared frame a transit node.
    bool IsCustomerDrop(string clip, string frame, string guide, string rack, double top,
        Medium medium, CableRole role)
    {
        var support = holders[frame];
        var hook = holders[guide];
        if (!support.Connector || rules.ContainsKey(frame) || support.RackId != null || hook.RackId != rack ||
            top - hook.Position.Y >= .02 || support.Position.Y <= hook.Position.Y ||
            support.Position.Distance(hook.Position) > .75 ||
            holders[clip].SectionId != support.SectionId || holders[clip].Connector ||
            holders[clip].Position.Distance(support.Position) > 1.05 ||
            holders[clip].Position.Y - support.Position.Y is <= .02 or >= .3 ||
            !laneByHolder.TryGetValue(clip, out var lane) || !rules.ContainsKey(lane)) return false;
        // Legacy lane-only layouts (#53) have no hook reservations. Once
        // this rack has per-hook rules, an inherited non-customer hook is
        // closed too. A rule on a neighbouring rack must not affect this one.
        if (hooks.Racks.TryGetValue(rack, out var drops) &&
            (!drops.Any(d => d.Frame == frame) || drops.Any(d => rules.ContainsKey(d.Frame)))) return false;
        // Only the traffic class differs. Preserve section media, roles and
        // explicit closures. The caller checks the clip's full rule and side.
        return rules.TryGetValue(support.SectionId, out var policy) &&
            !policy.Customer && policy.Allows(medium, false, role);
    }

    readonly Lazy<Dictionary<string, List<(string Id, double Cost)>>> customerTurns;
    readonly record struct LaneTip(string Id, V3 Point, double X, double Z, bool Start);

    // At elbow and T pieces the rows of clips stop short of the corner.
    // Collect the tips that can turn onto the same end of a perpendicular
    // bank. At a T, two of those tips can also face each other directly.
    Dictionary<string, List<(string Id, double Cost)>> CustomerTurns()
    {
        var turns = new Dictionary<string, List<(string Id, double Cost)>>();
        var cells = new Dictionary<(int, int), List<LaneTip>>();
        var junctions = new Dictionary<(string Section, bool Start), HashSet<LaneTip>>();
        // Native outer clips across a wide T can be 1.137 m apart. Only
        // extend the turn itself, not the inferred straight-through span.
        const double reach = 1.15;
        foreach (var lane in lanes)
        {
            if (sectionLanes[lane.SectionId].Length < 2 || lane.Points.Length < 2) continue;
            var a = lane.Points[0];
            var b = lane.Points[^1];
            var length = a.Distance(b);
            if (length < .5 || Math.Abs(a.Y - b.Y) > .02) continue;
            var dx = (b.X - a.X) / length;
            var dz = (b.Z - a.Z) / length;
            AddTip(new(lane.Holders[0], a, -dx, -dz, true));
            AddTip(new(lane.Holders[^1], b, dx, dz, false));
        }
        return turns;

        void AtJunction(LaneTip branch, LaneTip tip)
        {
            var key = (holders[branch.Id].SectionId, branch.Start);
            if (!junctions.TryGetValue(key, out var bank)) junctions[key] = bank = new();
            if (!bank.Add(tip)) return;
            foreach (var other in bank)
            {
                if (holders[tip.Id].SectionId == holders[other.Id].SectionId ||
                    Math.Abs(tip.Point.Y - other.Point.Y) > .02) continue;
                var dx = other.Point.X - tip.Point.X;
                var dz = other.Point.Z - tip.Point.Z;
                // The widest observed T spans 1.87 m. Match both centerlines
                // within 15 mm, well below the spacing of adjacent clip rows.
                if (dx * dx + dz * dz > 2 * 2 ||
                    dx * tip.X + dz * tip.Z <= 0 || dx * other.X + dz * other.Z >= 0 ||
                    Math.Abs(dx * tip.Z - dz * tip.X) > .015 ||
                    Math.Abs(dx * other.Z - dz * other.X) > .015) continue;
                // The branch establishes adjacency only. The cable does not
                // enter it, and cannot skip a real holder on the through path.
                if (traceIndex.Find(new[] { tip.Point, other.Point }).Any(id => id != tip.Id && id != other.Id)) continue;
                Join(turns, tip.Id, other.Id);
            }
        }

        void AddTip(LaneTip tip)
        {
            var cx = (int)Math.Floor(tip.Point.X / reach);
            var cz = (int)Math.Floor(tip.Point.Z / reach);
            for (int x = cx - 1; x <= cx + 1; x++)
            for (int z = cz - 1; z <= cz + 1; z++)
            {
                if (!cells.TryGetValue((x, z), out var nearby)) continue;
                foreach (var other in nearby)
                {
                    if (Math.Abs(tip.Point.Y - other.Point.Y) > .02 ||
                        Math.Abs(tip.X * other.X + tip.Z * other.Z) > .02 ||
                        holders[tip.Id].SectionId == holders[other.Id].SectionId) continue;
                    var dx = other.Point.X - tip.Point.X;
                    var dz = other.Point.Z - tip.Point.Z;
                    if (dx * tip.X + dz * tip.Z <= 0 || dx * other.X + dz * other.Z >= 0 ||
                        dx * dx + dz * dz > reach * reach) continue;
                    if (dx * dx + dz * dz > 1.1 * 1.1)
                    {
                        if (traceIndex.Find(new[] { tip.Point, other.Point })
                            .Any(id => id != tip.Id && id != other.Id)) continue;
                        Join(turns, tip.Id, other.Id);
                        continue;
                    }
                    Join(turns, tip.Id, other.Id);
                    AtJunction(tip, other);
                    AtJunction(other, tip);
                }
            }
            if (!cells.TryGetValue((cx, cz), out var cell)) cells[(cx, cz)] = cell = new();
            cell.Add(tip);
        }
    }
}
