using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine.InputSystem;

namespace RackAutoCableFix.Wiring;

internal static class WiringService
{
    const int Port=8178;
    static readonly JsonSerializerOptions Json=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,Converters={new JsonStringEnumConverter()}};
    static readonly string Token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    static readonly ConcurrentQueue<Action> requests=new();
    static readonly object gate=new();
    static readonly Dictionary<string,SectionRule> rules=new();
    static CablePreset[] presets=PresetCatalog.Defaults();
    static string folder="";static NativeWorld? native;
    static IEnumerator<int>? work;static WiringPlan? plan;static string planId="";static DateTime expires;
    static string status="Load your game, then capture its cabling.";static string error="";static bool busy;
    static bool oneAtATime;static volatile bool cancelRequested;
    static int revision;
    static int routeSettings;
    static readonly SemaphoreSlim routeSlots=new(2);
    static bool bottomUp;
    static long planMilliseconds;static bool reusedCapture;
    static NativeWorld? rackNative;
    static long serverRackMilliseconds,validationMilliseconds,commitMilliseconds;
    static double lastWorkSliceMs,maxWorkSliceMs;
    static FrameMonitor frames=new();
    static long nextTopologyCheck;
    static Key hotkey=Key.F9;
    static Key serverKey=Key.F10;
    static UnityEngine.KeyCode serverGuiKey=UnityEngine.KeyCode.F10;
    static RackShortcutLatch serverInput=new();
    static ShortcutSpec sanSpec=new(ShortcutModifiers.Alt,"F10");
    static Key sanKey=Key.F10;
    static UnityEngine.KeyCode sanGuiKey=UnityEngine.KeyCode.F10;
    static RackShortcutLatch sanInput=new();
    static string toast="";static long toastUntil;
    static UnityEngine.GUIStyle? toastStyle;
    static object? result;
    public static void Initialize()
    {
        folder=Path.Combine(MelonEnvironment.UserDataDirectory,"RackTide","CableFlow");Directory.CreateDirectory(folder);
        var key=MelonPreferences.CreateCategory("RackTide.CableFlow").CreateEntry("PlannerKey","F9","Open the CableFlow wiring planner");
        if(Enum.TryParse<Key>(key.Value,true,out var parsed)&&parsed!=Key.None)hotkey=parsed;
        var serverPreference=MelonPreferences.CreateCategory("RackTide.CableFlow").CreateEntry("ServerRackKey","F10","Connect missing server cables in the aimed rack, or disconnect them when fully wired; None disables it");
        if(Enum.TryParse<Key>(serverPreference.Value,true,out var serverParsed))serverKey=serverParsed;
        if(serverKey==hotkey){serverKey=Key.None;MelonLogger.Warning("ServerRackKey must differ from PlannerKey; rack shortcut disabled.");}
        Enum.TryParse<UnityEngine.KeyCode>(serverKey.ToString(),out serverGuiKey);
        var sanPreference=MelonPreferences.CreateCategory("RackTide.CableFlow").CreateEntry("SanRackKey","Alt+F10","Connect missing SAN cables in the aimed rack, or disconnect them when fully wired; None disables it");
        sanSpec=ShortcutSpec.Parse(sanPreference.Value,new(ShortcutModifiers.Alt,"F10"));
        if(sanSpec.IsNone){sanKey=Key.None;sanGuiKey=UnityEngine.KeyCode.None;}
        else if(Enum.TryParse<Key>(sanSpec.KeyName,true,out var sanParsed)&&sanParsed!=Key.None)
        {
            sanKey=sanParsed;
            if(sanSpec.Modifiers==ShortcutModifiers.None&&(sanKey==hotkey||sanKey==serverKey))
            {
                sanKey=Key.None;sanGuiKey=UnityEngine.KeyCode.None;sanSpec=new(ShortcutModifiers.None,"None");
                MelonLogger.Warning("SanRackKey without a modifier must differ from PlannerKey and ServerRackKey; SAN shortcut disabled.");
            }
            else Enum.TryParse<UnityEngine.KeyCode>(sanKey.ToString(),out sanGuiKey);
        }
        else {sanKey=Key.None;sanGuiKey=UnityEngine.KeyCode.None;sanSpec=new(ShortcutModifiers.None,"None");MelonLogger.Warning("SanRackKey could not be parsed; SAN shortcut disabled.");}
        var settings=Path.Combine(folder,"overhead-rules.json");
        if(File.Exists(settings))
        {
            try{var saved=JsonSerializer.Deserialize<Dictionary<string,SectionRule>>(File.ReadAllText(settings),Json);if(saved!=null)foreach(var p in saved)rules[p.Key]=p.Value;}
            catch(Exception ex){MelonLogger.Warning("CableFlow overhead rules were not loaded: "+ex.Message);}
        }
        var orderFile=Path.Combine(folder,"server-order.txt");
        if(File.Exists(orderFile))
        {
            try{bottomUp=File.ReadAllText(orderFile).Trim()=="BottomUp";}
            catch(Exception ex){MelonLogger.Warning("CableFlow server order was not loaded: "+ex.Message);}
        }
        var presetFile=Path.Combine(folder,"cable-presets.json");
        if(File.Exists(presetFile))
        {
            try{var saved=JsonSerializer.Deserialize<CablePreset[]>(File.ReadAllText(presetFile),Json)??throw new ArgumentException("Invalid preset file.");var valid=Array.Empty<CablePreset>();foreach(var item in saved)valid=PresetCatalog.Save(valid,item);presets=valid;}
            catch(Exception ex){MelonLogger.Warning("CableFlow presets were not loaded: "+ex.Message);}
        }
        // Defaults are materialized with the next explicit preset edit, just
        // like a new installation; loading the planner does not rewrite files.
        presets=PresetCatalog.WithFcDefaults(presets);
        RackPilot.CablingModule.Register(Handle);
        // Earlier Console builds can still open the planner and use F10.
        typeof(RackPilot.CablingModule).GetMethod("RegisterRackConnect")?.Invoke(null,
            new object[]{(Action)(()=>TriggerRackShortcut(false,connectOnly:true))});
        MelonLogger.Msg($"CableFlow is available in Console > Cabling ({hotkey}). Capture and preview do not alter game cabling.");
    }
    public static void Stop(){NativeRackHint.Clear();RackPilot.CablingModule.Unregister(Handle);work?.Dispose();work=null;}
    public static void Reset(){NativeRackHint.Clear();NativeContext.Reset();lock(gate){work?.Dispose();work=null;native=null;rackNative=null;frames=new();plan=null;planId="";busy=false;result=null;revision++;while(requests.TryDequeue(out _)){}status="Scene changed. Capture the loaded game.";}}
    public static void Tick()
    {
        var clock=Stopwatch.GetTimestamp();
        var player=Il2Cpp.PlayerManager.instance;
        frames.Begin(clock*1000d/Stopwatch.Frequency,UnityEngine.Application.isFocused&&player!=null&&!player.isGamePaused&&player.enabledPlayerMovement);
        try{TickCore();}finally{frames.End((Stopwatch.GetTimestamp()-clock)*1000d/Stopwatch.Frequency);}
    }
    static ShortcutModifiers CurrentModifiers(Keyboard? kb)
    {
        if(kb==null)return ShortcutModifiers.None;
        var m=ShortcutModifiers.None;
        if(kb.leftAltKey.isPressed||kb.rightAltKey.isPressed)m|=ShortcutModifiers.Alt;
        if(kb.leftShiftKey.isPressed||kb.rightShiftKey.isPressed)m|=ShortcutModifiers.Shift;
        if(kb.leftCtrlKey.isPressed||kb.rightCtrlKey.isPressed)m|=ShortcutModifiers.Control;
        return m;
    }
    static ShortcutModifiers EventModifiers(UnityEngine.Event e)
    {
        var m=ShortcutModifiers.None;
        if(e.alt)m|=ShortcutModifiers.Alt;
        if(e.shift)m|=ShortcutModifiers.Shift;
        if(e.control)m|=ShortcutModifiers.Control;
        return m;
    }
    static void TriggerRackShortcut(bool san,bool connectOnly=false)
    {
        try
        {
            var rack=NativeServerRack.AimedRack();
            lock(gate){if(busy||!requests.IsEmpty)throw new InvalidOperationException("Wait for the current cabling operation.");busy=true;error="";requests.Enqueue(()=>{work=RackServers(rack,connectOnly?"connect-now":"toggle",san:san).GetEnumerator();});}
            Notice(san?"Planning SAN cabling…":"Planning server cabling…");
        }catch(Exception ex){Notice(ex.GetBaseException().Message);}
    }
    static void TickCore()
    {
        NativeRackHint.Tick(serverKey,sanKey,sanSpec.Display);
        var kb=Keyboard.current;var mods=CurrentModifiers(kb);
        if(kb?[hotkey].wasPressedThisFrame==true&&mods==ShortcutModifiers.None&&UnityEngine.Application.isFocused)RackPilot.CablingModule.Open();
        var serverPress=serverInput.Consume(serverKey!=Key.None&&mods==ShortcutModifiers.None&&kb?[serverKey].wasPressedThisFrame==true,serverKey!=Key.None&&kb?[serverKey].wasReleasedThisFrame==true,Environment.TickCount64);
        var sanPress=sanInput.Consume(sanKey!=Key.None&&sanSpec.Matches(mods)&&kb?[sanKey].wasPressedThisFrame==true,sanKey!=Key.None&&kb?[sanKey].wasReleasedThisFrame==true,Environment.TickCount64);
        if(UnityEngine.Application.isFocused&&sanPress)TriggerRackShortcut(true);
        else if(UnityEngine.Application.isFocused&&serverPress)TriggerRackShortcut(false);
        lock(gate)
        {
            // Read only three scalar native values, never enumerate the scene.
            // A saved network can arrive after the initial room is ready; new
            // or removed cabling must also invalidate that detached snapshot.
            if(!busy&&native!=null&&Environment.TickCount64>=nextTopologyCheck)
            {
                nextTopologyCheck=Environment.TickCount64+250;
                if(native.TopologyChanged()){native=null;plan=null;planId="";revision++;status="Network changed. Reading the updated cabling…";}
            }
            if(cancelRequested){cancelRequested=false;work?.Dispose();work=null;plan=null;planId="";busy=false;while(requests.TryDequeue(out _)){}status="Cancelled. Completed game operations remain.";}
            if(work==null&&requests.TryDequeue(out var request)){try{request();}catch(Exception ex){Fail(ex);}}
            if(work==null)return;
            var player=Il2Cpp.PlayerManager.instance;
            if(player==null||player.isGamePaused)return;
            var started=Stopwatch.GetTimestamp();
            try
            {
                do
                {
                    if(!work.MoveNext()){work.Dispose();work=null;busy=false;break;}
                    if(oneAtATime||work.Current==1)break;
                }while((Stopwatch.GetTimestamp()-started)*1000d/Stopwatch.Frequency<1);
            }
            catch(Exception ex){work?.Dispose();work=null;busy=false;Fail(ex);}
            finally{lastWorkSliceMs=(Stopwatch.GetTimestamp()-started)*1000d/Stopwatch.Frequency;maxWorkSliceMs=Math.Max(maxWorkSliceMs,lastWorkSliceMs);}
        }
    }
    static void Notice(string text){toast=text;toastUntil=Environment.TickCount64+6000;}
    public static void Gui()
    {
        // IMGUI retains short taps that can fall between Input System frames.
        // A held key latches until KeyUp; OS key repeat cannot toggle the rack.
        var e=UnityEngine.Event.current;
        if(UnityEngine.Application.isFocused&&e!=null)
        {
            var mods=EventModifiers(e);
            if(sanGuiKey!=UnityEngine.KeyCode.None&&e.keyCode==sanGuiKey)
            {
                if(e.type==UnityEngine.EventType.KeyUp)sanInput.KeyEvent(false);
                else if(e.type==UnityEngine.EventType.KeyDown&&sanSpec.Matches(mods)){sanInput.KeyEvent(true);e.Use();}
            }
            if(serverGuiKey!=UnityEngine.KeyCode.None&&e.keyCode==serverGuiKey)
            {
                if(e.type==UnityEngine.EventType.KeyUp)serverInput.KeyEvent(false);
                else if(e.type==UnityEngine.EventType.KeyDown&&mods==ShortcutModifiers.None){serverInput.KeyEvent(true);e.Use();}
            }
        }
        if(toast.Length==0||Environment.TickCount64>toastUntil)return;
        toastStyle??=new UnityEngine.GUIStyle{normal={textColor=UnityEngine.Color.white},fontSize=16,wordWrap=true,alignment=UnityEngine.TextAnchor.MiddleCenter};
        var rect=new UnityEngine.Rect((UnityEngine.Screen.width-620)/2f,UnityEngine.Screen.height-210,620,72);var oldColor=UnityEngine.GUI.color;
        try{UnityEngine.GUI.color=new UnityEngine.Color(.06f,.1f,.15f,.96f);UnityEngine.GUI.DrawTexture(rect,UnityEngine.Texture2D.whiteTexture);UnityEngine.GUI.color=UnityEngine.Color.white;UnityEngine.GUI.Label(rect,toast,toastStyle);}finally{UnityEngine.GUI.color=oldColor;}
    }
    static void Fail(Exception ex){lock(gate){error=ex.GetBaseException().Message;status="Stopped";busy=false;}Notice(error);MelonLogger.Warning("CableFlow: "+error);}
    static IEnumerable<int> RackServers(string rack,string action,int[]? expected=null,bool san=false)
    {
        var operation=Stopwatch.StartNew();
        NativeWorld.RequireWorld(true);oneAtATime=false;plan=null;planId="";result=null;
        NativeContext.RequireEmptyHands();
        // Disconnect always reads fresh endpoints. Connect previews may reuse
        // an unchanged capture, just like explicitly selected connections.
        var next=rackNative?.RackScope==rack?rackNative:null;
        // SAN cables are tracked in SanNetwork rather than NetworkMap.cableConnections,
        // so always perform a fast rack-scoped read for SAN actions.
        reusedCapture=!san&&action!="disconnect"&&next!=null&&next.CanReuse();
        if(next==null||!reusedCapture){next=new NativeWorld();status="Reading rack cabling…";foreach(var step in next.Capture(rack))yield return step;rackNative=next;}
        var savedRules=new Dictionary<string,SectionRule>(rules);var savedPresets=presets.ToArray();var order=bottomUp;
        var task=Task.Run(()=>
        {
            if(action=="disconnect")return (Wires:Array.Empty<WireRequest>(),CapacityNote:(string?)null);
            if(!san)return (Wires:ServerRack.Connect(next.World,rack,savedPresets,order),CapacityNote:(string?)null);
            var connections=SanRack.Connect(next.World,rack,savedPresets,allowEmpty:action=="toggle");
            return (connections.Wires,connections.CapacityNote);
        });
        oneAtATime=true;while(!task.IsCompleted)yield return 0;oneAtATime=false;
        var (requested,capacityNote)=task.GetAwaiter().GetResult();var remove=san?SanRack.Connections(next.World,rack):ServerRack.Connections(next.World,rack);var what=san?"SAN":"server";
        if(action=="disconnect"||action=="toggle"&&requested.Length==0&&remove.Length>0)
        {
            if(reusedCapture)
            {
                var previousHash=next.Hash;next=new NativeWorld();status=$"Checking {what} cables before removal…";
                foreach(var step in next.Capture(rack))yield return step;
                rackNative=next;if(previousHash!=next.Hash)throw new InvalidOperationException("The rack cabling changed. Review the removal again.");
                remove=san?SanRack.Connections(next.World,rack):ServerRack.Connections(next.World,rack);
            }
            if(expected!=null&&!expected.OrderBy(i=>i).SequenceEqual(remove.Select(w=>w.Id).OrderBy(i=>i)))throw new InvalidOperationException($"The rack's {what} cables changed. Review the removal again.");
            if(remove.Length==0)throw new InvalidOperationException($"No local {what} cables to disconnect.");
            var log=Path.Combine(folder,"wiring-"+Guid.NewGuid().ToString("N")+".jsonl");
            oneAtATime=true;foreach(var step in NativeServerRack.Disconnect(next,remove,s=>status=s,e=>File.AppendAllText(log,JsonSerializer.Serialize(new{at=DateTime.UtcNow,entry=e},Json)+Environment.NewLine),san))yield return step;oneAtATime=false;
            status=$"Disconnected {remove.Length} {what} cables. "+NativeContext.Persistence;Notice(status);
            rackNative=null;native=null;revision++;serverRackMilliseconds=operation.ElapsedMilliseconds;yield break;
        }
        if(requested.Length==0)throw new InvalidOperationException(san?"No missing SAN connections in this rack.":"No missing compatible server connections in this rack.");
        var building=Task.Run(()=>{var clock=Stopwatch.StartNew();var built=Planner.Build(next.World,savedRules,requested,savedPresets,()=>next.Graph(savedRules),next.Hash) with{RackScope=rack,CapacityNote=capacityNote};return(built,clock.ElapsedMilliseconds);});
        oneAtATime=true;status=$"Finding {what} cable routes…";while(!building.IsCompleted)yield return 0;oneAtATime=false;
        (plan,planMilliseconds)=building.GetAwaiter().GetResult();planId=Guid.NewGuid().ToString("N");expires=DateTime.UtcNow.AddSeconds(90);status=$"Review the {what} wiring plan.";
        if(action is "toggle" or "connect-now")
        {
            if(!plan.CanApply)throw new InvalidOperationException(string.Join(" ",plan.Errors));
            foreach(var step in Apply(planId))yield return step;
            var message=(san?"SAN cabling complete. ":"Server cabling complete. ")+NativeContext.Persistence;
            if(capacityNote!=null)message+=" "+capacityNote;
            Notice(message);
        }
        serverRackMilliseconds=operation.ElapsedMilliseconds;
    }
    static IEnumerable<int> Capture()
    {
        status="Reading placed equipment and physical cable holders…";error="";result=null;plan=null;planId="";rackNative=null;
        oneAtATime=false;
        var next=new NativeWorld();foreach(var step in next.Capture())yield return step;
        native=next;revision++;status=$"Captured {next.World.Devices.Length} devices and {next.World.Wires.Length} cables.";
    }
    static IEnumerable<int> Preview(string path,JsonElement body,WireRequest[]? recheck=null)
    {
        oneAtATime=false;plan=null;planId="";status="Reading the current wiring before planning…";
        var next=native;
        reusedCapture=next!=null&&next.CanReuse();
        if(!reusedCapture){next=new NativeWorld();foreach(var step in next.Capture())yield return step;native=next;revision++;}
        var captured=next!;
        var savedRules=new Dictionary<string,SectionRule>(rules);var savedPresets=presets.ToArray();var order=bottomUp;
        // Graph construction, path searches and hashing never call Unity, and
        // therefore run outside the game's main thread.
        var task=Task.Run(()=>
        {
            var requested=recheck??(path=="/api/template"?Planner.FromRack(captured.World,body.Deserialize<TemplateRequest>(Json)??throw new ArgumentException("Invalid rack template."),order):
                body.GetProperty("wires").Deserialize<WireRequest[]>(Json)??throw new ArgumentException("Invalid wiring request."));
            var clock=Stopwatch.StartNew();var built=Planner.Build(captured.World,savedRules,requested,savedPresets,()=>captured.Graph(savedRules),captured.Hash);return (built,clock.ElapsedMilliseconds);
        });
        oneAtATime=true;status="Finding permitted cable routes…";
        while(!task.IsCompleted)yield return 0;
        (plan,planMilliseconds)=task.GetAwaiter().GetResult();planId=Guid.NewGuid().ToString("N");expires=DateTime.UtcNow.AddSeconds(90);status="Review the wiring plan.";oneAtATime=false;
    }
    static IEnumerable<int> Apply(string id)
    {
        if(plan==null||id!=planId||DateTime.UtcNow>expires)throw new InvalidOperationException("Preview expired. Review a new plan.");
        var accepted=plan;planId="";NativeWorld.RequireWorld(true);
        oneAtATime=false;
        var validationClock=Stopwatch.StartNew();
        var next=new NativeWorld();foreach(var step in next.Capture(accepted.RackScope))yield return step;
        var savedRules=new Dictionary<string,SectionRule>(rules);
        var validation=Task.Run(()=>accepted.WorldHash==next.Hash&&accepted.RulesHash==Planner.RulesHash(savedRules));
        oneAtATime=true;while(!validation.IsCompleted)yield return 0;oneAtATime=false;
        if(!validation.GetAwaiter().GetResult())throw new InvalidOperationException("The wiring or overhead rules changed. Review a new plan.");
        validationMilliseconds=validationClock.ElapsedMilliseconds;
        if(!accepted.CanApply)throw new InvalidOperationException("Resolve all planning errors before applying.");
        if(accepted.RackScope==null)native=next;else rackNative=next;
        var run=Guid.NewGuid().ToString("N");var log=Path.Combine(folder,"wiring-"+run+".jsonl");
        void Journal(object entry)=>File.AppendAllText(log,JsonSerializer.Serialize(new{at=DateTime.UtcNow,entry},Json)+Environment.NewLine);
        var commitClock=Stopwatch.StartNew();
        oneAtATime=true;foreach(var step in NativeCommit.Run(next,accepted,s=>status=s,Journal))yield return step;oneAtATime=false;commitMilliseconds=commitClock.ElapsedMilliseconds;
        plan=null;result=new{completed=true};
        // Every cable was already confirmed natively. Do not hold the completed
        // operation open for another snapshot. The next command reads fresh
        // endpoints; only the visible workspace requests a map refresh.
        rackNative=null;
        native=null;revision++;
        status="Cabling complete. "+NativeContext.Persistence;
        if(accepted.CapacityNote!=null)status+=" "+accepted.CapacityNote;
    }
    static object State(string? knownRevision)
    {
        lock(gate)return new{status,error,busy,revision,routeSettings,ready=native!=null,world=knownRevision==revision.ToString()?null:native?.World,rules=new Dictionary<string,SectionRule>(rules),presets,bottomUp,plan,planId,expires,result,
            timings=new{captureMs=native?.CaptureMilliseconds,rackCaptureMs=rackNative?.CaptureMilliseconds,planMs=planMilliseconds,reusedCapture,serverRackMs=serverRackMilliseconds,validationMs=validationMilliseconds,commitMs=commitMilliseconds,lastWorkSliceMs,maxWorkSliceMs,frames},shortcuts=new{planner=hotkey.ToString(),serverRack=serverKey.ToString(),sanRack=sanSpec.Display,rackHintVisible=NativeRackHint.Visible,sanHintVisible=NativeRackHint.SanVisible},orphanedRules=native==null?Array.Empty<string>():rules.Keys.Where(k=>!native.RuleIds.Contains(k)).ToArray()};
    }
    // Work on captured data only. Editing a cable must not replace the reviewed
    // plan, refresh its expiry or enqueue work on the Unity thread.
    static async Task<object> PreviewRoute(JsonElement body)
    {
        var version=body.GetProperty("revision").GetInt32();
        var settings=body.GetProperty("routeSettings").GetInt32();
        var review=body.GetProperty("planId").GetString();
        var request=body.GetProperty("wire").Deserialize<WireRequest>(Json)??throw new ArgumentException("Choose a connection.");
        void CheckCurrent()
        {
            if(busy||native==null||version!=revision||settings!=routeSettings||review!=null&&review!=planId)
                throw new InvalidOperationException("The wiring changed. Reopen the route to use the latest capture.");
        }
        if(!await routeSlots.WaitAsync(1000))throw new InvalidOperationException("Route planner is busy. Try again.");
        try
        {
            NativeWorld snapshot;Dictionary<string,SectionRule> savedRules;CablePreset[] savedPresets;
            lock(gate)
            {
                CheckCurrent();
                snapshot=native!;
                savedRules=new(rules);savedPresets=presets.ToArray();
            }
            var preview=await Task.Run(()=>Planner.PreviewRoute(snapshot.World,savedRules,request,savedPresets,()=>snapshot.Graph(savedRules),snapshot.Hash));
            lock(gate)CheckCurrent();
            return preview;
        }
        finally{routeSlots.Release();}
    }
    static async Task Handle(HttpListenerContext ctx)
    {
        try
        {
            var req=ctx.Request;var res=ctx.Response;var urlPath=req.Url?.AbsolutePath??"";
            if(!urlPath.StartsWith("/cableflow/",StringComparison.Ordinal))throw new ArgumentException("Unknown CableFlow endpoint.");
            var path=urlPath.Substring("/cableflow".Length);
            res.Headers["Cache-Control"]="no-store";res.Headers["X-Content-Type-Options"]="nosniff";
            res.Headers["Content-Security-Policy"]="default-src 'self'; style-src 'self'; script-src 'self'; connect-src 'self'; img-src 'self' data:; frame-ancestors 'self'; base-uri 'none'; form-action 'self'";
            if(!LocalAccess.Allows(req.Headers["Host"],req.Headers["Origin"],req.Headers["Sec-Fetch-Site"],Port))
                throw new InvalidOperationException("Only the local CableFlow page may access this service.");
            if(path=="/api/session"&&req.HttpMethod=="GET"){await Reply(res,new{token=Token});return;}
            if(path=="/api/state"&&req.HttpMethod=="GET"){await Reply(res,State(req.QueryString["world"]));return;}
            if(path=="/api/template-peers"&&req.HttpMethod=="GET")
            {
                WorldInfo snapshot;
                lock(gate) snapshot=native?.World??throw new InvalidOperationException("Capture the game first.");
                await Reply(res,RackPairs.Suggest(snapshot,req.QueryString["source"]??"",req.QueryString["target"]??""));
                return;
            }
            if(path.StartsWith("/api/"))
            {
                if(req.HttpMethod!="POST"||req.Headers["X-CableFlow-Token"]!=Token)throw new InvalidOperationException("Session expired. Reload the local page.");
                if(req.ContentLength64 is <0 or >65536||!(req.ContentType??"").StartsWith("application/json",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("A bounded JSON request is required.");
                using var memory=new MemoryStream();var buffer=new byte[4096];int read;
                while((read=await req.InputStream.ReadAsync(buffer.AsMemory()))>0){if(memory.Length+read>65536)throw new ArgumentException("Request too large.");await memory.WriteAsync(buffer.AsMemory(0,read));}
                using var doc=JsonDocument.Parse(memory.ToArray());var body=doc.RootElement.Clone();
                if(path=="/api/route-preview"){await Reply(res,await PreviewRoute(body));return;}
                if(path=="/api/cancel"){cancelRequested=true;await Reply(res,new{accepted=true});return;}
                lock(gate)
                {
                    if(busy||!requests.IsEmpty)throw new InvalidOperationException("Wait for the current operation to finish.");
                    busy=true;error="";
                    requests.Enqueue(()=>
                    {
                        if(path=="/api/capture"){oneAtATime=false;work=Capture().GetEnumerator();return;}
                        if(path=="/api/cancel"){work?.Dispose();work=null;plan=null;planId="";status="Cancelled. Completed game operations remain.";busy=false;return;}
                        if(path=="/api/preset-save"||path=="/api/preset-delete")
                        {
                            var next=path=="/api/preset-save"?PresetCatalog.Save(presets,body.Deserialize<CablePreset>(Json)??throw new ArgumentException("Invalid preset.")):
                                presets.Where(p=>p.Id!=(body.GetProperty("id").GetString()??throw new ArgumentException("Preset ID required."))).ToArray();
                            var temporary=Path.Combine(folder,"cable-presets.json.tmp");File.WriteAllText(temporary,JsonSerializer.Serialize(next,Json));File.Move(temporary,Path.Combine(folder,"cable-presets.json"),true);
                            presets=next;routeSettings++;status="Cable presets saved.";busy=false;return;
                        }
                        if(path=="/api/server-order")
                        {
                            var next=body.GetProperty("bottomUp").GetBoolean();
                            var temporary=Path.Combine(folder,"server-order.txt.tmp");File.WriteAllText(temporary,next?"BottomUp":"TopDown");File.Move(temporary,Path.Combine(folder,"server-order.txt"),true);
                            bottomUp=next;plan=null;planId="";status=next?"Servers are wired bottom to top.":"Servers are wired top to bottom.";busy=false;return;
                        }
                        if(path=="/api/rack-servers")
                        {
                            var action=body.GetProperty("action").GetString()??"";
                            if(action!="connect"&&action!="disconnect")throw new ArgumentException("Choose connect or disconnect.");
                            var expected=action=="disconnect"?body.GetProperty("cables").Deserialize<int[]>(Json):null;
                            if(action=="disconnect"&&expected==null)throw new ArgumentException("Review the server cables first.");
                            var san=body.TryGetProperty("scope",out var scope)&&scope.GetString()=="san";
                            if(san&&action!="disconnect")throw new ArgumentException("Use SAN wiring to connect SAN cables.");
                            work=RackServers(body.GetProperty("rack").GetString()??"",action,expected,san).GetEnumerator();return;
                        }
                        if(path=="/api/plan-remove")
                        {
                            if(plan==null||body.GetProperty("planId").GetString()!=planId||DateTime.UtcNow>expires)throw new ArgumentException("The reviewed plan changed or expired.");
                            plan=plan.Remove(body.GetProperty("index").GetInt32());planId=Guid.NewGuid().ToString("N");busy=false;status="Connection removed from the plan.";return;
                        }
                        if(path=="/api/rule")
                        {
                            if(native==null)throw new InvalidOperationException("Capture the game first.");
                            var key=body.GetProperty("id").GetString()??"";
                            WireRequest[]? recheck=null;
                            if(body.TryGetProperty("routeSettings",out var settings))
                            {
                                var review=body.GetProperty("planId").GetString();
                                if(settings.GetInt32()!=routeSettings||body.GetProperty("revision").GetInt32()!=revision||
                                    !rules.ContainsKey(key)||review!=null&&(review!=planId||plan?.Requests==null||plan.RackScope!=null))
                                    throw new InvalidOperationException("The wiring changed. Reopen the rule from the latest preview.");
                                if(review!=null)recheck=plan!.Requests;
                            }
                            if(!native.RuleIds.Contains(key))throw new ArgumentException("Unknown overhead section, lane, hook or crossing.");
                            var lane=key.StartsWith("lane:",StringComparison.Ordinal);
                            var hook=key.StartsWith("holder:",StringComparison.Ordinal);
                            var crossing=key.StartsWith("crossing:",StringComparison.Ordinal);
                            var inherit=(lane||hook||crossing)&&body.TryGetProperty("inherit",out var inherited)&&inherited.GetBoolean();
                            var rule=inherit?null:body.GetProperty("rule").Deserialize<SectionRule>(Json)??throw new ArgumentException("Invalid overhead rule.");
                            if(rule!=null&&(!Enum.IsDefined(typeof(CableRole),rule.Role)||rule.Media==null||rule.Media.Length>Enum.GetValues<Medium>().Length||rule.Media.Any(m=>!Enum.IsDefined(typeof(Medium),m))))throw new ArgumentException("Invalid medium.");
                            var nextRules=new Dictionary<string,SectionRule>(rules);
                            if(inherit)nextRules.Remove(key);else nextRules[key]=rule!;
                            // Persist atomically before accepting the in-memory
                            // edit, retaining the previous file on write failure.
                            var temporary=Path.Combine(folder,"overhead-rules.json.tmp");
                            File.WriteAllText(temporary,JsonSerializer.Serialize(nextRules,Json));File.Move(temporary,Path.Combine(folder,"overhead-rules.json"),true);
                            if(inherit)rules.Remove(key);else rules[key]=rule!;
                            routeSettings++;
                            if(recheck!=null)
                            {
                                // Rebuild every original request, including rejected rows.
                                // The previous review is never valid for the changed rules.
                                plan=null;planId="";work=Preview("/api/preview",body,recheck).GetEnumerator();return;
                            }
                            plan=null;planId="";status=inherit?"Rule removed.":crossing?"Crossing rule saved.":hook?"Hook rule saved.":lane?"Overhead lane rule saved.":"Overhead rule saved.";busy=false;return;
                        }
                        if(path=="/api/san-rack"){work=RackServers(body.GetProperty("rack").GetString()??"","connect",san:true).GetEnumerator();return;}
                        if(path=="/api/preview"||path=="/api/template")
                        {
                            work=Preview(path,body).GetEnumerator();return;
                        }
                        if(path=="/api/apply"){work=Apply(body.GetProperty("planId").GetString()??"").GetEnumerator();return;}
                        throw new ArgumentException("Unknown operation.");
                    });
                }
                await Reply(res,new{accepted=true});return;
            }
            if(req.HttpMethod!="GET")throw new ArgumentException("GET required.");
            var asset=LocalAccess.WebAsset(path);
            if(asset==null){res.StatusCode=404;return;}
            var localAsset=LocalAccess.LocalWebFile(folder,path);
            using var stream=localAsset!=null?File.OpenRead(localAsset):typeof(WiringService).Assembly.GetManifestResourceStream("CableFlow.Web."+asset);
            if(stream==null){res.StatusCode=404;return;}
            res.ContentType=asset.EndsWith(".js")?"text/javascript; charset=utf-8":asset.EndsWith(".css")?"text/css; charset=utf-8":"text/html; charset=utf-8";await stream.CopyToAsync(res.OutputStream);
        }
        catch(Exception ex){try{ctx.Response.StatusCode=409;await Reply(ctx.Response,new{error=ex.GetBaseException().Message});}catch { }}
    }
    static async Task Reply(HttpListenerResponse response,object value){var bytes=JsonSerializer.SerializeToUtf8Bytes(value,Json);response.ContentType="application/json; charset=utf-8";response.ContentLength64=bytes.Length;await response.OutputStream.WriteAsync(bytes.AsMemory());}
}
