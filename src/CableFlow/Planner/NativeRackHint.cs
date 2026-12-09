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
    static GameObject? hint;static long next;static bool failed;
    public static bool Visible {get;private set;}
    public static void Clear(){if(hint!=null)UObj.Destroy(hint);hint=null;Visible=false;next=0;}
    public static void Tick(Key key)
    {
        if(failed||Environment.TickCount64<next)return;next=Environment.TickCount64+100;
        try
        {
            var pm=PlayerManager.instance;var ui=StaticUIElements.instance;
            var show=key!=Key.None&&Application.isFocused&&pm!=null&&!pm.isGamePaused&&pm.enabledPlayerMovement&&
                (int)pm.objectInHand!=6&&ui!=null&&ui.isKeyboardOrMouse&&NetworkMap.instance!=null&&
                RackPilot.GameBridge.InventoryCache.Stable&&CoopSession.Instance?.IsActive!=true&&!ComputerShop.designerRoomActive;
            if(show)show=NativeServerRack.FindAimedRack(pm!)!=null;
            if(show&&hint==null&&ui!.keyHintCustomPrefab!=null&&ui.keyboardParent!=null)
            {
                // Configure an inactive clone before native OnEnable can run.
                // ActionKeyHint's native resolver cannot resolve a mod-created
                // action reliably. Reuse its typography/layout, with our own
                // text and existing shortcut input; no duplicate input asset.
                var staging=new GameObject("RackTide hint staging");staging.SetActive(false);
                try
                {
                    hint=UObj.Instantiate(ui.keyHintCustomPrefab,staging.transform,false);hint.SetActive(false);
                    hint.name="RackTide_ServerRackHint";
                    var label=hint.GetComponent<ActionKeyHint>()??hint.GetComponentInChildren<ActionKeyHint>(true);
                    if(label==null||label.keyText==null||label.actionText==null)throw new InvalidOperationException("The native key-hint prefab has no text fields.");
                    label.enabled=false;
                    label.keyText.text=key.ToString();label.keyText.enabled=true;label.keyText.gameObject.SetActive(true);
                    label.actionText.text="Connect / disconnect servers";label.actionText.enabled=true;label.actionText.gameObject.SetActive(true);
                    if(label.key_image!=null)
                    {
                        label.key_image.sprite=ui.sprite_KeyBorder;label.key_image.enabled=true;
                        // Keep the native keycap dimensions. Three-character
                        // keys such as F10 must fit inside, like the stock E/L/H.
                        var text=label.keyText;var rect=text.rectTransform;
                        rect.SetParent(label.key_image.rectTransform,false);
                        rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
                        rect.offsetMin=new Vector2(2,0);rect.offsetMax=new Vector2(-2,0);
                        text.alignment=Il2CppTMPro.TextAlignmentOptions.Center;
                        text.fontSizeMax=Math.Max(8,text.fontSize);text.fontSizeMin=8;text.enableAutoSizing=true;
                    }
                    hint.transform.SetParent(ui.keyboardParent,false);
                }
                finally{UObj.Destroy(staging);}
            }
            if(hint!=null&&hint.activeSelf!=show)hint.SetActive(show);Visible=show&&hint!=null;
        }
        catch(Exception ex){Clear();failed=true;MelonLogger.Warning("Rack shortcut hint disabled for this session: "+ex.Message);}
    }
}
