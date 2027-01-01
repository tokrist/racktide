namespace RackAutoCableFix.Wiring;

internal sealed class RouteFailure : InvalidOperationException
{
    public RouteProblem Problem {get;}
    public RouteFailure(string message,RouteProblem problem):base(message)=>Problem=problem;
}

// Operates only on captured values, never Unity objects. There is deliberately no
// straight-line fallback: an unavailable permitted overhead route is an error.
public sealed partial class HolderGraph
{
    public static bool DirectWithinRack(WorldInfo world,PortInfo a,PortInfo b,DeviceInfo da,DeviceInfo db,ExistingWire? reference)
    {
        if(IsSan(da)||IsSan(db))return false;
        if(da.RackId==null||da.RackId!=db.RackId)return false;
        if(reference?.Direct==true)return true;
        if(reference!=null)return false;
        bool NetworkDevice(DeviceInfo d)=>d.Kind is "switch" or "router" or "firewall" or "patchpanel";
        if(!NetworkDevice(da)||!NetworkDevice(db)||Math.Abs(a.Position.Y-b.Position.Y)>.14||a.Position.Distance(b.Position)>.75)return false;
        var angle=(world.Racks.FirstOrDefault(r=>r.Id==da.RackId)?.Yaw??0)*Math.PI/180;
        var depth=(a.Position.X-b.Position.X)*Math.Sin(angle)+(a.Position.Z-b.Position.Z)*Math.Cos(angle);
        return Math.Abs(depth)<.035;
    }
    readonly Dictionary<string,HolderInfo> holders;
    readonly ILookup<string,HolderInfo> rackHooks;
    readonly Dictionary<string,List<(string Id,double Cost)>> edges = new();
    readonly IReadOnlyDictionary<string,SectionRule> rules;
    readonly WorldInfo world;
    readonly TraceRecovery.Index traceIndex;
    readonly Dictionary<string,SectionInfo> sections;
    readonly Dictionary<string,LaneInfo[]> sectionLanes;
    readonly Dictionary<string,string> laneByHolder;
    readonly LaneInfo[] lanes;
    readonly HookLayout hooks;
    readonly Dictionary<string,string> opposite=new();
    readonly Dictionary<(string From,string To),string> crossingRules=new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,(int Cross,double Center)> sectionSides=new();
    readonly HashSet<string> regulatedClipSections;
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string,CableRole),HashSet<string>> serverGuides=new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string,CableRole),HashSet<string>> sanGuides=new();

    public HolderGraph(WorldInfo world,IReadOnlyDictionary<string,SectionRule> rules,bool rackOnly=false)
    {
        this.world=world;this.rules=rules; holders=world.Holders.Where(h=>!rackOnly||h.RackId!=null).ToDictionary(h=>h.Id);
        rackHooks=holders.Values.Where(h=>h.RackId!=null).ToLookup(h=>h.RackId!);
        traceIndex=new(holders.Values.ToArray(),.02);sections=world.Sections.ToDictionary(s=>s.Id);
        lanes=rackOnly?Array.Empty<LaneInfo>():world.Lanes??OverheadLanes.Build(world);
        hooks=rackOnly?new(new(),new(),Array.Empty<string>()):world.Hooks??HookLayout.Build(world,lanes);
        sectionLanes=lanes.GroupBy(l=>l.SectionId).ToDictionary(g=>g.Key,g=>g.ToArray());
        regulatedClipSections=lanes.Where(l=>rules.ContainsKey(l.Id)).Select(l=>l.SectionId).ToHashSet();
        laneByHolder=lanes.SelectMany(l=>l.Holders.Select(h=>(Holder:h,Lane:l.Id))).ToDictionary(x=>x.Holder,x=>x.Lane);
        foreach(var h in holders.Values) edges[h.Id]=new();
        foreach(var crossing in hooks.Crossings)
        {
            // Use the very same pairs as the map. Add still enforces the clip
            // requirement on regulated trays. A crossing never opens a hook.
            Add(crossing.A,crossing.B);
            if(FrameBypass(crossing.A,crossing.B))continue;
            opposite[crossing.A]=crossing.B;
            opposite[crossing.B]=crossing.A;
            if(!rules.ContainsKey(crossing.Id))continue;
            crossingRules[(crossing.A,crossing.B)]=crossing.Id;
            crossingRules[(crossing.B,crossing.A)]=crossing.Id;
        }
        foreach(var e in world.Edges) AddProven(e.A,e.B);
        // Only adjacent, collinear hooks on the same physical section may form
        // a new rail edge. Cross-section joins must touch, or be proven by an
        // existing physical cable. This avoids connecting nearby parallel trays.
        foreach(var group in holders.Values.GroupBy(h=>h.SectionId))
        {
            var list=group.ToArray();
            for(var axis=0;axis<3;axis++)
            {
                double Axis(HolderInfo h,int a) => a==0?h.Position.X:a==1?h.Position.Y:h.Position.Z;
                var at=axis;
                foreach(var line in list.GroupBy(h=>(Math.Round(Axis(h,(at+1)%3)/0.015),Math.Round(Axis(h,(at+2)%3)/0.015))))
                {
                    var sorted=line.OrderBy(h=>Axis(h,at)).ToArray();
                    for(var i=1;i<sorted.Length;i++) if(sorted[i].Position.Distance(sorted[i-1].Position)<=1.25) Add(sorted[i-1].Id,sorted[i].Id);
                }
            }
        }
        var cells=holders.Values.GroupBy(h=>(Math.Floor(h.Position.X/.08),Math.Floor(h.Position.Y/.08),Math.Floor(h.Position.Z/.08))).ToDictionary(g=>g.Key,g=>g.ToArray());
        foreach(var h in holders.Values)
        {
            var c=(Math.Floor(h.Position.X/.08),Math.Floor(h.Position.Y/.08),Math.Floor(h.Position.Z/.08));
            for(var x=-1;x<=1;x++)for(var y=-1;y<=1;y++)for(var z=-1;z<=1;z++)
                if(cells.TryGetValue((c.Item1+x,c.Item2+y,c.Item3+z),out var nearby))
                    foreach(var b in nearby) if(h.SectionId!=b.SectionId && h.Position.Distance(b.Position)<.06) Add(h.Id,b.Id);
        }
        // A clip sits above its own piece's support frame. These short
        // transitions enter real numbered lanes; support-frame travel itself
        // cannot bypass a regulated lane.
        foreach(var group in holders.Values.Where(h=>h.RackId==null).GroupBy(h=>h.SectionId))
        {
            var clips=group.Where(h=>!h.Connector&&laneByHolder.ContainsKey(h.Id)).ToArray();
            if(clips.Length==0)continue;
            var axis=Enumerable.Range(0,3).OrderByDescending(i=>clips.Max(h=>At(h.Position,i))-clips.Min(h=>At(h.Position,i))).First();
            foreach(var frame in group.Where(h=>h.Connector))
                foreach(var lane in sectionLanes.GetValueOrDefault(group.Key)??Array.Empty<LaneInfo>())
                {
                    var near=lane.Holders.Select(id=>holders[id]).MinBy(h=>Math.Abs(At(h.Position,axis)-At(frame.Position,axis)));
                    if(near!=null&&Math.Abs(At(near.Position,axis)-At(frame.Position,axis))<=.32&&
                        near.Position.Y-frame.Position.Y is >.02 and <.3&&near.Position.Distance(frame.Position)<=1.05)Add(frame.Id,near.Id);
                }
        }
        LearnRisers();
        customerTurns=new(CustomerTurns);

    }
    static double At(V3 p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;
    void LearnRisers()
    {
        var racks=world.Racks.ToDictionary(r=>r.Id);
        var recipes=new List<(double X,double Y,double Z)>();
        foreach(var edge in world.Edges)
        {
            if(!holders.TryGetValue(edge.A,out var a)||!holders.TryGetValue(edge.B,out var b))continue;
            if((a.RackId==null)==(b.RackId==null))continue;
            if(a.RackId==null)(a,b)=(b,a);
            if(!racks.TryGetValue(a.RackId!,out var rack)||a.Position.Distance(b.Position)>.75||b.Position.Y<=a.Position.Y)continue;
            var angle=-rack.Yaw*Math.PI/180;var x=b.Position.X-a.Position.X;var z=b.Position.Z-a.Position.Z;
            recipes.Add((x*Math.Cos(angle)+z*Math.Sin(angle),b.Position.Y-a.Position.Y,-x*Math.Sin(angle)+z*Math.Cos(angle)));
        }
        recipes=recipes.DistinctBy(r=>(Math.Round(r.X/.01),Math.Round(r.Y/.01),Math.Round(r.Z/.01))).ToList();
        var trayCells=holders.Values.Where(h=>h.RackId==null).GroupBy(h=>Cell(h.Position)).ToDictionary(g=>g.Key,g=>g.ToArray());
        static (int,int,int) Cell(V3 p)=>((int)Math.Floor(p.X/.12),(int)Math.Floor(p.Y/.12),(int)Math.Floor(p.Z/.12));
        IEnumerable<HolderInfo> Nearby(V3 p){var c=Cell(p);for(var x=-1;x<=1;x++)for(var y=-1;y<=1;y++)for(var z=-1;z<=1;z++)if(trayCells.TryGetValue((c.Item1+x,c.Item2+y,c.Item3+z),out var values))foreach(var v in values)yield return v;}
        foreach(var group in holders.Values.Where(h=>h.RackId!=null).GroupBy(h=>h.RackId!))
        {
            if(!racks.TryGetValue(group.Key,out var rack))continue;
            var top=group.Max(h=>h.Position.Y);var angle=rack.Yaw*Math.PI/180;
            foreach(var h in group.Where(h=>top-h.Position.Y<.02))foreach(var recipe in recipes)
            {
                var target=new V3(h.Position.X+recipe.X*Math.Cos(angle)+recipe.Z*Math.Sin(angle),h.Position.Y+recipe.Y,h.Position.Z-recipe.X*Math.Sin(angle)+recipe.Z*Math.Cos(angle));
                var match=Nearby(target).Where(b=>Math.Abs(b.Position.Y-target.Y)<.02&&h.Position.Distance(b.Position)<=.75).MinBy(b=>b.Position.Distance(target));
                // Reproduce a demonstrated short rack-to-rail transition only
                // when a real hook exists at the translated/rotated location.
                if(match!=null&&match.Position.Distance(target)<=.12)Add(h.Id,match.Id);
            }
        }
    }
    void AddProven(string a,string b)
    {
        if(!holders.TryGetValue(a,out var first)||!holders.TryGetValue(b,out var last))return;
        var dx=last.Position.X-first.Position.X;var dy=last.Position.Y-first.Position.Y;var dz=last.Position.Z-first.Position.Z;
        var length=dx*dx+dy*dy+dz*dz;
        // A vertical riser may pass a tray at another height without using
        // that tray. Split only horizontal runs along the overhead surface.
        if(length<.0625||Math.Abs(dy)>.02){Add(a,b);return;}
        var stops=new List<(string Id,double At)>{(a,0),(b,1)};
        foreach(var id in traceIndex.Find(new[]{first.Position,last.Position}))
        {
            var h=holders[id];
            if(h.Id==a||h.Id==b)continue;
            var x=h.Position.X-first.Position.X;var y=h.Position.Y-first.Position.Y;var z=h.Position.Z-first.Position.Z;
            var t=(x*dx+y*dy+z*dz)/length;
            if(t<=.001||t>=.999)continue;
            if(Math.Pow(x-t*dx,2)+Math.Pow(y-t*dy,2)+Math.Pow(z-t*dz,2)<.0004)stops.Add((h.Id,t));
        }
        var ordered=stops.OrderBy(s=>s.At).ToArray();for(var i=1;i<ordered.Length;i++)Add(ordered[i-1].Id,ordered[i].Id);
    }
    void Add(string a,string b)
    {
        if(a==b || !holders.ContainsKey(a) || !holders.ContainsKey(b))return;
        if(FrameBypass(a,b))return;
        var distance=Math.Max(.00001,holders[a].Position.Distance(holders[b].Position));
        if(!edges[a].Any(e=>e.Id==b)){edges[a].Add((b,distance));edges[b].Add((a,distance));}
    }
    bool OnRackSide(LaneInfo lane,DeviceInfo da,DeviceInfo db)
    {
        var section=sections[lane.SectionId];var angle=section.Yaw*Math.PI/180;
        V3 Local(V3 p){var x=p.X-section.Position.X;var z=p.Z-section.Position.Z;return new(x*Math.Cos(angle)-z*Math.Sin(angle),p.Y-section.Position.Y,x*Math.Sin(angle)+z*Math.Cos(angle));}
        V3 Anchor(string id)=>holders[id].LocalPosition??Local(holders[id].Position);
        double At(V3 p,int axis)=>axis==0?p.X:p.Z;
        if(!sectionSides.TryGetValue(section.Id,out var frame))
        {
            var points=sectionLanes[section.Id].SelectMany(l=>l.Holders).Distinct().Select(Anchor).ToArray();
            var cross=points.Max(p=>p.X)-points.Min(p=>p.X)>=points.Max(p=>p.Z)-points.Min(p=>p.Z)?2:0;
            frame=(cross,(points.Max(p=>At(p,cross))+points.Min(p=>At(p,cross)))/2);sectionSides[section.Id]=frame;
        }
        var side=lane.Holders.Average(id=>At(Anchor(id),frame.Cross))-frame.Center;
        if(Math.Abs(side)<.025)return true;
        // The endpoint rack nearest this physical piece determines its bank.
        // This keeps a distant distribution rack from selecting the opposite
        // bank beside the target row. Customer-only centre lanes need no bank.
        var endpoints=new[]{da.RackId,db.RackId}.Where(id=>id!=null).Distinct()
            .Select(id=>world.Racks.FirstOrDefault(r=>r.Id==id)).Where(r=>r!=null).Select(r=>Local(r!.Position)).ToArray();
        if(endpoints.Length==0)return false;
        var rack=endpoints.MinBy(p=>p.X*p.X+p.Z*p.Z)!;var rackSide=At(rack,frame.Cross)-frame.Center;
        return Math.Abs(rackSide)<.025||side*rackSide>0;
    }
    string? RuleKey(string id)
    {
        if(holders[id].RackId==null&&rules.ContainsKey(id))return id;
        if(laneByHolder.TryGetValue(id,out var lane)&&rules.ContainsKey(lane))return lane;
        var section=holders[id].SectionId;
        return rules.ContainsKey(section)?section:null;
    }
    bool Allowed(string id,Medium medium,bool customer,CableRole role)=>
        RuleKey(id) is not { } key||rules[key].Allows(medium,customer,role);
    bool FrameBypass(string a,string b)=>holders[a].Connector&&holders[b].Connector&&
        holders[a].SectionId==holders[b].SectionId&&regulatedClipSections.Contains(holders[a].SectionId);
    public static bool IsSan(DeviceInfo d)=>d.Kind is "storagebox" or "storageswitch" or "hba";
    public string[] Find(PortInfo a,PortInfo b,DeviceInfo da,DeviceInfo db,Medium medium,bool customer,ExistingWire? reference,string[]? via=null,bool exact=false,CableRole role=CableRole.Any,
        string? startHook=null,string? endHook=null)
    {
        var pinned=startHook!=null||endHook!=null;
        if(pinned&&(exact||IsSan(da)||IsSan(db)||da.RackId!=null&&da.RackId==db.RackId))
            throw new ArgumentException("Endpoint hooks require automatic routing between separate racks or panels.");
        HashSet<string>? guide=null;
        if(!exact&&(via==null||via.Length==0)&&da.RackId!=null&&da.RackId==db.RackId&&role!=CableRole.Any&&
            (da.Kind=="server"&&db.Kind=="switch"||db.Kind=="server"&&da.Kind=="switch"))
        {
            var key=(da.RackId,role);if(!serverGuides.TryGetValue(key,out guide))serverGuides[key]=guide=ServerRack.Guide(world,da.RackId,role,a,b);
        }
        var otherSide=(guide==null?lanes:Array.Empty<LaneInfo>()).Where(l=>
            (rules.GetValueOrDefault(l.Id)??rules.GetValueOrDefault(l.SectionId))?.SameSide==true&&!OnRackSide(l,da,db)).Select(l=>l.Id).ToHashSet();
        if(IsSan(da)!=IsSan(db))throw new InvalidOperationException("SAN ports can only connect to other SAN ports.");
        var sanRack=IsSan(da)?(da.RackId!=null&&da.RackId==db.RackId?da.RackId:throw new InvalidOperationException("SAN cables are planned only inside one rack.")):null;
        if(sanRack!=null&&medium!=Medium.FC)throw new InvalidOperationException("SAN connections require FC cable.");
        HashSet<string>? sanGuide=null;
        if(sanRack!=null&&!exact&&!sanGuides.TryGetValue((sanRack,role),out sanGuide))sanGuides[(sanRack,role)]=sanGuide=SanRack.Guide(world,sanRack,role);
        bool OnGuide(string id)=>(sanRack==null||holders[id].RackId==sanRack&&(sanGuide==null||sanGuide.Contains(id)))&&
            (guide==null||guide.Contains(id));
        bool Permitted(string id)=>OnGuide(id)&&Allowed(id,medium,customer,role)&&(!laneByHolder.TryGetValue(id,out var lane)||!otherSide.Contains(lane));
        string? DeniedCrossing(string from,string to)=>
            crossingRules.Count!=0&&crossingRules.TryGetValue((from,to),out var key)&&!rules[key].Allows(medium,customer,role)?key:null;
        bool RegulatedClip(string id)=>laneByHolder.TryGetValue(id,out var lane)&&regulatedClipSections.Contains(holders[id].SectionId);
        var route=new List<string>();
        string Location(string id)
        {
            var h=holders[id];
            var section=sections.GetValueOrDefault(h.SectionId);
            var lane=laneByHolder.TryGetValue(id,out var key)?sectionLanes[h.SectionId].First(l=>l.Id==key).Name:null;
            var name=h.RackId==null?section?.Name:world.Racks.FirstOrDefault(r=>r.Id==h.RackId)?.Name;
            return (name??"Holder")+(lane==null?"":" · "+lane)+FormattableString.Invariant($" (X {h.Position.X:0.##}, Z {h.Position.Z:0.##})");
        }
        RouteFailure Blocked(string id,string[] reached,bool more=false,string? crossing=null)
        {
            var lane=laneByHolder.GetValueOrDefault(id);
            var ruleId=crossing??RuleKey(id);
            var rule=ruleId==null?null:rules[ruleId];
            var reasons=new List<(string Kind,string Text)>();
            if(rule!=null&&!rule.Media.Contains(medium))reasons.Add(("medium",$"{medium} is not allowed"));
            if(rule!=null&&!(customer?rule.Customer:rule.Internal))reasons.Add(("class",customer?"Customer wall leads are not allowed":"Only customer wall leads are allowed"));
            if(rule!=null&&rule.Role!=CableRole.Any&&rule.Role!=role)reasons.Add(("role",$"Reserved for {rule.Role} cables"));
            if(lane!=null&&otherSide.Contains(lane))reasons.Add(("side","Reserved for racks on the other side"));
            if(!OnGuide(id))reasons.Add(("guide","Outside the required rack guide"));
            if(reasons[0].Kind=="side"&&lane!=null)ruleId=rules.ContainsKey(lane)?lane:holders[id].SectionId;
            var source=crossing!=null?"Crossing rule":ruleId==id?"Hook rule":lane!=null&&ruleId==lane?"Lane rule":reasons[0].Kind=="guide"?"Rack guide":"Section rule";
            var why=string.Join(". ",reasons.Select(r=>r.Text));
            var hint=more?"Further rules also block this path.":crossing!=null?"Choose another crossing or review its rule.":ruleId==id?"Choose another hook or review its rule.":"Choose a compatible lane or review its rule.";
            if(reasons[0].Kind=="guide")ruleId=null;
            return new($"{Location(id)}. {source} · {why}. {hint}",new(reasons[0].Kind,reached,id,RuleId:ruleId));
        }
        via??=Array.Empty<string>();
        // A proven rack-only path does not use a nearby overhead tray. Translate
        // accepts only guides on the two matching racks. Keep the actual anchor
        // and segment checks below, including forbidden crossings.
        if(!pinned && !exact && via.Length==0 && reference!=null && da.RackId!=db.RackId &&
            RackPairs.Translate(world,reference,a,b,da,db,holders,rackHooks) is { } copied)
        {
            via=copied;
            exact=true;
        }
        if(via.Length>64||via.Distinct().Count()!=via.Length)throw new ArgumentException("Choose at most 64 distinct route waypoints.");
        if(pinned&&via.Any(id=>id==startHook||id==endHook))throw new ArgumentException("Remove the endpoint hook from intermediate waypoints.");
        foreach(var id in via)
        {
            if(!holders.ContainsKey(id))throw new ArgumentException("A selected route waypoint no longer exists.");
            if(!Permitted(id))throw Blocked(id,Array.Empty<string>());
        }
        if(exact)
        {
            if(via.Length==0)throw new ArgumentException("Mark the complete holder route before using exact routing.");
            for(var i=1;i<via.Length;i++)
            {
                if(FrameBypass(via[i-1],via[i]))
                    throw new RouteFailure($"Follow a clip lane between the support frames on {Location(via[i])}.",new("clip",Array.Empty<string>(),via[i]));
                if(DeniedCrossing(via[i-1],via[i]) is { } crossing)
                    throw Blocked(via[i],via[..i],crossing:crossing);
            }
            var points=new[]{a.Position}.Concat(via.Select(id=>holders[id].Position)).Append(b.Position).ToArray();
            for(var i=1;i<points.Length;i++)
            {
                var start=points[i-1];var end=points[i];var dx=end.X-start.X;var dy=end.Y-start.Y;var dz=end.Z-start.Z;var length=dx*dx+dy*dy+dz*dz;
                if(length<.000001||Math.Abs(dy)>.02)continue;
                foreach(var h in holders.Values.Where(h=>h.RackId==null))
                {
                    var x=h.Position.X-start.X;var y=h.Position.Y-start.Y;var z=h.Position.Z-start.Z;var t=(x*dx+y*dy+z*dz)/length;
                    if(t>0&&t<1&&Math.Pow(x-t*dx,2)+Math.Pow(y-t*dy,2)+Math.Pow(z-t*dz,2)<.0004&&!Permitted(h.Id))
                        throw Blocked(h.Id,Array.Empty<string>());
                }
            }
            // Explicit map routing is the player's complete sequence of real
            // anchors, usable before any reference cables exist. It is never
            // an automatic fallback for a disconnected graph.
            return via;
        }
        // A proven direct connection is reproducible only within the same rack.
        if(via.Length==0&&DirectWithinRack(world,a,b,da,db,reference))return Array.Empty<string>();
        Dictionary<string,string>? facing=null;
        if(via.Length==0&&reference==null&&da.RackId!=db.RackId&&da.RackId!=null&&db.RackId!=null&&
            hooks.Racks.TryGetValue(da.RackId,out var near)&&hooks.Racks.TryGetValue(db.RackId,out var far))
        {
            foreach(var drop in near)
            {
                var frame=drop.Frame;
                if(startHook!=null&&startHook!=frame||!opposite.TryGetValue(frame,out var other))continue;
                if(endHook!=null&&endHook!=other||!far.Any(f=>f.Frame==other))continue;
                if(Permitted(frame)&&Permitted(other)&&DeniedCrossing(frame,other)==null)
                    (facing??=new())[frame]=other;
            }
        }
        (HolderInfo Holder,double Preference)[] Ends(PortInfo port,DeviceInfo device,bool start)
        {
            var pin=start?startHook:endHook;
            if(pin!=null)
            {
                var panel=device.RackId==null;
                var valid=panel?hooks.Panels.TryGetValue(device.Id,out var barIds)&&barIds.Contains(pin):
                    hooks.Racks.TryGetValue(device.RackId!,out var drops)&&drops.Any(d=>d.Frame==pin);
                if(!valid||!holders.TryGetValue(pin,out var hook))
                    throw new ArgumentException($"The selected {(start?"start":"end")} hook is not above {device.Name}. Choose another hook.");
                if(!Permitted(pin)&&(panel||rules.ContainsKey(pin)))throw Blocked(pin,Array.Empty<string>());
                if(panel)
                {
                    if(hook.Position.Distance(port.Position)>1.5||WallNormal(port,hook)==null)
                        throw new ArgumentException("The selected hook is outside the panel entry.");
                    return new[]{(hook,0d)};
                }
            }
            V3 preferred=port.Position;var directOverhead=false;var directSpan=0d;
            if(reference?.Holders.Length>0)
            {
                var key=start?reference.Holders[0]:reference.Holders[^1];
                if(holders.TryGetValue(key,out var old))
                {
                    var oldPort=world.Ports.First(p=>p.Id==(start?reference.A:reference.B));
                    var oldDevice=world.Devices.First(d=>d.Id==oldPort.DeviceId);
                    var oldRack=world.Racks.FirstOrDefault(r=>r.Id==oldDevice.RackId);
                    var newRack=world.Racks.FirstOrDefault(r=>r.Id==device.RackId);
                    var angle=((newRack?.Yaw??0)-(oldRack?.Yaw??0))*Math.PI/180;
                    var dx=old.Position.X-oldPort.Position.X;var dz=old.Position.Z-oldPort.Position.Z;
                    preferred=new(port.Position.X+dx*Math.Cos(angle)+dz*Math.Sin(angle),
                        port.Position.Y+old.Position.Y-oldPort.Position.Y,
                        port.Position.Z-dx*Math.Sin(angle)+dz*Math.Cos(angle));
                    directSpan=old.Position.Distance(oldPort.Position);
                    directOverhead=pin==null&&old.RackId==null&&oldDevice.RackId!=null&&directSpan<=1.5;
                }
            }
            // A top-of-rack port can demonstrably enter the overhead directly,
            // without a rack-side hook. Reproduce only that short translated
            // reference transition, rather than forcing it down the rack.
            // A translated reference must not put a port directly on a
            // neighbouring hook outside the endpoint's selectable bank.
            bool DirectEntry(HolderInfo h)=>directOverhead&&h.RackId==null&&
                h.Position.Distance(preferred)<=.12&&h.Position.Distance(port.Position)<=directSpan+.12&&
                (!hooks.Racks.TryGetValue(device.RackId!,out var drops)||drops.Any(d=>d.Frame==h.Id));
            var pool=(guide==null?holders.Values.AsEnumerable():guide.Select(id=>holders[id])).Where(h=>
                (device.RackId!=null ? h.RackId==device.RackId||DirectEntry(h):
                    h.RackId==null&&h.Position.Distance(port.Position)<=1.5)).ToArray();
            // Identify the physical wall bar before filtering by policy. A
            // neighbor's open bar or existing lead cannot replace this one.
            if(device.Kind=="customer"&&device.RackId==null&&
                pool.MinBy(h=>h.Position.Distance(port.Position)) is { } bar&&WallNormal(port,bar)!=null)
                pool=pool.Where(h=>h.SectionId==bar.SectionId).ToArray();
            var ordered=pool.Where(h=>Permitted(h.Id)).OrderBy(h=>h.Position.Distance(preferred)).ThenBy(h=>h.Id,StringComparer.Ordinal).ToArray();
            var eligible=device.Kind=="customer"?ordered:ordered.Take(4).ToArray();
            // All four nearest guides can be on the same upright. Include the
            // closest physical entry on each candidate drop's column as well.
            // Walk must still traverse the real guides to get to the top.
            if(da.RackId!=db.RackId&&device.RackId!=null&&hooks.Racks.TryGetValue(device.RackId,out var entries))
            {
                var columns=entries.Where(d=>pin==null||d.Frame==pin)
                    .Select(d=>d.Guide).Distinct().Select(id=>holders[id].Position);
                var extra=columns.Select(p=>ordered.FirstOrDefault(h=>Math.Abs(h.Position.X-p.X)<.01&&Math.Abs(h.Position.Z-p.Z)<.01));
                eligible=eligible.Concat(extra.OfType<HolderInfo>()).DistinctBy(h=>h.Id).ToArray();
            }
            if(eligible.Length==0)
            {
                if(pool.Length>0)throw Blocked(pool.MinBy(h=>h.Position.Distance(preferred))!.Id,Array.Empty<string>());
                var reason=device.RackId==null?"No overhead holder within 1.5 m":"No rack guide or matching reference entry";
                throw new RouteFailure($"{device.Name} · port {port.Index+1}. {reason}. Mark the complete route or add a holder.",new("endpoint",Array.Empty<string>(),Port:port.Id));
            }
            // The final segment already includes the distance to the port.
            // At the top switch, a second preference for the adjoining guide
            // would add a sideways jog after an otherwise straight descent.
            var topSwitch=reference==null&&device.Kind=="switch"&&device.RackId!=null&&
                da.RackId!=db.RackId&&hooks.Racks.TryGetValue(device.RackId,out var options)&&options.Length>0&&
                Math.Abs(port.Position.Y-holders[options[0].Guide].Position.Y)<.25;
            return eligible.Select(h=>(h,topSwitch?0:h.Position.Distance(preferred)*10)).ToArray();
        }
        var starts=Ends(a,da,true); var ends=Ends(b,db,false);
        var switchRack=(customer,da.Kind,da.RackId,db.Kind,db.RackId) switch
        {
            (true,"customer",null,"switch",var rack)=>rack,
            (true,"switch",var rack,"customer",null)=>rack,
            _=>null
        };
        var rackTop=switchRack==null?0:rackHooks[switchRack].Select(h=>h.Position.Y).DefaultIfEmpty().Max();
        // The graph is shared between previews. Keep inferred customer links
        // local to this cable, and prefer a route already known to work.
        var localLinks=new Dictionary<string,List<(string Id,double Cost)>>();
        if(da.RackId!=db.RackId&&!IsSan(da)&&!IsSan(db))
        {
            EndpointLinks(da,db.RackId,startHook,localLinks);
            EndpointLinks(db,da.RackId,endHook,localLinks);
        }
        bool triedEntry=false;
        Dictionary<string,List<(string Id,double Cost)>>? turns=null;
        List<(string Id,double Cost)> Links(string id)=>localLinks.GetValueOrDefault(id)??turns?.GetValueOrDefault(id)??edges[id];
        // A drop through an upper clip can be cheaper than shifting to the
        // next usable pair. Try aligned, facing drops first. The same search
        // still checks both rack guides, both hooks and the crossing policy.
        if(facing!=null&&Walk(starts,ends,false,null,false,facing) is { } direct)return direct;
        var from=starts;
        foreach(var id in via)
        {
            var stop=new[]{(Holder:holders[id],Preference:0d)};
            var leg=Search(from,stop);route.AddRange(route.Count==0?leg:leg.Skip(1));from=stop;
        }
        // A neighbouring tray can belong to a different run or floor. Only the
        // actual path (or its reference) can require a reserved clip transition.
        var requireClip=reference?.Holders.Any(RegulatedClip)==true&&!route.Any(RegulatedClip);
        var final=Search(from,ends,requireClip);
        if(!requireClip&&da.RackId!=db.RackId&&!route.Concat(final).Any(RegulatedClip))
        {
            var used=route.Concat(final).Select(id=>holders[id].SectionId).Where(regulatedClipSections.Contains).Distinct();
            var racks=world.Racks.Where(r=>r.Id==da.RackId||r.Id==db.RackId).ToArray();
            requireClip=used.Any(s=>sectionLanes[s].Any(l=>l.Points.Any(p=>racks.Any(r=>
                Math.Pow(p.X-r.Position.X,2)+Math.Pow(p.Z-r.Position.Z,2)<2.25))));
            if(requireClip)final=Search(from,ends,true);
        }
        // A two-state shortest walk can touch a clip and double back through
        // the same entry anchor. Build two disjoint legs instead of laying a
        // loop merely to satisfy the clip requirement.
        if(requireClip&&final.Distinct().Count()!=final.Length)final=SimpleClipRoute(from,ends);
        route.AddRange(route.Count==0?final:final.Skip(1));
        if(pinned)
        {
            var first=route.FirstOrDefault(id=>holders[id].RackId==null);
            var last=route.LastOrDefault(id=>holders[id].RackId==null);
            if(startHook!=null&&first!=startHook||endHook!=null&&last!=endHook||route.Distinct().Count()!=route.Count)
                throw new ArgumentException("The selected endpoint hooks cannot be joined without doubling back. Choose another hook or waypoint.");
        }
        return route.ToArray();

        string[] SimpleClipRoute((HolderInfo Holder,double Preference)[] starts,(HolderInfo Holder,double Preference)[] ends)
        {
            V3 preferred=new((a.Position.X+b.Position.X)/2,(a.Position.Y+b.Position.Y)/2,(a.Position.Z+b.Position.Z)/2);
            var oldClip=reference?.Holders.FirstOrDefault(RegulatedClip);
            if(oldClip!=null){var oldPort=world.Ports.First(p=>p.Id==reference!.A);var p=holders[oldClip].Position;preferred=new(p.X+a.Position.X-oldPort.Position.X,p.Y+a.Position.Y-oldPort.Position.Y,p.Z+a.Position.Z-oldPort.Position.Z);}
            foreach(var clip in holders.Values.Where(h=>RegulatedClip(h.Id)&&Permitted(h.Id)).OrderBy(h=>h.Position.Distance(preferred)).Take(24))
            {
                try
                {
                    var stop=new[]{(Holder:clip,Preference:0d)};var first=Search(starts,stop,explain:false);
                    var second=Search(stop,ends,banned:first.Take(first.Length-1).ToHashSet(),explain:false);
                    return first.Concat(second.Skip(1)).ToArray();
                }catch(InvalidOperationException){/* Try another reachable physical clip, without changing the game. */}
            }
            var deadEnd=final.First(RegulatedClip);
            throw new RouteFailure($"{Location(deadEnd)}. The clip path doubles back. Mark a through route on another lane.",
                new("clip",Progress(final.TakeWhile(id=>id!=deadEnd)),deadEnd));
        }

        string[] Progress(IEnumerable<string> leg)=>route.Concat(route.Count==0?leg:leg.Skip(1)).ToArray();

        string[] Search((HolderInfo Holder,double Preference)[] fromHooks,(HolderInfo Holder,double Preference)[] toHooks,bool requireClip=false,HashSet<string>? banned=null,bool explain=true)
        {
            // A proven Primary lead can connect the physical graph while the
            // Backup row still needs its own entry or corner. Exhaust retries
            // before running diagnostics, including when no entry was inferred.
            if(customer && turns==null && explain && !triedEntry)
            {
                if(Walk(fromHooks,toHooks,requireClip,banned,false) is { } known)return known;
                triedEntry=true;
                CustomerLinks(a,da,starts[0].Holder,b,db,ends[0].Holder,Permitted,localLinks);
            }
            if(triedEntry && turns==null && explain && localLinks.Count>0)
            {
                if(Walk(fromHooks,toHooks,requireClip,banned,false) is { } entry)return entry;
                turns=customerTurns.Value;
                foreach(var (id,links) in localLinks)
                    if(turns.TryGetValue(id,out var corner))
                        links.AddRange(corner.Where(e=>!links.Any(existing=>existing.Id==e.Id)));
            }
            return Walk(fromHooks,toHooks,requireClip,banned,explain)??throw new InvalidOperationException("No disjoint clip path.");
        }

        string[]? Walk((HolderInfo Holder,double Preference)[] fromHooks,(HolderInfo Holder,double Preference)[] toHooks,bool requireClip,HashSet<string>? banned,bool explain,
            Dictionary<string,string>? pairs=null)
        {
        var finish=toHooks.ToDictionary(h=>h.Holder.Id,h=>h.Holder.Position.Distance(b.Position)+h.Preference);
        var distance=new Dictionary<(string Id,bool Clip),double>();
        var previous=new Dictionary<(string Id,bool Clip),((string Id,bool Clip) Parent,string? Frame)>();
        var queue=new PriorityQueue<(string Id,bool Clip),double>();
        var down=switchRack!=null&&db.RackId==switchRack&&ReferenceEquals(ends,toHooks);
        var up=switchRack!=null&&da.RackId==switchRack&&ReferenceEquals(starts,fromHooks);
        foreach(var h in fromHooks){if(banned?.Contains(h.Holder.Id)==true)continue;var d=h.Holder.Position.Distance(a.Position)+h.Preference;var key=(h.Holder.Id,requireClip&&RegulatedClip(h.Holder.Id));distance[key]=d;queue.Enqueue(key,d);}
        (string Id,bool Clip)? found=null;double best=double.PositiveInfinity;
        while(queue.TryDequeue(out var key,out var cost))
        {
            if(cost!=distance[key] || cost>=best)continue;
            if((!requireClip||key.Clip)&&finish.TryGetValue(key.Id,out var tail)&&cost+tail<best){found=key;best=cost+tail;}
            foreach(var e in Links(key.Id))
            {
                if(banned?.Contains(e.Id)==true||DeniedCrossing(key.Id,e.Id)!=null)continue;
                if(pairs!=null)
                {
                    var src=holders[key.Id].RackId;
                    var dst=holders[e.Id].RackId;
                    if(src==da.RackId){if(dst!=src&&!pairs.ContainsKey(e.Id))continue;}
                    else if(src==db.RackId){if(dst!=src)continue;}
                    else if(pairs.TryGetValue(key.Id,out var other)){if(e.Id!=other)continue;}
                    else if(dst!=db.RackId)continue;
                }
                if(Permitted(e.Id)){Relax(e.Id,cost+e.Cost,null);continue;}
                // Traverse both physical edges together. The frame remains
                // blocked for waypoints, other clips and unrelated racks.
                if(!(down||up)||!holders[e.Id].Connector)continue;
                foreach(var exit in Links(e.Id))
                {
                    if(banned?.Contains(exit.Id)==true||!Permitted(exit.Id))continue;
                    var clip=down?key.Id:exit.Id;
                    var guide=down?exit.Id:key.Id;
                    if(IsCustomerDrop(clip,e.Id,guide,switchRack!,rackTop,medium,role))
                        Relax(exit.Id,cost+e.Cost+exit.Cost,e.Id);
                }
            }
            void Relax(string id,double candidate,string? frame)
            {
                var next=(id,key.Clip||requireClip&&RegulatedClip(id));
                if(!distance.TryGetValue(next,out var old)||candidate<old)
                {distance[next]=candidate;previous[next]=(key,frame);queue.Enqueue(next,candidate);}
            }
        }
        if(found!=null)return Trace(found.Value);
        if(!explain)return null;

        // Wait for the customer's entry and junction retries before diagnosing.
        // Only the permitted prefix is ever exposed to the preview.
        if(FindRestriction(distance,finish,Links,Permitted,OnGuide,RegulatedClip,DeniedCrossing,requireClip) is { } stop)
            throw Blocked(stop.Holder,Progress(Trace(stop.Before)),stop.More,stop.Crossing);
        var goal=toHooks[0].Holder;
        var nearest=distance.Keys.MinBy(k=>holders[k.Id].Position.Distance(goal.Position));
        if(requireClip&&finish.Keys.Any(id=>distance.ContainsKey((id,false))))
        {
            var entry=distance.Keys.Where(k=>regulatedClipSections.Contains(holders[k.Id].SectionId))
                .OrderBy(k=>distance[k]).FirstOrDefault();
            if(entry.Id==null)entry=nearest;
            throw new RouteFailure($"No connected clip lane at {Location(entry.Id)}. Check the tray entry and exit or mark a complete route.",
                new("clip",Progress(Trace(entry)),entry.Id));
        }
        throw new RouteFailure($"No connected path to {Location(goal.Id)}. Closest reachable holder at {Location(nearest.Id)}. Check the gap or mark a complete route.",
            new("gap",Progress(Trace(nearest)),nearest.Id));

        string[] Trace((string Id,bool Clip) node)
        {
            var path=new List<string>{node.Id};
            while(previous.TryGetValue(node,out var step))
            {
                if(step.Frame!=null)path.Add(step.Frame);
                node=step.Parent;path.Add(node.Id);
            }
            path.Reverse();return path.ToArray();
        }
        }
    }
}
