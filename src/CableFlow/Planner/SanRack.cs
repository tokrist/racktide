namespace RackAutoCableFix.Wiring;

[Flags]
public enum ShortcutModifiers { None=0, Alt=1, Shift=2, Control=4 }

public readonly record struct ShortcutSpec(ShortcutModifiers Modifiers,string KeyName)
{
    public bool IsNone=>string.IsNullOrEmpty(KeyName)||KeyName.Equals("None",StringComparison.OrdinalIgnoreCase);
    public string Display=>IsNone?"None":
        (Modifiers.HasFlag(ShortcutModifiers.Control)?"Ctrl+":"")+
        (Modifiers.HasFlag(ShortcutModifiers.Alt)?"Alt+":"")+
        (Modifiers.HasFlag(ShortcutModifiers.Shift)?"Shift+":"")+KeyName;
    public static ShortcutSpec Parse(string? text,ShortcutSpec fallback)
    {
        if(string.IsNullOrWhiteSpace(text))return fallback;
        var parts=text.Split('+',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(parts.Length==0)return fallback;
        var mods=ShortcutModifiers.None;string? key=null;
        foreach(var part in parts)
        {
            if(part.Equals("Alt",StringComparison.OrdinalIgnoreCase))mods|=ShortcutModifiers.Alt;
            else if(part.Equals("Shift",StringComparison.OrdinalIgnoreCase))mods|=ShortcutModifiers.Shift;
            else if(part.Equals("Ctrl",StringComparison.OrdinalIgnoreCase)||part.Equals("Control",StringComparison.OrdinalIgnoreCase))mods|=ShortcutModifiers.Control;
            else if(key==null)key=part;
            else return fallback;
        }
        if(string.IsNullOrEmpty(key))return fallback;
        if(key.Equals("None",StringComparison.OrdinalIgnoreCase))return new(ShortcutModifiers.None,"None");
        return new(mods,key);
    }
    public bool Matches(ShortcutModifiers active)=>!IsNone&&active==Modifiers;
}

// SAN rack template: storage boxes, two storage switches (upper = fabric A,
// lower = fabric B) and servers with HBA cards, all inside one rack.
// Boxes take free ports from the low end of each switch; HBAs take the high end.
public static class SanRack
{
    static bool SanKind(string kind)=>kind is "storagebox" or "storageswitch" or "hba";
    // Right is viewed from the equipment's cable face. Use real port depth,
    // rather than the rack pivot or a fixed world axis, for rotated/modded racks.
    public static HashSet<string> Guide(WorldInfo world,string rack,CableRole role)
    {
        var r=world.Racks.Single(x=>x.Id==rack);var angle=r.Yaw*Math.PI/180;
        V3 Local(V3 p){var x=p.X-r.Position.X;var z=p.Z-r.Position.Z;return new(x*Math.Cos(angle)-z*Math.Sin(angle),p.Y,x*Math.Sin(angle)+z*Math.Cos(angle));}
        var all=world.Holders.Where(h=>h.RackId==rack&&!h.Connector).ToArray();
        if(all.Length==0)throw new InvalidOperationException("This rack has no SAN cable guides.");
        var center=(all.Min(h=>Local(h.Position).X)+all.Max(h=>Local(h.Position).X))/2;
        var devices=world.Devices.Where(d=>d.RackId==rack&&SanKind(d.Kind)).ToDictionary(d=>d.Id);
        var depth=world.Ports.Where(p=>devices.ContainsKey(p.DeviceId)).Select(p=>Local(p.Position).Z-Local(devices[p.DeviceId].Position).Z).Where(z=>Math.Abs(z)>.02).ToArray();
        var right=depth.Length==0?1:-Math.Sign(depth.Sum());if(right==0)right=1;
        var columns=all.GroupBy(h=>{var p=Local(h.Position);return(h.SectionId,X:Math.Round(p.X/.004),Z:Math.Round(p.Z/.004));})
            .Select(g=>new{Section=g.Key.SectionId,Point=Local(g.First().Position),Ids=g.Select(h=>h.Id).ToHashSet(),Count=g.Count()})
            .Where(c=>c.Count>=2&&right*(c.Point.X-center)>.01).ToArray();
        var pair=columns.GroupBy(c=>c.Section).Where(g=>g.Count()>=2)
            .OrderBy(g=>g.Min(c=>Math.Abs(c.Point.X-center))).Select(g=>g.OrderBy(c=>right*(c.Point.X-center)).ThenBy(c=>c.Point.Z).Take(2).ToArray()).FirstOrDefault();
        if(pair==null)throw new InvalidOperationException("This rack needs two separate right-side SAN guides. Choose an explicit holder route.");
        return role==CableRole.Any?pair.SelectMany(c=>c.Ids).ToHashSet():pair[role==CableRole.Backup?1:0].Ids;
    }
    public static ExistingWire[] Connections(WorldInfo world,string rack)
    {
        var devices=world.Devices.ToDictionary(d=>d.Id);var ports=world.Ports.ToDictionary(p=>p.Id);
        bool Local(string id)=>ports.TryGetValue(id,out var p)&&devices.TryGetValue(p.DeviceId,out var d)&&d.RackId==rack&&SanKind(d.Kind);
        bool ToSwitch(string a,string b)=>devices[ports[b].DeviceId].Kind=="storageswitch"&&devices[ports[a].DeviceId].Kind!="storageswitch";
        return world.Wires.Where(w=>Local(w.A)&&Local(w.B)&&(ToSwitch(w.A,w.B)||ToSwitch(w.B,w.A))).ToArray();
    }
    public static WireRequest[] Connect(WorldInfo world,string rack,IReadOnlyList<CablePreset> presets,bool allowEmpty=false)
    {
        if(!world.Racks.Any(r=>r.Id==rack))throw new ArgumentException("Select a placed rack.");
        var inRack=world.Devices.Where(d=>d.RackId==rack).ToArray();
        var boxes=inRack.Where(d=>d.Kind=="storagebox").OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id,StringComparer.Ordinal).ToArray();
        var switches=inRack.Where(d=>d.Kind=="storageswitch").OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id).ToArray();
        var hbas=inRack.Where(d=>d.Kind=="hba").OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id).ToArray();
        if(switches.Length!=2)throw new ArgumentException("A SAN rack needs exactly two storage switches (found "+switches.Length+").");
        var portsByDevice=world.Ports.ToLookup(p=>p.DeviceId);
        PortInfo[] Ports(DeviceInfo d)=>portsByDevice[d.Id].OrderBy(p=>p.Index).ToArray();
        var free=switches.Select(d=>new LinkedList<PortInfo>(Ports(d).Where(p=>p.CableId<0))).ToArray();
        CablePreset Preset(CableRole role)=>presets.FirstOrDefault(p=>p.Medium==Medium.FC&&p.Role==role)??throw new InvalidOperationException("Create a "+role+" preset for FC first.");
        var result=new List<WireRequest>();
        void Wire(DeviceInfo device,PortInfo source,int side,bool fromHighEnd)
        {
            if(source.CableId>=0)return;
            var available=free[side];
            var target=fromHighEnd?available.Last:available.First;
            if(target==null)throw new InvalidOperationException($"No free port on {switches[side].Name} for {device.Name}.");
            available.Remove(target);
            var role=side==0?CableRole.Primary:CableRole.Backup;
            result.Add(new(source.Id,target.Value.Id,Color:Preset(role).Color,Medium:Medium.FC,Role:role));
        }
        foreach(var box in boxes)
        {
            var boxPorts=Ports(box);
            for(var i=0;i<boxPorts.Length;i++)
                Wire(box,boxPorts[i],i<boxPorts.Length/2?0:1,fromHighEnd:false);
        }
        foreach(var hba in hbas)
        {
            var hp=Ports(hba);
            for(var side=0;side<2&&side<hp.Length;side++)
                Wire(hba,hp[side],side,fromHighEnd:true);
        }
        if(result.Count==0&&!allowEmpty)throw new InvalidOperationException("Nothing to connect: the SAN ports in this rack are already cabled.");
        return result.ToArray();
    }
}
