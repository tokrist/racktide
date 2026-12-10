using Il2Cpp;
using MelonLoader;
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
    static GameObject CreateHint(StaticUIElements ui,string name,string keyLabel,string actionLabel)
    {
        // Configure an inactive clone before native OnEnable can run.
        // ActionKeyHint's native resolver cannot resolve a mod-created
        // action reliably. Reuse its typography/layout, with our own
        // text and existing shortcut input; no duplicate input asset.
        var staging=new GameObject("RackTide hint staging");staging.SetActive(false);
        try
        {
            var created=UObj.Instantiate(ui.keyHintCustomPrefab,staging.transform,false);created.SetActive(false);
            created.name=name;
            var label=created.GetComponent<ActionKeyHint>()??created.GetComponentInChildren<ActionKeyHint>(true);
            if(label==null||label.keyText==null||label.actionText==null)throw new InvalidOperationException("The native key-hint prefab has no text fields.");
            label.enabled=false;
            label.keyText.text=keyLabel;label.keyText.enabled=true;label.keyText.gameObject.SetActive(true);
            label.actionText.text=actionLabel;label.actionText.enabled=true;label.actionText.gameObject.SetActive(true);
            if(label.key_image!=null)
            {
                label.key_image.sprite=ui.sprite_KeyBorder;label.key_image.enabled=true;
                // Keep the native keycap dimensions. Longer key labels such as
                // F10 or Alt+F10 auto-size inside the stock keycap border.
                var text=label.keyText;var rect=text.rectTransform;
                rect.SetParent(label.key_image.rectTransform,false);
                rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
                rect.offsetMin=new Vector2(2,0);rect.offsetMax=new Vector2(-2,0);
                text.alignment=Il2CppTMPro.TextAlignmentOptions.Center;
                text.fontSizeMax=Math.Max(8,text.fontSize);text.fontSizeMin=6;text.enableAutoSizing=true;
            }
            created.transform.SetParent(ui.keyboardParent,false);
            return created;
        }
        finally{UObj.Destroy(staging);}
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
                hint=CreateHint(ui,"RackTide_ServerRackHint",key.ToString(),"Connect / disconnect servers");
            if(showSan&&sanHint==null&&ui!.keyHintCustomPrefab!=null&&ui.keyboardParent!=null)
                sanHint=CreateHint(ui,"RackTide_SanRackHint",sanLabel,"Connect / disconnect SAN");
            if(hint!=null&&hint.activeSelf!=show)hint.SetActive(show);Visible=show&&hint!=null;
            if(sanHint!=null&&sanHint.activeSelf!=showSan)sanHint.SetActive(showSan);SanVisible=showSan&&sanHint!=null;
        }
        catch(Exception ex){Clear();failed=true;MelonLogger.Warning("Rack shortcut hint disabled for this session: "+ex.Message);}
    }
}
