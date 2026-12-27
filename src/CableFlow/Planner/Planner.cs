using System.Text.Json;
using System.Text.RegularExpressions;

namespace RackAutoCableFix.Wiring;

public static class Planner
{
    public sealed record RoutePreview(PlannedWire? Wire,string? Error,RouteProblem? Problem);
    public static RoutePreview PreviewRoute(WorldInfo world,IReadOnlyDictionary<string,SectionRule> rules,WireRequest request,
        IReadOnlyList<CablePreset> presets,Func<HolderGraph> graphFactory,string capturedHash)
    {
        var preview=Build(world,rules,new[]{request},presets,graphFactory,capturedHash);
        var row=preview.Reviews![0];
        return new(preview.Wires.SingleOrDefault(),row.Skipped?"These ports are already connected.":row.Error,row.Problem);
    }
    public static string RulesHash(IReadOnlyDictionary<string,SectionRule> rules) => WorldInfo.Hash(JsonSerializer.Serialize(rules.OrderBy(p=>p.Key).Select(p=>new{p.Key,p.Value})));
    public static WiringPlan Build(WorldInfo world,IReadOnlyDictionary<string,SectionRule> rules,IEnumerable<WireRequest> requests,IReadOnlyList<CablePreset>? presets=null,Func<HolderGraph>? graphFactory=null,string? capturedHash=null)
    {
        var ports=world.Ports.ToDictionary(p=>p.Id);var devices=world.Devices.ToDictionary(d=>d.Id);var holders=world.Holders.ToDictionary(h=>h.Id);
        HolderGraph? graph=null,localGraph=null;var result=new List<PlannedWire>();var errors=new List<string>();var skipped=new List<string>();var reserved=new HashSet<string>();var reviews=new List<WireReview>();
        var inputs=requests.ToArray();if(inputs.Length>512)throw new ArgumentException("Plan at most 512 connections at a time.");
        for(var requestIndex=0;requestIndex<inputs.Length;requestIndex++)
        {
            var request=inputs[requestIndex];
            try
            {
                if(!ports.TryGetValue(request.A,out var a)||!ports.TryGetValue(request.B,out var b))throw new ArgumentException("Port no longer exists.");
                if(a.DeviceId==b.DeviceId)throw new ArgumentException("A device cannot be connected to itself.");
                if(world.Wires.Any(w=>w.A==a.Id&&w.B==b.Id||w.A==b.Id&&w.B==a.Id)){skipped.Add($"{a.Id} ↔ {b.Id}: already connected.");reviews.Add(new(requestIndex,Skipped:true));continue;}
                if(a.CableId>=0||b.CableId>=0||reserved.Contains(a.Id)||reserved.Contains(b.Id))throw new ArgumentException("A port is occupied or already reserved in this plan.");
                var reference=request.ReferenceCable is int rid ? world.Wires.SingleOrDefault(w=>w.Id==rid) : null;
                if(request.ReferenceCable!=null&&reference==null)throw new ArgumentException("Reference cable no longer exists.");
                var medium=request.Medium??reference?.Medium??(a.ModuleId>=0||a.Family<0?a.Medium:b.Medium);
                bool Carries(PortInfo port)=>port.ModuleId>=0||port.Family<0?port.Medium==medium:world.Modules.Any(m=>m.Family==port.Family&&m.Medium==medium);
                if(!Carries(a)||!Carries(b))throw new ArgumentException("The ports cannot carry the selected cable medium.");
                if(reference!=null&&reference.Medium!=medium)throw new ArgumentException("Reference medium does not match the selected cable medium.");
                var color=request.Color??reference?.Color;
                if(color==null||!Regex.IsMatch(color,"^#[0-9a-fA-F]{6}$"))throw new ArgumentException("Choose a known cable color or a reference cable.");
                var role=request.Role??PresetCatalog.RoleFor(presets??PresetCatalog.Defaults(),medium,color);
                if(!Enum.IsDefined(typeof(CableRole),role))throw new ArgumentException("Choose a valid cable role.");
                var da=devices[a.DeviceId];var db=devices[b.DeviceId];
                // Customer means a physical customer wall lead, never merely a
                // VLAN, server assignment, or packets carried on a trunk.
                var customer=da.Kind=="customer"||db.Kind=="customer";
                var pinned=request.StartHook!=null||request.EndHook!=null;
                var localServer=!pinned&&!request.ExactRoute&&(request.Via==null||request.Via.Length==0)&&da.RackId!=null&&da.RackId==db.RackId&&role!=CableRole.Any&&
                    (da.Kind=="server"&&db.Kind=="switch"||db.Kind=="server"&&da.Kind=="switch");
                var route=!pinned&&!request.ExactRoute&&(request.Via==null||request.Via.Length==0)&&HolderGraph.DirectWithinRack(world,a,b,da,db,reference)?Array.Empty<string>():
                    (localServer||HolderGraph.IsSan(da)&&HolderGraph.IsSan(db)?(localGraph??=new HolderGraph(world,rules,true)):(graph??=graphFactory?.Invoke()??new HolderGraph(world,rules))).Find(a,b,da,db,medium,customer,reference,request.Via,request.ExactRoute,role,request.StartHook,request.EndHook);
                var modules=new List<InsertModule>();var wanted=reference?.Speed??0;
                double Speed(PortInfo port)
                {
                    if(port.ModuleId>=0||port.Family<0)return port.Speed;
                    var choices=world.Modules.Where(m=>m.Family==port.Family&&m.Medium==medium).ToArray();
                    var choice=choices.Where(m=>m.Speed>=wanted).OrderBy(m=>m.Price).ThenBy(m=>m.Id).FirstOrDefault();
                    if(choice==null)throw new InvalidOperationException("No purchasable compatible module meets the reference speed.");
                    modules.Add(new(port.Id,choice.Id,choice.Price));return choice.Speed;
                }
                var capacity=Math.Min(Speed(a),Speed(b));
                if(capacity<=0||capacity+0.00001<wanted)throw new InvalidOperationException("Installed modules are slower than the reference cable.");
                var positions=new[]{a.Position}.Concat(route.Select(id=>holders[id].Position)).Append(b.Position).ToArray();
                var length=0d;for(var i=1;i<positions.Length;i++)length+=positions[i-1].Distance(positions[i]);
                // Native bends can increase length slightly. Quote a fixed
                // visible allowance; commit never charges more than this quote.
                length=Math.Max(.01,length*1.05);
                if(!world.CablePrices.TryGetValue(medium,out var price))throw new InvalidOperationException("No purchasable cable reel for this medium.");
                result.Add(new(a.Id,b.Id,color.ToUpperInvariant(),medium,customer,route,modules.ToArray(),length,length*price,capacity,request.ReferenceCable,request.Via,request.ExactRoute,role));
                reviews.Add(new(requestIndex,result.Count-1));
                reserved.Add(a.Id);reserved.Add(b.Id);
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException)
            {
                errors.Add($"{request.A} ↔ {request.B}: {ex.Message}");
                reviews.Add(new(requestIndex,Error:ex.Message,Problem:(ex as RouteFailure)?.Problem));
            }
        }
        return new(capturedHash??world.Fingerprint(),RulesHash(rules),result.ToArray(),skipped.ToArray(),errors.ToArray(),inputs,reviews.ToArray());
    }

