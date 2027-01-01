namespace RackAutoCableFix.Wiring;

// The IDs used for policies and pins are the stable native anchor IDs. Numbers
// and bank letters are presentation only. Derive candidates once, off-thread.
public sealed record RackDrop(string Frame, string Guide, double Offset);
public sealed record HookCrossing(string Id, string A, string B);
public sealed record HookLayout(Dictionary<string,string[]> Panels, Dictionary<string,RackDrop[]> Racks, string[] BarHolders)
{
    public HookCrossing[] Crossings { get; init; } = Array.Empty<HookCrossing>();

    // A crossing connects two real frame anchors. Numbering, rack names and
    // camera orientation are deliberately excluded from its persistent key.
    static IEnumerable<HookCrossing> PairBanks(HolderInfo[] frames, IEnumerable<LaneInfo> lanes)
    {
        var lane = lanes.MaxBy(l => l.Points[0].Distance(l.Points[^1]));
        if (lane == null) yield break;
        var first = lane.Points[0];
        var last = lane.Points[^1];
        var horizontal = Math.Abs(first.X-last.X) >= Math.Abs(first.Z-last.Z);
        double Along(HolderInfo h) => horizontal ? h.Position.X : h.Position.Z;
        double Across(HolderInfo h) => horizontal ? h.Position.Z : h.Position.X;
        foreach (var level in frames.GroupBy(h => Math.Round(h.Position.Y/.015)))
        {
            var banks = level.GroupBy(h => Math.Round(Across(h)/.015)).OrderBy(g => g.Key).ToArray();
            if (banks.Length != 2 || banks.Any(g => g.Count() < 2)) continue;
            var far = banks[1].OrderBy(Along).ToArray();
            var j = 0;
            foreach (var a in banks[0].OrderBy(Along))
            {
                while (j < far.Length && Along(far[j]) < Along(a)-.001) j++;
                if (j == far.Length) break;
                var b = far[j];
                if (Math.Abs(Along(b)-Along(a)) >= .001 || Math.Abs(b.Position.Y-a.Position.Y) >= .001 ||
                    a.Position.Distance(b.Position) > 1.25) continue;
                var key = string.CompareOrdinal(a.Id,b.Id) < 0 ? a.Id+"|"+b.Id : b.Id+"|"+a.Id;
                yield return new("crossing:"+WorldInfo.Hash(key),a.Id,b.Id);
                j++;
            }
        }
    }

