using Il2Cpp;

namespace RackAutoCableFix.Wiring;

// Automatic placement owns one synchronous native call sequence, not the
// player's reel state. Restore before yielding so native hand/hotbar updates
// cannot mistake an automatically completed cable for the player's cable.
internal sealed class NativeCableState : IDisposable
{
    readonly CablePositions cp;
    readonly int active,completed,startCustomer,endCustomer;
    readonly float length,speed;
    readonly bool san;
    readonly string startSwitch,endSwitch,startServer,endServer;
    readonly CableLink.TypeOfLink startType,endType;
    public NativeCableState(CablePositions value)
    {
        cp=value;active=cp.activeCableId;completed=cp.lastCompletedCableId;
        length=cp.currentCableLength;speed=cp.packetSpeed;san=cp.isSANCable;
        startCustomer=cp.startCustomerID;endCustomer=cp.endCustomerID;
        startSwitch=cp.startSwitchID;endSwitch=cp.endSwitchID;startServer=cp.startServerID;endServer=cp.endServerID;
        startType=cp.startCableLinkType;endType=cp.endtCableLinkType;
    }
    public void Dispose()
    {
        if(cp==null)return;
        cp.activeCableId=active;cp.lastCompletedCableId=completed;
        cp.currentCableLength=length;cp.packetSpeed=speed;cp.isSANCable=san;
        cp.startCustomerID=startCustomer;cp.endCustomerID=endCustomer;
        cp.startSwitchID=startSwitch;cp.endSwitchID=endSwitch;cp.startServerID=startServer;cp.endServerID=endServer;
        cp.startCableLinkType=startType;cp.endtCableLinkType=endType;
    }
}