    // Only matched neighbouring server switches get a relative default.
    // Explicit overrides (including retaining the old switch) always win.
    public static WireRequest[] FromRack(WorldInfo world,TemplateRequest template,bool bottomUp=false)
    {
        if(template.ReferenceRack==template.TargetRack)throw new ArgumentException("Choose a different target rack.");
        var source=world.Devices.Where(d=>d.RackId==template.ReferenceRack).ToArray();
        var target=world.Devices.Where(d=>d.RackId==template.TargetRack).ToArray();
        if(source.Length==0||target.Length==0)throw new ArgumentException("Both racks must contain equipment.");
        // HBA cards are server attachments: their count may change with the
        // server count, just like ordinary NICs. They are not fixed rack gear.
        static bool ServerEndpoint(DeviceInfo d)=>d.Kind is "server" or "hba";
        var mapping=new Dictionary<string,string>();
        foreach(var group in source.Where(d=>!ServerEndpoint(d)).GroupBy(d=>d.Kind+"|"+d.Model))
        {
            var from=group.OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id).ToArray();
            var to=target.Where(d=>d.Kind+"|"+d.Model==group.Key).OrderByDescending(d=>d.Position.Y).ThenBy(d=>d.Id).ToArray();
            // A switch-only rack can receive its uplinks before servers arrive.
            if(to.Length==0)continue;
            if(to.Length!=from.Length)throw new ArgumentException("Reference and target counts differ for "+group.Key+". Choose a matching template.");
            for(var i=0;i<from.Length;i++)mapping[from[i].Id]=to[i].Id;
        }
        foreach(var pair in RackPairs.Suggest(world,template.ReferenceRack,template.TargetRack))
            mapping[pair.Key]=pair.Value;
        foreach(var pair in template.PeerOverrides??new())
        {
            var original=world.Devices.SingleOrDefault(d=>d.Id==pair.Key)??throw new ArgumentException("Unknown original peer.");
            var replacement=world.Devices.SingleOrDefault(d=>d.Id==pair.Value)??throw new ArgumentException("Unknown replacement peer.");
            if(original.Kind!=replacement.Kind||original.Model!=replacement.Model)throw new ArgumentException("A replacement peer must have the same role and port layout.");
            mapping[pair.Key]=pair.Value;
        }
        var ports=world.Ports.ToDictionary(p=>p.Id);var used=new HashSet<string>();var result=new List<WireRequest>();
        foreach(var wire in world.Wires.OrderBy(w=>w.Id))
        {
            var a=ports[wire.A];var b=ports[wire.B];
            if(world.Devices.Any(d=>ServerEndpoint(d)&&(d.Id==a.DeviceId||d.Id==b.DeviceId)))continue;
            if(!source.Any(d=>d.Id==a.DeviceId||d.Id==b.DeviceId))continue;
            if(source.Any(d=>d.Id==a.DeviceId)&&!mapping.ContainsKey(a.DeviceId)||source.Any(d=>d.Id==b.DeviceId)&&!mapping.ContainsKey(b.DeviceId))continue;
            PortInfo Pick(PortInfo old)
            {
                if(!mapping.TryGetValue(old.DeviceId,out var id))id=old.DeviceId;
                var candidates=world.Ports.Where(p=>p.DeviceId==id&&p.Medium==old.Medium&&!used.Contains(p.Id)).ToArray();
                var selected=candidates.FirstOrDefault(p=>p.Index==old.Index&&p.CableId<0)
                    ?? candidates.Where(p=>p.CableId<0).OrderBy(p=>p.Index).FirstOrDefault();
                return selected??throw new InvalidOperationException("Not enough free compatible ports on "+id+".");
            }
            // Existing target links satisfy the template by device peer and
            // color; never tear down or duplicate an already wired branch.
            var mappedA=mapping.GetValueOrDefault(a.DeviceId,a.DeviceId);var mappedB=mapping.GetValueOrDefault(b.DeviceId,b.DeviceId);
            var already=world.Wires.Count(w=>w.Medium==wire.Medium&&w.Color==wire.Color&&
                (ports[w.A].DeviceId==mappedA&&ports[w.B].DeviceId==mappedB||ports[w.B].DeviceId==mappedA&&ports[w.A].DeviceId==mappedB));
            var ordinal=world.Wires.Where(w=>w.Id<=wire.Id&&w.Medium==wire.Medium&&w.Color==wire.Color&&
                (ports[w.A].DeviceId==a.DeviceId&&ports[w.B].DeviceId==b.DeviceId||ports[w.B].DeviceId==a.DeviceId&&ports[w.A].DeviceId==b.DeviceId)).Count();
            if(already>=ordinal)continue;
            var pa=Pick(a);used.Add(pa.Id);var pb=Pick(b);used.Add(pb.Id);result.Add(new(pa.Id,pb.Id,wire.Id));
        }
        var targetServers=target.Where(ServerEndpoint);
        var racks=world.Racks.ToDictionary(r=>r.Id);
        var devices=world.Devices.ToDictionary(d=>d.Id);
        var serverWires=world.Wires.SelectMany(w=>new[]{(Node:ports[w.A].DeviceId,Wire:w),(Node:ports[w.B].DeviceId,Wire:w)})
            .ToLookup(item=>item.Node,item=>item.Wire);
        double Height(DeviceInfo d)=>d.Position.Y-(racks.GetValueOrDefault(d.RackId!)?.Position.Y??0);
        var pending=new List<(PortInfo Socket,string Switch,ExistingWire Wire,bool ServerIsA,bool Hba)>();
        foreach(var server in bottomUp?targetServers.OrderBy(d=>d.Position.Y):targetServers.OrderByDescending(d=>d.Position.Y))
        {
            var sample=source.Where(d=>d.Kind==server.Kind&&(server.Kind=="hba"||
                    (server.ServerType>=0?d.ServerType==server.ServerType:d.Model==server.Model)))
                .OrderByDescending(d=>serverWires[d.Id].Any())
                .ThenBy(d=>Math.Abs(Height(d)-Height(server)))
                .ThenByDescending(d=>serverWires[d.Id].Count()).ThenBy(d=>d.Id).FirstOrDefault();
            // An unused/new HBA must not prevent copying an Ethernet template.
            if(sample==null&&server.Kind=="hba")continue;
            if(sample==null)throw new ArgumentException("No reference server with the same hardware family as "+server.Name+".");
            foreach(var wire in serverWires[sample.Id].OrderBy(w=>w.Id))
            {
                var serverIsA=ports[wire.A].DeviceId==sample.Id;
                var oldServer=ports[serverIsA?wire.A:wire.B];var oldPeer=ports[serverIsA?wire.B:wire.A];
                if(!mapping.TryGetValue(oldPeer.DeviceId,out var peer))throw new ArgumentException("Map the reference server's switch before copying its wiring.");
                var socket=world.Ports.SingleOrDefault(p=>p.DeviceId==server.Id&&p.Index==oldServer.Index&&p.Medium==oldServer.Medium)
                    ??throw new ArgumentException("The target server's port layout does not match the reference family.");
                if(world.Wires.Any(w=>(w.A==socket.Id&&ports[w.B].DeviceId==peer)||(w.B==socket.Id&&ports[w.A].DeviceId==peer)))continue;
                if(socket.CableId>=0||used.Contains(socket.Id))throw new InvalidOperationException("Server port "+socket.Id+" is already occupied. Existing cabling is retained.");
                used.Add(socket.Id);
                pending.Add((socket,peer,wire,serverIsA,server.Kind=="hba"));
            }
        }
        // Reserve only genuinely usable ports. Allocate faster requests first
        // within each switch, preserving server order for equal speeds.
        var assignments=new Dictionary<string,string>();
        var free=world.Ports.Where(p=>p.CableId<0&&!used.Contains(p.Id)).ToLookup(p=>p.DeviceId);
        foreach(var group in pending.GroupBy(link=>(link.Switch,link.Wire.Medium)))
        {
            var (peer,medium)=group.Key;
            var count=0;
            foreach(var link in group.OrderByDescending(l=>l.Wire.Speed))
            {
                var destination=free[peer].Where(p=>!used.Contains(p.Id) && (p.Family<0 || p.ModuleId>=0
                    ? p.Medium==medium && p.Speed+.00001>=link.Wire.Speed
                    : world.Modules.Any(m=>m.Family==p.Family&&m.Medium==medium&&m.Speed>=link.Wire.Speed)))
                    .OrderBy(p=>p.Medium==medium?0:1)
                    .ThenBy(p=>link.Hba?-p.Index:p.Index).FirstOrDefault();
                if(destination==null) continue;
                assignments.Add(link.Socket.Id,destination.Id);
                used.Add(destination.Id);
                count++;
            }
            if(count!=group.Count())throw new InvalidOperationException(
                $"{devices[peer].Name} can serve only {count} of {group.Count()} new {medium} connections. Choose another switch or free compatible ports.");
        }
        foreach(var link in pending)
        {
            var destination=assignments[link.Socket.Id];
            result.Add(new(link.ServerIsA?link.Socket.Id:destination,link.ServerIsA?destination:link.Socket.Id,link.Wire.Id));
        }
        return result.ToArray();
    }
}