    public static HookLayout Build(WorldInfo world, LaneInfo[] lanes)
    {
        var result = new HookLayout(new(), new(), Array.Empty<string>());
        if (lanes.Length == 0) return result;
        var rows = lanes.ToLookup(l => l.SectionId);
        var bars = rows.Where(g => g.Count() == 1).Select(g => g.First()).Where(l =>
            l.Points.Length >= 2 && l.Points[0].Distance(l.Points[^1]) is >= .05 and <= 1.25 &&
            l.Points.All(p => Math.Abs(p.Y - l.Points[0].Y) <= .02)).ToArray();
        var panelBars = new HashSet<string>();
        foreach (var panel in world.Devices.Where(d => d.Kind == "customer" && d.RackId == null))
        {
            var bar = bars.Where(l => l.Points[0].Y > panel.Position.Y)
                .Select(l => (Lane:l, Distance:l.Points.Min(p => p.Distance(panel.Position))))
                .Where(x => x.Distance <= 1.5).OrderBy(x => x.Distance).ThenBy(x => x.Lane.Id, StringComparer.Ordinal).FirstOrDefault();
            if (bar.Lane == null) continue;
            result.Panels[panel.Id] = bar.Lane.Holders;
            panelBars.Add(bar.Lane.SectionId);
        }
        // A customer can move out while its physical mounting bar remains.
        // Keep those hooks editable even before the next panel is assigned.
        // Matching modded bars are identified by their physical spacing.
        var templates = bars.Where(b => panelBars.Contains(b.SectionId)).ToArray();
        var bases = world.Sections.Where(s => s.Name.StartsWith("Cable_holder_base",StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Id).ToHashSet();
        bool Matches(LaneInfo a, LaneInfo b) => a.Points.Length == b.Points.Length &&
            a.Points.Select((p,i) => Math.Abs(p.Distance(a.Points[0])-b.Points[i].Distance(b.Points[0]))).All(d => d < .002);
        result = result with { BarHolders = bars.Where(b => bases.Contains(b.SectionId) || templates.Any(t => Matches(t,b)))
            .SelectMany(b => b.Holders).ToArray() };

        // A rack can only use the facing, lowest support bank of its own tray.
        // Work in rack coordinates so turning the rack also turns the drop.
        var guides = world.Holders.Where(h => h.RackId != null).ToLookup(h => h.RackId!);
        var supports = world.Holders.Where(h => h.RackId == null && h.Connector && rows.Contains(h.SectionId))
            .GroupBy(h => h.SectionId).Where(g => g.Count() > 1).ToArray();
        result = result with { Crossings = supports.SelectMany(g => PairBanks(g.ToArray(),rows[g.Key])).ToArray() };
        var frames = supports.SelectMany(g => g)
            .ToLookup(h => ((int)Math.Floor(h.Position.X), (int)Math.Floor(h.Position.Z)));
        if (frames.Count == 0) return result;
        foreach (var rack in world.Racks)
        {
            var hooks = guides[rack.Id].ToArray();
            if (hooks.Length == 0) continue;
            var top = hooks.Max(h => h.Position.Y);
            var upper = hooks.Where(h => top - h.Position.Y < .02).OrderBy(h => h.Id, StringComparer.Ordinal).ToArray();
            var angle = rack.Yaw * Math.PI / 180;
            double Side(V3 p) => (p.X-rack.Position.X)*Math.Cos(angle) - (p.Z-rack.Position.Z)*Math.Sin(angle);
            double Front(V3 p) => (p.X-rack.Position.X)*Math.Sin(angle) + (p.Z-rack.Position.Z)*Math.Cos(angle);
            var width = upper.Max(h => Math.Abs(Side(h.Position))) + .09;
            var candidates = new List<(HolderInfo Frame, HolderInfo Guide, double Gap)>();
            var cx = (int)Math.Floor(rack.Position.X);
            var cz = (int)Math.Floor(rack.Position.Z);
            for (int x = cx-1; x <= cx+1; x++)
            for (int z = cz-1; z <= cz+1; z++)
            foreach (var frame in frames[(x,z)])
            {
                var p = frame.Position;
                if (p.Y <= top || p.Y-top > .75 || Math.Abs(Side(p)) > width) continue;
                var nearest = upper.Where(h => Front(h.Position)*Front(p) >= 0).MinBy(h => h.Position.Distance(p));
                if (nearest == null) continue;
                var q = nearest.Position;
                if (p.Distance(q) > .75 || Math.Pow(p.X-q.X,2)+Math.Pow(p.Z-q.Z,2) > .45*.45) continue;
                if (!rows[frame.SectionId].Any(l => l.Points.Any(c => c.Y-p.Y is > .02 and < .3 && c.Distance(p) <= 1.05))) continue;
                candidates.Add((frame,nearest,Math.Abs(Front(p)-Front(q))));
            }
            if (candidates.Count == 0) continue;
            var first = candidates.OrderBy(c => c.Frame.Position.Distance(c.Guide.Position))
                .ThenBy(c => c.Frame.Id, StringComparer.Ordinal).First();
            // Don't let an unavailable front bank silently select the next one.
            var drops = candidates.Where(c => c.Frame.SectionId == first.Frame.SectionId &&
                    Math.Abs(c.Frame.Position.Y-first.Frame.Position.Y)<.02 && Math.Abs(c.Gap-first.Gap)<.02 &&
                    Math.Abs(Front(c.Frame.Position)-Front(first.Frame.Position))<.02)
                .OrderBy(c => Side(c.Frame.Position)).ThenBy(c => c.Frame.Id, StringComparer.Ordinal)
                .Select(c => new RackDrop(c.Frame.Id,c.Guide.Id,Math.Abs(Side(c.Frame.Position)-Side(c.Guide.Position)))).ToArray();
            result.Racks[rack.Id] = drops;
        }
        return result;
    }
}

public sealed partial class HolderGraph
{
    // Only the two endpoints get fresh drops. Keep inferred links and pin
    // constraints local to this search, never in the shared graph.
    void EndpointLinks(DeviceInfo device,string? peerRack,string? pin,Dictionary<string,List<(string Id,double Cost)>> links)
    {
        List<(string Id,double Cost)> Edit(string id)
        {
            if(!links.TryGetValue(id,out var list))links[id]=list=new(edges[id]);
            return list;
        }
        void Unlink(string a,string b)
        {
            Edit(a).RemoveAll(e=>e.Id==b);
            Edit(b).RemoveAll(e=>e.Id==a);
        }
        if(device.RackId==null)
        {
            // A pinned panel hook is a departure point, not a waypoint on
            // the way to a different departure on the same short bar.
            if(pin!=null)
                foreach(var e in edges[pin])
                    if(holders[e.Id].SectionId==holders[pin].SectionId)Unlink(pin,e.Id);
            return;
        }
        if(!hooks.Racks.TryGetValue(device.RackId,out var drops))return;
        var rack=world.Racks.First(r=>r.Id==device.RackId);
        var angle=rack.Yaw*Math.PI/180;
        foreach(var guide in rackHooks[device.RackId])
        foreach(var (id,_) in edges[guide.Id])
        {
            var other=holders[id];
            if(other.RackId==device.RackId)continue;
            // A previous cable can teach a short diagonal to the next rack's
            // bank. Restrict both directions before the shortest-path search,
            // including the special clip-to-guide customer transition (#69).
            // Keep a demonstrated lateral run between the two endpoints.
            if(pin!=null || (other.RackId!=null ? other.RackId!=peerRack : !drops.Any(d=>d.Frame==id)))
            {
                Unlink(guide.Id,id);
                continue;
            }
            if(!other.Connector)continue;
            var x=other.Position.X-guide.Position.X;
            var z=other.Position.Z-guide.Position.Z;
            Align(guide.Id,id,Math.Abs(x*Math.Cos(angle)-z*Math.Sin(angle)));
        }
        foreach(var drop in drops)
        {
            if(pin!=null&&pin!=drop.Frame)continue;
            Join(links,drop.Guide,drop.Frame);
            Align(drop.Guide,drop.Frame,drop.Offset);
        }
        // Prefer nearly straight drops to diagonal learned shortcuts. The
        // quoted length and cost use only the real positions in Planner.Build.
        void Align(string guide,string frame,double offset)
        {
            var score=holders[guide].Position.Distance(holders[frame].Position)+2*offset;
            Set(guide,frame);Set(frame,guide);
            void Set(string a,string b)
            {
                var list=Edit(a);
                var i=list.FindIndex(e=>e.Id==b);
                if(i>=0)list[i]=(b,score);
            }
        }
    }
}
