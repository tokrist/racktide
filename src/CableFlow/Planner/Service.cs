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
    static long nextTopologyCheck;
    static Key hotkey=Key.F9;
    static object? result;
    public static void Initialize()
    {
        folder=Path.Combine(MelonEnvironment.UserDataDirectory,"RackTide","CableFlow");Directory.CreateDirectory(folder);
        var key=MelonPreferences.CreateCategory("RackTide.CableFlow").CreateEntry("PlannerKey","F9","Open the CableFlow wiring planner");
        if(Enum.TryParse<Key>(key.Value,true,out var parsed)&&parsed!=Key.None)hotkey=parsed;
        var settings=Path.Combine(folder,"overhead-rules.json");
        if(File.Exists(settings))
        {
            try{var saved=JsonSerializer.Deserialize<Dictionary<string,SectionRule>>(File.ReadAllText(settings),Json);if(saved!=null)foreach(var p in saved)rules[p.Key]=p.Value;}
            catch(Exception ex){MelonLogger.Warning("CableFlow overhead rules were not loaded: "+ex.Message);}
        }
        var presetFile=Path.Combine(folder,"cable-presets.json");
        if(File.Exists(presetFile))
        {
            try{var saved=JsonSerializer.Deserialize<CablePreset[]>(File.ReadAllText(presetFile),Json)??throw new ArgumentException("Invalid preset file.");var valid=Array.Empty<CablePreset>();foreach(var item in saved)valid=PresetCatalog.Save(valid,item);presets=valid;}
            catch(Exception ex){MelonLogger.Warning("CableFlow presets were not loaded: "+ex.Message);}
        }
        try
        {
            RackPilot.CablingModule.Register(Handle);
            MelonLogger.Msg($"CableFlow is available in Console > Cabling ({hotkey}). Capture and preview do not alter game cabling.");
        }catch(Exception ex){MelonLogger.Error("CableFlow planner startup: "+ex.Message);}
    }
    public static void Stop(){RackPilot.CablingModule.Unregister(Handle);work?.Dispose();work=null;}
    public static void Reset(){lock(gate){work?.Dispose();work=null;native=null;plan=null;planId="";busy=false;result=null;revision++;while(requests.TryDequeue(out _)){}status="Scene changed. Capture the loaded game.";}}
    public static void Tick()
    {
        if(Keyboard.current?[hotkey].wasPressedThisFrame==true)RackPilot.CablingModule.Open();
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
        }
    }
    static void Fail(Exception ex){lock(gate){error=ex.GetBaseException().Message;status="Stopped";busy=false;}MelonLogger.Warning("CableFlow: "+error);}
    static IEnumerable<int> Capture()
    {
        status="Reading placed equipment and physical cable holders…";error="";result=null;plan=null;planId="";
        oneAtATime=false;
        var next=new NativeWorld();foreach(var step in next.Capture())yield return step;
        native=next;revision++;status=$"Captured {next.World.Devices.Length} devices and {next.World.Wires.Length} cables.";
    }
    static IEnumerable<int> Preview(string path,JsonElement body)
    {
        oneAtATime=false;plan=null;planId="";status="Reading the current wiring before planning…";
        var next=new NativeWorld();foreach(var step in next.Capture())yield return step;native=next;revision++;
        var savedRules=new Dictionary<string,SectionRule>(rules);var savedPresets=presets.ToArray();
        // Graph construction, path searches and hashing never call Unity, and
        // therefore run outside the game's main thread.
        var task=Task.Run(()=>
        {
            var requested=path=="/api/template"?Planner.FromRack(next.World,body.Deserialize<TemplateRequest>(Json)??throw new ArgumentException("Invalid rack template.")):
                body.GetProperty("wires").Deserialize<WireRequest[]>(Json)??throw new ArgumentException("Invalid wiring request.");
            return Planner.Build(next.World,savedRules,requested,savedPresets);
        });
        oneAtATime=true;status="Finding permitted cable routes…";
        while(!task.IsCompleted)yield return 0;
        plan=task.GetAwaiter().GetResult();planId=Guid.NewGuid().ToString("N");expires=DateTime.UtcNow.AddSeconds(90);status="Review the wiring plan.";oneAtATime=false;
    }
    static IEnumerable<int> Apply(string id)
    {
        if(plan==null||id!=planId||DateTime.UtcNow>expires)throw new InvalidOperationException("Preview expired. Review a new plan.");
        var accepted=plan;planId="";NativeWorld.RequireWorld(true);
        oneAtATime=false;
        var next=new NativeWorld();foreach(var step in next.Capture())yield return step;
        var savedRules=new Dictionary<string,SectionRule>(rules);
        var validation=Task.Run(()=>accepted.WorldHash==next.World.Fingerprint()&&accepted.RulesHash==Planner.RulesHash(savedRules));
        oneAtATime=true;while(!validation.IsCompleted)yield return 0;oneAtATime=false;
        if(!validation.GetAwaiter().GetResult())throw new InvalidOperationException("The wiring or overhead rules changed. Review a new plan.");
        if(!accepted.CanApply)throw new InvalidOperationException("Resolve all planning errors before applying.");
        native=next;
        var run=Guid.NewGuid().ToString("N");var log=Path.Combine(folder,"wiring-"+run+".jsonl");
        void Journal(object entry)=>File.AppendAllText(log,JsonSerializer.Serialize(new{at=DateTime.UtcNow,entry},Json)+Environment.NewLine);
        oneAtATime=true;foreach(var step in NativeCommit.Run(next,accepted,s=>status=s,Journal))yield return step;oneAtATime=false;
        status="Cabling complete. Save in the game to persist it.";plan=null;result=new{completed=true};
        // Refresh values only after the requested work completes.
        next=new NativeWorld();foreach(var step in next.Capture())yield return step;native=next;revision++;
    }
    static object State(string? knownRevision)
    {
        lock(gate)return new{status,error,busy,revision,ready=native!=null,world=knownRevision==revision.ToString()?null:native?.World,rules=new Dictionary<string,SectionRule>(rules),presets,plan,planId,expires,result,
            orphanedRules=rules.Keys.Where(k=>native!=null&&!native.World.Sections.Any(s=>s.Id==k)&&!(native.World.Lanes?.Any(l=>l.Id==k)??false)).ToArray()};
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
            if(path.StartsWith("/api/"))
            {
                if(req.HttpMethod!="POST"||req.Headers["X-CableFlow-Token"]!=Token)throw new InvalidOperationException("Session expired. Reload the local page.");
                if(req.ContentLength64 is <0 or >65536||!(req.ContentType??"").StartsWith("application/json",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("A bounded JSON request is required.");
                using var memory=new MemoryStream();var buffer=new byte[4096];int read;
                while((read=await req.InputStream.ReadAsync(buffer.AsMemory()))>0){if(memory.Length+read>65536)throw new ArgumentException("Request too large.");await memory.WriteAsync(buffer.AsMemory(0,read));}
                using var doc=JsonDocument.Parse(memory.ToArray());var body=doc.RootElement.Clone();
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
                            presets=next;status="Cable presets saved.";busy=false;return;
                        }
                        if(native==null)throw new InvalidOperationException("Capture the game first.");
                        if(path=="/api/rule")
                        {
                            var key=body.GetProperty("id").GetString()??"";
                            var lane=native.World.Lanes?.Any(l=>l.Id==key)??false;
                            if(!lane&&!native.World.Sections.Any(s=>s.Id==key&&s.Overhead))throw new ArgumentException("Unknown overhead section or lane.");
                            var inherit=lane&&body.TryGetProperty("inherit",out var inherited)&&inherited.GetBoolean();
                            var rule=inherit?null:body.GetProperty("rule").Deserialize<SectionRule>(Json)??throw new ArgumentException("Invalid overhead rule.");
                            if(rule!=null&&(!Enum.IsDefined(typeof(CableRole),rule.Role)||rule.Media==null||rule.Media.Length>3||rule.Media.Any(m=>!Enum.IsDefined(typeof(Medium),m))))throw new ArgumentException("Invalid medium.");
                            var nextRules=new Dictionary<string,SectionRule>(rules);
                            if(inherit)nextRules.Remove(key);else nextRules[key]=rule!;
                            // Persist atomically before accepting the in-memory
                            // edit, retaining the previous file on write failure.
                            var temporary=Path.Combine(folder,"overhead-rules.json.tmp");
                            File.WriteAllText(temporary,JsonSerializer.Serialize(nextRules,Json));File.Move(temporary,Path.Combine(folder,"overhead-rules.json"),true);
                            if(inherit)rules.Remove(key);else rules[key]=rule!;
                            plan=null;planId="";status=lane?"Overhead lane rule saved.":"Overhead rule saved.";busy=false;return;
                        }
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
            var asset=path switch{"/" or "/index.html"=>"index.html","/app.js"=>"app.js","/route-editor.js"=>"route-editor.js","/map-view.js"=>"map-view.js","/workspace.js"=>"workspace.js","/overhead-map.js"=>"overhead-map.js","/style.css"=>"style.css",_=>""};
            using var stream=typeof(WiringService).Assembly.GetManifestResourceStream("CableFlow.Web."+asset);
            if(stream==null){res.StatusCode=404;return;}
            res.ContentType=asset.EndsWith(".js")?"text/javascript; charset=utf-8":asset.EndsWith(".css")?"text/css; charset=utf-8":"text/html; charset=utf-8";await stream.CopyToAsync(res.OutputStream);
        }
        catch(Exception ex){try{ctx.Response.StatusCode=409;await Reply(ctx.Response,new{error=ex.GetBaseException().Message});}catch { }}
    }
    static async Task Reply(HttpListenerResponse response,object value){var bytes=JsonSerializer.SerializeToUtf8Bytes(value,Json);response.ContentType="application/json; charset=utf-8";response.ContentLength64=bytes.Length;await response.OutputStream.WriteAsync(bytes.AsMemory());}
}
