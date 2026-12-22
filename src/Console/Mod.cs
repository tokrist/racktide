using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;
using RackTide.Runtime;

[assembly: MelonInfo(typeof(RackPilot.Mod), "RackTide Console", RackPilot.Mod.Version, "tokrist")]
[assembly: MelonGame("Waseku", "Data Center")]

namespace RackPilot;

public sealed class Mod : MelonMod
{
    public const string Version = "1.2.5";
    const int Port = 8178;
    readonly ConcurrentQueue<Job> jobs = new();
    readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    HttpListener? listener;
    readonly FeatureSafety loadSafety = new("Network load compatibility", message => MelonLogger.Warning(message));
    readonly FeatureSafety inventorySafety = new("Inventory", message => MelonLogger.Warning(message));
    readonly FeatureSafety policySafety = new("VLAN port policy", message => MelonLogger.Warning(message));
    readonly FeatureSafety mediaSafety = new("Cable media capture", message => MelonLogger.Warning(message));
    readonly FeatureSafety compatibilitySafety = new("Optional mod compatibility", message => MelonLogger.Warning(message));
    readonly FeatureSafety routerSafety = new("ASN translation writes", message => MelonLogger.Warning(message));
    HarmonyLib.Harmony? loadHooks, inventoryHooks, mediaHooks;
    HarmonyLib.Harmony? compatibilityHooks;
    HarmonyLib.Harmony? routerHooks;
    MelonPreferences_Entry<bool>? openBrowser;
    Process? managedWindow;
    UnityEngine.InputSystem.Key consoleKey = UnityEngine.InputSystem.Key.F7;
    readonly ConsoleShortcut consoleShortcut = new();
    bool useLocalWeb;
    readonly FeatureSafety shortcutSafety = new("Console shortcut", message => MelonLogger.Warning(message));
    readonly FeatureSafety hintSafety = new("Console shortcut hint", message => MelonLogger.Warning(message));
    readonly ConsoleHint consoleHint = new();
    long nextHintCheck;
    long openBrowserAfter;
    bool browserOpened;
    string requestedPage = "";
    long navigationRevision;
    readonly string instance = Guid.NewGuid().ToString("N");
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    sealed class Job
    {
        public readonly TaskCompletionSource<object> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Func<object> Run = null!;
        public long Deadline = Environment.TickCount64 + 6000;
        public int State; // 0 queued, 1 running, 2 cancelled/completed
    }

    public override void OnInitializeMelon()
    {
        try
        {
            GameBridge.DataDirectory = Path.Combine(MelonEnvironment.UserDataDirectory, "RackPilot");
            Directory.CreateDirectory(GameBridge.DataDirectory);
            useLocalWeb = ConsoleDisplay.MatchingWebFolder(GameBridge.DataDirectory, Version);
            var preferences = MelonPreferences.CreateCategory("RackPilot");
            var shortcut = preferences.CreateEntry("ConsoleKey", ConsoleDisplay.DefaultKey, "Console shortcut (F1 to F12 or None)");
            consoleKey = Enum.Parse<UnityEngine.InputSystem.Key>(ConsoleDisplay.Shortcut(shortcut.Value));
            openBrowser = preferences.CreateEntry("OpenBrowserOnStart", true, "Automatically open Console in separate window mode");
            GameBridge.PortPolicy.Enabled = preferences.CreateEntry("AutoAccessVlan", true, "Allow only the connected server VLAN on access ports").Value;
            policySafety.Run(GameBridge.PortPolicy.Initialize);
            loadHooks = new HarmonyLib.Harmony(HarmonyInstance.Id + ".load");
            inventoryHooks = new HarmonyLib.Harmony(HarmonyInstance.Id + ".inventory");
            mediaHooks = new HarmonyLib.Harmony(HarmonyInstance.Id + ".media");
            compatibilityHooks = new HarmonyLib.Harmony(HarmonyInstance.Id + ".compatibility");
            routerHooks = new HarmonyLib.Harmony(HarmonyInstance.Id + ".routers");
            routerSafety.Run(() => RouterWrites.Install(routerHooks), () => { RouterWrites.Stop(); routerHooks.UnpatchSelf(); });
            compatibilitySafety.Run(() => OptionalCompatibility.Install(compatibilityHooks), compatibilityHooks.UnpatchSelf);
            loadSafety.Run(() => LoadGuard.Install(loadHooks), loadHooks.UnpatchSelf);
            inventorySafety.Run(() => GameBridge.InventoryCache.InstallRackEvents(inventoryHooks), inventoryHooks.UnpatchSelf);
            mediaSafety.Run(() => GameBridge.CableMedia.Install(mediaHooks), mediaHooks.UnpatchSelf);
            preferences.SaveToFile();
            listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            listener.Start();
            CablingModule.OpenConsole = () => { requestedPage = "cabling"; Interlocked.Increment(ref navigationRevision); LaunchWindow(true); };
            openBrowserAfter = Environment.TickCount64 + 2500;
            _ = Serve();
            MelonLogger.Msg($"RackPilot: http://127.0.0.1:{Port}/");
        }
        catch (Exception ex) { MelonLogger.Error("RackPilot startup: " + ex.Message); }
    }

