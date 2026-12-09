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
    static GameObject? hint;static InputAction? action;static InputActionAsset? actions;static InputActionMap? map;static long next;static bool warned;
    public static bool Visible {get;private set;}
    public static void Clear(){if(hint!=null)UObj.Destroy(hint);hint=null;map?.Dispose();map=null;action=null;if(actions!=null)UObj.Destroy(actions);actions=null;Visible=false;next=0;}
    public static void Tick(Key key)
    {
        if(Environment.TickCount64<next)return;next=Environment.TickCount64+100;
        try
        {
            var pm=PlayerManager.instance;var ui=StaticUIElements.instance;
            var show=key!=Key.None&&Application.isFocused&&pm!=null&&!pm.isGamePaused&&pm.enabledPlayerMovement&&
                (int)pm.objectInHand!=6&&ui!=null&&ui.isKeyboardOrMouse&&NetworkMap.instance!=null&&
                RackPilot.GameBridge.InventoryCache.Stable&&CoopSession.Instance?.IsActive!=true&&!ComputerShop.designerRoomActive;
            if(show)show=NativeServerRack.FindAimedRack(pm!)!=null;
            if(show&&hint==null&&ui!.keyHintCustomPrefab!=null&&ui.keyboardParent!=null)
            {
                // Native hints create InputActionReference, which requires an asset.
                actions=ScriptableObject.CreateInstance<InputActionAsset>();
                map=InputActionSetupExtensions.AddActionMap(actions,"RackTide hints");
                action=InputActionSetupExtensions.AddAction(map,"Server cabling",InputActionType.Button,"<Keyboard>/"+key.ToString().ToLowerInvariant(),null,null,null,null);
                hint=UObj.Instantiate(ui.keyHintCustomPrefab,ui.keyboardParent,false);hint.name="RackTide_ServerRackHint";
                var label=hint.GetComponent<ActionKeyHint>()??hint.GetComponentInChildren<ActionKeyHint>(true);
                if(label==null)throw new InvalidOperationException("The native key-hint prefab has no ActionKeyHint.");
                label.CustomKey(action,"Connect / disconnect servers");
            }
            if(hint!=null&&hint.activeSelf!=show)hint.SetActive(show);Visible=show&&hint!=null;
        }
        catch(Exception ex){Clear();next=Environment.TickCount64+5000;if(!warned){warned=true;MelonLogger.Warning("Rack shortcut hint: "+ex.Message);}}
    }
}
