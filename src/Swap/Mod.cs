using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using InputManager = Il2Cpp.InputManager;
using RackTide.Runtime;

[assembly: MelonInfo(typeof(QuickSwap.Mod), "RackTide Swap", "1.0.4", "tokrist")]
[assembly: MelonGame("Waseku", "Data Center")]

namespace QuickSwap;

public sealed class Mod : MelonMod
{
    readonly FeatureSafety safety = new("Swap", message => MelonLogger.Warning(message));
    MelonPreferences_Entry<Key> hotkey = null!;
    GameSwap.Offer? offer;
    NetworkSwitch[]? rackChoices;
    GameSwap.Plan? plan;
    InputLease? input;
    bool buy, powerOn, pending, succeeded;
    int selected;
    string error = "", toast = "";
    float toastUntil;
    int rackPage, sparePage;
    GUIStyle? titleStyle, textStyle, mutedStyle, buttonStyle;
    KeyCode guiKey;
    bool toggleRequested, closeRequested;
    long lastToggle;
    Rect? pressedButton;
    const float Width = 740, Height = 595;

    public override void OnInitializeMelon() => safety.Run(Initialize);
    void Initialize()
    {
        hotkey = MelonPreferences.CreateCategory("QuickSwap").CreateEntry("Key", Key.F8, "QuickSwap key", "Aim at a rack-mounted switch, then press this key.");
        if (!Enum.IsDefined(typeof(Key), hotkey.Value) || hotkey.Value == Key.None) hotkey.Value = Key.F8;
        Enum.TryParse(hotkey.Value.ToString(), out guiKey);
        MelonLogger.Msg("QuickSwap: aim at a rack-mounted switch and press " + hotkey.Value + ". Uses an owned spare or buys the same model; preserves cables, SFPs, VLANs and LACP.");
    }

