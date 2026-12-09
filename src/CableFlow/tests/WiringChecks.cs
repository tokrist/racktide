using RackAutoCableFix.Wiring;
using System.Text.Json;

static class WiringChecks
{
    public static void Run()
    {
        var count=0;
        void Check(bool valid,string name){if(!valid)throw new Exception(name);count++;Console.WriteLine("PASS "+name);}
        var rackA=new RackInfo("r1","R100",new(0,0,0));var rackB=new RackInfo("r2","R101",new(10,0,0));
        DeviceInfo Node(string id,string rack,string kind="switch")=>new(id,id,kind,kind=="server"?"Server":"Switch",rack,new(rack=="r1"?0:10,1,0));
        PortInfo Port(string id,string node,int index,double x,int cable=-1)=>new(id,node,index,Medium.Fibre,0,2,5,cable,new(x,1,0));
        var world=new WorldInfo("Demo",new[]{rackA,rackB},new[]{Node("sw1","r1"),Node("sw2","r2")},
            new[]{Port("a","sw1",0,0),Port("b","sw2",0,10)},
            new[]{new HolderInfo("h1","r1","rack1",new(0,1,.1)),new HolderInfo("h2",null,"upper",new(0,3,.1)),
                new HolderInfo("h3",null,"upper",new(10,3,.1)),new HolderInfo("h4","r2","rack2",new(10,1,.1)),
                new HolderInfo("h5",null,"lower",new(0,4,.1)),new HolderInfo("h6",null,"lower",new(10,4,.1))},
            new[]{new SectionInfo("rack1","Rack hooks",new(0,1,.1),false),new SectionInfo("upper","Tray A",new(5,3,.1),true),
                new SectionInfo("lower","Tray B",new(5,4,.1),true),new SectionInfo("rack2","Rack hooks",new(10,1,.1),false)},
            new[]{new EdgeInfo("h1","h2"),new EdgeInfo("h2","h3"),new EdgeInfo("h3","h4"),new EdgeInfo("h1","h5"),new EdgeInfo("h5","h6"),new EdgeInfo("h6","h4")},
            Array.Empty<ExistingWire>(),Array.Empty<ModuleChoice>(),new(){{Medium.Fibre,2}});
        var request=new WireRequest("a","b",Color:"#00FF00");
        var shortcut=new RackShortcutLatch();shortcut.KeyEvent(true);shortcut.KeyEvent(false);
        Check(shortcut.Consume(false,false,1000)&&!shortcut.Consume(true,false,1010),"A short GUI tap survives between input frames and both input sources trigger only once");
        shortcut.KeyEvent(true);Check(shortcut.Consume(false,false,1400),"A second physical key press is accepted after release");
        shortcut.KeyEvent(true);Check(!shortcut.Consume(false,false,2000),"Holding the rack key and OS autorepeat cannot toggle the rack repeatedly");
        var shortRack=world with{Devices=new[]{Node("sw1","r1"),Node("sw2","r1")},Ports=new[]{Port("a","sw1",0,0),Port("b","sw2",0,0) with{Position=new(0,1.04445,0)}}};
        var graphBuilds=0;
        var shortPlan=Planner.Build(shortRack,new Dictionary<string,SectionRule>(),new[]{request},graphFactory:()=>{graphBuilds++;throw new Exception("Unnecessary graph build");});
        Check(shortPlan.CanApply&&shortPlan.Wires.Single().Holders.Length==0&&Math.Abs(shortPlan.Wires.Single().Length-.04445*1.05)<.00001&&graphBuilds==0,"Adjacent same-face switches use a short direct cable without building the overhead graph");
        Check(!HolderGraph.DirectWithinRack(shortRack,shortRack.Ports[0],shortRack.Ports[1] with{Position=new(0,1.04445,.5)},shortRack.Devices[0],shortRack.Devices[1],null),"Opposite-face ports are not guessed as a direct rack connection");
        var scored=world with{Ports=new[]{Port("a","sw1",0,0),Port("b","sw2",0,1)},Holders=new[]{new HolderInfo("start","r1","start",new(0,1,.1)),new HolderInfo("near","r2","near",new(1,1,.1)),new HolderInfo("far","r2","far",new(1,1,.3))},Edges=new[]{new EdgeInfo("start","near"),new EdgeInfo("start","far")}};
        Check(Planner.Build(scored,new Dictionary<string,SectionRule>(),new[]{request}).Wires.Single().Holders.Last()=="near","A later destination with a worse complete route score cannot overwrite the best endpoint");
        var doublePlan=shortPlan with{Wires=new[]{shortPlan.Wires[0],shortPlan.Wires[0] with{A="other",Modules=new[]{new InsertModule("other",2,25)}}},Requests=new[]{request,request with{A="other"}}};
        var removed=doublePlan.Remove(0);
        Check(removed.Wires.Length==1&&removed.Requests!.Single().A=="other"&&Math.Abs(removed.Cost-(doublePlan.Cost-shortPlan.Cost))<.00001,"Removing a review row drops its request and recomputes cable and module totals");
        Check(!removed.Remove(0).CanApply&&removed.Remove(0).Cost==0,"Removing the final connection disables application and clears the quote");
        var invalidRemove=false;try{doublePlan.Remove(-1);}catch(ArgumentException){invalidRemove=true;}Check(invalidRemove,"Stale or negative review row indices are rejected");
        var serverRack=world with{Devices=new[]{Node("sw1","r1"),Node("sw2","r1"),Node("server1","r1","server"),Node("server2","r1","server")},Ports=new[]{Port("s1a","server1",0,0),Port("s1b","server1",1,0),Port("s2a","server2",0,0),Port("s2b","server2",1,0),Port("sw1a","sw1",0,0),Port("sw1b","sw1",1,0),Port("sw2a","sw2",0,0),Port("sw2b","sw2",1,0)}};
        var serverRequests=ServerRack.Connect(serverRack,"r1",PresetCatalog.Defaults());
        var scoped=ServerRack.Scope(serverRack,"r1");
        Check(scoped.Racks.Length==1&&scoped.Devices.All(d=>d.RackId=="r1")&&scoped.Holders.All(h=>h.RackId=="r1")&&scoped.Lanes!.Length==0,"A rack operation excludes overhead and unrelated racks while retaining local anchors");
        Check(ServerRack.Connect(scoped,"r1",PresetCatalog.Defaults()).SequenceEqual(serverRequests),"Scoped capture reserves the same server ports, colors and roles as a full capture");
        var foreignChanged=serverRack with{Racks=serverRack.Racks.Select(r=>r.Id=="r2"?r with{Position=new(90,0,0)}:r).ToArray()};
        Check(ServerRack.Scope(foreignChanged,"r1").Fingerprint()==scoped.Fingerprint(),"Unrelated rack movement does not invalidate a local server plan");
        Check(ServerRack.Scope(serverRack with{Ports=serverRack.Ports.Select(p=>p.Id=="s1a"?p with{CableId=99}:p).ToArray()},"r1").Fingerprint()!=scoped.Fingerprint(),"A newly occupied local port invalidates the scoped review");
        var escaped=ServerRack.Scope(serverRack with{Wires=new[]{new ExistingWire(99,"s1a","sw1a",Medium.Fibre,"#00FF00",5,new[]{"h1","h2","h1"})}},"r1");
        Check(escaped.Wires.Single().Holders.Length==0&&escaped.Edges.Length==0,"A local cable that leaves its rack cannot prove a shortcut across uncaptured hooks");
        Check((doublePlan with{RackScope="r1"}).Remove(0).RackScope=="r1","Removing a server plan row retains its capture boundary");
        var monitor=new FrameMonitor();monitor.Begin(1000,true);monitor.Begin(1016,true);monitor.End(.2);monitor.Begin(1136,true);monitor.Begin(1137,false);monitor.Begin(10000,true);monitor.Begin(10016,true);
        Check(monitor.Frames==3&&monitor.Over100Ms==1&&monitor.MaxFrameMs==120&&monitor.MaxModMs==.2,"Frame diagnostics distinguish a slow game update from CableFlow work and exclude paused gaps");
        Check(serverRequests.Length==4&&serverRequests.Select(r=>r.B).Distinct().Count()==4,"Server rack wiring reserves distinct physical ports on both local access switches");
        Check(serverRequests.Count(r=>r.Role==CableRole.Primary&&r.Color=="#00FF00")==2&&serverRequests.Count(r=>r.Role==CableRole.Backup&&r.Color=="#00C2FF")==2,"Server rack cabling takes medium, primary and backup colors from saved presets");
        var oneSwitch=serverRack with{Devices=serverRack.Devices.Where(d=>d.Id!="sw2").ToArray(),Ports=serverRack.Ports.Where(p=>p.DeviceId!="sw2").ToArray()};
        Check(ServerRack.Connect(oneSwitch,"r1",PresetCatalog.Defaults()).Length==2,"A one-switch rack receives one connection per server without duplicating a backup");
        var partial=serverRack with{Ports=serverRack.Ports.Select(p=>p.Id is "s1a" or "sw2a"?p with{CableId=71}:p).ToArray(),Wires=new[]{new ExistingWire(71,"s1a","sw2a",Medium.Fibre,"#00FF00",5,Array.Empty<string>())}};
        var filling=ServerRack.Connect(partial,"r1",PresetCatalog.Defaults());
        Check(filling.Length==3&&filling.Single(w=>w.A=="s1b").B.StartsWith("sw1")&&filling.Single(w=>w.A=="s2a").B.StartsWith("sw2"),"Partial server racks preserve the established primary switch and fill only missing links");
        var mixed=partial with{Wires=partial.Wires.Append(new ExistingWire(72,"sw1a","sw2b",Medium.Fibre,"#123456",5,Array.Empty<string>())).ToArray()};
        Check(ServerRack.Connections(mixed,"r1").Select(w=>w.Id).SequenceEqual(new[]{71}),"Server cable removal excludes switch uplinks and other connection roles");
        var ambiguousServers=false;try{ServerRack.Connect(serverRack with{Devices=serverRack.Devices.Append(Node("sw3","r1")).ToArray(),Ports=serverRack.Ports.Append(Port("sw3a","sw3",0,0)).ToArray()},"r1",PresetCatalog.Defaults());}catch(ArgumentException){ambiguousServers=true;}
        Check(ambiguousServers,"A rack with three compatible switches requires explicit port selection instead of guessing");
        var moddedServers=serverRack with{Devices=serverRack.Devices.Select(d=>d with{Model="Custom equipment 9000"}).ToArray(),Ports=serverRack.Ports.Select(p=>p with{Medium=Medium.QFibre,Family=1}).ToArray()};
        Check(ServerRack.Connect(moddedServers,"r1",PresetCatalog.Defaults()).All(r=>r.Medium==Medium.QFibre),"Modded server and switch models use captured port capabilities rather than name allowlists");
        Check(PresetCatalog.Defaults().Single(p=>p.Id=="cat6e-primary").Color=="#1450FF"&&PresetCatalog.Defaults().Single(p=>p.Id=="cat6e-backup").Color=="#0A0A0A","Copper server defaults retain the established blue Primary and black Backup colors");
        var guides=world with{Devices=new[]{Node("server1","r1","server"),Node("sw1","r1"),Node("sw2","r1")},
            Ports=new[]{Port("s1a","server1",0,.2),Port("s1b","server1",1,.2),Port("sw1a","sw1",0,.2) with{Position=new(.2,2,0)},Port("sw2a","sw2",0,.2) with{Position=new(.2,2,0)}},
            Holders=new[]{new HolderInfo("outer-low","r1","rack1",new(.3,1,.1)),new HolderInfo("outer-high","r1","rack1",new(.3,2,.1)),new HolderInfo("inner-low","r1","rack1",new(.275,1,.1)),new HolderInfo("inner-high","r1","rack1",new(.275,2,.1))},Edges=Array.Empty<EdgeInfo>()};
        var guideRequests=ServerRack.Connect(guides,"r1",PresetCatalog.Defaults());var guidePlan=Planner.Build(guides,new Dictionary<string,SectionRule>(),guideRequests);
        Check(guidePlan.CanApply&&guidePlan.Wires.Length==2&&!guidePlan.Wires[0].Holders.Intersect(guidePlan.Wires[1].Holders).Any(),"Primary and Backup server cables use disjoint real vertical hook columns");
        Check(guidePlan.Wires.Single(w=>w.Role==CableRole.Primary).Holders.All(id=>id.StartsWith("outer"))&&guidePlan.Wires.Single(w=>w.Role==CableRole.Backup).Holders.All(id=>id.StartsWith("inner")),"A rack without a reference uses two neighboring guides on the nearest physical side");
        var loneGuide=guides with{Holders=guides.Holders.Where(h=>h.Id.StartsWith("outer")).ToArray()};
        Check(Planner.Build(loneGuide,new Dictionary<string,SectionRule>(),ServerRack.Connect(loneGuide,"r1",PresetCatalog.Defaults())).Errors.Any(e=>e.Contains("separate backup cable guide")),"A one-guide prefab reports the missing separate backup path rather than silently sharing it");
        var turnedGuides=guides with{Racks=guides.Racks.Select(r=>r.Id=="r1"?r with{Yaw=90}:r).ToArray(),Ports=guides.Ports.Select(p=>p with{Position=new(p.Position.Z,p.Position.Y,-p.Position.X)}).ToArray(),Holders=guides.Holders.Select(h=>h with{Position=new(h.Position.Z,h.Position.Y,-h.Position.X)}).ToArray()};
        Check(Planner.Build(turnedGuides,new Dictionary<string,SectionRule>(),guideRequests).Wires.SelectMany(w=>w.Holders).SequenceEqual(guidePlan.Wires.SelectMany(w=>w.Holders)),"Separated rack guide selection follows rotated physical geometry");
        var learnedGuides=guides with{Devices=guides.Devices.Concat(new[]{Node("old-server","r2","server"),Node("old-a","r2"),Node("old-b","r2")}).ToArray(),
            Ports=guides.Ports.Concat(new[]{Port("old-0","old-server",0,10),Port("old-1","old-server",1,10),Port("old-a0","old-a",0,10),Port("old-b0","old-b",0,10)}).ToArray(),
            Holders=guides.Holders.Concat(new[]{new HolderInfo("known-primary","r2","rack2",new(10.28,1,.1)),new HolderInfo("known-backup","r2","rack2",new(10.27,1,.1))}).ToArray(),
            Wires=new[]{new ExistingWire(80,"old-0","old-a0",Medium.Fibre,"#00FF00",5,new[]{"known-primary"}),new ExistingWire(81,"old-1","old-b0",Medium.Fibre,"#00C2FF",5,new[]{"known-backup"})}};
        Check(!ServerRack.Guide(learnedGuides,"r1",CableRole.Primary,guides.Ports[0],guides.Ports[2]).Intersect(ServerRack.Guide(learnedGuides,"r1",CableRole.Backup,guides.Ports[1],guides.Ports[3])).Any(),"Learned primary and backup guides are matched as one pair even when both samples are nearest the same target column");
        var physical=Enumerable.Range(0,12).SelectMany(row=>Enumerable.Range(0,7).Select(col=>
            new HolderInfo($"clip-{row}-{col}",null,"upper",new(col*.5,3.35,row*.07),LocalPosition:new(col*.5,0,row*.07))))
            .Concat(Enumerable.Range(0,2).SelectMany(row=>Enumerable.Range(0,37).Select(col=>
                new HolderInfo($"join-{row}-{col}",null,"upper",new(col*.08,3.18,row*.9-.03),true,new(col*.08,-.17,row*.9-.03))))).ToArray();
        var physicalWorld=world with{Holders=physical};var clipLanes=OverheadLanes.Build(physicalWorld);
        Check(clipLanes.Length==12&&clipLanes.All(l=>l.Holders.Length==7),"Twelve clip rows stay twelve lanes when two dense support connector chains are present");
        Check(physicalWorld.Holders.Length==158&&clipLanes.SelectMany(l=>l.Holders).All(id=>id.StartsWith("clip-")),"Connector anchors remain in the physical routing inventory without becoming clip lanes");
        Check(OverheadLanes.IsConnectorName("ConnectorLine (1)")&&OverheadLanes.IsConnectorName("LowerConnectorLine")&&!OverheadLanes.IsConnectorName("CableHolder_Vertical"),"Native connector ancestry distinguishes support chains from cable clips");
        var rotated=physicalWorld with{Holders=physical.Select(h=>h with{Position=new(10+(h.Position.X-h.Position.Z)/Math.Sqrt(2),h.Position.Y,20+(h.Position.X+h.Position.Z)/Math.Sqrt(2))}).Reverse().ToArray()};
        Check(OverheadLanes.Build(rotated).Select(l=>(l.Id,l.Name)).SequenceEqual(clipLanes.Select(l=>(l.Id,l.Name))),"Piece-local lane numbering and identities survive rotated placements and enumeration changes");
        var fifteen=physicalWorld with{Holders=Enumerable.Range(0,15).SelectMany(row=>Enumerable.Range(0,2).Select(col=>new HolderInfo($"h-{row}-{col}",null,"upper",new(row*.05,3,col),LocalPosition:new(row*.05,0,col)))).ToArray()};
        Check(OverheadLanes.Build(fifteen).Length==15,"A different physical prefab with fifteen real clip lanes is not truncated to twelve");
        var laneWorld=world with{
            Holders=new[]{world.Holders[0],world.Holders[3],
                new HolderInfo("a0",null,"upper",new(0,3,0)),new HolderInfo("a1",null,"upper",new(.5,3,0)),new HolderInfo("a2",null,"upper",new(1,3,0)),
                new HolderInfo("b0",null,"upper",new(0,3,.3)),new HolderInfo("b1",null,"upper",new(.5,3,.3)),new HolderInfo("b2",null,"upper",new(1,3,.3))},
            Edges=new[]{new EdgeInfo("h1","a0"),new EdgeInfo("a2","h4"),new EdgeInfo("h1","b0"),new EdgeInfo("b2","h4")}};
        var lanes=OverheadLanes.Build(laneWorld);var firstLane=lanes.Single(l=>l.Holders.Contains("a0"));var backupLane=lanes.Single(l=>l.Holders.Contains("b0"));
        Check(lanes.Length==2&&lanes.All(l=>l.Holders.Length==3),"Parallel anchor rows in one piece become separate lanes without rack hooks");
        Check(OverheadLanes.Build(laneWorld with{Holders=laneWorld.Holders.Reverse().ToArray()}).Select(l=>l.Id).SequenceEqual(lanes.Select(l=>l.Id)),"Lane identities survive capture enumeration changes");
        var laneRules=new Dictionary<string,SectionRule>{{firstLane.Id,new(Array.Empty<Medium>(),true,true)}};
        var lanePlan=Planner.Build(laneWorld,laneRules,new[]{request});
        Check(lanePlan.CanApply&&lanePlan.Wires[0].Holders.Contains("b1")&&!lanePlan.Wires[0].Holders.Contains("a1"),"A blocked lane selects its parallel allowed lane within the same piece");
        laneRules[backupLane.Id]=new(new[]{Medium.Fibre},false,true);
        Check(!Planner.Build(laneWorld with{Devices=new[]{Node("sw1","r1","customer"),Node("sw2","r2")}},laneRules,new[]{request}).CanApply,"Customer wall leads respect per-lane class restrictions");
        Check(Planner.Build(laneWorld,laneRules,new[]{request}).CanApply,"Internal cables can still use an internal-only parallel lane");
        Check(!Planner.Build(laneWorld,laneRules,new[]{request with{Via=new[]{"a0","a1","a2"},ExactRoute=true}}).CanApply,"Exact manual routes cannot bypass a blocked lane");
        laneRules["upper"]=new(Array.Empty<Medium>(),false,false);
        Check(Planner.Build(laneWorld,laneRules,new[]{request}).CanApply,"An explicit lane policy overrides the piece default");
        laneRules.Remove(backupLane.Id);
        Check(!Planner.Build(laneWorld,laneRules,new[]{request}).CanApply,"Removing a lane override restores the restrictive piece default");
        var roleRules=new Dictionary<string,SectionRule>{{firstLane.Id,new(new[]{Medium.Fibre},true,true,CableRole.Primary)},{backupLane.Id,new(new[]{Medium.Fibre},true,true,CableRole.Backup)}};
        var primary=Planner.Build(laneWorld,roleRules,new[]{request});
        Check(primary.CanApply&&primary.Wires[0].Role==CableRole.Primary&&primary.Wires[0].Holders.Contains("a1"),"Primary preset colors automatically select a Primary lane");
        var backup=Planner.Build(laneWorld,roleRules,new[]{request with{Role=CableRole.Backup}});
        Check(backup.CanApply&&backup.Wires[0].Holders.Contains("b1")&&!backup.Wires[0].Holders.Contains("a1"),"Explicit Backup role uses the Backup lane independently of cable color");
        Check(!Planner.Build(laneWorld,roleRules,new[]{request with{Role=CableRole.Any}}).CanApply,"Shared cables cannot enter lanes reserved for Primary or Backup");
        Check(!Planner.Build(laneWorld,roleRules,new[]{request with{Role=CableRole.Backup,Via=new[]{"a0","a1","a2"},ExactRoute=true}}).CanApply,"Manual waypoints enforce Primary/Backup reservations");
        var sideRules=roleRules.ToDictionary(p=>p.Key,p=>p.Value with{SameSide=true});
        Check(Planner.Build(laneWorld,sideRules,new[]{request}).CanApply&&!Planner.Build(laneWorld,sideRules,new[]{request with{Role=CableRole.Backup}}).CanApply,"Nearby racks use their own bank rather than a reserved lane across the tray");
        var opposite=laneWorld with{Racks=laneWorld.Racks.Select(r=>r with{Position=r.Position with{Z=1}}).ToArray()};
        Check(Planner.Build(opposite,sideRules,new[]{request with{Role=CableRole.Backup}}).CanApply&&!Planner.Build(opposite,sideRules,new[]{request}).CanApply,"Moving the endpoint racks to the other side selects the other bank");
        Check(!Planner.Build(laneWorld,sideRules,new[]{request with{Role=CableRole.Backup,Via=new[]{"b0","b1","b2"},ExactRoute=true}}).CanApply,"Exact manual routes also respect the chosen rack side");
        var supportBypass=laneWorld with{Holders=laneWorld.Holders.Concat(new[]{new HolderInfo("frame-a",null,"upper",new(0,2.8,-.1),true),new HolderInfo("frame-b",null,"upper",new(1,2.8,-.1),true)}).ToArray(),Edges=laneWorld.Edges.Concat(new[]{new EdgeInfo("h1","frame-a"),new EdgeInfo("frame-a","frame-b"),new EdgeInfo("frame-b","h4")}).ToArray()};
        Check(!Planner.Build(supportBypass,sideRules,new[]{request with{Role=CableRole.Backup}}).CanApply,"Support-frame chains cannot bypass the clip bank's rack-side reservation");
        var frameEntry=Planner.Build(supportBypass,roleRules,new[]{request with{Role=CableRole.Primary}});
        Check(frameEntry.CanApply&&frameEntry.Wires[0].Holders.Contains("a1"),"A support-frame endpoint enters and traverses its real permitted clip lane");
        var fullyBlocked=roleRules.ToDictionary(p=>p.Key,p=>p.Value with{Media=Array.Empty<Medium>()});
        Check(!Planner.Build(supportBypass,fullyBlocked,new[]{request with{Role=CableRole.Primary}}).CanApply,"Frame-to-clip entries cannot bypass blocked media or use only the support frame");
        V3 Turn(V3 p)=>new(p.Z,p.Y,-p.X);
        var turned=laneWorld with{Lanes=OverheadLanes.Build(laneWorld),Holders=laneWorld.Holders.Select(h=>h with{Position=Turn(h.Position)}).ToArray(),Racks=laneWorld.Racks.Select(r=>r with{Position=Turn(r.Position)}).ToArray(),Sections=laneWorld.Sections.Select(s=>s with{Position=Turn(s.Position),Yaw=90}).ToArray(),Ports=laneWorld.Ports.Select(p=>p with{Position=Turn(p.Position)}).ToArray()};
        Check(Planner.Build(turned,sideRules,new[]{request}).CanApply&&!Planner.Build(turned,sideRules,new[]{request with{Role=CableRole.Backup}}).CanApply,"Rack-side reservations follow a ninety-degree rotated physical piece");
        var topWorld=world with{Racks=new[]{rackA,rackB with{Position=new(1,0,0)}},
            Ports=new[]{Port("old-a","sw1",0,0,91) with{Position=new(0,2.9,0)},Port("old-b","sw2",0,1,91) with{Position=new(1,2.9,0)},Port("a","sw1",1,0) with{Position=new(0,2.9,0)},Port("b","sw2",1,1) with{Position=new(1,2.9,0)}},
            Holders=new[]{new HolderInfo("entry",null,"upper",new(0,3,-.05),true),new HolderInfo("clip",null,"upper",new(.5,3.2,0)),new HolderInfo("exit",null,"upper",new(1,3,-.05),true)},
            Edges=new[]{new EdgeInfo("entry","clip"),new EdgeInfo("clip","exit")},Wires=new[]{new ExistingWire(91,"old-a","old-b",Medium.Fibre,"#00FF00",5,new[]{"entry","clip","exit"})}};
        var topLane=OverheadLanes.Build(topWorld).Single();var topRules=new Dictionary<string,SectionRule>{{topLane.Id,new(new[]{Medium.Fibre},false,true,CableRole.Primary)}};
        var topPlan=Planner.Build(topWorld,topRules,new[]{request with{ReferenceCable=91}});
        Check(topPlan.CanApply&&topPlan.Wires.Single().Holders.SequenceEqual(new[]{"entry","clip","exit"}),"A demonstrated top-of-rack direct entry follows its real clip lane without inventing rack hooks");
        Check(!Planner.Build(topWorld,topRules,new[]{request}).CanApply,"A direct top-of-rack transition is not guessed without a demonstrated reference");
        var leaf=topWorld with{Holders=topWorld.Holders.Append(new HolderInfo("shortcut",null,"other",new(.5,2.8,-.4))).ToArray(),Edges=new[]{new EdgeInfo("entry","clip"),new EdgeInfo("entry","shortcut"),new EdgeInfo("shortcut","exit")}};
        Check(!Planner.Build(leaf,topRules,new[]{request with{ReferenceCable=91}}).CanApply,"A dead-end clip cannot satisfy lane routing by laying a loop and doubling back");
        Check(PresetCatalog.RoleFor(PresetCatalog.Defaults(),Medium.QFibre,"#FF00D4")==CableRole.Primary&&PresetCatalog.RoleFor(PresetCatalog.Defaults(),Medium.QFibre,"#FFC300")==CableRole.Backup,"Pink QSFP is Primary and orange QSFP is Backup");
        var migrated=PresetCatalog.Save(Array.Empty<CablePreset>(),new("qsfp-primary","QSFP Primary",Medium.QFibre,"#FF00D4"));
        Check(migrated.Single().Role==CableRole.Primary,"Existing default presets without role metadata upgrade to their named role");
        var ambiguous=false;try{PresetCatalog.RoleFor(new[]{new CablePreset("one","One",Medium.Fibre,"#00FF00",CableRole.Primary),new CablePreset("two","Two",Medium.Fibre,"#00FF00",CableRole.Backup)},Medium.Fibre,"#00FF00");}catch(ArgumentException){ambiguous=true;}
        Check(ambiguous,"Conflicting preset roles fail without silently choosing the wrong reserved lane");
        var open=new Dictionary<string,SectionRule>();
        var planned=Planner.Build(world,open,new[]{request});
        Check(planned.CanApply&&planned.Wires.Length==1,"A connected physical hook graph produces a plan");
        Check(planned.Wires[0].Holders.Contains("h2")&&!planned.Wires[0].Holders.Contains("h5"),"Shortest permitted tray is selected");
        Check(planned.Wires[0].Color=="#00FF00"&&planned.Wires[0].Medium==Medium.Fibre,"Requested color and medium are retained");
        var upperBlocked=new Dictionary<string,SectionRule>{{"upper",new(new[]{Medium.UTP},true,true)}};
        var alternate=Planner.Build(world,upperBlocked,new[]{request});
        Check(alternate.CanApply&&alternate.Wires[0].Holders.Contains("h5")&&!alternate.Wires[0].Holders.Contains("h2"),"A medium restriction selects the allowed alternate overhead");
        var allBlocked=new Dictionary<string,SectionRule>(upperBlocked){{"lower",new(Array.Empty<Medium>(),true,true)}};
        var blocked=Planner.Build(world,allBlocked,new[]{request});
        Check(!blocked.CanApply&&blocked.Errors.Length==1,"No permitted route fails without a straight-line fallback");
        var disconnected=world with{Edges=Array.Empty<EdgeInfo>()};
        Check(!Planner.Build(disconnected,open,new[]{request}).CanApply,"Distant parallel hooks are not joined across empty space");
        var customerWorld=world with{Devices=new[]{Node("sw1","r1","customer"),Node("sw2","r2")}};
        var internalOnly=new Dictionary<string,SectionRule>{{"upper",new(new[]{Medium.Fibre},false,true)},{"lower",new(new[]{Medium.Fibre},false,true)}};
        Check(!Planner.Build(customerWorld,internalOnly,new[]{request}).CanApply,"A customer wall lead cannot use internal-only overhead");
        Check(Planner.Build(world,internalOnly,new[]{request}).CanApply,"A non-customer switch link can use internal-only overhead");
        var serverWorld=world with{Devices=new[]{Node("sw1","r1","server"),Node("sw2","r2")}};
        Check(!Planner.Build(serverWorld,internalOnly,new[]{request}).Wires[0].Customer,"A customer-assigned server does not turn its physical cable into a customer wall lead");
        var occupied=world with{Ports=new[]{world.Ports[0] with{CableId=7},world.Ports[1]}};
        Check(!Planner.Build(occupied,open,new[]{request}).CanApply,"Occupied ports are not replaced");
        Check(!Planner.Build(world,open,new[]{request,request}).CanApply,"Duplicate reservations invalidate a whole reviewed plan");
        Check(!Planner.Build(world,open,new[]{request with{B="a"}}).CanApply,"A device cannot be wired to itself");
        Check(!Planner.Build(world,open,new[]{request with{Color="red<script>"}}).CanApply,"Unknown or malformed cable colors are rejected");
        var mismatch=world with{Ports=new[]{world.Ports[0],world.Ports[1] with{Medium=Medium.QFibre}}};
        Check(!Planner.Build(mismatch,open,new[]{request}).CanApply,"Fibre and QFibre ports cannot be mixed");
        var correctionWorld=world with{Ports=world.Ports.Concat(world.Ports.Select(p=>p with{Id=p.Id+"2",Index=1})).ToArray()};
        var wrongType=Planner.Build(correctionWorld,open,new[]{request with{Medium=Medium.UTP},request with{A="a2",B="b2"}});
        Check(wrongType.Requests!.Length==2&&wrongType.Reviews!.Length==2&&wrongType.Reviews[0].Error!.Contains("selected cable medium")&&wrongType.Reviews[1].WireIndex==0,"A wrong cable type keeps its request and indexed error alongside unrelated priced wires");
        var corrected=Planner.Build(correctionWorld,open,wrongType.Requests.Select((r,i)=>i==0?r with{Medium=Medium.Fibre}:r));
        Check(corrected.CanApply&&corrected.Wires.Length==2&&corrected.Reviews!.All(r=>r.Error==null)&&corrected.Wires[1].A=="a2","Changing the rejected cable type revalidates the same endpoints and preserves the other connection");
        var discarded=Planner.Build(correctionWorld,open,wrongType.Requests.Skip(1));
        Check(discarded.CanApply&&discarded.Reviews!.Single().RequestIndex==0&&discarded.Errors.Length==0,"Removing a failed request clears its error instead of leaving an unfixable empty preview");
        var missing=world with{Ports=world.Ports.Select(p=>p with{ModuleId=-1,Speed=0}).ToArray(),Modules=new[]{new ModuleChoice(8,0,Medium.Fibre,5,12),new ModuleChoice(9,1,Medium.QFibre,80,1)}};
        var modulePlan=Planner.Build(missing,open,new[]{request});
        Check(modulePlan.CanApply&&modulePlan.Wires[0].Modules.All(m=>m.Type==8),"Cheap incompatible QSFP modules are excluded");
        Check(modulePlan.Cost==modulePlan.Wires[0].CableCost+24,"The quote includes both required modules");
        Check(!Planner.Build(missing with{Modules=Array.Empty<ModuleChoice>()},open,new[]{request}).CanApply,"Missing purchasable modules fail before any game changes");
        Check(!Planner.Build(world with{CablePrices=new()},open,new[]{request}).CanApply,"An unavailable cable reel cannot be quoted");
        Check(Planner.RulesHash(open)!=Planner.RulesHash(internalOnly),"Changing overhead policy invalidates its plan fingerprint");
        Check(LocalAccess.Allows("127.0.0.1:8178","http://127.0.0.1:8178","same-origin",8178),"Same-origin planner requests are accepted");
        Check(!LocalAccess.Allows("evil.example:8178",null,null,8178),"DNS rebinding hosts are refused");
        Check(!LocalAccess.Allows("127.0.0.1:8178","https://evil.example","cross-site",8178),"Foreign web origins are refused");
        Check(!LocalAccess.Allows("127.0.0.1:8178",null,"cross-site",8178),"Cross-site browser requests without Origin are refused");
        var middle=world with{Holders=world.Holders.Append(new HolderInfo("middle",null,"middle-section",new(5,3,.1))).ToArray()};
        var avoidMiddle=Planner.Build(middle,new Dictionary<string,SectionRule>{{"middle-section",new(Array.Empty<Medium>(),true,true)}},new[]{request});
        Check(avoidMiddle.CanApply&&avoidMiddle.Wires[0].Holders.Contains("h5"),"A learned long segment cannot skip the policy of an intermediate overhead section");
        Check(world.Fingerprint()!=(world with{Ports=world.Ports.Select(p=>p with{CableId=10}).ToArray()}).Fingerprint(),"Occupancy changes invalidate the reviewed world fingerprint");
        var recovered=TraceRecovery.HoldersOnTrace(new[]{new HolderInfo("second",null,"tray",new(2,.005,0)),new HolderInfo("first",null,"tray",new(1,0,0)),new HolderInfo("other-lane",null,"tray2",new(1,.03,0))},new[]{new V3(0,0,0),new V3(3,0,0)});
        Check(recovered.SequenceEqual(new[]{"first","second"}),"Saved trace segments recover real hooks in travel order and exclude adjacent lanes");
        Check(TraceRecovery.HoldersOnTrace(world.Holders,Array.Empty<V3>()).Length==0,"An absent loaded trace never invents holders");
        var directWorld=world with{Holders=Array.Empty<HolderInfo>(),Devices=world.Devices.Select(d=>d with{RackId="r1"}).ToArray(),Wires=new[]{new ExistingWire(88,"a","b",Medium.Fibre,"#00FF00",5,Array.Empty<string>())},Edges=Array.Empty<EdgeInfo>()};
        Check(TraceRecovery.Recover(directWorld,new Dictionary<int,V3[]>{{88,new[]{world.Ports[0].Position,world.Ports[1].Position}}}).Wires[0].Direct,"A saved straight connection inside one rack retains its demonstrated direct route");
        var riserWorld=world with{Holders=new[]{new HolderInfo("old","r1","old-rack",new(0,1,0)),new HolderInfo("old-tray",null,"tray",new(0,1.2,.2)),new HolderInfo("new","r2","new-rack",new(10,1,0)),new HolderInfo("new-tray",null,"tray",new(10,1.2,.2))},Edges=new[]{new EdgeInfo("old","old-tray"),new EdgeInfo("old-tray","new-tray")}};
        Check(Planner.Build(riserWorld,open,new[]{request}).CanApply,"An empty rack learns a short rack-to-rail transition from demonstrated geometry");
        Check(!Planner.Build(riserWorld with{Holders=riserWorld.Holders.Select(h=>h.Id=="new-tray"?h with{Position=new(10,1.2,1)}:h).ToArray()},open,new[]{request}).CanApply,"A learned riser cannot jump to a different overhead lane");
        Check(!Planner.Build(riserWorld,new Dictionary<string,SectionRule>{{"tray",new(Array.Empty<Medium>(),true,true)}},new[]{request}).CanApply,"A learned rack riser still obeys the physical overhead policy");
        var manual=Planner.Build(world,open,new[]{request with{Via=new[]{"h5","h6"}}});
        Check(manual.CanApply&&manual.Wires[0].Holders.Contains("h5")&&manual.Wires[0].Via!.SequenceEqual(new[]{"h5","h6"}),"Map-selected waypoints override the shorter automatic route and survive preview");
        Check(!Planner.Build(world,allBlocked,new[]{request with{Via=new[]{"h5"}}}).CanApply,"A manually selected waypoint cannot bypass an overhead prohibition");
        Check(!Planner.Build(world,open,new[]{request with{Via=new[]{"missing"}}}).CanApply,"A removed manual waypoint fails instead of silently rerouting");
        Check(!Planner.Build(world,open,new[]{request with{Via=new[]{"h5","h5"}}}).CanApply,"Repeated manual waypoints are refused");
        Check(Planner.Build(disconnected,open,new[]{request with{Via=new[]{"h1","h2","h3","h4"},ExactRoute=true}}).CanApply,"An explicitly marked complete route works before any reference cables exist");
        Check(!Planner.Build(disconnected,open,new[]{request with{ExactRoute=true}}).CanApply,"Exact routing requires a user-marked holder sequence");
        Check(!Planner.Build(middle,new Dictionary<string,SectionRule>{{"middle-section",new(Array.Empty<Medium>(),true,true)}},new[]{request with{Via=new[]{"h1","h2","h3","h4"},ExactRoute=true}}).CanApply,"An exact horizontal path cannot skip a forbidden intermediate overhead section");
        Check(manual.Requests![0].Via!.Length==2,"Original requests remain available when individual preview routes are edited");
        var copper=missing with{Ports=new[]{world.Ports[0] with{Medium=Medium.UTP,Family=-1,ModuleId=-1,Speed=.2},missing.Ports[1]},Modules=new[]{new ModuleChoice(3,0,Medium.UTP,.2,12)},CablePrices=new(){{Medium.UTP,2}}};
        Check(Planner.Build(copper,open,new[]{request with{Medium=Medium.UTP}}).CanApply,"An empty SFP cage accepts a compatible copper module for a fixed copper endpoint");
        Check(!Planner.Build(copper,open,new[]{request with{Medium=Medium.QFibre}}).CanApply,"Explicit cable medium cannot override incompatible fixed hardware");
        var defaults=PresetCatalog.Defaults();
        Check(defaults.Length==6&&defaults.Single(p=>p.Id=="qsfp-backup").Color=="#FFC300","The six requested primary and backup cable presets retain their exact colors");
        var savedPreset=PresetCatalog.Save(defaults,new("","Lab trunk",Medium.Fibre,"#abcdef"));
        Check(savedPreset.Length==7&&savedPreset[^1].Color=="#ABCDEF","A new named cable preset normalizes and retains its explicit color");
        Check(PresetCatalog.Save(savedPreset,savedPreset[^1] with{Name="New name"}).Length==7,"Editing a preset updates the same record without duplication");
        var invalidPreset=false;try{PresetCatalog.Save(defaults,new("","FIBER Primary",Medium.Fibre,"#FFFFFF"));}catch(ArgumentException){invalidPreset=true;}
        Check(invalidPreset,"Duplicate preset names are refused");
        invalidPreset=false;try{PresetCatalog.Save(defaults,new("","Invalid",(Medium)99,"red"));}catch(ArgumentException){invalidPreset=true;}
        Check(invalidPreset,"Invalid preset colors and media are refused before saving");

        // A learned rack has a local switch and an explicit remote distributor.
        var template=world with
        {
            Devices=new[]{Node("source","r1"),Node("target","r2"),new DeviceInfo("dist","Distribution A","switch","Distributor",null,new(20,1,0))},
            Ports=new[]{Port("s0","source",0,0,42),Port("s1","source",1,0,43),Port("t0","target",0,10),Port("t1","target",1,10),Port("d0","dist",0,20,42),Port("d1","dist",1,20,43),Port("d2","dist",2,20),Port("d3","dist",3,20)},
            Wires=new[]{new ExistingWire(42,"s0","d0",Medium.Fibre,"#00FFFF",5,Array.Empty<string>()),new ExistingWire(43,"s1","d1",Medium.Fibre,"#00FFFF",5,Array.Empty<string>())}
        };
        var generated=Planner.FromRack(template,new("r1","r2",new()));
        Check(generated.Length==2&&generated.All(w=>w.B is "d2" or "d3"),"A rack template uses new free ports on the same explicit distributor");
        Check(generated.Select(w=>w.B).Distinct().Count()==2,"Parallel reference cables reserve different distributor ports");
        Check(generated.Select(w=>w.ReferenceCable).SequenceEqual(new int?[]{42,43}),"Parallel cable counts and their learned branch styles are preserved");
        var original=template.Wires[0];
        var already=template with{Ports=template.Ports.Select(p=>p.Id is "t0" or "d2"?p with{CableId=90}:p).ToArray(),
            Wires=template.Wires.Append(new ExistingWire(90,"t0","d2",Medium.Fibre,"#00FFFF",5,Array.Empty<string>())).ToArray()};
        Check(Planner.FromRack(already,new("r1","r2",new())).Length==1,"A partially wired target receives only the missing parallel cable");
        var full=template with{Ports=template.Ports.Select(p=>p.DeviceId=="dist"?p with{CableId=1}:p).ToArray()};
        var refused=false;try{Planner.FromRack(full,new("r1","r2",new()));}catch(InvalidOperationException){refused=true;}
        Check(refused,"An exhausted distribution switch is reported instead of choosing another role");
        var noOverride=false;try{Planner.FromRack(template,new("r1","r2",new(){{"dist","target"}}));}catch(ArgumentException){noOverride=true;}
        Check(noOverride,"A rack switch cannot silently replace a distribution switch");
        var servers=template with
        {
            Devices=template.Devices.Concat(new[]{new DeviceInfo("old-server","Old server","server","Blue1","r1",new(0,.5,0),1),
                new DeviceInfo("new-server-1","New server 1","server","Blue2","r2",new(10,.5,0),1),new DeviceInfo("new-server-2","New server 2","server","Blue2","r2",new(10,.2,0),1)}).ToArray(),
            Ports=template.Ports.Concat(new[]{new PortInfo("old-nic","old-server",0,Medium.UTP,-1,-1,.2,44,new(0,.5,0)),
                new PortInfo("old-tor","source",2,Medium.UTP,-1,-1,.2,44,new(0,1,0)),new PortInfo("new-nic-1","new-server-1",0,Medium.UTP,-1,-1,.2,-1,new(10,.5,0)),
                new PortInfo("new-nic-2","new-server-2",0,Medium.UTP,-1,-1,.2,-1,new(10,.2,0)),new PortInfo("new-tor-1","target",2,Medium.UTP,-1,-1,.2,-1,new(10,1,0)),new PortInfo("new-tor-2","target",3,Medium.UTP,-1,-1,.2,-1,new(10,1,0))}).ToArray(),
            Wires=template.Wires.Append(new ExistingWire(44,"old-nic","old-tor",Medium.UTP,"#0000FF",.2,Array.Empty<string>(),true)).ToArray()
        };
        var copiedServers=Planner.FromRack(servers,new("r1","r2",new()));
        Check(copiedServers.Count(r=>r.ReferenceCable==44)==2,"Server count and generation may change within the same hardware family");
        Check(copiedServers.Where(r=>r.ReferenceCable==44).Select(r=>r.B).Distinct().Count()==2,"Every copied server reserves a distinct rack-switch port");
        var wrongFamily=false;try{Planner.FromRack(servers with{Devices=servers.Devices.Select(d=>d.Id=="new-server-2"?d with{ServerType=2}:d).ToArray()},new("r1","r2",new()));}catch(ArgumentException){wrongFamily=true;}
        Check(wrongFamily,"An unrelated server hardware family is not given a guessed wiring template");
        var json=JsonSerializer.Serialize(world,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,Converters={new System.Text.Json.Serialization.JsonStringEnumConverter()}});
        if(Environment.GetEnvironmentVariable("CABLEFLOW_FIXTURE") is string fixture)File.WriteAllText(fixture,json);
        Console.WriteLine($"{count} wiring planner checks passed.");
    }
}
