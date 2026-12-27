using RackAutoCableFix.Wiring;
using System.Text.Json;

static class WiringChecks
{
    public static void Run()
    {
        var count=0;
        void Check(bool valid,string name){if(!valid)throw new Exception(name);count++;Console.WriteLine("PASS "+name);}
        var reelPrices=new Dictionary<Medium,double>();
        CableCatalog.RecordReel(reelPrices,0,100,200);CableCatalog.RecordReel(reelPrices,2,100,900);
        Check(!reelPrices.ContainsKey(Medium.FC),"Copper and quad fibre reels cannot supply FC pricing");
        CableCatalog.RecordReel(reelPrices,1,100,400);CableCatalog.RecordReel(reelPrices,1,200,600);
        Check(reelPrices[Medium.FC]==3&&reelPrices[Medium.Fibre]==3,"Native type-1 fibre supplies the same cheapest reel price to Fibre and FC");
        CableCatalog.RecordReel(reelPrices,3,100,1);CableCatalog.RecordReel(reelPrices,1,0,1);CableCatalog.RecordReel(reelPrices,1,100,-1);
        Check(reelPrices[Medium.FC]==3&&reelPrices.Count==4,"Unknown native reel types and invalid prices do not create a cheap FC fallback");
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
        RouteProblem Diagnosis(WiringPlan plan)
        {
            if(plan.CanApply||plan.Wires.Length!=0||plan.Reviews?.Single().Problem is not { } problem)
                throw new Exception("Expected a rejected review with a diagnostic and no buildable wire.");
            return problem;
        }
        var noExit=world with{Edges=world.Edges.Where(e=>e.B!="h4").ToArray()};
        var gap=Diagnosis(Planner.Build(noExit,open,new[]{request}));
        Check(gap.Kind=="gap"&&gap.Holder=="h3"&&gap.Reached.SequenceEqual(new[]{"h1","h2","h3"}),"A physical gap highlights only the reachable prefix with all rules open");
        Check(Diagnosis(blocked).Kind=="medium"&&Diagnosis(blocked).Reached.SequenceEqual(new[]{"h1"}),"A forbidden medium identifies the first restriction without pricing the diagnostic trace");
        Check(Diagnosis(Planner.Build(noExit,upperBlocked,new[]{request})).Kind=="gap","A blocked dead end does not turn a physical gap into a rule error");
        Check(Diagnosis(Planner.Build(laneWorld,roleRules,new[]{request with{Role=CableRole.Any}})).Kind=="role","A role restriction is distinct from a missing physical link");
        Check(Diagnosis(Planner.Build(laneWorld,sideRules,new[]{request with{Role=CableRole.Backup,Via=new[]{"b0"}}})).Kind=="side","A reserved rack side identifies the blocked waypoint");
        Check(Diagnosis(Planner.Build(topWorld,topRules,new[]{request})).Port=="a","A missing rack entry focuses the port itself");
        var nearby=world with{Edges=world.Edges.Take(3).ToArray()};
        var adjacent=OverheadLanes.Build(nearby).Single(l=>l.Holders.Contains("h5"));
        foreach(var overrideRule in new[]{new SectionRule(new[]{Medium.UTP,Medium.Fibre,Medium.QFibre},true,true),new SectionRule(Array.Empty<Medium>(),false,false)})
        {
            var adjacentRules=new Dictionary<string,SectionRule>{{adjacent.Id,overrideRule}};
            var samePath=Planner.Build(nearby,adjacentRules,new[]{request});
            Check(samePath.CanApply&&samePath.Wires.Single().Holders.SequenceEqual(new[]{"h1","h2","h3","h4"}),"A separate overhead beside a rack cannot force a clip detour (#53)");
        }
        var panel=nearby with{Devices=new[]{world.Devices[0] with{RackId=null,Kind="customer"},world.Devices[1]},
            Ports=new[]{world.Ports[0] with{Position=new(0,2.7,.1)},world.Ports[1]}};
        Check(Planner.Build(panel,new Dictionary<string,SectionRule>{{adjacent.Id,SectionRule.All}},new[]{request}).CanApply,"An unrelated regulated tray does not block a customer panel");
        var marked=request with{ExactRoute=true,Via=new[]{"h1","h2","h3","h4"}};
        Check(Planner.Build(noExit,open,new[]{marked}).CanApply&&Diagnosis(Planner.Build(noExit,allBlocked,new[]{marked})).Kind=="medium","Marking a gap explicitly still validates rules");
        var customerWorld=world with{Devices=new[]{Node("sw1","r1","customer"),Node("sw2","r2")}};
        var internalOnly=new Dictionary<string,SectionRule>{{"upper",new(new[]{Medium.Fibre},false,true)},{"lower",new(new[]{Medium.Fibre},false,true)}};
        Check(!Planner.Build(customerWorld,internalOnly,new[]{request}).CanApply,"A customer wall lead cannot use internal-only overhead");
        Check(Diagnosis(Planner.Build(customerWorld,internalOnly,new[]{request})).Kind=="class","Customer restrictions identify the cable class");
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
        Check(LocalAccess.WebAsset("/")=="index.html"&&LocalAccess.WebAsset("/overhead-map.js")=="overhead-map.js","Whitelisted CableFlow web assets resolve to their filename");
        Check(LocalAccess.WebAsset("/../overhead-rules.json")==null&&LocalAccess.WebAsset("/web/app.js")==null&&LocalAccess.WebAsset("/unknown.js")==null,"Path traversal and unknown web asset paths are refused");
        {
            var tempRoot=Path.Combine(Path.GetTempPath(),"cableflow-web-check-"+Guid.NewGuid().ToString("N"));
            try
            {
                var webDir=Path.Combine(tempRoot,"web");Directory.CreateDirectory(webDir);
                var overrideFile=Path.Combine(webDir,"app.js");File.WriteAllText(overrideFile,"// override");
                Check(LocalAccess.LocalWebFile(tempRoot,"/app.js")==overrideFile,"Existing local web override file takes precedence over embedded assets");
                Check(LocalAccess.LocalWebFile(tempRoot,"/style.css")==null,"Missing local web override falls back to embedded resources");
                Check(LocalAccess.LocalWebFile(tempRoot,"/../overhead-rules.json")==null,"Local web override rejects non-whitelisted paths");
            }
            finally{if(Directory.Exists(tempRoot))Directory.Delete(tempRoot,true);}
        }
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
        var savedFingerprint=world.Fingerprint();
        var previewGraph=new HolderGraph(world,open);
        Planner.RoutePreview Preview(WireRequest r)=>Planner.PreviewRoute(world,open,r,PresetCatalog.Defaults(),()=>previewGraph,savedFingerprint);
        var automaticPreview=Preview(request);
        var viaPreview=Preview(request with{Via=new[]{"h5","h6"}});
        Check(automaticPreview.Wire!.Holders.SequenceEqual(new[]{"h1","h2","h3","h4"})&&automaticPreview.Wire.Color=="#00FF00","Live preview follows every automatic holder in cable color");
        Check(viaPreview.Wire!.Holders.SequenceEqual(manual.Wires[0].Holders)&&viaPreview.Wire.Length==manual.Wires[0].Length,"Preview with waypoints matches the quoted route and length");
        Check(Preview(request).Wire!.Holders.SequenceEqual(automaticPreview.Wire.Holders)&&world.Fingerprint()==savedFingerprint,"Reset restores the original route without changing the world");
        var rejected=Planner.PreviewRoute(world,allBlocked,request with{Via=new[]{"h5"}},PresetCatalog.Defaults(),()=>new HolderGraph(world,allBlocked),savedFingerprint);
        Check(rejected.Wire==null&&rejected.Problem?.Holder=="h5"&&rejected.Error!=null,"Blocked preview identifies the actual failing holder and supplies no wire");
        Check(Preview(request with{ExactRoute=true}).Wire==null&&Preview(request with{Via=new[]{"h5","h5"}}).Wire==null,"An empty exact route and duplicate waypoints cannot produce a preview");
        var exact=Preview(request with{ExactRoute=true,Via=manual.Wires[0].Holders});
        Check(exact.Wire!.ExactRoute&&exact.Wire.Holders.SequenceEqual(manual.Wires[0].Holders),"Exact mode uses the complete selected path");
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
        Check(defaults.Length==8&&defaults.Single(p=>p.Id=="qsfp-backup").Color=="#FFC300","The six Ethernet presets retain their colors alongside two FC presets");
        var savedPreset=PresetCatalog.Save(defaults,new("","Lab trunk",Medium.Fibre,"#abcdef"));
        Check(savedPreset.Length==9&&savedPreset[^1].Color=="#ABCDEF","A new named cable preset normalizes and retains its explicit color");
        Check(PresetCatalog.Save(savedPreset,savedPreset[^1] with{Name="New name"}).Length==9,"Editing a preset updates the same record without duplication");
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
        // SAN: servers added later take free switch ports instead of colliding with cabled ones,
        // box links route through the topmost copper-side ring, and HBA cables stay on the opposite side.
        {
            var rackS=new RackInfo("rs","RS",new(30,0,0));
            var sanPresets=new[]{new CablePreset("fa","A",Medium.FC,"#FF8800",CableRole.Primary),new CablePreset("fb","B",Medium.FC,"#00AAFF",CableRole.Backup)};
            DeviceInfo Dev(string id,string kind,double y)=>new(id,id,kind,kind,"rs",new(30,y,0));
            PortInfo P(string dev,int i,int cable=-1,double y=1)=>new(dev+":"+i,dev,i,Medium.FC,-1,-1,32,cable,new(30,y,0));
            var devs=new[]{Dev("swA","storageswitch",3),Dev("swB","storageswitch",2.9),Dev("box","storagebox",2.5),
                Dev("n1","hba",2.2),Dev("o1","hba",2.0),Dev("n2","hba",1.9),Dev("o2","hba",1.8),Dev("srv","server",1.5),Dev("tor","switch",3.1)};
            var ports=new List<PortInfo>();
            for(var i=0;i<8;i++){ports.Add(P("swA",i,i<2?100+i:i==7?200:i==6?201:-1,3));ports.Add(P("swB",i,i<2?110+i:i==7?210:i==6?211:-1,2.9));}
            for(var i=0;i<4;i++)ports.Add(P("box",i,i<2?100+i:110+i-2,2.5));
            ports.AddRange(new[]{P("o1",0,200,2.0),P("o1",1,210,2.0),P("o2",0,201,1.8),P("o2",1,211,1.8),P("n1",0,-1,2.2),P("n1",1,-1,2.2),P("n2",0,-1,1.9),P("n2",1,-1,1.9)});
            ports.AddRange(new[]{new PortInfo("srv:0","srv",0,Medium.UTP,-1,-1,.2,50,new(29.8,1.5,0)),new PortInfo("tor:0","tor",0,Medium.UTP,-1,-1,.2,50,new(29.8,3.1,0))});
            var sanHolders=new List<HolderInfo>();
            for(var i=0;i<4;i++)
            {
                var y=1.5+i*.5;
                sanHolders.Add(new($"cu-out-{i}","rs","cu-side",new(29.67,y,.1)));
                sanHolders.Add(new($"cu-in-{i}","rs","cu-side",new(29.70,y,.1)));
                sanHolders.Add(new($"san-out-{i}","rs","san-side",new(30.33,y,.1)));
                sanHolders.Add(new($"san-in-{i}","rs","san-side",new(30.30,y,.1)));
            }
            var wires=new List<ExistingWire>{new(50,"srv:0","tor:0",Medium.UTP,"#1450FF",.2,new[]{"cu-out-0","cu-out-3"})};
            void W(int id,string a,string b)=>wires.Add(new(id,a,b,Medium.FC,"#FF8800",32,Array.Empty<string>()));
            W(100,"box:0","swA:0");W(101,"box:1","swA:1");W(110,"box:2","swB:0");W(111,"box:3","swB:1");
            W(200,"o1:0","swA:7");W(210,"o1:1","swB:7");W(201,"o2:0","swA:6");W(211,"o2:1","swB:6");
            var sWorld=world with{Racks=new[]{rackS},Devices=devs,Ports=ports.ToArray(),Holders=sanHolders.ToArray(),
                Sections=new[]{new SectionInfo("cu-side","Copper side",new(29.68,2,.1),false),new SectionInfo("san-side","SAN side",new(30.32,2,.1),false)},
                Edges=Array.Empty<EdgeInfo>(),Wires=wires.ToArray(),Lanes=null,CablePrices=new(){{Medium.FC,2}}};
            var add=SanRack.Connect(sWorld,"rs",sanPresets).Wires;
            var targets=add.Select(r=>r.B).ToHashSet();
            Check(add.Length==4&&targets.SetEquals(new[]{"swA:5","swA:4","swB:5","swB:4"}),"New HBA servers take the free storage switch ports, never ports already cabled");
            Check(add.Single(r=>r.A=="n1:0").B=="swA:5"&&add.Single(r=>r.A=="n2:1").B=="swB:4","Free SAN ports are handed out top to bottom from the last free port down");
            var sanPlan=Planner.Build(sWorld,new Dictionary<string,SectionRule>(),add,sanPresets);
            Check(sanPlan.CanApply&&sanPlan.Wires.Length==4,"SAN HBA wiring plans cleanly on the side opposite copper");
            Check(sanPlan.Wires.All(w=>w.Medium==Medium.FC&&w.Holders.All(h=>h.StartsWith("san-"))),"SAN HBA cables use only FC on the right-side guides");
            Check(sanPlan.Wires.Where(w=>w.Role==CableRole.Primary).All(w=>w.Holders.All(h=>h.StartsWith("san-in-")))&&
                sanPlan.Wires.Where(w=>w.Role==CableRole.Backup).All(w=>w.Holders.All(h=>h.StartsWith("san-out-"))),"SAN Primary uses the right frame's inner/left column and Secondary the outer/right column");
            var freshBoxWorld=sWorld with{Ports=sWorld.Ports.Select(p=>p.DeviceId=="box"||(p.DeviceId is "swA" or "swB"&&p.Index<2)?p with{CableId=-1}:p).ToArray(),
                Wires=sWorld.Wires.Where(w=>w.Id is not (100 or 101 or 110 or 111)).ToArray()};
            var boxPlan=Planner.Build(freshBoxWorld,new Dictionary<string,SectionRule>(),new[]{
                new WireRequest("box:0","swA:0",Color:"#FF8800",Medium:Medium.FC,Role:CableRole.Primary),
                new WireRequest("box:2","swB:0",Color:"#00AAFF",Medium:Medium.FC,Role:CableRole.Backup)},sanPresets);
            Check(boxPlan.CanApply&&boxPlan.Wires.Single(w=>w.A=="box:0").Holders.All(h=>h.StartsWith("san-in-"))&&
                boxPlan.Wires.Single(w=>w.A=="box:2").Holders.All(h=>h.StartsWith("san-out-")),"Storage box links use the same separate right-side FC columns as HBAs");
            WorldInfo AddSecondBox(WorldInfo first)=>first with
            {
                Devices=first.Devices.Prepend(Dev("box-2","storagebox",2.3)).ToArray(),
                Ports=first.Ports.Concat(Enumerable.Range(0,4).Select(i=>P("box-2",i,y:2.3))).ToArray()
            };
            var twoFresh=AddSecondBox(freshBoxWorld);
            var freshRequests=SanRack.Connect(twoFresh,"rs",sanPresets).Wires;
            Check(freshRequests.Length==12&&freshRequests.Select(r=>r.B).Distinct().Count()==12&&
                freshRequests.Single(r=>r.A=="box:0").B=="swA:0"&&freshRequests.Single(r=>r.A=="box-2:0").B=="swA:2"&&
                freshRequests.Single(r=>r.A=="box-2:2").B=="swB:2",
                "Two storage boxes use distinct low ports on both fabrics, starting with the upper box");
            var addBoxWorld=AddSecondBox(sWorld);
            var addBox=SanRack.Connect(addBoxWorld,"rs",sanPresets).Wires;
            var addBoxPlan=Planner.Build(addBoxWorld,new Dictionary<string,SectionRule>(),addBox,sanPresets);
            Check(addBoxPlan.CanApply&&addBoxPlan.Wires.Length==8&&addBox.All(r=>!r.A.StartsWith("box:"))&&
                addBox.Select(r=>r.B).ToHashSet().SetEquals(new[]{"swA:2","swA:3","swA:4","swA:5","swB:2","swB:3","swB:4","swB:5"})&&
                addBoxPlan.Wires.All(w=>w.Medium==Medium.FC&&w.Holders.All(h=>h.StartsWith(w.Role==CableRole.Primary?"san-in-":"san-out-"))),
                "Adding a second storage box preserves existing links and keeps both new FC fabrics separated from HBA port allocation");
            var sparseBox=addBoxWorld with
            {
                Ports=addBoxWorld.Ports.Where(p=>p.DeviceId!="n2").Select(p=>p.Id=="swA:2"?p with{CableId=999}:p).ToArray()
            };
            var sparseRequests=SanRack.Connect(sparseBox,"rs",sanPresets).Wires;
            Check(sparseRequests.Single(r=>r.A=="box-2:0").B=="swA:3"&&
                sparseRequests.Single(r=>r.A=="box-2:1").B=="swA:4"&&sparseRequests.Single(r=>r.A=="n1:0").B=="swA:5",
                "An already occupied low port is skipped when extending a wired SAN rack");
            var fullBackup=addBoxWorld with
            {
                Ports=addBoxWorld.Ports.Select(p=>p.DeviceId=="swB"&&p.Index is 2 or 3 or 4?p with{CableId=999}:p).ToArray()
            };
            var fullSan=sWorld with{Ports=sWorld.Ports.Select(p=>p.DeviceId=="swA"&&p.Index is 2 or 3 or 4 or 5?p with{CableId=999}:p).ToArray()};
            var limitedHbas=SanRack.Connect(fullSan,"rs",sanPresets);
            Check(limitedHbas.CapacityNote!=null&&limitedHbas.Wires.Select(r=>r.A).ToHashSet().SetEquals(new[]{"n1:1","n2:1"})&&
                limitedHbas.Wires.All(r=>r.Role==CableRole.Backup),"With a full Primary switch each unwired HBA gets one Backup link");
            var limitedBackup=SanRack.Connect(fullBackup,"rs",sanPresets);
            Check(limitedBackup.CapacityNote!=null&&limitedBackup.Wires.Select(r=>r.A.Split(':')[0]).Distinct().Count()==3,
                "A scarce fabric gives each unwired device a connection before a second fabric link");
            var manyBoxes=Enumerable.Range(0,15).Select(i=>Dev("b"+i,"storagebox",2.5-i*.06)).ToArray();
            var denseSan=sWorld with
            {
                Designer=true,Devices=devs.Take(2).Concat(manyBoxes).ToArray(),Wires=Array.Empty<ExistingWire>(),
                Ports=manyBoxes.SelectMany(d=>Enumerable.Range(0,8).Select(i=>P(d.Id,i,y:d.Position.Y)))
                    .Concat(Enumerable.Range(0,16).SelectMany(i=>new[]{P("swA",i,y:3),P("swB",i,y:2.9)})).ToArray()
            };
            var dense=SanRack.Connect(denseSan,"rs",sanPresets);
            Check(dense.CapacityNote?.Contains("90 FC ports")==true&&dense.Wires.Length==30&&
                dense.Wires.GroupBy(w=>w.A.Split(':')[0]).All(g=>g.Count()==2&&g.Any(w=>w.Role==CableRole.Primary)&&g.Any(w=>w.Role==CableRole.Backup))&&
                !dense.Wires.Any(w=>w.B.EndsWith(":15")),
                "Fifteen eight-port boxes on two sixteen-port fabrics receive one link per fabric and leave the last switch port free");
            var wiredPorts=dense.Wires.SelectMany(w=>new[]{w.A,w.B}).ToHashSet();
            var alreadyReduced=denseSan with{Ports=denseSan.Ports.Select(p=>wiredPorts.Contains(p.Id)?p with{CableId=500}:p).ToArray()};
            var preservesReduced=false;
            try{SanRack.Connect(alreadyReduced,"rs",sanPresets,allowEmpty:true);}
            catch(InvalidOperationException e){preservesReduced=e.Message.Contains("No additional SAN cables");}
            Check(preservesReduced,"Running the SAN toggle again does not treat a reduced plan as fully wired and disconnect it");
            var san=SanRack.Connections(sWorld,"rs");
            Check(san.Length==8&&san.All(w=>w.Id is 100 or 101 or 110 or 111 or 200 or 201 or 210 or 211),"SAN disconnect lists box and HBA cables to the storage switches in the rack");
            var wiredSan=sWorld with{Ports=sWorld.Ports.Select(p=>p.DeviceId is "n1" or "n2"?p with{CableId=300}:p).ToArray()};
            Check(SanRack.Connect(wiredSan,"rs",sanPresets,allowEmpty:true).Wires.Length==0,"SAN toggle receives an empty request list when all SAN ports are already wired");
            var altF10=ShortcutSpec.Parse("Alt+F10",new(ShortcutModifiers.None,"None"));
            Check(altF10.Modifiers==ShortcutModifiers.Alt&&altF10.KeyName=="F10"&&altF10.Display=="Alt+F10"&&altF10.Matches(ShortcutModifiers.Alt)&&!altF10.Matches(ShortcutModifiers.None),"Alt+F10 parses cleanly and does not trigger without Alt");
            var shiftF10=ShortcutSpec.Parse("Shift+F10",altF10);
            Check(shiftF10.Modifiers==ShortcutModifiers.Shift&&shiftF10.Display=="Shift+F10"&&!shiftF10.Matches(ShortcutModifiers.Alt),"Alternative modifier shortcuts like Shift+F10 parse cleanly");
            var disabledSan=ShortcutSpec.Parse("None",altF10);
            Check(disabledSan.IsNone&&disabledSan.Display=="None"&&!disabledSan.Matches(ShortcutModifiers.None),"None disables the SAN rack shortcut");
            // Off-centre rack pivot with no copper cables yet: UTP switch ports select the copper side.
            var offPivotRack=new RackInfo("rso","RSO",new(40,0,0));
            var rsoHolders=Enumerable.Range(0,5).SelectMany(i=>new[]{
                new HolderInfo($"l-out-{i}","rso","l-side",new(40.00,1.0+i*.35,.1)),
                new HolderInfo($"l-in-{i}","rso","l-side",new(40.03,1.0+i*.35,.1)),
                new HolderInfo($"r-in-{i}","rso","r-side",new(40.63,1.0+i*.35,.1)),
                new HolderInfo($"r-out-{i}","rso","r-side",new(40.66,1.0+i*.35,.1))
            }).ToArray();
            var rsoDevs=new[]{
                new DeviceInfo("acc","acc","switch","Switch","rso",new(40.33,2.6,0)),
                new DeviceInfo("sbox","sbox","storagebox","Box","rso",new(40.33,2.2,0)),
                new DeviceInfo("sswA","sswA","storageswitch","SSW","rso",new(40.33,2.0,0)),
                new DeviceInfo("sswB","sswB","storageswitch","SSW","rso",new(40.33,1.9,0)),
                new DeviceInfo("shba","shba","hba","HBA","rso",new(40.33,1.1,0))
            };
            var rsoPorts=new[]{
                new PortInfo("acc:0","acc",0,Medium.UTP,-1,-1,1,-1,new(40.15,2.6,0)),
                new PortInfo("acc:1","acc",1,Medium.FC,0,2,10,-1,new(40.55,2.6,0)),
                new PortInfo("sbox:0","sbox",0,Medium.FC,-1,-1,32,-1,new(40.20,2.2,0)),
                new PortInfo("sbox:1","sbox",1,Medium.FC,-1,-1,32,-1,new(40.40,2.2,0)),
                new PortInfo("sswA:0","sswA",0,Medium.FC,-1,-1,32,-1,new(40.20,2.0,0)),
                new PortInfo("sswA:1","sswA",1,Medium.FC,-1,-1,32,-1,new(40.35,2.0,0)),
                new PortInfo("sswB:0","sswB",0,Medium.FC,-1,-1,32,-1,new(40.20,1.9,0)),
                new PortInfo("sswB:1","sswB",1,Medium.FC,-1,-1,32,-1,new(40.35,1.9,0)),
                new PortInfo("shba:0","shba",0,Medium.FC,-1,-1,32,-1,new(40.25,1.1,0)),
                new PortInfo("shba:1","shba",1,Medium.FC,-1,-1,32,-1,new(40.30,1.1,0))
            };
            var rsoWorld=world with{Racks=new[]{offPivotRack},Devices=rsoDevs,Ports=rsoPorts,Holders=rsoHolders,
                Sections=new[]{new SectionInfo("l-side","Left",new(40.01,1.7,.1),false),new SectionInfo("r-side","Right",new(40.65,1.7,.1),false)},
                Wires=Array.Empty<ExistingWire>(),Edges=Array.Empty<EdgeInfo>(),Lanes=null,CablePrices=new(){{Medium.FC,2}}};
            var emptyCopperSan=Planner.Build(rsoWorld,new Dictionary<string,SectionRule>(),SanRack.Connect(rsoWorld,"rso",sanPresets).Wires,sanPresets);
            Check(emptyCopperSan.CanApply&&emptyCopperSan.Wires.Length==4,"SAN plan routes cleanly even before any copper cables are laid");
            Check(emptyCopperSan.Wires.Single(w=>w.A=="sbox:0").Holders.All(h=>h.StartsWith("r-in-"))&&
                emptyCopperSan.Wires.Single(w=>w.A=="sbox:1").Holders.All(h=>h.StartsWith("r-out-")),"Box jumpers keep Primary and Secondary on the right even with an off-centre rack pivot");
            Check(emptyCopperSan.Wires.Single(w=>w.A=="shba:0").Holders.All(h=>h.StartsWith("r-in-"))&&
                emptyCopperSan.Wires.Single(w=>w.A=="shba:1").Holders.All(h=>h.StartsWith("r-out-")),"HBA cables retain the same right-side fabric separation as storage boxes");
            var mixedSan=Planner.Build(rsoWorld,new Dictionary<string,SectionRule>(),new[]{new WireRequest("shba:0","acc:1",Color:"#FF8800",Medium:Medium.FC)},sanPresets);
            Check(!mixedSan.CanApply&&mixedSan.Errors.Any(e=>e.Contains("SAN ports can only connect")),"Manual SAN-to-non-SAN cabling in the same rack is rejected");
            foreach(var yaw in new[]{90d,180d,270d})
            {
                V3 Rotate(V3 p){var a=yaw*Math.PI/180;var x=p.X-40;return new(40+x*Math.Cos(a)+p.Z*Math.Sin(a),p.Y,-x*Math.Sin(a)+p.Z*Math.Cos(a));}
                var sanTurned=rsoWorld with{Racks=new[]{offPivotRack with{Yaw=yaw}},Devices=rsoDevs.Select(d=>d with{Position=Rotate(d.Position)}).ToArray(),Ports=rsoPorts.Select(p=>p with{Position=Rotate(p.Position)}).ToArray(),Holders=rsoHolders.Select(h=>h with{Position=Rotate(h.Position)}).ToArray()};
                var plan=Planner.Build(sanTurned,new Dictionary<string,SectionRule>(),SanRack.Connect(sanTurned,"rso",sanPresets).Wires,sanPresets);
                Check(plan.CanApply&&plan.Wires.Where(w=>w.Role==CableRole.Primary).All(w=>w.Holders.All(h=>h.StartsWith("r-in-")))&&plan.Wires.Where(w=>w.Role==CableRole.Backup).All(w=>w.Holders.All(h=>h.StartsWith("r-out-"))),"SAN guide directions follow rack rotation "+yaw);
            }
            var frontFace=rsoWorld with{Ports=rsoPorts.Select(p=>p with{Position=p.Position with{Z=.3}}).ToArray()};
            Check(SanRack.Guide(frontFace,"rso",CableRole.Primary).All(h=>h.StartsWith("l-in-"))&&SanRack.Guide(frontFace,"rso",CableRole.Backup).All(h=>h.StartsWith("l-out-")),"Right/left is viewed from the physical cable face, including mirrored prefab faces");
            var oneRail=rsoWorld with{Holders=rsoHolders.Where(h=>!h.Id.StartsWith("r-out-")).ToArray()};
            var sanGuideRefused=false;try{SanRack.Guide(oneRail,"rso",CableRole.Backup);}catch(InvalidOperationException){sanGuideRefused=true;}
            Check(sanGuideRefused,"A missing separate Secondary guide is rejected instead of sharing the Primary column");
            Check(!HolderGraph.DirectWithinRack(rsoWorld,rsoPorts[2],rsoPorts[4],rsoDevs[1],rsoDevs[2],new(9,"sbox:0","sswA:0",Medium.FC,"#00FF00",32,Array.Empty<string>(),true)),"A direct SAN reference cannot bypass automatic fabric separation");
            var wrongMedium=Planner.Build(rsoWorld,new Dictionary<string,SectionRule>(),new[]{new WireRequest("shba:0","sswA:1",Color:"#00FF00",Medium:Medium.Fibre)},sanPresets);
            Check(!wrongMedium.CanApply,"Ordinary optical Ethernet fibre cannot be selected for FC-only SAN sockets");
            var designer=rsoWorld with{Designer=true,CablePrices=new(){{Medium.FC,0}}};
            var designerPlan=Planner.Build(designer,new Dictionary<string,SectionRule>(),SanRack.Connect(designer,"rso",sanPresets).Wires,sanPresets);
            Check(designerPlan.CanApply&&designerPlan.Cost==0&&designer.Fingerprint()!=rsoWorld.Fingerprint(),"Designer previews are free and cannot reuse a live-room snapshot hash");
            var legacy=new[]{new CablePreset("fiber-primary","FIBER Primary",Medium.Fibre,"#112233",CableRole.Primary),new CablePreset("fiber-backup","FIBER Backup",Medium.Fibre,"#445566",CableRole.Backup)};
            var upgraded=PresetCatalog.WithFcDefaults(legacy);
            Check(upgraded.Take(2).SequenceEqual(legacy)&&upgraded.Single(p=>p.Medium==Medium.FC&&p.Role==CableRole.Primary).Color=="#112233"&&upgraded.Single(p=>p.Medium==Medium.FC&&p.Role==CableRole.Backup).Color=="#445566","FC preset migration preserves existing colors and keeps Ethernet presets intact");
            Check(PresetCatalog.WithFcDefaults(upgraded).SequenceEqual(upgraded),"FC preset migration is idempotent and preserves explicit FC presets");
        }
        // Server wiring order: top-down gives port 1 to the highest server; bottom-up gives port 1 to the lowest.
        {
            var orderedRack=serverRack with{
                Devices=new[]{Node("sw1","r1"),Node("sw2","r1"),
                    new DeviceInfo("srv-top","srv-top","server","Server","r1",new(0,2.5,0)),
                    new DeviceInfo("srv-bot","srv-bot","server","Server","r1",new(0,1.2,0))},
                Ports=new[]{Port("top-a","srv-top",0,0),Port("top-b","srv-top",1,0),Port("bot-a","srv-bot",0,0),Port("bot-b","srv-bot",1,0),
                    Port("sw1a","sw1",0,0),Port("sw1b","sw1",1,0),Port("sw2a","sw2",0,0),Port("sw2b","sw2",1,0)}};
            var topDown=ServerRack.Connect(orderedRack,"r1",PresetCatalog.Defaults(),bottomUp:false);
            var bottomUp=ServerRack.Connect(orderedRack,"r1",PresetCatalog.Defaults(),bottomUp:true);
            Check(topDown.Single(r=>r.A=="top-a").B=="sw1a"&&topDown.Single(r=>r.A=="bot-a").B=="sw1b","Top-down server wiring assigns switch port 1 to the highest server");
            Check(bottomUp.Single(r=>r.A=="bot-a").B=="sw1a"&&bottomUp.Single(r=>r.A=="top-a").B=="sw1b","Bottom-up server wiring assigns switch port 1 to the lowest server");
            var tplTop=Planner.FromRack(servers,new("r1","r2",new()),bottomUp:false);
            var tplBot=Planner.FromRack(servers,new("r1","r2",new()),bottomUp:true);
            Check(tplTop.Single(r=>r.A=="new-nic-1").B=="new-tor-1"&&tplBot.Single(r=>r.A=="new-nic-2").B=="new-tor-1","Rack template server copy respects the chosen top-down or bottom-up order");
        }
        // HBA cardinality follows the number of servers, not fixed rack gear.
        {
            var hbDevices=new[]{
                new DeviceInfo("old-hba","Old HBA","hba","HBA","r1",new(0,.5,0),1),
                new DeviceInfo("new-hba-1","New HBA 1","hba","HBA","r2",new(10,.5,0),1),
                new DeviceInfo("new-hba-2","New HBA 2","hba","HBA","r2",new(10,.2,0),2)};
            PortInfo Hp(string id,string d,int index,int cable=-1)=>new(id,d,index,Medium.FC,-1,-1,32,cable,new(0,.5,0));
            var hbaPorts=new[]{Hp("old-hba:0","old-hba",0),Hp("new-hba-1:0","new-hba-1",0),Hp("new-hba-2:0","new-hba-2",0)};
            var unconnected=servers with{Devices=servers.Devices.Concat(hbDevices).ToArray(),Ports=servers.Ports.Concat(hbaPorts).ToArray()};
            var ethernet=Planner.FromRack(servers,new("r1","r2",new()));
            Check(Planner.FromRack(unconnected,new("r1","r2",new())).SequenceEqual(ethernet),"Different unused HBA counts do not break Ethernet rack copying");
            Check(Planner.FromRack(unconnected with{Devices=unconnected.Devices.Where(d=>d.Id!="old-hba").ToArray()},new("r1","r2",new())).SequenceEqual(ethernet),"Target-only HBA cards do not require a nonexistent SAN template");
            var sanTemplate=unconnected with{
                Devices=unconnected.Devices.Concat(new[]{new DeviceInfo("old-san","Old SAN switch","storageswitch","SSW","r1",new(0,1,0)),new DeviceInfo("new-san","New SAN switch","storageswitch","SSW","r2",new(10,1,0))}).ToArray(),
                Ports=unconnected.Ports.Select(p=>p.Id=="old-hba:0"?p with{CableId=90}:p).Concat(new[]{Hp("old-san:7","old-san",7,90),Hp("new-san:0","new-san",0),Hp("new-san:6","new-san",6),Hp("new-san:7","new-san",7)}).ToArray(),
                Wires=unconnected.Wires.Append(new ExistingWire(90,"old-hba:0","old-san:7",Medium.FC,"#00FF00",32,Array.Empty<string>())).ToArray()};
            var copied=Planner.FromRack(sanTemplate,new("r1","r2",new()));
            Check(copied.Count(r=>r.ReferenceCable==90)==2&&copied.Single(r=>r.A=="new-hba-1:0").B=="new-san:7"&&copied.Single(r=>r.A=="new-hba-2:0").B=="new-san:6","SAN templates copy unequal HBA counts and reserve switch ports from the end");
            Check(Planner.FromRack(sanTemplate,new("r1","r2",new()),bottomUp:true).Single(r=>r.A=="new-hba-2:0").B=="new-san:7","HBA template copies retain the selected server order");
        }
        RackPairChecks.Run(Check);
        CustomerEntryChecks.Run(Check);
        HookChecks.Run(Check);
        Console.WriteLine($"{count} wiring planner checks passed.");
    }
}
