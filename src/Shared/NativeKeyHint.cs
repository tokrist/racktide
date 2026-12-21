using Il2Cpp;
using UnityEngine;
using UObj = UnityEngine.Object;

namespace RackTide.Runtime;

// Compiled into each mod so Console's HUD also works without CableFlow.
internal static class NativeKeyHint
{
    public static GameObject Create(StaticUIElements ui,string name,string keyLabel,string actionLabel)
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
}
