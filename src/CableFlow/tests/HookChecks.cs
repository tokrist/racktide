using RackAutoCableFix.Wiring;

static class HookChecks
{
    public static void Run(Action<bool,string> check)
    {
        // Two opposing rack backs share a tray. A learned path used the
        // diagonal bank. The new route should use the aligned pair instead.
        var racks = new[] { new RackInfo("left","Rack A",new(0,0,-.7)), new RackInfo("right","Rack B",new(0,0,.7),180) };
        var devices = racks.Select(r => new DeviceInfo("sw-"+r.Id,r.Name,"switch","demo",r.Id,
            new(0,3.05,r.Position.Z))).ToArray();
        var ports = devices.Select(d => new PortInfo(d.Id,d.Id,0,Medium.UTP,-1,-1,1,-1,d.Position)).ToArray();
        var holders = new[] {
            new HolderInfo("ga","left","left",new(0,3,-.54)),
            new HolderInfo("gb","right","right",new(0,3,.54)),
            new HolderInfo("a",null,"tray",new(.005,3.18,-.4),true),
            new HolderInfo("b",null,"tray",new(.005,3.18,.4),true),
            new HolderInfo("a2",null,"tray",new(.085,3.18,-.4),true),
            new HolderInfo("b2",null,"tray",new(.085,3.18,.4),true),
            new HolderInfo("start",null,"tray",new(0,3.35,0)),
            new HolderInfo("end",null,"tray",new(1,3.35,0)),
            new HolderInfo("other-floor",null,"tray",new(0,8.18,-.4),true)
        };
        var w=new WorldInfo("Demo",racks,devices,ports,holders,new[]{new SectionInfo("tray","Overhead",new(0,3.2,0),true)},
            new[]{new EdgeInfo("ga","a2"),new EdgeInfo("gb","b2")},Array.Empty<ExistingWire>(),Array.Empty<ModuleChoice>(),new(){[Medium.UTP]=2});
        var lanes=OverheadLanes.Build(w);
        var hooks=HookLayout.Build(w,lanes);
        check(hooks.Racks["left"].Select(d=>d.Frame).SequenceEqual(new[]{"a","a2"})&&
            hooks.Racks["right"].Select(d=>d.Frame).SequenceEqual(new[]{"b2","b"}),
            "Each rack sees only its facing bank in rack order, excluding other floors");
        var wire=new WireRequest(ports[0].Id,ports[1].Id,Color:"#1450FF",Role:CableRole.Primary);
        var manual=wire with {StartHook="a2",EndHook="b2"};
        var rules=new Dictionary<string,SectionRule>();
        var graph=new HolderGraph(w,rules);
        string[] Path(WireRequest r)=>Planner.Build(w,rules,new[]{r},graphFactory:()=>graph).Wires.Single().Holders;
        var straight=new[]{"ga","a","b","gb"};
        check(Path(wire).SequenceEqual(straight),"Aligned rack hooks cross the aisle without a detour");
        check(Path(manual).SequenceEqual(new[]{"ga","a2","b2","gb"}),"Manual pins choose the other physical pair");
        check(Path(manual with {A=wire.B,B=wire.A,StartHook="b2",EndHook="a2"}).SequenceEqual(Path(manual).Reverse()),
            "Pinned rack drops are symmetric");
        check(Path(wire).SequenceEqual(straight),"Pinning a route does not change the cached graph");
        foreach(var bad in new[]{manual with {StartHook="b"}, manual with {EndHook="other-floor"},
            manual with {StartHook="missing"},manual with {Via=new[]{"a2"}},manual with {ExactRoute=true,Via=new[]{"a","b"}}})
            check(!Planner.Build(w,rules,new[]{bad}).CanApply,"Reject an invalid or conflicting endpoint selection");
        foreach(var (kind,policy) in new[]{
            ("role",SectionRule.All with {Role=CableRole.Backup}),
            ("medium",SectionRule.All with {Media=new[]{Medium.FC}}),
            ("class",SectionRule.All with {Internal=false})})
        {
            var restricted=new Dictionary<string,SectionRule>{{"a",policy}};
            check(Planner.Build(w,restricted,new[]{wire with {StartHook="a"}}).Reviews![0].Problem is
                {RuleId:"a",Holder:"a"} error && error.Kind==kind,"Pinned hook reports the actual "+kind+" restriction");
            check(!Planner.Build(w,restricted,new[]{wire}).Wires.Single().Holders.Contains("a"),
                "Automatic routing respects the "+kind+" restriction");
        }
        var blocked=new Dictionary<string,SectionRule>{{lanes.Single().Id,SectionRule.All with {Internal=false}}};
        check(!Planner.Build(w,blocked,new[]{manual}).CanApply,"Pins cannot bypass a regulated clip lane");
        V3 Turn(V3 v)=>new(v.Z,v.Y,-v.X);
        var turned=w with {
            Racks=racks.Select(r=>r with {Position=Turn(r.Position),Yaw=r.Yaw+90}).ToArray(),
            Holders=holders.Reverse().Select(h=>h with {Position=Turn(h.Position)}).ToArray(),
            Ports=ports.Select(p=>p with {Position=Turn(p.Position)}).ToArray(),
            Devices=devices.Select(d=>d with {Position=Turn(d.Position)}).ToArray()
        };
        var auto=Planner.Build(turned,rules,new[]{wire}).Wires.Single();
        check(auto.Holders.SequenceEqual(straight),"Quarter turn and capture order preserve the aligned path");
    }
}
