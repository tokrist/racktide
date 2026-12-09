namespace RackAutoCableFix.Wiring;

public sealed class RackShortcutLatch
{
    bool held,requested;long last=-1000;
    public void KeyEvent(bool down){if(!down)held=false;else if(!held){held=true;requested=true;}}
    public bool Consume(bool pressed,bool released,long now)
    {
        var fire=requested||pressed;requested=false;if(released)held=false;
        if(!fire||now-last<250)return false;last=now;return true;
    }
}

// Detached planning only. Never guesses a distribution peer or edits uplinks.
public static class ServerRack
{
    // Both native scoped captures and detached reference snapshots use these
    // boundaries. A local cable's path must not skip an uncaptured foreign hook.
    public static WorldInfo Scope(WorldInfo world,string rack)
    {
        var racks=world.Racks.Where(r=>r.Id==rack).ToArray();
        if(racks.Length!=1)throw new ArgumentException("Select one placed rack.");
        var devices=world.Devices.Where(d=>d.RackId==rack).ToArray();var deviceIds=devices.Select(d=>d.Id).ToHashSet();
        var ports=world.Ports.Where(p=>deviceIds.Contains(p.DeviceId)).ToArray();var portIds=ports.Select(p=>p.Id).ToHashSet();
        var holders=world.Holders.Where(h=>h.RackId==rack).ToArray();var holderIds=holders.Select(h=>h.Id).ToHashSet();
        var wires=world.Wires.Where(w=>portIds.Contains(w.A)&&portIds.Contains(w.B))
            .Select(w=>w.Holders.All(holderIds.Contains)?w:w with{Holders=Array.Empty<string>(),Direct=false}).ToArray();
        var sections=holders.Select(h=>h.SectionId).ToHashSet();
        var edges=wires.SelectMany(w=>w.Holders.Zip(w.Holders.Skip(1),(a,b)=>string.CompareOrdinal(a,b)<0?(a,b):(b,a)))
            .Where(e=>e.Item1!=e.Item2).Distinct().OrderBy(e=>e.Item1,StringComparer.Ordinal).ThenBy(e=>e.Item2,StringComparer.Ordinal).Select(e=>new EdgeInfo(e.Item1,e.Item2)).ToArray();
        return world with{Racks=racks,Devices=devices,Ports=ports,Holders=holders,Sections=world.Sections.Where(s=>sections.Contains(s.Id)).ToArray(),Wires=wires,Edges=edges,Lanes=Array.Empty<LaneInfo>()};
    }
    // Keep the two local server links on separate real vertical hook columns.
    // A demonstrated separated pair wins over a geometry-only default; neither
    // device names nor a particular rack prefab are required.
    public static HashSet<string> Guide(WorldInfo world,string rack,CableRole role,PortInfo a,PortInfo b)
    {
        var racks=world.Racks.ToDictionary(r=>r.Id);var ports=world.Ports.ToDictionary(p=>p.Id);var devices=world.Devices.ToDictionary(d=>d.Id);
        V3 Local(V3 p,string id){var r=racks[id];var angle=r.Yaw*Math.PI/180;var x=p.X-r.Position.X;var z=p.Z-r.Position.Z;return new(x*Math.Cos(angle)-z*Math.Sin(angle),0,x*Math.Sin(angle)+z*Math.Cos(angle));}
        var columns=world.Holders.Where(h=>h.RackId==rack).GroupBy(h=>{var p=Local(h.Position,rack);return(h.SectionId,X:Math.Round(p.X/.004),Z:Math.Round(p.Z/.004));})
            .Select(g=>new{Section=g.Key.SectionId,Point=Local(g.First().Position,rack),Ids=g.Select(h=>h.Id).ToHashSet(),Count=g.Count()}).Where(g=>g.Count>=2).ToArray();
        if(columns.Length==0)throw new InvalidOperationException("This rack has no vertical cable guide. Choose an explicit holder route.");
        var holderMap=world.Holders.ToDictionary(h=>h.Id);var examples=new List<(V3 Primary,V3 Backup,double Priority)>();
        foreach(var server in world.Devices.Where(d=>d.Kind=="server"&&d.RackId!=null&&racks.ContainsKey(d.RackId)))
        {
            V3? Rail(int index){var wire=world.Wires.FirstOrDefault(w=>ports.TryGetValue(w.A,out var x)&&ports.TryGetValue(w.B,out var y)&&
                (x.DeviceId==server.Id&&x.Index==index&&devices[y.DeviceId].Kind=="switch"||y.DeviceId==server.Id&&y.Index==index&&devices[x.DeviceId].Kind=="switch"));
                if(wire==null)return null;var hs=wire.Holders.Where(holderMap.ContainsKey).Select(id=>holderMap[id]).Where(h=>h.RackId==server.RackId).ToArray();
                return hs.Length==0?null:hs.GroupBy(h=>{var p=Local(h.Position,server.RackId!);return(Math.Round(p.X/.004),Math.Round(p.Z/.004));}).OrderByDescending(g=>g.Count()).Select(g=>Local(g.First().Position,server.RackId!)).First();}
            var primary=Rail(0);var backup=Rail(1);if(primary==null||backup==null||primary.Distance(backup)<.008)continue;
            examples.Add((primary,backup,server.RackId==rack?0:1));
        }
        var learned=examples.Select(e=>{
            var primary=columns.MinBy(c=>c.Point.Distance(e.Primary))!;
            var backup=columns.Where(c=>c!=primary).MinBy(c=>c.Point.Distance(e.Backup));
            return new{Primary=primary,Backup=backup,First=primary.Point.Distance(e.Primary),Second=backup?.Point.Distance(e.Backup)??double.PositiveInfinity,e.Priority};
        }).Where(x=>x.First<.04&&x.Second<.04).OrderBy(x=>x.Priority).ThenBy(x=>x.First+x.Second).FirstOrDefault();
        if(learned!=null)return role==CableRole.Backup?learned.Backup!.Ids:learned.Primary.Ids;
        var pa=Local(a.Position,rack);var pb=Local(b.Position,rack);
        var section=columns.GroupBy(c=>c.Section).OrderBy(g=>g.Min(c=>c.Point.Distance(pa)+c.Point.Distance(pb))).First();
        var ordered=section.OrderByDescending(c=>c.Point.X*c.Point.X+c.Point.Z*c.Point.Z).ToArray();
        if(role==CableRole.Backup&&ordered.Length<2)throw new InvalidOperationException("This rack has no separate backup cable guide. Choose an explicit holder route.");
        return ordered[role==CableRole.Backup?1:0].Ids;
    }
    public static ExistingWire[] Connections(WorldInfo world,string rack)
    {
        var devices=world.Devices.ToDictionary(d=>d.Id);var ports=world.Ports.ToDictionary(p=>p.Id);
        bool Pair(string a,string b)=>ports.TryGetValue(a,out var pa)&&ports.TryGetValue(b,out var pb)&&
            devices[pa.DeviceId].RackId==rack&&devices[pb.DeviceId].RackId==rack&&devices[pa.DeviceId].Kind=="server"&&devices[pb.DeviceId].Kind=="switch";
        return world.Wires.Where(w=>Pair(w.A,w.B)||Pair(w.B,w.A)).ToArray();
    }
    public static WireRequest[] Connect(WorldInfo world,string rack,IReadOnlyList<CablePreset> presets)
    {
        if(!world.Racks.Any(r=>r.Id==rack))throw new ArgumentException("Select a placed rack.");
        var servers=world.Devices.Where(d=>d.RackId==rack&&d.Kind=="server").OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id).ToArray();
        if(servers.Length==0)throw new ArgumentException("There are no servers in this rack.");
        var pp=world.Ports.ToDictionary(p=>p.Id);
        Medium[] Media(PortInfo p)=>p.Family<0||p.ModuleId>=0?new[]{p.Medium}:world.Modules.Where(m=>m.Family==p.Family).Select(m=>m.Medium).Distinct().ToArray();
        var serverPorts=world.Ports.Where(p=>servers.Any(s=>s.Id==p.DeviceId)).ToArray();
        var switches=world.Devices.Where(d=>d.RackId==rack&&d.Kind=="switch"&&world.Ports.Any(p=>p.DeviceId==d.Id&&serverPorts.Any(s=>Media(s).Intersect(Media(p)).Any())))
            .OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id).ToArray();
        if(switches.Length==0)throw new ArgumentException("No compatible access switch in this rack.");
        if(switches.Length>2)throw new ArgumentException("More than two compatible switches: choose the ports explicitly in the workspace.");
        var wires=Connections(world,rack);
        // Retain the established primary/backup switch order in a partial rack.
        if(switches.Length==2)
        {
            int Votes(string id)=>wires.Count(w=>(pp[w.A].DeviceId==id&&pp[w.B].Index==0)||(pp[w.B].DeviceId==id&&pp[w.A].Index==0));
            if(Votes(switches[1].Id)>Votes(switches[0].Id))(switches[0],switches[1])=(switches[1],switches[0]);
        }
        var result=new List<WireRequest>();var used=new HashSet<string>();
        foreach(var server in servers)
        {
            var sockets=serverPorts.Where(p=>p.DeviceId==server.Id).OrderBy(p=>p.Index).ToArray();
            var connected=wires.Where(w=>pp[w.A].DeviceId==server.Id||pp[w.B].DeviceId==server.Id)
                .Select(w=>pp[pp[w.A].DeviceId==server.Id?w.B:w.A].DeviceId).ToHashSet();
            for(var i=0;i<Math.Min(switches.Length,sockets.Length);i++)
            {
                var socket=sockets[i];if(socket.CableId>=0)continue;
                var peer=switches[i];if(connected.Contains(peer.Id))peer=switches.FirstOrDefault(d=>!connected.Contains(d.Id))!;
                if(peer==null)continue;
                var candidates=world.Ports.Where(p=>p.DeviceId==peer.Id&&p.CableId<0&&!used.Contains(p.Id)).OrderBy(p=>p.Family<0?0:1).ThenBy(p=>p.Index);
                var match=candidates.SelectMany(p=>Media(socket).Intersect(Media(p)).Select(m=>(Port:p,Medium:m))).FirstOrDefault();
                if(match.Port==null)throw new InvalidOperationException("Not enough compatible free ports on "+peer.Name+".");
                var role=i==0?CableRole.Primary:CableRole.Backup;
                var preset=presets.FirstOrDefault(p=>p.Medium==match.Medium&&p.Role==role)??throw new InvalidOperationException("Create a "+role+" preset for "+match.Medium+" first.");
                result.Add(new(socket.Id,match.Port.Id,Color:preset.Color,Medium:match.Medium,Role:role));used.Add(match.Port.Id);connected.Add(peer.Id);
            }
        }
        return result.ToArray();
    }
}
