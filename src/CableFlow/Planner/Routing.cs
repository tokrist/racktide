namespace RackAutoCableFix.Wiring;

// Operates only on captured values, never Unity objects. There is deliberately no
// straight-line fallback: an unavailable permitted overhead route is an error.
public sealed class HolderGraph
{
    readonly Dictionary<string,HolderInfo> holders;
    readonly Dictionary<string,List<(string Id,double Cost)>> edges = new();
    readonly IReadOnlyDictionary<string,SectionRule> rules;
    readonly WorldInfo world;
    readonly Dictionary<string,string> laneByHolder;
    public HolderGraph(WorldInfo world,IReadOnlyDictionary<string,SectionRule> rules)
    {
        this.world=world;this.rules=rules; holders=world.Holders.ToDictionary(h=>h.Id);
        laneByHolder=(world.Lanes??OverheadLanes.Build(world)).SelectMany(l=>l.Holders.Select(h=>(Holder:h,Lane:l.Id))).ToDictionary(x=>x.Holder,x=>x.Lane);
        foreach(var h in holders.Values) edges[h.Id]=new();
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
        LearnRisers();
    }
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
        var trays=holders.Values.Where(h=>h.RackId==null).ToArray();
        foreach(var group in holders.Values.Where(h=>h.RackId!=null).GroupBy(h=>h.RackId!))
        {
            if(!racks.TryGetValue(group.Key,out var rack))continue;
            var top=group.Max(h=>h.Position.Y);var angle=rack.Yaw*Math.PI/180;
            foreach(var h in group.Where(h=>top-h.Position.Y<.02))foreach(var recipe in recipes)
            {
                var target=new V3(h.Position.X+recipe.X*Math.Cos(angle)+recipe.Z*Math.Sin(angle),h.Position.Y+recipe.Y,h.Position.Z-recipe.X*Math.Sin(angle)+recipe.Z*Math.Cos(angle));
                var match=trays.Where(b=>Math.Abs(b.Position.Y-target.Y)<.02&&h.Position.Distance(b.Position)<=.75).MinBy(b=>b.Position.Distance(target));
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
        foreach(var h in holders.Values)
        {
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
        var distance=Math.Max(.00001,holders[a].Position.Distance(holders[b].Position));
        if(!edges[a].Any(e=>e.Id==b)){edges[a].Add((b,distance));edges[b].Add((a,distance));}
    }
    bool Allowed(string id,Medium medium,bool customer,CableRole role)
    {
        if(laneByHolder.TryGetValue(id,out var lane)&&rules.TryGetValue(lane,out var specific))return specific.Allows(medium,customer,role);
        return !rules.TryGetValue(holders[id].SectionId,out var policy)||policy.Allows(medium,customer,role);
    }
    public string[] Find(PortInfo a,PortInfo b,DeviceInfo da,DeviceInfo db,Medium medium,bool customer,ExistingWire? reference,string[]? via=null,bool exact=false,CableRole role=CableRole.Any)
    {
        via??=Array.Empty<string>();
        if(via.Length>64||via.Distinct().Count()!=via.Length)throw new ArgumentException("Choose at most 64 distinct route waypoints.");
        foreach(var id in via)
        {
            if(!holders.ContainsKey(id))throw new ArgumentException("A selected route waypoint no longer exists.");
            if(!Allowed(id,medium,customer,role))throw new ArgumentException("A selected route waypoint forbids this cable medium or class.");
        }
        if(exact)
        {
            if(via.Length==0)throw new ArgumentException("Mark the complete holder route before using exact routing.");
            var points=new[]{a.Position}.Concat(via.Select(id=>holders[id].Position)).Append(b.Position).ToArray();
            for(var i=1;i<points.Length;i++)
            {
                var start=points[i-1];var end=points[i];var dx=end.X-start.X;var dy=end.Y-start.Y;var dz=end.Z-start.Z;var length=dx*dx+dy*dy+dz*dz;
                if(length<.000001||Math.Abs(dy)>.02)continue;
                foreach(var h in holders.Values.Where(h=>h.RackId==null))
                {
                    var x=h.Position.X-start.X;var y=h.Position.Y-start.Y;var z=h.Position.Z-start.Z;var t=(x*dx+y*dy+z*dz)/length;
                    if(t>0&&t<1&&Math.Pow(x-t*dx,2)+Math.Pow(y-t*dy,2)+Math.Pow(z-t*dz,2)<.0004&&!Allowed(h.Id,medium,customer,role))
                        throw new ArgumentException("The marked route crosses a forbidden overhead section.");
                }
            }
            // Explicit map routing is the player's complete sequence of real
            // anchors, usable before any reference cables exist. It is never
            // an automatic fallback for a disconnected graph.
            return via;
        }
        // A proven direct connection is reproducible only within the same rack.
        if(via.Length==0&&da.RackId!=null && da.RackId==db.RackId && reference?.Direct==true)return Array.Empty<string>();
        (HolderInfo Holder,double Preference)[] Ends(PortInfo port,DeviceInfo device,bool start)
        {
            var pool=holders.Values.Where(h=>Allowed(h.Id,medium,customer,role) &&
                (device.RackId!=null ? h.RackId==device.RackId : h.RackId==null && h.Position.Distance(port.Position)<=1.5)).ToArray();
            V3 preferred=port.Position;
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
                }
            }
            return pool.OrderBy(h=>h.Position.Distance(preferred)).Take(4).Select(h=>(h,h.Position.Distance(preferred)*10)).ToArray();
        }
        var starts=Ends(a,da,true); var ends=Ends(b,db,false);
        if(starts.Length==0 || ends.Length==0) throw new InvalidOperationException("No permitted holder near one of the endpoints.");
        var route=new List<string>();var from=starts;
        foreach(var id in via)
        {
            var stop=new[]{(Holder:holders[id],Preference:0d)};
            var leg=Search(from,stop);route.AddRange(route.Count==0?leg:leg.Skip(1));from=stop;
        }
        var final=Search(from,ends);route.AddRange(route.Count==0?final:final.Skip(1));return route.ToArray();

        string[] Search((HolderInfo Holder,double Preference)[] starts,(HolderInfo Holder,double Preference)[] ends)
        {
        var finish=ends.ToDictionary(h=>h.Holder.Id,h=>h.Holder.Position.Distance(b.Position)+h.Preference);
        var distance=new Dictionary<string,double>();var previous=new Dictionary<string,string>();var queue=new PriorityQueue<string,double>();
        foreach(var h in starts){var d=h.Holder.Position.Distance(a.Position)+h.Preference;distance[h.Holder.Id]=d;queue.Enqueue(h.Holder.Id,d);}
        string? found=null;double best=double.PositiveInfinity;
        while(queue.TryDequeue(out var id,out var cost))
        {
            if(cost!=distance[id] || cost>=best)continue;
            if(finish.TryGetValue(id,out var tail)){found=id;best=cost+tail;}
            foreach(var e in edges[id])
            {
                if(!Allowed(e.Id,medium,customer,role))continue;
                var candidate=cost+e.Cost;
                if(!distance.TryGetValue(e.Id,out var old)||candidate<old){distance[e.Id]=candidate;previous[e.Id]=id;queue.Enqueue(e.Id,candidate);}
            }
        }
        if(found==null)throw new InvalidOperationException("No connected holder route satisfies the overhead rules.");
        var result=new List<string>{found};while(previous.TryGetValue(result[^1],out var p))result.Add(p);result.Reverse();return result.ToArray();
        }
    }
}
