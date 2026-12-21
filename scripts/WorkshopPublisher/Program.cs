using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
using RackTide.Workshop;

if(args.Length<3)throw new ArgumentException("Usage: WorkshopPublisher check|publish|update|gallery|previews|dependencies GAME_ROOT REPO_ROOT [MOD [CONTENT CHANGE_NOTE]]");
var command=args[0];var game=Path.GetFullPath(args[1]);var root=Path.GetFullPath(args[2]);
var library=NativeLibrary.Load(Path.Combine(game,"Data Center_Data/Plugins/x86_64/steam_api64.dll"));
NativeLibrary.SetDllImportResolver(typeof(Steam).Assembly,(name,_,_)=>name=="steam_api64"?library:0);
Environment.SetEnvironmentVariable("SteamAppId","4170200");Environment.SetEnvironmentVariable("SteamGameId","4170200");
var steamError=Marshal.AllocHGlobal(1024);
try { Marshal.WriteByte(steamError,0);if(Steam.Init(steamError)!=0)throw new InvalidOperationException("Steam initialization failed: "+Marshal.PtrToStringUTF8(steamError)); }
finally { Marshal.FreeHGlobal(steamError); }
try {
 nint Interface(params string[] versions){foreach(var version in versions)if(NativeLibrary.TryGetExport(library,"SteamAPI_"+version,out var pointer)){var value=Marshal.GetDelegateForFunctionPointer<GetInterface>(pointer)();if(value!=0)return value;}throw new InvalidOperationException("Required Steam interface is unavailable.");}
 var ugc=Interface("SteamUGC_v021","SteamUGC_v020","SteamUGC_v019");var utils=Interface("SteamUtils_v010");var user=Interface("SteamUser_v023","SteamUser_v022","SteamUser_v021");
 if(Steam.GetAppID(utils)!=4170200)throw new InvalidOperationException("Steam app identity does not match Data Center.");
 var loginDeadline=DateTime.UtcNow.AddSeconds(20);
 while(!Steam.BLoggedOn(user)&&DateTime.UtcNow<loginDeadline){Steam.RunCallbacks();Thread.Sleep(100);}
 var loggedOn=Steam.BLoggedOn(user);
 Console.WriteLine(JsonSerializer.Serialize(new{appId=4170200,loggedOn}));
 if(command=="check")return;
 if(!loggedOn)throw new InvalidOperationException("The desktop Steam client is not logged on. No Workshop changes were attempted.");
 var catalogPath=Path.Combine(root,"mods.json");var catalog=JsonNode.Parse(File.ReadAllText(catalogPath))!;
 if(command=="previews"&&args.Length==3){
  foreach(var entry in catalog["mods"]!.AsArray()){
   var item=ulong.Parse(entry!["workshopId"]!.GetValue<string>());
   if(item==0)throw new InvalidOperationException("Preview inspection requires an existing Workshop item.");
   ReadPreviews(ugc,utils,item,report:true);
  }
  return;
 }
 if(!((command is "publish" or "gallery" or "dependencies"&&args.Length==4)||(command=="update"&&args.Length==6)))throw new ArgumentException("Choose publish MOD, gallery MOD, dependencies MOD, or update MOD CONTENT CHANGE_NOTE.");
 var mod=catalog["mods"]!.AsArray().Single(m=>m!["id"]!.GetValue<string>()==args[3])!;
 var id=ulong.Parse(mod["workshopId"]!.GetValue<string>());var version=mod["version"]!.GetValue<string>();var name=mod["name"]!.GetValue<string>();
 if(command=="dependencies"){
  if(id==0)throw new InvalidOperationException("Dependency reconciliation requires an existing Workshop item.");
  EnsureDependencies(ugc,utils,id,mod);
  Console.WriteLine(JsonSerializer.Serialize(new{mod=args[3],id,dependenciesVerified=true,contentUploaded=false}));return;
 }
 if(command=="gallery"){
  if(id==0)throw new InvalidOperationException("Gallery upload requires an existing Workshop item.");
  var galleries=JsonNode.Parse(File.ReadAllText(Path.Combine(root,"assets/screenshots/gallery.json")))!["mods"]!.AsArray();
  var gallery=galleries.Single(g=>g!["id"]!.GetValue<string>()==args[3])!;
  var packaged=gallery["files"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
  var images=(gallery["galleryFiles"]??gallery["files"])!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
  var retired=gallery["retiredGalleryFiles"]?.AsArray().Select(n=>n!.GetValue<string>()).ToArray()??Array.Empty<string>();
  if(images.Length==0||images.Any(n=>!packaged.Contains(n))||retired.Any(n=>!packaged.Contains(n)||images.Contains(n)))throw new InvalidOperationException("Gallery selection must use cataloged, non-retired files.");
  foreach(var image in images){
   if(!System.Text.RegularExpressions.Regex.IsMatch(image,@"^[0-9]{2}-[a-z0-9-]+\.jpg$"))throw new InvalidOperationException("Invalid gallery filename.");
   var file=Path.Combine(root,"assets/screenshots",args[3],image);var info=new FileInfo(file);
   if(!info.Exists||info.Length<3||info.Length>=1024*1024)throw new InvalidOperationException("Gallery JPEG is missing or oversized.");
   using var stream=File.OpenRead(file);if(stream.ReadByte()!=255||stream.ReadByte()!=216||stream.ReadByte()!=255)throw new InvalidOperationException("Gallery image is not a JPEG.");
  }
  if(images.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=images.Length)throw new InvalidOperationException("Duplicate gallery filename.");
  var existing=ReadPreviews(ugc,utils,id);
  var removals=retired.Where(existing.ContainsKey).Select(n=>existing[n]).Distinct().OrderByDescending(i=>i).ToArray();
  if(removals.Length>0){
   var cleanup=Steam.StartItemUpdate(ugc,4170200,id);if(cleanup==0||cleanup==ulong.MaxValue)throw new InvalidOperationException("Invalid gallery cleanup handle.");
   foreach(var index in removals)Check(Steam.RemoveItemPreview(ugc,cleanup,index),"retired preview removal");
   var cleaned=Wait<SubmitResult>(Steam.SubmitItemUpdate(ugc,cleanup,"Replace outdated CableFlow screenshots."),3404,utils);
   Success(cleaned.Result,"Retire gallery images");
   if(cleaned.Legal!=0)throw new InvalidOperationException("Workshop agreement requires owner review.");
   // Removing previews changes their indices. Re-query before updating files.
   existing=ReadPreviews(ugc,utils,id);
   if(retired.Any(existing.ContainsKey))throw new InvalidOperationException("Retired previews remain; inspect the item before retrying.");
  }
  var update=Steam.StartItemUpdate(ugc,4170200,id);if(update==0||update==ulong.MaxValue)throw new InvalidOperationException("Invalid gallery update handle.");
  foreach(var image in images){
   var file=Path.GetFullPath(Path.Combine(root,"assets/screenshots",args[3],image));
   if(existing.TryGetValue(image,out var index))Check(Steam.UpdateItemPreviewFile(ugc,update,index,file),"gallery replacement");
   else Check(Steam.AddItemPreviewFile(ugc,update,file,0),"gallery addition");
  }
  var result=Wait<SubmitResult>(Steam.SubmitItemUpdate(ugc,update,"Update planner screenshots."),3404,utils);
  Success(result.Result,"Submit gallery");
  if(result.Legal!=0)throw new InvalidOperationException("Workshop agreement requires owner review; inspect the item before retrying.");
  var verified=ReadPreviews(ugc,utils,id);
  if(images.Any(image=>!verified.ContainsKey(image)))throw new InvalidOperationException("Gallery submission succeeded but verification is incomplete. Inspect the existing item; do not recreate it.");
  Console.WriteLine(JsonSerializer.Serialize(new{mod=args[3],id,galleryUploaded=true,verifiedImages=images.Length,retiredImages=removals.Length}));return;
 }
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
 if(command=="publish")EnsureDependencies(ugc,utils,id,mod);
 Console.WriteLine(JsonSerializer.Serialize(new{mod=args[3],id,url="https://steamcommunity.com/sharedfiles/filedetails/?id="+id,uploaded=true,needsLegalAgreement=legal}));
 if(legal){Console.WriteLine("Steam requires the account owner to accept the Workshop agreement manually. This tool does not accept agreements.");Environment.ExitCode=3;}
}finally{Steam.Shutdown();}

static void Check(bool success,string field){if(!success)throw new InvalidOperationException("Steam rejected item "+field);}
static void EnsureDependencies(nint ugc,nint utils,ulong parent,JsonNode mod){
 if(mod["requiredWorkshopIds"] is not JsonArray dependencies)return;
 foreach(var dependency in dependencies){
  var child=ulong.Parse(dependency!.GetValue<string>());
  var outcome=DependencyPublisher.Ensure(parent,child,
   (p,c)=>HasDependency(ugc,utils,p,c),
   (p,c)=>{var result=Wait<DependencyResult>(Steam.AddDependency(ugc,p,c),3412,utils);return new(result.Result,result.Id,result.Child);});
  Console.WriteLine(JsonSerializer.Serialize(new{parent,child,dependency=outcome.ToString(),verified=true}));
 }
}
static bool HasDependency(nint ugc,nint utils,ulong parent,ulong child){
 var query=Steam.CreateQueryUGCDetailsRequest(ugc,new[]{parent},1);if(query==0||query==ulong.MaxValue)throw new InvalidOperationException("Invalid dependency query handle.");
 try{
  Check(Steam.SetReturnChildren(ugc,query,true),"dependency query");
  Check(Steam.SetAllowCachedResponse(ugc,query,0),"fresh dependency query");
  var response=Wait<QueryResult>(Steam.SendQueryUGCRequest(ugc,query),3401,utils);Success(response.Result,"Query dependency");
  if(response.Handle!=query||response.Returned!=1)throw new InvalidOperationException("The requested Workshop item was not returned by the dependency query.");
  // Only membership is needed. A zero-initialized, bounded buffer avoids
  // mirroring the SDK's large version-dependent SteamUGCDetails_t struct.
  // A full buffer fails closed rather than treating a truncated list as absent.
  var children=new ulong[4096];
  Check(Steam.GetQueryUGCChildren(ugc,query,0,children,(uint)children.Length),"dependency children");
  if(!children.Contains(0UL))throw new InvalidOperationException("Workshop dependency list reached the verification limit; inspect the existing item.");
  return children.Contains(child);
 }finally{Steam.ReleaseQueryUGCRequest(ugc,query);}
}
static Dictionary<string,uint> ReadPreviews(nint ugc,nint utils,ulong id,bool report=false){
 var query=Steam.CreateQueryUGCDetailsRequest(ugc,new[]{id},1);if(query==0||query==ulong.MaxValue)throw new InvalidOperationException("Invalid preview query.");
 try{
  Check(Steam.SetReturnAdditionalPreviews(ugc,query,true),"preview query");
  Check(Steam.SetAllowCachedResponse(ugc,query,0),"fresh preview query");
  var response=Wait<QueryResult>(Steam.SendQueryUGCRequest(ugc,query),3401,utils);Success(response.Result,"Query gallery");
  if(response.Returned!=1)throw new InvalidOperationException("Workshop item was not returned by the preview query.");
  var previews=new Dictionary<string,uint>(StringComparer.OrdinalIgnoreCase);
  for(uint i=0;i<Steam.GetQueryUGCNumAdditionalPreviews(ugc,query,0);i++){
   var url=new StringBuilder(2048);var filename=new StringBuilder(1024);
   Check(Steam.GetQueryUGCAdditionalPreview(ugc,query,0,i,url,2048,filename,1024,out var type),"preview details");
   if(type==0&&!previews.TryAdd(Path.GetFileName(filename.ToString()),i))throw new InvalidOperationException("Existing gallery has duplicate filenames; inspect it before updating.");
   if(type==0&&report)Console.WriteLine(JsonSerializer.Serialize(new{item=id,file=Path.GetFileName(filename.ToString()),url=url.ToString()}));
  }
  return previews;
 }finally{Steam.ReleaseQueryUGCRequest(ugc,query);}
}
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
[StructLayout(LayoutKind.Explicit,Size=280)]struct QueryResult{[FieldOffset(0)]public ulong Handle;[FieldOffset(8)]public int Result;[FieldOffset(12)]public uint Returned;}
static class Steam {
 const string Dll="steam_api64";
 [DllImport(Dll,EntryPoint="SteamAPI_InitFlat",CallingConvention=CallingConvention.Cdecl)]public static extern int Init(nint error);
 [DllImport(Dll,EntryPoint="SteamAPI_Shutdown",CallingConvention=CallingConvention.Cdecl)]public static extern void Shutdown();
 [DllImport(Dll,EntryPoint="SteamAPI_RunCallbacks",CallingConvention=CallingConvention.Cdecl)]public static extern void RunCallbacks();
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUser_BLoggedOn",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool BLoggedOn(nint self);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest",CallingConvention=CallingConvention.Cdecl)]public static extern ulong CreateQueryUGCDetailsRequest(nint self,[In]ulong[] ids,uint count);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetReturnAdditionalPreviews",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetReturnAdditionalPreviews(nint self,ulong query,[MarshalAs(UnmanagedType.I1)]bool enabled);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetReturnChildren",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetReturnChildren(nint self,ulong query,[MarshalAs(UnmanagedType.I1)]bool enabled);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_GetQueryUGCChildren",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool GetQueryUGCChildren(nint self,ulong query,uint index,[In,Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=4)]ulong[] children,uint count);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SetAllowCachedResponse",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool SetAllowCachedResponse(nint self,ulong query,uint age);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_SendQueryUGCRequest",CallingConvention=CallingConvention.Cdecl)]public static extern ulong SendQueryUGCRequest(nint self,ulong query);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_ReleaseQueryUGCRequest",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool ReleaseQueryUGCRequest(nint self,ulong query);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews",CallingConvention=CallingConvention.Cdecl)]public static extern uint GetQueryUGCNumAdditionalPreviews(nint self,ulong query,uint index);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool GetQueryUGCAdditionalPreview(nint self,ulong query,uint index,uint previewIndex,StringBuilder url,uint urlSize,StringBuilder filename,uint filenameSize,out int type);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_AddItemPreviewFile",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool AddItemPreviewFile(nint self,ulong update,[MarshalAs(UnmanagedType.LPUTF8Str)]string filename,int type);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_RemoveItemPreview",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool RemoveItemPreview(nint self,ulong update,uint index);
 [DllImport(Dll,EntryPoint="SteamAPI_ISteamUGC_UpdateItemPreviewFile",CallingConvention=CallingConvention.Cdecl)][return:MarshalAs(UnmanagedType.I1)]public static extern bool UpdateItemPreviewFile(nint self,ulong update,uint index,[MarshalAs(UnmanagedType.LPUTF8Str)]string filename);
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
