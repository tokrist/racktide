using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

if(args.Length<3)throw new ArgumentException("Usage: WorkshopPublisher check|publish|update GAME_ROOT REPO_ROOT [MOD [CONTENT CHANGE_NOTE]]");
var command=args[0];var game=Path.GetFullPath(args[1]);var root=Path.GetFullPath(args[2]);
var library=NativeLibrary.Load(Path.Combine(game,"Data Center_Data/Plugins/x86_64/steam_api64.dll"));
NativeLibrary.SetDllImportResolver(typeof(Steam).Assembly,(name,_,_)=>name=="steam_api64"?library:0);
Environment.SetEnvironmentVariable("SteamAppId","4170200");Environment.SetEnvironmentVariable("SteamGameId","4170200");
var steamError=Marshal.AllocHGlobal(1024);
try { Marshal.WriteByte(steamError,0);if(Steam.Init(steamError)!=0)throw new InvalidOperationException("Steam initialization failed: "+Marshal.PtrToStringUTF8(steamError)); }
finally { Marshal.FreeHGlobal(steamError); }
try {
 nint Interface(params string[] versions){foreach(var version in versions)if(NativeLibrary.TryGetExport(library,"SteamAPI_"+version,out var pointer)){var value=Marshal.GetDelegateForFunctionPointer<GetInterface>(pointer)();if(value!=0)return value;}throw new InvalidOperationException("Required Steam interface is unavailable.");}
 var ugc=Interface("SteamUGC_v021","SteamUGC_v020","SteamUGC_v019");var utils=Interface("SteamUtils_v010");
 if(Steam.GetAppID(utils)!=4170200)throw new InvalidOperationException("Steam app identity does not match Data Center.");
 Console.WriteLine("Connected to the existing Steam client for Data Center (4170200).");
 if(command=="check")return;
 if(!((command=="publish"&&args.Length==4)||(command=="update"&&args.Length==6)))throw new ArgumentException("Choose publish MOD, or update MOD CONTENT CHANGE_NOTE.");
 var catalogPath=Path.Combine(root,"mods.json");var catalog=JsonNode.Parse(File.ReadAllText(catalogPath))!;
 var mod=catalog["mods"]!.AsArray().Single(m=>m!["id"]!.GetValue<string>()==args[3])!;
 var id=ulong.Parse(mod["workshopId"]!.GetValue<string>());var version=mod["version"]!.GetValue<string>();var name=mod["name"]!.GetValue<string>();
 if(command=="update"&&id==0)throw new InvalidOperationException("Automatic updates require an existing Workshop ID; they never create items.");
 var content=command=="update"?Path.GetFullPath(args[4]):Path.Combine(root,"artifacts/packages",args[3],version);var preview=Path.Combine(content,"preview.png");
 if(!File.Exists(Path.Combine(content,"manifest.json"))||!Directory.Exists(Path.Combine(content,"Mods")))throw new InvalidOperationException("Build and review the explicit package before publishing.");
 var package=JsonNode.Parse(File.ReadAllText(Path.Combine(content,"manifest.json")))!;
 if(package["name"]!.GetValue<string>()!=name||!Version.TryParse(package["version"]!.GetValue<string>(),out _))throw new InvalidOperationException("Package identity does not match the selected mod.");
 if(command=="publish"&&package["version"]!.GetValue<string>()!=version)throw new InvalidOperationException("Package version does not match the local catalog.");
 if(command=="update")version=package["version"]!.GetValue<string>();
 foreach(var file in package["files"]!.AsArray()){
  var source=Path.GetFullPath(Path.Combine(content,file!["path"]!.GetValue<string>()));
  if(!source.StartsWith(Path.GetFullPath(content)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Package path escaped content folder.");
  using var stream=File.OpenRead(source);if(Convert.ToHexString(SHA256.HashData(stream))!=file["sha256"]!.GetValue<string>())throw new InvalidOperationException("Package checksum mismatch: "+file["path"]);
 }
 if(new FileInfo(preview).Length>=1024*1024)throw new InvalidOperationException("Workshop preview must be smaller than one MiB.");
 var description=File.ReadAllText(Path.Combine(root,"docs/workshop",args[3]+".txt"));
 bool legal=false;
 if(id==0){var created=Wait<CreateResult>(Steam.CreateItem(ugc,4170200,0),3403,utils);Success(created.Result,"CreateItem");id=created.Id;legal=created.Legal!=0;mod["workshopId"]=id.ToString();File.WriteAllText(catalogPath,catalog.ToJsonString(new JsonSerializerOptions{WriteIndented=true})+Environment.NewLine);Console.WriteLine($"Created {name}: {id}. Saved ID before upload.");}
 var handle=Steam.StartItemUpdate(ugc,4170200,id);if(handle==ulong.MaxValue||handle==0)throw new InvalidOperationException("Invalid Steam update handle.");
 if(command=="publish"){Check(Steam.SetItemTitle(ugc,handle,name),"title");Check(Steam.SetItemDescription(ugc,handle,description),"description");Check(Steam.SetItemVisibility(ugc,handle,0),"visibility");}
 Check(Steam.SetItemUpdateLanguage(ugc,handle,"english"),"language");Check(Steam.SetItemContent(ugc,handle,content),"content");Check(Steam.SetItemPreview(ugc,handle,preview),"preview");
 var submitted=Wait<SubmitResult>(Steam.SubmitItemUpdate(ugc,handle,command=="update"?args[5]:$"{name} {version}; source, support and changelog on GitHub."),3404,utils);
 Success(submitted.Result,"SubmitItemUpdate");legal|=submitted.Legal!=0;
 if(command=="publish"&&mod["requiredWorkshopIds"] is JsonArray dependencies)foreach(var dependency in dependencies){var result=Wait<DependencyResult>(Steam.AddDependency(ugc,id,ulong.Parse(dependency!.GetValue<string>())),3412,utils);Success(result.Result,"AddDependency");}
 Console.WriteLine(JsonSerializer.Serialize(new{mod=args[3],id,url="https://steamcommunity.com/sharedfiles/filedetails/?id="+id,uploaded=true,needsLegalAgreement=legal}));
 if(legal){Console.WriteLine("Steam requires the account owner to accept the Workshop agreement manually. This tool does not accept agreements.");Environment.ExitCode=3;}
}finally{Steam.Shutdown();}

static void Check(bool success,string field){if(!success)throw new InvalidOperationException("Steam rejected item "+field);}
static void Success(int result,string operation){if(result!=1)throw new InvalidOperationException($"{operation} failed with Steam EResult {result}. Do not recreate the item; inspect its saved ID first.");}
static T Wait<T>(ulong call,int callback,nint utils)where T:struct{
 if(call==0)throw new InvalidOperationException("Steam returned an invalid asynchronous call.");var deadline=DateTime.UtcNow.AddMinutes(3);var next=DateTime.UtcNow.AddSeconds(10);
 while(!Steam.IsAPICallCompleted(utils,call,out var failed)){if(DateTime.UtcNow>deadline)throw new TimeoutException("Steam operation is still pending. Inspect the saved item ID before retrying.");Steam.RunCallbacks();Thread.Sleep(100);if(DateTime.UtcNow>next){Console.WriteLine("Waiting for Steam upload/result...");next=DateTime.UtcNow.AddSeconds(10);}}
 var memory=Marshal.AllocHGlobal(Marshal.SizeOf<T>());try{if(!Steam.GetAPICallResult(utils,call,memory,Marshal.SizeOf<T>(),callback,out var failed)||failed)throw new InvalidOperationException("Steam asynchronous call failed.");return Marshal.PtrToStructure<T>(memory);}finally{Marshal.FreeHGlobal(memory);}
}
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate nint GetInterface();
[StructLayout(LayoutKind.Explicit,Size=24)]struct CreateResult{[FieldOffset(0)]public int Result;[FieldOffset(8)]public ulong Id;[FieldOffset(16)]public byte Legal;}
[StructLayout(LayoutKind.Explicit,Size=16)]struct SubmitResult{[FieldOffset(0)]public int Result;[FieldOffset(4)]public byte Legal;[FieldOffset(8)]public ulong Id;}
[StructLayout(LayoutKind.Explicit,Size=24)]struct DependencyResult{[FieldOffset(0)]public int Result;[FieldOffset(8)]public ulong Id;[FieldOffset(16)]public ulong Child;}
static class Steam {
 const string Dll="steam_api64";
 [DllImport(Dll,EntryPoint="SteamAPI_InitFlat",CallingConvention=CallingConvention.Cdecl)]public static extern int Init(nint error);
 [DllImport(Dll,EntryPoint="SteamAPI_Shutdown",CallingConvention=CallingConvention.Cdecl)]public static extern void Shutdown();
 [DllImport(Dll,EntryPoint="SteamAPI_RunCallbacks",CallingConvention=CallingConvention.Cdecl)]public static extern void RunCallbacks();
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUtils_GetAppID",CallingConvention=CallingConvention.Cdecl)]public static extern uint GetAppID(nint self);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUtils_IsAPICallCompleted",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool IsAPICallCompleted(nint self,ulong call,[MarshalAs(UnmanagedType.I1)]out bool failed);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUtils_GetAPICallResult",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool GetAPICallResult(nint self,ulong call,nint result,int size,int callback,[MarshalAs(UnmanagedType.I1)]out bool failed);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_CreateItem",CallingConvention=CallingConvention.Cdecl)]public static extern ulong CreateItem(nint self,uint app,int type);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_StartItemUpdate",CallingConvention=CallingConvention.Cdecl)]public static extern ulong StartItemUpdate(nint self,uint app,ulong id);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetItemTitle",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetItemTitle(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string title);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetItemDescription",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetItemDescription(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string description);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetItemUpdateLanguage",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetItemUpdateLanguage(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string language);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetItemVisibility",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetItemVisibility(nint self,ulong update,int visibility);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetItemContent",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetItemContent(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string folder);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetItemPreview",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetItemPreview(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string preview);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SubmitItemUpdate",CallingConvention=CallingConvention.Cdecl)]public static extern ulong SubmitItemUpdate(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string changeNote);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_AddDependency",CallingConvention=CallingConvention.Cdecl)]public static extern ulong AddDependency(nint self,ulong parent,ulong child);
}
