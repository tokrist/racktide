using Il2Cpp;
using UnityEngine;
using UObj=UnityEngine.Object;

namespace RackAutoCableFix.Wiring;

internal static class NativeContext
{
    static ComputerShop[]? shops;
    public static bool Designer=>ComputerShop.designerRoomActive;
    public static string Persistence=>Designer?"Save the designer configuration to keep it.":"Save in the game to persist it.";
    public static void Reset()=>shops=null;
    static ComputerShop[] Shops=>shops??=UObj.FindObjectsOfType<ComputerShop>().Where(s=>s!=null&&s.rackMountInTheEditRoom!=null).ToArray();
    public static bool IsDesignerRack(Rack rack)=>rack.rackMount!=null&&Shops.Any(s=>s!=null&&s.IsDesignerRoomMount(rack.rackMount));
    public static bool Allows(Rack rack)=>Designer==IsDesignerRack(rack);
    public static void RequireRack(Rack rack)
    {
        if(!Allows(rack))throw new InvalidOperationException("Select equipment in the current room. Designer cabling cannot change the live data centre.");
    }
    // Hotbar/stack mods can leave the enum and actual held object out of sync.
    // Check both, before planning and before every native write.
    public static bool HasHeldItem(PlayerManager? pm)
    {
        if(pm==null)return true;
        if(pm.objectInHand!=PlayerManager.ObjectInHand.None||pm.numberOfObjectsInHand>0)return true;
        var held=pm.objectInHandGO;
        if(held!=null)foreach(var go in held)if(go!=null&&go.GetComponent<UsableObject>()?.objectInHands==true)return true;
        return false;
    }
    public static void RequireEmptyHands()
    {
        if(HasHeldItem(PlayerManager.instance))throw new InvalidOperationException("Put down the held item before automatic cabling. It will not be used or removed.");
    }
}
