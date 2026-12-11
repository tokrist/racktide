using Il2Cpp;
using UnityEngine;
using UObj=UnityEngine.Object;

namespace RackAutoCableFix.Wiring;

internal static class NativeCommit
{
    public static IEnumerable<int> Run(NativeWorld native,WiringPlan plan,Action<string> progress,Action<object> journal)
    {
        NativeWorld.RequireWorld(true);
        var pm=PlayerManager.instance;
        var player=pm?.playerClass??throw new InvalidOperationException("Player is unavailable.");
        NativeContext.RequireEmptyHands();
        if(native.World.Designer!=NativeContext.Designer)throw new InvalidOperationException("The active room changed. Review again.");
        if(!native.World.Designer&&player.money+0.001<plan.Cost)throw new InvalidOperationException("Not enough money for the reviewed plan.");
        var completed=0;var capturedPorts=native.World.Ports.ToDictionary(p=>p.Id);var capturedHolders=native.World.Holders.ToDictionary(h=>h.Id);
        foreach(var wire in plan.Wires)
        {
            NativeWorld.RequireWorld(true);
            var a=native.Ports[wire.A];var b=native.Ports[wire.B];
            void Available()
            {
                NativeContext.RequireEmptyHands();
                if(native.World.Designer!=NativeContext.Designer)throw new InvalidOperationException("The active room changed. Remaining operations stopped.");
                if(a==null||b==null||Busy(a)||Busy(b))throw new InvalidOperationException("An endpoint changed or became occupied. Remaining operations stopped.");
                if(a.parentServer?.isBroken==true||b.parentServer?.isBroken==true||a.parentSwitch?.isBroken==true||b.parentSwitch?.isBroken==true)
                    throw new InvalidOperationException("An endpoint is broken.");
            }
            Available();
            foreach(var module in wire.Modules)
            {
                NativeWorld.RequireWorld(true);Available();
                var port=native.Ports[module.PortId];
                if(port==null||(!port.isSFPPort&&!port.isFibrePort)||port.sfpTypeInserted>=0)throw new InvalidOperationException("The reviewed module slot changed. Remaining operations stopped.");
                if(!native.World.Designer&&player.money+0.001<module.Price)throw new InvalidOperationException("Not enough money for the next module.");
                var manager=MainGameManager.instance;
                var prefab=manager.GetSfpPrefab(module.Type)??throw new InvalidOperationException("Reviewed module prefab is unavailable.");
                journal(new{operation="module",status="started",port=module.PortId,type=module.Type,cost=module.Price});
                var created=UObj.Instantiate(prefab,port.transform.position,port.transform.rotation,manager.parentUsableObjects);
                var component=created?.GetComponent<SFPModule>()??throw new InvalidOperationException("Module creation failed. Inspect the port before retrying.");
                created!.SetActive(true);component.InsertedInSFPPort(port,true);
                if(port.insertedSFP==null||port.insertedSFP.Pointer!=component.Pointer)throw new InvalidOperationException("Module insertion was not confirmed. Inspect the port before retrying.");
                if(!native.World.Designer)player.UpdateCoin(-(float)module.Price,true,true);
                journal(new{operation="module",status="completed",port=module.PortId,type=module.Type,cost=module.Price});
                progress($"Inserted module on {module.PortId}");yield return 0;
            }
            NativeWorld.RequireWorld(true);Available();
            if(!native.World.Designer&&player.money+0.001<wire.CableCost)throw new InvalidOperationException("Not enough money for the next cable.");
            if(capturedPorts[wire.A].Position.Distance(Point(a))>.005||capturedPorts[wire.B].Position.Distance(Point(b))>.005)
                throw new InvalidOperationException("An endpoint moved. Create a new preview.");
            foreach(var key in wire.Holders)
                if(!native.Holders.TryGetValue(key,out var hook)||hook==null||capturedHolders[key].Position.Distance(Point(hook))>.005)
                    throw new InvalidOperationException("A cable holder moved or disappeared. Create a new preview.");
            var cp=CablePositions.instance;
            void PlaceCable()
            {
            using var state=new NativeCableState(cp);
            cp.isSANCable=wire.Medium==Medium.FC;
            journal(new{operation="cable",status="started",wire.A,wire.B,wire.Color,wire.Medium,wire.Customer,cost=wire.CableCost});
            var id=cp.CreateNewCable();
            if(native.World.Designer)
            {
                ComputerShop.designerRoomCableIds??=new();
                if(!ComputerShop.designerRoomCableIds.Contains(id))ComputerShop.designerRoomCableIds.Add(id);
            }
            // After a native operation starts, a failure is reported once and
            // never retried automatically: it may already have changed the game.
            cp.startSwitchID=a.switchID;cp.endSwitchID=b.switchID;
            cp.startCustomerID=a.CustomerID;cp.endCustomerID=b.CustomerID;
            cp.packetSpeed=Math.Min(a.connectionSpeed,b.connectionSpeed);
            ColorUtility.TryParseHtmlString(wire.Color,out var color);cp.SetCableColor(id,color);
            var firstServer=a.parentServer?.ServerID??a.parentInternet?.ServerID??"";
            var lastServer=b.parentServer?.ServerID??b.parentInternet?.ServerID??"";
            a.isEndPoint=false;cp.AssignNewPosition(id,a.transform,true,false,a.typeOfLink,firstServer);a.cableIDsOnLink=id;
            foreach(var key in wire.Holders)
            {
                var hook=native.Holders[key];cp.AssignNewPosition(id,hook.transform,false,false,CableLink.TypeOfLink.None,"");hook.cableIDsOnLink=id;
            }
            b.isEndPoint=true;cp.AssignNewPosition(id,b.transform,false,true,b.typeOfLink,lastServer);b.cableIDsOnLink=id;
            var positions=cp.GetCablePositions(id);
            if(!cp.IsCableComplete(id)||positions==null||positions.Count<2)throw new InvalidOperationException("Cable completion was not confirmed. Inspect the partial operation before retrying.");
            if(IsSan(a)||IsSan(b))
            {
                // The game keeps SAN cables out of the network map
                // (WaypointInitializationSystem.RegisterCableInNetworkMap) and
                // rebuilds the SAN graph instead.
                SanNetwork.MarkDirty();SanNetwork.RefreshChainSanFlags(id);
            }
            else
            {
                NetworkMap.instance.RegisterCableConnection(id,positions[0],positions[positions.Count-1],a.typeOfLink,b.typeOfLink,a.switchID,b.switchID,a.CustomerID,b.CustomerID,firstServer,lastServer);
                a.parentServer?.RegisterLink(a);b.parentServer?.RegisterLink(b);
                if(a.parentSwitch!=null&&!a.parentSwitch.isOn)a.parentSwitch.HandleNewCableWhileOff(id);
                if(b.parentSwitch!=null&&!b.parentSwitch.isOn)b.parentSwitch.HandleNewCableWhileOff(id);
            }
            // NativeCableState restores CablePositions.lastCompletedCableId before
            // yielding, so WaypointInitializationSystem.OnUpdate will not pick up
            // this cable on the next frame. Register it synchronously while the
            // transient endpoint/speed/SAN fields on CablePositions are still set,
            // so packet spawners, route evaluation and save serialization include it.
            var waypoints=WaypointInitializationSystem.Instance;
            var registeredCables=waypoints?.cables
                ??throw new InvalidOperationException("The game cable registry is unavailable.");
            // IL2CPP marshals a missing Nullable<CableInfo> as a null wrapper.
            // Use the same dictionary check the game's update loop uses.
            if(!registeredCables.ContainsKey(id))
            {
                waypoints!.CreateCableWithSpawners(id,positions);
                waypoints.RequestRouteEvaluation();
            }
            if(!registeredCables.ContainsKey(id))
                throw new InvalidOperationException("Cable route registration was not confirmed. Inspect the cable before retrying.");
            var actualLength=Math.Max(.01,cp.currentCableLength>0?cp.currentCableLength:CablePositions.GetPathLength(positions));
            var actualCost=Math.Min(wire.CableCost,actualLength*native.World.CablePrices[wire.Medium]);
            if(!native.World.Designer)player.UpdateCoin(-(float)actualCost,true,true);
            journal(new{operation="cable",status="completed",id,wire.A,wire.B,wire.Color,cost=actualCost,actualLength});
            }
            PlaceCable();
            progress($"Connected {++completed}/{plan.Wires.Length} cables");yield return 0;
        }
    }
    static bool IsSan(CableLink l)=>l.typeOfLink is CableLink.TypeOfLink.StorageBox or CableLink.TypeOfLink.StorageSwitch or CableLink.TypeOfLink.HBA;
    // Network ports use -1 when free; a SAN port may also report 0.
    static bool Busy(CableLink l)=>IsSan(l)?l.cableIDsOnLink>0:l.cableIDsOnLink>=0;
    static V3 Point(Component c){var p=c.transform.position;return new(p.x,p.y,p.z);}
}
