using Il2Cpp;
using UnityEngine;

namespace RackAutoCableFix.Wiring;

internal static class NativeServerRack
{
    public static string AimedRack()
    {
        NativeWorld.RequireWorld(true);
        NativeContext.RequireEmptyHands();
        var pm=PlayerManager.instance;
        if(pm==null||pm.isGamePaused||!pm.enabledPlayerMovement)throw new InvalidOperationException("Return to the game and aim at a rack.");
        var rack=FindAimedRack(pm);
        if(rack==null)throw new InvalidOperationException("Aim at a rack or its installed equipment within 6 metres.");
        NativeContext.RequireRack(rack);
        return "rack:"+(rack.rackMount?.uid??rack.GetInstanceID());
    }
    internal static Rack? FindAimedRack(PlayerManager pm)
    {
        var camera=Camera.main;
        if(camera==null||!Physics.Raycast(camera.ScreenPointToRay(new Vector3(Screen.width/2f,Screen.height/2f,0)),out var hit,6f))return null;
        var aimed=pm.fpc?.m_RayLookAt?.interactable;
        var item=aimed?.TryCast<UsableObject>()??aimed?.TryCast<CableLink>()?.parentServer?.TryCast<UsableObject>()??aimed?.TryCast<CableLink>()?.parentSwitch?.TryCast<UsableObject>()??hit.collider?.GetComponentInParent<UsableObject>();
        return item?.currentRackPosition?.rack??aimed?.GetComponentInParent<Rack>()??aimed?.GetComponentInChildren<Rack>()??hit.collider?.GetComponentInParent<Rack>()??hit.collider?.GetComponentInChildren<Rack>();
    }
    public static IEnumerable<int> Disconnect(NativeWorld native,ExistingWire[] wires,Action<string> progress,Action<object> journal,bool san=false)
    {
        NativeWorld.RequireWorld(true);
        NativeContext.RequireEmptyHands();
        var ports=native.World.Ports.ToDictionary(p=>p.Id);var devices=native.World.Devices.ToDictionary(d=>d.Id);var done=0;
        foreach(var wire in wires)
        {
            NativeWorld.RequireWorld(true);
            NativeContext.RequireEmptyHands();
            if(native.World.Designer!=NativeContext.Designer)throw new InvalidOperationException("The active room changed. Review again.");
            var pa=ports[wire.A];var pb=ports[wire.B];
            var hub=san?"storageswitch":"switch";
            var server=devices[pa.DeviceId].Kind!=hub?pa:pb;var peer=server==pa?pb:pa;
            var endOk=san?devices[server.DeviceId].Kind is "storagebox" or "hba":devices[server.DeviceId].Kind=="server";
            if(!endOk||devices[peer.DeviceId].Kind!=hub||devices[server.DeviceId].RackId!=devices[peer.DeviceId].RackId)throw new InvalidOperationException(san?"Only local SAN cables to storage switches may be removed.":"Only local server-to-switch cables may be removed.");
            var link=native.Ports[server.Id];var remote=native.Ports[peer.Id];
            if(link==null||remote==null||link.cableIDsOnLink!=wire.Id||remote.cableIDsOnLink!=wire.Id||!CablePositions.instance.IsCableComplete(wire.Id))throw new InvalidOperationException(san?"A SAN cable changed. Remaining removals stopped.":"A server cable changed. Remaining removals stopped.");
            journal(new{operation="disconnect",status="started",wire.Id,wire.A,wire.B});
            // Use the game's complete endpoint removal, including server,
            // network, route and rope cleanup, as the original rack action did.
            link.SecondActionOnClick();
            if(link.cableIDsOnLink==wire.Id||remote.cableIDsOnLink==wire.Id||CablePositions.instance.IsCableComplete(wire.Id))throw new InvalidOperationException("Cable removal was not confirmed. Inspect the rack before retrying.");
            if(native.World.Designer)ComputerShop.designerRoomCableIds?.Remove(wire.Id);
            journal(new{operation="disconnect",status="completed",wire.Id});progress($"Disconnected {++done}/{wires.Length} {(san?"SAN":"server")} cables");yield return 0;
        }
    }
}
