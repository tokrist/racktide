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
