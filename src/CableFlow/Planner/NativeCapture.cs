using System.Globalization;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using UObj=UnityEngine.Object;

namespace RackAutoCableFix.Wiring;

internal sealed class NativeWorld
{
    public readonly Dictionary<string,CableLink> Ports=new();
    public readonly Dictionary<string,CableLink> Holders=new();
    public WorldInfo World=null!;
    public string Hash="";
    public long CaptureMilliseconds;
    public string? RackScope {get;private set;}
    public HashSet<string> RuleIds=new();
    long sourceRevision;
    readonly object graphGate=new();
    HolderGraph? graph;string graphRules="";
    public bool CanReuse()=>RackPilot.GameBridge.InventoryCache.Stable&&sourceRevision==RackPilot.GameBridge.InventoryCache.Revision&&!TopologyChanged();
    public HolderGraph Graph(IReadOnlyDictionary<string,SectionRule> rules)
    {
        lock(graphGate)
        {
            var stamp=Planner.RulesHash(rules);
            if(graph==null||graphRules!=stamp){graph=new HolderGraph(World,rules);graphRules=stamp;}
            return graph;
        }
    }
    nint mapPointer;int networkDevices,networkCables;
    public bool TopologyChanged()
    {
        if(World!=null&&World.Designer!=NativeContext.Designer)return true;
        var map=NetworkMap.instance;
        return map==null||map.Pointer!=mapPointer||(map.devices?.Count??0)!=networkDevices||(map.cableConnections?.Count??0)!=networkCables;
    }
    // SAN cards may carry physics and drift by fractions of a millimetre.
    static V3 Mm(V3 p)=>new(Math.Round(p.X,3),Math.Round(p.Y,3),Math.Round(p.Z,3));
    static V3 Position(Component c){var p=c.transform.position;return new(p.x,p.y,p.z);}
    static bool Placed(Component c)=>c!=null&&c.gameObject.scene.IsValid()&&c.gameObject.scene.isLoaded&&c.gameObject.activeInHierarchy;
    static string Stable(string text)=>WorldInfo.Hash(text)[..24];
    static string PointKey(Component c){var t=c.transform;var p=t.position;var e=t.eulerAngles;return string.Create(CultureInfo.InvariantCulture,$"{c.gameObject.scene.name}|{c.name}|{p.x:F4}|{p.y:F4}|{p.z:F4}|{e.x:F3}|{e.y:F3}|{e.z:F3}");}
    static string Name(Component component,string fallback)
    {
        var interact=component.TryCast<Interact>();
        if(!string.IsNullOrWhiteSpace(interact?.labelText))return interact.labelText;
        return fallback.Replace("(Clone)","").Trim();
    }
    static string RackName(Rack r)
    {
        if(!string.IsNullOrWhiteSpace(r.rackMount?.labelText))return r.rackMount.labelText;
        try
        {
            var type=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="AutoLabels")?.GetType("AutoLabels.RackDevices");
            var method=type?.GetMethod("RackLabel",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public);
            if(method?.Invoke(null,new object[]{r}) is string label&&!string.IsNullOrWhiteSpace(label))return label;
        }catch { }
        return "Rack "+(r.rackMount?.uid??r.GetInstanceID());
    }
    public static void RequireWorld(bool write=false)
    {
        if(NetworkMap.instance==null||CablePositions.instance==null||WaypointInitializationSystem.Instance==null||
            WaypointInitializationSystem.Instance.isLoading||!WaypointInitializationSystem.Instance.HasCompletedPostLoadEvaluation)
            throw new InvalidOperationException("Load a saved game first.");
        if(write&&CoopSession.Instance?.IsActive==true)
            throw new InvalidOperationException("Automatic cabling is available only in single-player.");
    }
    public IEnumerable<int> Capture(string? rackScope=null)
    {
        RackScope=rackScope;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        // The scene and native "post-load complete" flag can precede the
        // deferred network restore. Console already tracks that lifecycle;
        // wait on its managed cache instead of capturing the empty room.
        while(!RackPilot.GameBridge.InventoryCache.Stable)yield return 1;
        RequireWorld();
        var designer=NativeContext.Designer;
        sourceRevision=RackPilot.GameBridge.InventoryCache.Revision;
        mapPointer=NetworkMap.instance.Pointer;networkDevices=NetworkMap.instance.devices?.Count??0;networkCables=NetworkMap.instance.cableConnections?.Count??0;
        var racks=new List<RackInfo>();var nodes=new List<DeviceInfo>();var ports=new List<PortInfo>();var holders=new List<HolderInfo>();
        var sections=new Dictionary<string,SectionInfo>();var edges=new HashSet<(string,string)>();var wires=new List<ExistingWire>();
        var rackBySlot=new Dictionary<int,string>();var rackByPointer=new Dictionary<int,string>();
        Rack? scopedRack=null;
        var nativeRacks=UObj.FindObjectsOfType<Rack>();yield return 0;
        foreach(var rack in nativeRacks)
        {
            if(!Placed(rack))continue;
            if(!NativeContext.Allows(rack))continue;
            var id="rack:"+(rack.rackMount?.uid??rack.GetInstanceID());
            if(rackScope!=null&&id!=rackScope)continue;
            scopedRack=rack;
            racks.Add(new(id,RackName(rack),Position(rack),rack.transform.eulerAngles.y));rackByPointer[rack.GetInstanceID()]=id;
            if(rack.positions!=null)foreach(var slot in rack.positions)if(slot!=null)rackBySlot[slot.GetInstanceID()]=id;
            yield return 0;
        }
        if(rackScope!=null&&scopedRack==null)throw new InvalidOperationException("The selected rack is no longer placed.");
        var holderByPointer=new Dictionary<nint,string>();var portByPointer=new Dictionary<nint,string>();var portTransformByPointer=new HashSet<nint>();
        IEnumerable<int> AddNode(Component component,string id,string kind,string model,IEnumerable<CableLink> links,string? rackId=null,int serverType=-1,string? display=null,bool san=false)
        {
            if(nodes.Any(n=>n.Id==id))yield break;
            nodes.Add(new(id,Name(component,display??model),kind,model,rackId,san?Mm(Position(component)):Position(component),serverType));
            var index=0;
            foreach(var link in links)
            {
                if(link==null||link.typeOfLink==CableLink.TypeOfLink.None){index++;continue;}
                var portId=id+":"+index++;if(portByPointer.ContainsKey(link.Pointer))continue;
                var cage=link.isSFPPort||link.isFibrePort||link.insertedSFP!=null||link.sfpTypeInserted>=0;
                var family=cage?link.sfpTypeSupported:-1;
                var module=link.insertedSFP;
                var medium=module!=null?module.sfpType switch{3=>Medium.QFibre,2=>Medium.Fibre,_=>Medium.UTP}:
                    cage?(family==1?Medium.QFibre:Medium.Fibre):Medium.UTP;
                // SAN ports (storage box, storage switch, HBA) take fibre directly, without modules.
                var cableId=link.cableIDsOnLink;
                if(san){medium=Medium.FC;family=-1;if(cableId<=0)cableId=-1;}
                Ports[portId]=link;portByPointer[link.Pointer]=portId;portTransformByPointer.Add(link.transform.Pointer);
                var local=component.transform.InverseTransformPoint(link.transform.position);
                var panel=new V3(local.x,local.y,local.z);
                ports.Add(new(portId,id,index-1,medium,family,san?-1:link.sfpTypeInserted,link.connectionSpeed,cableId,san?Mm(Position(link)):Position(link),san?Mm(panel):panel,link.labelText??""));
                yield return 0;
            }
        }
        var items=UObj.FindObjectsOfType<UsableObject>();yield return 0;
        foreach(var item in items)
        {
            if(item==null||item.currentRackPosition==null){yield return 0;continue;}
            rackBySlot.TryGetValue(item.currentRackPosition.GetInstanceID(),out var rackId);
            if(rackId==null||!Placed(item)){yield return 0;continue;}
            var model=item.shopItemSO?.itemName??item.name;
            if(string.IsNullOrWhiteSpace(model))model=item.name.Replace("(Clone)","").Trim();
            var server=item.TryCast<Server>();var sw=item.TryCast<NetworkSwitch>();var panel=item.TryCast<PatchPanel>();
            var steps=server!=null&&!string.IsNullOrWhiteSpace(server.ServerID)?AddNode(item,server.ServerID,"server",model,server.cablelinks,rackId,server.serverType):
                sw!=null&&!string.IsNullOrWhiteSpace(sw.switchId)?AddNode(item,sw.switchId,sw.TryCast<Router>()!=null?"router":sw.TryCast<Firewall>()!=null?"firewall":"switch",model,sw.cableLinkSwitchPorts,rackId):
                panel!=null?AddNode(item,"panel:"+Stable(PointKey(item)),"patchpanel",model,item.GetComponentsInChildren<CableLink>(),rackId):
                item.TryCast<SanDevice>() is SanDevice sanDevice&&!string.IsNullOrWhiteSpace(sanDevice.deviceId)&&sanDevice.sanPorts!=null?AddNode(item,"san:"+sanDevice.deviceId,item.TryCast<StorageSwitch>()!=null?"storageswitch":"storagebox",model,sanDevice.sanPorts,rackId,display:sanDevice.deviceId,san:true):Array.Empty<int>();
            foreach(var step in steps)yield return step;
            if(server!=null&&!string.IsNullOrWhiteSpace(server.ServerID))
            {
                HBACard? hba=null;try{hba=server.insertedHBA;}catch{}
                if(hba!=null&&hba.ports!=null)foreach(var step in AddNode(hba,"hba:"+server.ServerID,"hba","HBA",hba.ports,rackId,server.serverType,display:"HBA "+Name(item,model),san:true))yield return step;
            }
            yield return 0;
        }
        if(rackScope==null&&!designer)
        {
        var customers=UObj.FindObjectsOfType<CustomerBase>();yield return 0;
        foreach(var customer in customers)
        {
            if(customer==null)continue;
            if(customer.GetComponent<Internet>()!=null||customer.GetComponentInChildren<Internet>()!=null)continue;
            if(Placed(customer)&&customer.customerID>=0)
                foreach(var step in AddNode(customer,"customer:"+customer.customerID+":"+Stable(PointKey(customer)),"customer","Customer panel",customer.cableLinks,display:customer.customerItem?.customerName??"Customer"))yield return step;
            yield return 0;
        }
        var internet=UObj.FindObjectsOfType<Internet>();yield return 0;
        foreach(var isp in internet)
        {
            if(Placed(isp))foreach(var step in AddNode(isp,"internet:"+Stable(PointKey(isp)),"internet","Internet panel",isp.GetComponentsInChildren<CableLink>(),display:isp.name))yield return step;
            yield return 0;
        }
        }
        // Server rack operations do not inspect the room's overhead, customer
        // panels or other racks' thousands of hooks. The same stable IDs and
        // fresh native endpoint/holder validation still apply.
        // The detached DTO is sorted below. Asking Unity to sort forty thousand
        // scene anchors first adds a single unbudgetable main-thread stall.
        var nativeHolders=rackScope!=null?scopedRack!.GetComponentsInChildren<CableLink>(true):designer?nativeRacks.Where(r=>r!=null&&rackByPointer.ContainsKey(r.GetInstanceID())).SelectMany(r=>r.GetComponentsInChildren<CableLink>(true)).ToArray():UObj.FindObjectsByType<CableLink>(FindObjectsSortMode.None).ToArray();yield return 0;
        var parentInfo=new Dictionary<nint,(string? Rack,Transform Owner,bool Connector)>();
        var ignoredParents=new HashSet<nint>();
        var sectionIds=new Dictionary<nint,string>();
        foreach(var holder in nativeHolders)
        {
            if(!Placed(holder)||holder.typeOfLink!=CableLink.TypeOfLink.None||portByPointer.ContainsKey(holder.Pointer))continue;
            var transform=holder.transform;var parent=transform.parent??transform;
            if(ignoredParents.Contains(parent.Pointer))continue;
            if(!parentInfo.TryGetValue(parent.Pointer,out var info))
            {
                var rack=holder.GetComponentInParent<Rack>();string? capturedRack=null;
                if(rack!=null&&!rackByPointer.ContainsKey(rack.GetInstanceID())){ignoredParents.Add(parent.Pointer);yield return 0;continue;}
                if(rack!=null)rackByPointer.TryGetValue(rack.GetInstanceID(),out capturedRack);
                var found=parent;
                if(capturedRack==null)
                {
                    var candidate=parent;
                    for(var depth=0;depth<8&&candidate!=null;depth++,candidate=candidate.parent)
                        if(candidate.name.Contains("overhead",StringComparison.OrdinalIgnoreCase)||candidate.name.StartsWith("CableHolder_",StringComparison.OrdinalIgnoreCase)){found=candidate;break;}
                }
                var isConnector=false;for(var ancestor=parent;ancestor!=null;ancestor=ancestor.parent){isConnector|=OverheadLanes.IsConnectorName(ancestor.name);if(ancestor.Pointer==found.Pointer)break;}
                parentInfo[parent.Pointer]=info=(capturedRack,found,isConnector);
            }
            var rackId=info.Rack;var owner=info.Owner;
            // A physical overhead piece owns its hooks. Do not group all room
            // hooks under the scene root, or connect parallel overhead lanes.
            if(!sectionIds.TryGetValue(owner.Pointer,out var sectionId))
            {
                sectionIds[owner.Pointer]=sectionId="section:"+Stable(PointKey(owner));
                if(!sections.ContainsKey(sectionId))sections[sectionId]=new(sectionId,Name(owner,owner.name),Position(owner),rackId==null,owner.eulerAngles.y);
            }
            var id="holder:"+Stable(PointKey(holder)+"|"+sectionId);
            // Some native prefabs expose coincident equivalent hook components.
            // Alias equal position/orientation/section anchors rather than
            // invalidating the entire placed network.
            if(Holders.ContainsKey(id)){holderByPointer[transform.Pointer]=id;continue;}
            Holders[id]=holder;holderByPointer[transform.Pointer]=id;
            var connector=info.Connector||OverheadLanes.IsConnectorName(transform.name);
            var local=owner.InverseTransformPoint(transform.position);
            holders.Add(new(id,rackId,sectionId,Position(holder),connector,new(local.x,local.y,local.z)));yield return 0;
        }
        var traces=new Dictionary<int,V3[]>();
        var portsByCable=ports.Where(p=>p.CableId>=0).GroupBy(p=>p.CableId).ToArray();
        var holderCells=holders.GroupBy(h=>(Math.Round(h.Position.X/.02),Math.Round(h.Position.Y/.02),Math.Round(h.Position.Z/.02))).ToDictionary(g=>g.Key,g=>g.OrderBy(h=>h.Id,StringComparer.Ordinal).ToArray());
        foreach(var group in portsByCable)
        {
            var ends=group.ToArray();if(ends.Length!=2)continue;
            var raw=CablePositions.instance.GetRawLinkTransforms(group.Key);var path=new List<string>();
            var externalPath=false;
            if(raw!=null)foreach(var t in raw)if(t!=null)
            {
                if(holderByPointer.TryGetValue(t.Pointer,out var id))path.Add(id);
                else if(rackScope!=null&&!portTransformByPointer.Contains(t.Pointer))externalPath=true;
            }
            // Never fabricate a proven shortcut by joining local fragments of
            // a cable that actually leaves this rack.
            if(externalPath)path.Clear();
            var rawPositions=CablePositions.instance.GetRawCablePositions(group.Key);
            if(path.Count==0&&!externalPath&&rawPositions!=null)foreach(var point in rawPositions)
            {
                var cell=(Math.Round(point.x/.02),Math.Round(point.y/.02),Math.Round(point.z/.02));
                HolderInfo? match=null;var distance=.012;
                for(var x=-1;x<=1;x++)for(var y=-1;y<=1;y++)for(var z=-1;z<=1;z++)
                    if(holderCells.TryGetValue((cell.Item1+x,cell.Item2+y,cell.Item3+z),out var candidates))foreach(var h in candidates)
                    {var d=h.Position.Distance(new(point.x,point.y,point.z));if(d<distance){match=h;distance=d;}}
                if(match!=null&&(path.Count==0||path[^1]!=match.Id))path.Add(match.Id);
            }
            for(var i=1;i<path.Count;i++)if(path[i-1]!=path[i])edges.Add(string.CompareOrdinal(path[i-1],path[i])<0?(path[i-1],path[i]):(path[i],path[i-1]));
            var material=CablePositions.instance.GetCableMaterial(group.Key);string color="";
            if(material!=null)
            {
                var key=material.HasProperty("_BaseColor")?"_BaseColor":material.HasProperty("_Color")?"_Color":"";
                if(key!="")color="#"+ColorUtility.ToHtmlStringRGB(material.GetColor(key));
            }
            if(WiringObserved.Cables.TryGetValue(group.Key,out var observed))
            {
                if(observed.Color!="")color=observed.Color;
                if(path.Count==0&&!externalPath&&observed.Points.Length>1)traces[group.Key]=observed.Points;
            }
            // Orient the captured holder order to the source port, regardless
            // of dictionary enumeration or the player's original laying order.
            if(path.Count>0&&holders.First(h=>h.Id==path[0]).Position.Distance(ends[1].Position)<holders.First(h=>h.Id==path[0]).Position.Distance(ends[0].Position))path.Reverse();
            wires.Add(new(group.Key,ends[0].Id,ends[1].Id,ends[0].Medium,color,Math.Min(ends[0].Speed,ends[1].Speed),path.ToArray(),raw?.Count==2));yield return 0;
        }
        var modules=new List<ModuleChoice>();var cablePrices=new Dictionary<Medium,double>();var modulePrices=new Dictionary<int,double>();
        var manager=MainGameManager.instance;
        var availableXp=PlayerManager.instance?.playerClass?.xp??0;
        var shop=Resources.FindObjectsOfTypeAll<ShopItemSO>();yield return 0;
        foreach(var item in shop)
        {
            if(item==null)continue;
            if(!designer&&availableXp<item.xpToUnlock)continue;
            var kind=(int)item.itemType;
            if(kind==8&&item.price>=0)modulePrices[item.itemID]=Math.Min(modulePrices.GetValueOrDefault(item.itemID,double.PositiveInfinity),item.price);
            if(kind==9)
            {
                var box=manager.GetSfpBoxPrefab(item.itemID)?.GetComponent<SFPBox>();
                if(box!=null&&box.sfpPositions?.Length>0)modulePrices[box.sfpBoxType]=Math.Min(modulePrices.GetValueOrDefault(box.sfpBoxType,double.PositiveInfinity),(double)item.price/box.sfpPositions.Length);
            }
            if(kind==6)
            {
                var spool=manager.GetCableSpinnerPrefab(item.itemID)?.GetComponent<CableSpinner>();
                if(spool!=null)CableCatalog.RecordReel(cablePrices,spool.cableType,spool.cableLenght,item.price);
            }
            yield return 0;
        }
        foreach(var pair in modulePrices.OrderBy(p=>p.Key))
        {
            if(pair.Key<0||pair.Key>=(manager.sfpPrefabs?.Length??0))continue;
            var module=manager.GetSfpPrefab(pair.Key)?.GetComponent<SFPModule>();
            if(module!=null)modules.Add(new(pair.Key,module.sfpType==3?1:0,module.sfpType switch{3=>Medium.QFibre,2=>Medium.Fibre,_=>Medium.UTP},module.speed,designer?0:pair.Value));yield return 0;
        }
        World=new(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,racks.OrderBy(r=>r.Id).ToArray(),nodes.OrderBy(n=>n.Id).ToArray(),
            ports.OrderBy(p=>p.Id).ToArray(),holders.OrderBy(h=>h.Id).ToArray(),sections.Values.OrderBy(s=>s.Id).ToArray(),
            edges.OrderBy(e=>e.Item1).ThenBy(e=>e.Item2).Select(e=>new EdgeInfo(e.Item1,e.Item2)).ToArray(),wires.OrderBy(w=>w.Id).ToArray(),modules.ToArray(),designer?cablePrices.ToDictionary(p=>p.Key,_=>0d):cablePrices,Designer:designer);
        if(rackScope!=null)World=ServerRack.Scope(World,rackScope);
        // Loaded polyline projection is pure geometry work. Keep it off the
        // frame thread; native capture above only copies values.
        var captured=World;var recovery=Task.Run(()=>{
            var recovered=TraceRecovery.Recover(captured,traces);
            var lanes=OverheadLanes.Build(recovered);
            var hooks=HookLayout.Build(recovered,lanes);
            var full=recovered with{Lanes=lanes,Hooks=hooks};
            var keys=full.Sections.Where(s=>s.Overhead).Select(s=>s.Id).Concat(lanes.Select(l=>l.Id))
                  .Concat(hooks.BarHolders)
                  .Concat(hooks.Crossings.Select(c=>c.Id))
                .Concat(full.Holders.Where(h=>h.RackId==null&&h.Connector).Select(h=>h.Id)).ToHashSet();
            return (full,full.Fingerprint(),keys);
        });
        while(!recovery.IsCompleted)yield return 1;
        (World,Hash,RuleIds)=recovery.GetAwaiter().GetResult();CaptureMilliseconds=clock.ElapsedMilliseconds;
        if(TopologyChanged())throw new InvalidOperationException("The network changed while reading it. Capture again after loading finishes.");
    }
}