    public override void OnUpdate() => safety.Run(Update, Close);
    void Update()
    {
        var keyboard = Keyboard.current;
        var toggle = toggleRequested || keyboard != null && keyboard[hotkey.Value].wasPressedThisFrame;
        var close = closeRequested || keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        toggleRequested = false; closeRequested = false;
        if (toggle && Environment.TickCount64 - lastToggle < 250) toggle = false;
        if (toggle) lastToggle = Environment.TickCount64;
        if (offer != null || rackChoices != null)
        {
            if (PlayerManager.instance == null || offer != null && (offer.Target == null || offer.Target.gameObject.scene.isLoaded == false)) { Close(); return; }
            if (pending)
            {
                pending = false;
                try { GameSwap.Apply(plan ?? throw new InvalidOperationException("Review the replacement first."), Path.Combine(MelonEnvironment.UserDataDirectory, "QuickSwap", "changes")); succeeded = true; error = ""; }
                catch (Exception ex) { error = ex.Message; plan = null; MelonLogger.Error("QuickSwap: " + ex); }
                return;
            }
            if (close || toggle) Close();
            return;
        }
        if (!toggle) return;
        var player = PlayerManager.instance;
        if (player == null || player.isGamePaused || !player.enabledPlayerMovement) return;
        try
        {
            GameSwap.RequireWorld();
            var camera = Camera.main;
            if (camera == null || !Physics.Raycast(camera.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f, 0)), out var hit, 6f))
                throw new InvalidOperationException("Aim at a switch installed in a rack.");
            var aimed = player.fpc?.m_RayLookAt?.interactable;
            var target = aimed?.TryCast<NetworkSwitch>() ?? aimed?.TryCast<CableLink>()?.parentSwitch ?? aimed?.TryCast<SFPModule>()?.link?.parentSwitch
                ?? hit.collider?.GetComponentInParent<NetworkSwitch>();
            if (target != null) { OpenTarget(target, player!); return; }
            var aimedRack = aimed?.GetComponentInParent<Rack>() ?? aimed?.GetComponentInChildren<Rack>()
                ?? hit.collider?.GetComponentInParent<Rack>() ?? hit.collider?.GetComponentInChildren<Rack>();
            if (aimedRack == null) throw new InvalidOperationException("Aim at a switch or its rack.");
            rackChoices = UnityEngine.Object.FindObjectsOfType<NetworkSwitch>().Where(s => GameSwap.IsSwitch(s) && s.currentRackPosition != null
                && aimedRack.positions.Any(p => p != null && Vector3.Distance(p.transform.position, s.transform.position) < .12f)).OrderByDescending(s => s.transform.position.y).ToArray();
            if (rackChoices.Length == 0) { rackChoices = null; throw new InvalidOperationException("This rack contains no switches."); }
            input = new InputLease(player!); error = ""; plan = null; succeeded = false; rackPage = 0;
        }
        catch (Exception ex) { Close(); ShowToast(ex.Message); MelonLogger.Warning("QuickSwap: " + ex.Message); }
    }

    void OpenTarget(NetworkSwitch target, PlayerManager player)
    {
        var next = GameSwap.Inspect(target); input ??= new InputLease(player); offer = next; rackChoices = null;
        buy = next.Spares.Length == 0; selected = 0; powerOn = target.isOn || target.isBroken;
        plan = null; error = ""; succeeded = false; sparePage = 0;
    }

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName) => Close();
    public override void OnDeinitializeMelon() => Close();
    void ShowToast(string message) { toast = message; toastUntil = Time.realtimeSinceStartup + 5; }
    void Close()
    {
        offer = null; rackChoices = null; plan = null; pending = false; pressedButton = null;
        try { input?.Dispose(); } catch (Exception ex) { MelonLogger.Warning("QuickSwap input restore: " + ex.Message); }
        input = null;
    }

    public override void OnGUI() => safety.Run(Draw, Close);
    void Draw()
    {
        var inputEvent = Event.current;
        // IMGUI events retain short taps even when the Input System frame flags miss them.
        if (inputEvent != null && inputEvent.type == EventType.KeyDown)
        {
            if (guiKey != KeyCode.None && inputEvent.keyCode == guiKey && Environment.TickCount64 - lastToggle >= 250)
            { toggleRequested = true; inputEvent.Use(); }
            else if ((offer != null || rackChoices != null) && inputEvent.keyCode == KeyCode.Escape)
            { closeRequested = true; inputEvent.Use(); }
        }
        if (offer == null && rackChoices == null && (toast.Length == 0 || Time.realtimeSinceStartup > toastUntil)) return;
        titleStyle ??= new GUIStyle { fontSize = 23, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
        textStyle ??= new GUIStyle { fontSize = 15, wordWrap = true, normal = { textColor = Color.white } };
        mutedStyle ??= new GUIStyle { fontSize = 15, wordWrap = true, normal = { textColor = new Color(.69f, .75f, .82f) } };
        buttonStyle ??= new GUIStyle { fontSize = 15, wordWrap = true, alignment = TextAnchor.MiddleCenter, normal = GUI.skin.button.normal, hover = GUI.skin.button.hover, active = GUI.skin.button.active, border = GUI.skin.button.border };
        var previousMatrix = GUI.matrix; var previousColor = GUI.color; var previousEnabled = GUI.enabled;
        try
        {
            const float scale = 1;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            var screenWidth = Screen.width / scale; var screenHeight = Screen.height / scale;
            if (offer == null && rackChoices == null)
            {
                var bounds = new Rect((screenWidth - Width) / 2, 35, Width, 65);
                Fill(bounds, new Color(.10f, .14f, .19f, .97f)); GUI.Label(new Rect(bounds.x + 18, bounds.y + 12, Width - 36, 45), toast, textStyle); return;
            }
            Fill(new Rect(0, 0, screenWidth, screenHeight), new Color(0, 0, 0, .60f));
            var x = (screenWidth - Width) / 2; var y = (screenHeight - Height) / 2;
            Fill(new Rect(x, y, Width, Height), new Color(.10f, .14f, .19f, .99f));
            GUI.Label(new Rect(x + 24, y + 18, Width - 100, 34), succeeded ? "Switch replaced" : "RackTide Swap", titleStyle);
            if (Button(new Rect(x + Width - 65, y + 18, 40, 30), "×")) { Close(); return; }
            if (rackChoices != null) { DrawRackChoices(x, y); return; }
            if (offer == null) return;
            GUI.Label(new Rect(x + 24, y + 62, Width - 48, 29), offer.Name, textStyle);
            GUI.Label(new Rect(x + 24, y + 93, Width - 48, 45), offer.Model + "  ·  " + offer.Target.PortCount + " ports  ·  " + (offer.Target.isBroken ? "Broken" : offer.Target.isOn ? "On" : "Off") + "  ·  EOL " + Duration(offer.Target.eolTime), mutedStyle);
            if (succeeded) DrawSuccess(x, y);
            else if (plan != null) DrawReview(x, y);
            else DrawOptions(x, y);
            if (error.Length > 0) { GUI.color = new Color(1, .60f, .51f); GUI.Label(new Rect(x + 24, y + 450, Width - 48, 75), error, textStyle); GUI.color = Color.white; }
        }
        finally { if (inputEvent != null && inputEvent.rawType == EventType.MouseUp) pressedButton = null; GUI.matrix = previousMatrix; GUI.color = previousColor; GUI.enabled = previousEnabled; }
    }

    void DrawRackChoices(float x, float y)
    {
        var choices = rackChoices!;
        GUI.Label(new Rect(x + 24, y + 70, Width - 48, 45), "Select a switch in this rack", textStyle);
        NetworkSwitch? chosen = null;
        var first = rackPage * 5;
        for (var index = first; index < Math.Min(choices.Length, first + 5); index++)
        {
            var sw = choices[index];
            if (sw == null) continue;
            if (Button(new Rect(x + 24, y + 130 + (index - first) * 56, Width - 48, 48), GameSwap.DisplayName(sw) + "  ·  " + (sw.isBroken ? "Broken" : sw.isOn ? "On" : "Off") + "  ·  EOL " + Duration(sw.eolTime))) chosen = sw;
        }
        DrawPages(x + 24, y + 425, Width - 48, ref rackPage, choices.Length, 5);
        if (chosen != null) try { OpenTarget(chosen, PlayerManager.instance); } catch (Exception ex) { error = ex.Message; }
        if (error.Length > 0) GUI.Label(new Rect(x + 24, y + 465, Width - 48, 60), error, textStyle);
        if (Button(new Rect(x + 24, y + 540, 130, 35), "Cancel")) Close();
    }

    void DrawOptions(float x, float y)
    {
        var o = offer!;
        if (Button(new Rect(x + 24, y + 145, 338, 42), (buy ? "" : "✓  ") + "Use owned spare (" + o.Spares.Length + ")")) { buy = false; error = ""; }
        if (Button(new Rect(x + 378, y + 145, 338, 42), (buy ? "✓  " : "") + "Buy replacement  ·  $" + o.Price.ToString("N0"))) { buy = true; error = ""; }
        if (buy)
        {
            GUI.Label(new Rect(x + 24, y + 210, Width - 48, 80), o.PurchaseError ?? "Buy the same model from the game catalog. The price is deducted only when you confirm the replacement.", textStyle);
            GUI.Label(new Rect(x + 24, y + 302, Width - 48, 35), "Replacement service life: " + Duration(o.RatedLife), mutedStyle);
        }
        else if (o.Spares.Length == 0)
            GUI.Label(new Rect(x + 24, y + 210, Width - 48, 110), "No compatible spare is available. Place a working switch of the same model loose on the floor. Remove its cables and SFP modules first.", textStyle);
        else
        {
            var first = sparePage * 3;
            for (var i = first; i < Math.Min(o.Spares.Length, first + 3); i++)
            {
                var spare = o.Spares[i];
                if (Button(new Rect(x + 24, y + 200 + (i - first) * 54, Width - 48, 46), (selected == i ? "✓  " : "") + spare.Name + "  ·  EOL " + Duration(spare.Item != null ? spare.Item.eolTime : 0))) selected = i;
            }
            DrawPages(x + 24, y + 365, Width - 48, ref sparePage, o.Spares.Length, 3);
        }
        if (Button(new Rect(x + 24, y + 399, Width - 48, 35), "Power after replacement: " + (powerOn ? "On" : "Off"))) powerOn = !powerOn;
        if (Button(new Rect(x + 24, y + 540, 130, 35), "Cancel")) { Close(); return; }
        GUI.enabled = buy ? o.PurchaseError == null : o.Spares.Length > 0;
        if (Button(new Rect(x + Width - 225, y + 540, 201, 35), "Review replacement"))
            try { plan = GameSwap.Review(o, buy ? null : selected, powerOn); error = ""; }
            catch (Exception ex) { error = ex.Message; }
        GUI.enabled = true;
    }

    void DrawPages(float x, float y, float width, ref int page, int count, int size)
    {
        var pages = (count + size - 1) / size;
        if (pages <= 1) return;
        GUI.enabled = page > 0;
        if (Button(new Rect(x, y, 110, 28), "Previous")) page--;
        GUI.enabled = page < pages - 1;
        if (Button(new Rect(x + width - 110, y, 110, 28), "Next")) page++;
        GUI.enabled = true;
        GUI.Label(new Rect(x + 125, y + 4, width - 250, 24), "Page " + (page + 1) + " / " + pages, mutedStyle);
    }

    void DrawReview(float x, float y)
    {
        var p = plan!;
        var source = p.Spare == null ? "Buy new  ·  $" + p.Price.ToString("N0") : "Owned spare  ·  " + p.Offer.Spares.First(s => s.Item.Pointer == p.Spare.Pointer).Name;
        GUI.Label(new Rect(x + 24, y + 160, Width - 48, 50), source, textStyle);
        GUI.Label(new Rect(x + 24, y + 223, Width - 48, 45), "Replacement EOL: " + Duration(p.Spare?.eolTime ?? p.Offer.RatedLife) + "  ·  Power: " + (p.PowerOn ? "On" : "Off"), textStyle);
        GUI.Label(new Rect(x + 24, y + 291, Width - 48, 115), "The old unit is retired. Its rack position, name, cables, SFP modules, VLAN policies and LACP groups stay in place." + (p.Spare != null ? "\n\nThe selected spare is consumed; its remaining service life is preserved." : ""), mutedStyle);
        if (Button(new Rect(x + 24, y + 540, 130, 35), "Back")) plan = null;
        GUI.enabled = !pending;
        if (Button(new Rect(x + Width - 225, y + 540, 201, 35), pending ? "Replacing…" : "Replace switch")) pending = true;
        GUI.enabled = true;
    }

    void DrawSuccess(float x, float y)
    {
        GUI.Label(new Rect(x + 24, y + 178, Width - 48, 100), "Replacement complete. All physical connections and port settings were retained.", textStyle);
        GUI.Label(new Rect(x + 24, y + 305, Width - 48, 70), "Save from the game menu to keep the change.", mutedStyle);
        if (Button(new Rect(x + Width - 160, y + 540, 136, 35), "Done")) Close();
    }

    bool Button(Rect rect, string label)
    {
        var e = Event.current; var inside = rect.Contains(e.mousePosition);
        // GUI.Box goes through GetControlID and HasKeyFocus, which can be
        // stripped in Unity 6000.6. Supply the pointer state directly instead.
        if (e.type == EventType.Repaint)
        {
            var hover = inside && GUI.enabled;
            var pressed = hover && pressedButton is Rect down && down.Equals(rect);
            var color = GUI.color;
            try
            {
                if (hover) GUI.color = new Color(1.15f, 1.15f, 1.15f, 1);
                buttonStyle!.Draw(rect, label, hover, pressed, false, false);
            }
            finally { GUI.color = color; }
        }
        if (!GUI.enabled || e.button != 0) return false;
        if (e.type == EventType.MouseDown && inside) { pressedButton = rect; e.Use(); }
        else if (e.type == EventType.MouseUp && pressedButton.HasValue && pressedButton.Value.Equals(rect))
        { pressedButton = null; e.Use(); return inside; }
        return false;
    }
    static void Fill(Rect rect, Color color) { var old = GUI.color; GUI.color = color; GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = old; }
    static string Duration(int seconds) => seconds <= 0 ? "Expired" : seconds >= 3600 ? $"{seconds / 3600}h {(seconds % 3600) / 60}m" : $"{seconds / 60}m {seconds % 60}s";

    sealed class InputLease : IDisposable
    {
        readonly PlayerManager player;
        readonly bool movement, mouse, interaction, cursor, visible;
        readonly CursorLockMode lockMode;
        readonly List<(InputAction Action, bool Enabled)> actions = new();
        bool disposed;
        public InputLease(PlayerManager player)
        {
            this.player = player; movement = player.enabledPlayerMovement; mouse = player.enabledMouseMovement; interaction = player.enabledRayLookInteract;
            var controller = InputManager.inputActions;
            foreach (var map in new[] { controller.Player.Get(), controller.UI.Get() })
                foreach (var action in map.actions) actions.Add((action, action.enabled));
            cursor = InputManager.IsCursorEnabled; lockMode = Cursor.lockState; visible = Cursor.visible;
            try
            {
                player.PlayerStopMovement(); player.ConfinedCursorforUI();
                InputManager.SetCursorEnabled(true); Cursor.lockState = CursorLockMode.Confined; Cursor.visible = true;
                player.enabledPlayerMovement = false; player.enabledMouseMovement = false; player.enabledRayLookInteract = false;
            }
            catch { Dispose(); throw; }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            if (player == null || PlayerManager.instance?.Pointer != player.Pointer) return;
            player.LockedCursorForPlayerMovement();
            foreach (var (action, enabled) in actions) { if (enabled) action.Enable(); else action.Disable(); }
            InputManager.SetCursorEnabled(cursor); Cursor.lockState = lockMode; Cursor.visible = visible;
            player.enabledPlayerMovement = movement; player.enabledMouseMovement = mouse; player.enabledRayLookInteract = interaction;
        }
    }
}