    public override void OnUpdate()
    {
        // Overlay is opened on demand, so it never covers the loading screen.
        if (!browserOpened && openBrowser?.Value == true && listener?.IsListening == true && Environment.TickCount64 >= openBrowserAfter)
        {
            browserOpened = true;
            if (ConsoleDisplay.ReadWindowed(GameBridge.DataDirectory)) LaunchWindow(false);
        }
        if (listener?.IsListening == true) shortcutSafety.Run(CheckConsoleKey);
        if (!hintSafety.Disabled && Environment.TickCount64 >= nextHintCheck)
        {
            nextHintCheck = Environment.TickCount64 + 150;
            hintSafety.Run(() => consoleHint.Refresh(consoleKey, listener?.IsListening == true && !shortcutSafety.Disabled),
                consoleHint.Clear);
        }
        loadSafety.Run(LoadGuard.Tick, () => loadHooks?.UnpatchSelf());
        policySafety.Run(GameBridge.PortPolicy.Tick);
        inventorySafety.Run(GameBridge.InventoryCache.Tick, () => inventoryHooks?.UnpatchSelf());
        // All game objects are read or changed on Unity's main thread, only on request.
        for (var i = 0; i < 2 && jobs.TryDequeue(out var job); i++)
        {
            if (Environment.TickCount64 > job.Deadline || Interlocked.CompareExchange(ref job.State, 1, 0) != 0)
            {
                job.Done.TrySetException(new TimeoutException("The game did not respond. Load a saved game."));
                continue;
            }
            try { job.Done.TrySetResult(job.Run()); }
            catch (Exception ex) { job.Done.TrySetException(ex); }
            finally { Interlocked.Exchange(ref job.State, 2); }
        }
    }

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName) => hintSafety.Run(consoleHint.Clear);

    public override void OnDeinitializeMelon()
    {
        hintSafety.Run(consoleHint.Clear);
        CablingModule.OpenConsole = null;
        try { managedWindow?.StandardInput.Close(); } catch { }
        managedWindow?.Dispose();
        loadHooks?.UnpatchSelf(); inventoryHooks?.UnpatchSelf(); mediaHooks?.UnpatchSelf();
        compatibilityHooks?.UnpatchSelf();
        RouterWrites.Stop(); routerHooks?.UnpatchSelf();
        try { listener?.Close(); } catch { }
        while (jobs.TryDequeue(out var job)) job.Done.TrySetCanceled();
    }

    void CheckConsoleKey()
    {
        if (consoleKey == UnityEngine.InputSystem.Key.None) return;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        bool enabled = kb != null && UnityEngine.Application.isFocused &&
            !kb.leftAltKey.isPressed && !kb.rightAltKey.isPressed && !kb.leftCtrlKey.isPressed && !kb.rightCtrlKey.isPressed &&
            !kb.leftShiftKey.isPressed && !kb.rightShiftKey.isPressed;
        var key = kb?[consoleKey];
        var connect = CablingModule.ConnectRack;
        var gesture = consoleShortcut.Poll(enabled, key?.wasPressedThisFrame == true, key?.isPressed == true,
            key?.wasReleasedThisFrame == true, Environment.TickCount64, connect != null);
        if (gesture == ConsoleGesture.Show) LaunchWindow(false);
        else if (gesture == ConsoleGesture.Cable) connect?.Invoke();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);

    void LaunchWindow(bool cabling)
    {
        try
        {
            browserOpened = true;
            if (managedWindow is { HasExited: false })
            {
                AllowSetForegroundWindow(managedWindow.Id);
                managedWindow.StandardInput.WriteLine(cabling ? "cabling" : "show");
                return;
            }
            managedWindow?.Dispose();
            managedWindow = null;
            var helper = Path.Combine(Path.GetDirectoryName(MelonEnvironment.UserDataDirectory)!, "Mods", "RackPilot", "RackPilot.Window.exe");
            if (!File.Exists(helper)) throw new FileNotFoundException("RackPilot.Window.exe is missing. Install the complete RackPilot package.");
            var start = new ProcessStartInfo(helper) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.RedirectStandardInput = true;
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add($"http://127.0.0.1:{Port}/" + (cabling ? "#cabling" : ""));
            start.ArgumentList.Add(Path.Combine(GameBridge.DataDirectory, "browser"));
            start.ArgumentList.Add("--managed");
            managedWindow = Process.Start(start);
        }
        catch (Exception ex) { MelonLogger.Warning("RackPilot window: " + ex.Message); }
    }

    async Task<object> Main(Func<object> run)
    {
        if (jobs.Count > 8) throw new InvalidOperationException("Too many requests. Try again.");
        var job = new Job { Run = run };
        jobs.Enqueue(job);
        var winner = await Task.WhenAny(job.Done.Task, Task.Delay(6500));
        if (winner == job.Done.Task) return await job.Done.Task;
        if (Interlocked.CompareExchange(ref job.State, 2, 0) == 0)
            throw new TimeoutException("Request expired. No change was made.");
        // A started mutation must report its actual result, never a misleading timeout.
        return await job.Done.Task;
    }

    async Task Serve()
    {
        while (listener?.IsListening == true)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); } catch { break; }
            _ = Handle(context);
        }
    }

    async Task Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        try
        {
            res.Headers["X-Content-Type-Options"] = "nosniff";
            res.Headers["Referrer-Policy"] = "no-referrer";
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            var path = req.Url?.AbsolutePath ?? "/";
            var landingNavigation = (path is "/" or "/index.html") && Guard.LocalNavigation(req.Headers["Host"] ?? "", req.Headers["Origin"], req.HttpMethod, req.Headers["Sec-Fetch-Mode"], req.Headers["Sec-Fetch-Dest"], Port);
            if (!Guard.LocalRequest(req.Headers["Host"] ?? "", req.Headers["Origin"], req.Headers["Sec-Fetch-Site"], Port) && !landingNavigation)
            { await Reply(res, 403, new { error = "Only the local RackPilot page may use this API." }); return; }
            if (path.StartsWith("/cableflow/", StringComparison.Ordinal))
            {
                var response = CablingModule.Handle(ctx);
                if (response == null) await Reply(res, 503, new { error = "Install RackTide CableFlow to use Cabling." });
                else await response;
                return;
            }
            if (path == "/api/session" && req.HttpMethod == "GET")
            { await Reply(res, 200, new { token, instance, version = Version, mode = "live", snapshotVersion = GameBridge.InventoryCache.PublishedVersion, consoleKey = consoleKey.ToString(), cablingAvailable = CablingModule.Available, requestedPage, navigationRevision = Interlocked.Read(ref navigationRevision) }); return; }
            if (path == "/api/snapshot" && req.HttpMethod == "GET")
            {
                var bytes = GameBridge.InventoryCache.ReadJson();
                res.ContentType = "application/json; charset=utf-8"; res.ContentLength64 = bytes.Length;
                await res.OutputStream.WriteAsync(bytes.AsMemory()); return;
            }
            if (path == "/api/performance" && req.HttpMethod == "GET")
            { await Reply(res, 200, GameBridge.InventoryCache.Performance()); return; }
            if (path == "/api/diagnostics" && req.HttpMethod == "GET")
            { await Reply(res, 200, await Main(GameBridge.Diagnostics)); return; }
            if (path.StartsWith("/api/"))
            {
                if (req.HttpMethod != "POST") { await Reply(res, 405, new { error = "POST required." }); return; }
                if (req.Headers["X-RackPilot-Token"] != token) { await Reply(res, 403, new { error = "Session expired. Automatic reconnect is in progress." }); return; }
                if (req.ContentLength64 > 65536) { await Reply(res, 413, new { error = "Request is too large." }); return; }
                if (!(req.ContentType ?? "").StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
                { await Reply(res, 415, new { error = "JSON required." }); return; }
                using var buffer = new MemoryStream();
                var part = new byte[4096];
                int read;
                while ((read = await req.InputStream.ReadAsync(part.AsMemory())) > 0)
                {
                    if (buffer.Length + read > 65536) { await Reply(res, 413, new { error = "Request is too large." }); return; }
                    await buffer.WriteAsync(part.AsMemory(0, read));
                }
                using var document = JsonDocument.Parse(buffer.ToArray());
                var body = document.RootElement.Clone();
                object result = path switch
                {
                    "/api/allocate/preview" => await Main(() => GameBridge.AllocatePreview(body)),
                    "/api/change/preview" => await Main(() => GameBridge.ChangePreview(body)),
                    "/api/server/power" => await Main(() => GameBridge.SetServerPower(body)),
                    "/api/device/power" => await Main(() => GameBridge.SetDevicePower(body)),
                    "/api/san/assign" => await Main(() => GameBridge.AssignSan(body)),
                    "/api/apply" => await Main(() => GameBridge.Apply(body)),
                    _ => throw new ArgumentException("Unknown API endpoint.")
                };
                await Reply(res, 200, result);
                return;
            }
            if (req.HttpMethod != "GET") { res.StatusCode = 405; return; }
            var resource = path switch { "/" or "/index.html" => "index.html", "/app.js" => "app.js", "/ui.js" => "ui.js", "/layout.js" => "layout.js", "/columns.js" => "columns.js", "/theme.js" => "theme.js", "/topology.js" => "topology.js", "/style.css" => "style.css", "/brand.png" => "brand.png", "/favicon.ico" => "favicon.ico", _ => "" };
            var localAsset = Path.Combine(GameBridge.DataDirectory, "web", resource);
            using var stream = useLocalWeb && resource.Length > 0 && File.Exists(localAsset) ? File.OpenRead(localAsset)
                : Assembly.GetExecutingAssembly().GetManifestResourceStream("RackPilot.Web." + resource);
            if (stream == null) { res.StatusCode = 404; return; }
            res.ContentType = resource.EndsWith(".js") ? "application/javascript; charset=utf-8" : resource.EndsWith(".css") ? "text/css; charset=utf-8" : resource.EndsWith(".png") ? "image/png" : resource.EndsWith(".ico") ? "image/x-icon" : "text/html; charset=utf-8";
            await stream.CopyToAsync(res.OutputStream);
        }
        catch (Exception ex)
        {
            try { await Reply(res, ex is TimeoutException ? 503 : ex is ArgumentException or InvalidOperationException ? 409 : 500, new { error = ex.GetBaseException().Message }); } catch { }
        }
        finally { try { res.Close(); } catch { } }
    }

    static async Task Reply(HttpListenerResponse response, int status, object payload)
    {
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes.AsMemory());
    }
}
