namespace RackAutoCableFix.Wiring;

public static class TraceRecovery
{
    // Loaded saves contain a rendered polyline, but no raw hook references.
    // Project nearby real hooks onto each segment, preserving travel order.
    public static string[] HoldersOnTrace(HolderInfo[] holders,V3[] points)
        =>new Index(holders).Find(points);

    public sealed class Index
    {
        const double cell=.1;
        readonly double tolerance;
        readonly Dictionary<(int,int,int),HolderInfo[]> cells;
        static (int,int,int) Cell(V3 p)=>((int)Math.Floor(p.X/cell),(int)Math.Floor(p.Y/cell),(int)Math.Floor(p.Z/cell));
        public Index(HolderInfo[] holders,double tolerance=.012){this.tolerance=tolerance;cells=holders.GroupBy(h=>Cell(h.Position)).ToDictionary(g=>g.Key,g=>g.ToArray());}
        public string[] Find(V3[] points)
        {
        if(points.Length<2)return Array.Empty<string>();
        var matches=new Dictionary<string,(double Distance,double Along)>();var along=0d;
        for(var i=1;i<points.Length;i++)
        {
            var a=points[i-1];var b=points[i];var length=a.Distance(b);if(length<.000001)continue;
            var dx=b.X-a.X;var dy=b.Y-a.Y;var dz=b.Z-a.Z;var candidates=new Dictionary<string,HolderInfo>();
            var visited=new HashSet<(int,int,int)>();var steps=(int)Math.Ceiling(length/(cell*.5));
            for(var k=0;k<=steps;k++)
            {
                var at=(double)k/steps;var c=Cell(new(a.X+dx*at,a.Y+dy*at,a.Z+dz*at));
                if(!visited.Add(c))continue;
                for(var x=-1;x<=1;x++)for(var y=-1;y<=1;y++)for(var z=-1;z<=1;z++)
                    if(cells.TryGetValue((c.Item1+x,c.Item2+y,c.Item3+z),out var nearby))foreach(var h in nearby)candidates[h.Id]=h;
            }
            foreach(var h in candidates.Values)
            {
                var t=Math.Clamp(((h.Position.X-a.X)*dx+(h.Position.Y-a.Y)*dy+(h.Position.Z-a.Z)*dz)/(length*length),0,1);
                var distance=h.Position.Distance(new(a.X+t*dx,a.Y+t*dy,a.Z+t*dz));
                if(distance>tolerance)continue;
                if(!matches.TryGetValue(h.Id,out var old)||distance<old.Distance)matches[h.Id]=(distance,along+t*length);
            }
            along+=length;
        }
        return matches.OrderBy(m=>m.Value.Along).ThenBy(m=>m.Key).Select(m=>m.Key).ToArray();
        }
    }

    public static WorldInfo Recover(WorldInfo world,IReadOnlyDictionary<int,V3[]> traces)
    {
        if(traces.Count==0)return world;
        var index=new Index(world.Holders);var ports=world.Ports.ToDictionary(p=>p.Id);var holders=world.Holders.ToDictionary(h=>h.Id);var devices=world.Devices.ToDictionary(d=>d.Id);
        var edges=new HashSet<(string,string)>(world.Edges.Select(e=>(e.A,e.B)));
        var wires=world.Wires.Select(w=>
        {
            if(w.Holders.Length>0||!traces.TryGetValue(w.Id,out var points))return w;
            var path=index.Find(points);
            if(path.Length>0&&holders[path[0]].Position.Distance(ports[w.B].Position)<holders[path[0]].Position.Distance(ports[w.A].Position))Array.Reverse(path);
            for(var i=1;i<path.Length;i++)edges.Add(string.CompareOrdinal(path[i-1],path[i])<0?(path[i-1],path[i]):(path[i],path[i-1]));
            var a=ports[w.A];var b=ports[w.B];var rack=devices[a.DeviceId].RackId;
            return w with{Holders=path,Direct=w.Direct||path.Length==0&&rack!=null&&rack==devices[b.DeviceId].RackId&&Straight(points,a.Position,b.Position)};
        }).ToArray();
        return world with{Wires=wires,Edges=edges.OrderBy(e=>e.Item1).ThenBy(e=>e.Item2).Select(e=>new EdgeInfo(e.Item1,e.Item2)).ToArray()};
    }
    static bool Straight(V3[] points,V3 a,V3 b)
    {
        var dx=b.X-a.X;var dy=b.Y-a.Y;var dz=b.Z-a.Z;var squared=dx*dx+dy*dy+dz*dz;
        if(points.Length<2||squared<.000001)return false;
        if(Math.Min(points[0].Distance(a),points[^1].Distance(a))>.02||Math.Min(points[0].Distance(b),points[^1].Distance(b))>.02)return false;
        return points.All(p=>{var t=((p.X-a.X)*dx+(p.Y-a.Y)*dy+(p.Z-a.Z)*dz)/squared;return t>=-.01&&t<=1.01&&p.Distance(new(a.X+t*dx,a.Y+t*dy,a.Z+t*dz))<=.012;});
    }
}
