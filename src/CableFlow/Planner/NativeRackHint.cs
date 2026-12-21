using Il2Cpp;
using MelonLoader;
using RackTide.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UObj=UnityEngine.Object;

namespace RackAutoCableFix.Wiring;

// Own one instance of the game's native key-hint prefab. The native layout
// places it beside the other controls; never clear another mod's key hints.
internal static class NativeRackHint
{
    static GameObject? hint,sanHint;static long next;static bool failed;
    static long sanRevision=-1;static readonly Dictionary<int,bool> sanRacks=new();
    public static bool Visible {get;private set;}
    public static bool SanVisible {get;private set;}
    public static void Clear(){if(hint!=null)UObj.Destroy(hint);hint=null;if(sanHint!=null)UObj.Destroy(sanHint);sanHint=null;Visible=false;SanVisible=false;next=0;sanRevision=-1;sanRacks.Clear();}
    static bool HasSanSwitch(Rack rack)
    {
        var rev=RackPilot.GameBridge.InventoryCache.Revision;
        if(rev!=sanRevision){sanRevision=rev;sanRacks.Clear();}
        var id=rack.GetInstanceID();
        if(!sanRacks.TryGetValue(id,out var has))sanRacks[id]=has=RackPilot.GameBridge.RackHasSanSwitch(id);
        return has;
    }
    public static void Tick(Key key,Key sanKey=Key.None,string sanLabel="")
    {
        if(failed||Environment.TickCount64<next)return;next=Environment.TickCount64+100;
        try
        {
            var pm=PlayerManager.instance;var ui=StaticUIElements.instance;
            var eligible=(key!=Key.None||sanKey!=Key.None)&&Application.isFocused&&pm!=null&&!pm.isGamePaused&&pm.enabledPlayerMovement&&
                !NativeContext.HasHeldItem(pm)&&ui!=null&&ui.isKeyboardOrMouse&&NetworkMap.instance!=null&&
                RackPilot.GameBridge.InventoryCache.Stable&&CoopSession.Instance?.IsActive!=true;
            var aimedRack=eligible?NativeServerRack.FindAimedRack(pm!):null;
            if(aimedRack!=null&&!NativeContext.Allows(aimedRack))aimedRack=null;
            var show=aimedRack!=null&&key!=Key.None;
            var showSan=aimedRack!=null&&sanKey!=Key.None&&!string.IsNullOrEmpty(sanLabel)&&HasSanSwitch(aimedRack);
            if(show&&hint==null&&ui!.keyHintCustomPrefab!=null&&ui.keyboardParent!=null)
                hint=NativeKeyHint.Create(ui,"RackTide_ServerRackHint",key.ToString(),"Connect / disconnect servers");
            if(showSan&&sanHint==null&&ui!.keyHintCustomPrefab!=null&&ui.keyboardParent!=null)
                sanHint=NativeKeyHint.Create(ui,"RackTide_SanRackHint",sanLabel,"Connect / disconnect SAN");
            if(hint!=null&&hint.activeSelf!=show)hint.SetActive(show);Visible=show&&hint!=null;
            if(sanHint!=null&&sanHint.activeSelf!=showSan)sanHint.SetActive(showSan);SanVisible=showSan&&sanHint!=null;
        }
        catch(Exception ex){Clear();failed=true;MelonLogger.Warning("Rack shortcut hint disabled for this session: "+ex.Message);}
    }
}
