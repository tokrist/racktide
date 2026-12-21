using Il2Cpp;
using RackTide.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RackPilot;

// Console opens anywhere in the game. Only CableFlow's hints need a rack target.
internal sealed class ConsoleHint
{
    GameObject? row;

    public void Refresh(Key key, bool shortcutReady)
    {
        if (!shortcutReady || key == Key.None)
        {
            Clear();
            return;
        }

        var ui = StaticUIElements.instance;
        if (ui == null || ui.keyboardParent == null)
        {
            Clear();
            return;
        }
        if (row != null && row.transform.parent != ui.keyboardParent) Clear();

        var player = PlayerManager.instance;
        var show = Application.isFocused && ui.isKeyboardOrMouse && Keyboard.current != null &&
            player != null && !player.isGamePaused && player.enabledPlayerMovement;
        if (show && row == null && ui.keyHintCustomPrefab != null)
            row = NativeKeyHint.Create(ui, "RackTide_ConsoleHint", key.ToString(), "Open RackTide Console");
        if (row != null && row.activeSelf != show) row.SetActive(show);
    }

    public void Clear()
    {
        if (row != null) UnityEngine.Object.Destroy(row);
        row = null;
    }
}
