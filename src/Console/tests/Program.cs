using RackPilot;
var checks = 0;
void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
void Reject(Action run, string name) { var rejected = false; try { run(); } catch (ArgumentException) { rejected = true; } Check(rejected, name); }
Check(Guard.Ip("0.0.0.0") == 0, "IPv4 zero");
var display = Directory.CreateTempSubdirectory("racktide-display-pref-");
Check(ConsoleDisplay.Shortcut(" f2 ") == "F2", "Configurable Console function key");
Check(ConsoleDisplay.Shortcut("none") == "None", "The Console shortcut can be disabled");
Check(ConsoleDisplay.Shortcut("F0") == "F7" && ConsoleDisplay.Shortcut(null) == "F7", "Default shortcut is F7");
var gesture = new ConsoleShortcut();
ConsoleGesture Press(long now, bool down = false, bool up = false, bool active = true, bool cf = true)
    => gesture.Poll(active, down, !up, up, now, cf);
Check(Press(0,true)==ConsoleGesture.None && Press(1999,up:true)==ConsoleGesture.Show,"Tap waits for release");
Check(Press(3000,true)==ConsoleGesture.None && Press(5000)==ConsoleGesture.Cable && Press(8000)==ConsoleGesture.None &&
    Press(9000,up:true)==ConsoleGesture.None,"Hold cables once without opening Console");
Check(Press(10000,true)==ConsoleGesture.None && Press(11111,active:false)==ConsoleGesture.None &&
    Press(13000,up:true)==ConsoleGesture.None,"Modifiers and focus loss cancel the gesture");
Check(Press(14000,true,true)==ConsoleGesture.Show,"Same-frame tap");
Check(Press(15000,true)==ConsoleGesture.None && Press(17000,up:true)==ConsoleGesture.Cable,"Release on threshold");
Check(Press(18000,true,cf:false)==ConsoleGesture.None && Press(21000,up:true,cf:false)==ConsoleGesture.Show,"Console works alone");
try
{
    Check(!ConsoleDisplay.ReadWindowed(display.FullName), "First launch defaults to in-game overlay");
    ConsoleDisplay.Save(display.FullName, true);
    Check(ConsoleDisplay.ReadWindowed(display.FullName), "Separate window survives a restart");
    ConsoleDisplay.Save(display.FullName, false);
    Check(!ConsoleDisplay.ReadWindowed(display.FullName), "Overlay preference survives a restart");
    File.WriteAllText(Path.Combine(display.FullName, "display-mode.txt"), "bad value");
    Check(!ConsoleDisplay.ReadWindowed(display.FullName), "Unknown setting falls back to overlay");
    var web = display.CreateSubdirectory("web");
    File.WriteAllText(Path.Combine(web.FullName, "index.html"), "<small>Data Center · 1.2.2</small>");
    Check(ConsoleDisplay.MatchingWebFolder(display.FullName, "1.2.2"), "Matching local Console UI is available");
    Check(!ConsoleDisplay.MatchingWebFolder(display.FullName, "1.2.3"), "Stale local UI cannot mask packaged controls");
}
finally { display.Delete(true); }
Check(Guard.Ip("255.255.255.255") == uint.MaxValue, "IPv4 upper bound");
Check(Guard.Ip("10.0.0.2") < Guard.Ip("10.0.0.10"), "Allocation uses numeric IP order");
foreach (var value in new[] {"10.0.0", "10.0.0.256", "10.-1.0.1", "10.0.0.1.2", "10.0. 1.2", "<script>", "::1"}) Reject(() => Guard.Ip(value), "Reject IPv4: " + value);
Check(Guard.Cidr(" 10.1.0.0/24 ") == "10.1.0.0/24", "CIDR trim");
Check(Guard.Cidr("0.0.0.0/0") == "0.0.0.0/0", "Default route");
Check(Guard.Cidr("*", true) == "", "Wildcard becomes native unrestricted field");
Check(Guard.Cidr("", true) == "", "Preserve native unrestricted field");
Reject(() => Guard.Cidr("*"), "No wildcard in subnet");
Reject(() => Guard.Cidr("10.0.0.0/33"), "Reject oversized mask");
Reject(() => Guard.Cidr("10.0.0.0/-1"), "Reject negative mask");
Reject(() => Guard.Cidr("10.0.0.0/24/25"), "Reject nested mask");
Reject(() => Guard.Range(0,1,4094,"VLAN"), "Reject VLAN zero");
Reject(() => Guard.Range(4095,1,4094,"VLAN"), "Reject reserved VLAN");
Check(Guard.Range(4094,1,4094,"VLAN")==4094, "Max VLAN");
Check(Guard.LocalRequest("127.0.0.1:8178","http://127.0.0.1:8178","same-origin",8178), "Local same-origin accepted");
Check(Guard.LocalRequest("127.0.0.1:8178",null,null,8178), "Local CLI accepted");
Check(!Guard.LocalRequest("127.0.0.1:8178","https://evil.example","cross-site",8178), "CSRF rejected");
Check(!Guard.LocalRequest("attacker.example:8178",null,null,8178), "DNS rebinding rejected");
Check(!Guard.LocalRequest("127.0.0.1:8178","null","cross-site",8178), "Opaque origin rejected");
Check(Guard.LocalNavigation("127.0.0.1:8178",null,"GET","navigate","document",8178),"A user can navigate to the public HTML landing page from another site");
Check(!Guard.LocalNavigation("127.0.0.1:8178",null,"POST","navigate","document",8178),"Landing navigation exception cannot authorize a POST");
Check(!Guard.LocalNavigation("127.0.0.1:8178",null,"GET","cors","empty",8178),"Cross-site fetch cannot use the landing navigation exception");
Check(!Guard.LocalNavigation("127.0.0.1:8178",null,"GET","navigate","iframe",8178),"External iframe cannot use the landing navigation exception");
Check(!Guard.LocalNavigation("attacker.example:8178",null,"GET","navigate","document",8178)&&!Guard.LocalNavigation("127.0.0.1:8178","https://evil.example","GET","navigate","document",8178),"Navigation still rejects foreign Host and Origin values");
Check(Guard.Hash(new {a=1})==Guard.Hash(new {a=1}), "Stable state hash");
Check(Guard.Hash(new {a=1})!=Guard.Hash(new {a=2}), "Changed state invalidates preview");
Check(Domain.Gbps(.20000000298023224)==1,"Native 1 Gbps conversion");
Check(Domain.Gbps(2)==10 && Domain.Gbps(5)==25,"Native 10 / 25 Gbps conversion");
Check(Domain.Lifetime(16,100,false)=="healthy","Above 15% remains healthy");
Check(Domain.Lifetime(15,100,false)=="warning","15% boundary");
Check(Domain.Lifetime(10,100,false)=="warning","10% remains warning until expiry");
Check(Domain.Lifetime(1,100,false)=="warning","One second remaining is not expired");
Check(Domain.Lifetime(90,100,true)=="broken","Broken is a separate state");
Check(Domain.CableMedium(0)=="UTP" && Domain.CableMedium(1)=="Fibre" && Domain.CableMedium(2)=="QFibre" && Domain.CableMedium(3)==null && Domain.CableMedium(99)==null,"Native reels retain their three media; SAN endpoint metadata identifies FC separately");
Check(Domain.CableIdentity(2,"a",1,"b",2)==Domain.CableIdentity(2,"b",2,"a",1),"Cable identity survives reversed endpoints");
Check(Domain.CableIdentity(2,"a",1,"b",2)!=Domain.CableIdentity(2,"a",1,"c",2),"Cable history does not follow a reused ID to new endpoints");
Check(Domain.Lifetime(0,100,false)=="critical","Expired is critical");
Check(Domain.Lifetime(10,0,false)=="unknown","Unknown rated life");
var mounts=new[]{new Domain.Mount(1,0,100,new(0,0,0)),new Domain.Mount(1,1,101,new(0,.1,0))};
var aliases=new[]{new Domain.Mount(1,1,102,new(0,3.072,0)),new Domain.Mount(1,2,102,new(0,3.028,0)),new Domain.Mount(1,4,102,new(0,2.939,0))};
Check(Domain.ResolvePlacement(new(0,3.028,0),102,102,aliases).Mount?.Index==2,"Aliased native UID uses physical row");
Check(Domain.ResolvePlacement(new(0,0,0),100,101,mounts).Mount?.Uid==100,"Persistent UID wins over stale reference");
Check(Domain.ResolvePlacement(new(0,.1,0),100,100,mounts).Mount?.Uid==101,"Exact physical mount corrects stale UID");
Check(Domain.ResolvePlacement(new(0,2,0),100,100,mounts).Issue!=null,"Physical disagreement is visible");
Check(Domain.Overlap(4,3,4,1)&&!Domain.Overlap(4,3,7,1),"Rack overlap boundaries");
var access=Domain.Compact(Enumerable.Range(1,4094).Where(v=>v!=784));
Check(access.Mode=="allow"&&access.Vlans.SequenceEqual(new[]{784})&&access.DeniedCount==4093,"Single VLAN allow-list is compact");
Check(Enumerable.Range(1,4094).All(v=>access.Allows(v)==(v==784)),"Exactly one server VLAN passes");
Check(Domain.Compact(Array.Empty<int>()).Allows(4094),"Empty deny-list is unrestricted");
Check(!Domain.MakePolicy("allow",Array.Empty<int>()).Allows(1),"Empty allow-list blocks all");
Reject(()=>Domain.MakePolicy("allow",new[]{4095}),"Reserved VLAN rejected");
Reject(()=>Domain.MakePolicy("bad",new[]{1}),"Invalid mode rejected");
double frameTime = 0; var operations = 0; var disposed = false;
IEnumerable<int> BudgetedWork(double cost)
{
    try { for (var i = 0; i < 7; i++) { operations++; frameTime += cost; yield return 0; } }
    finally { disposed = true; }
}
using (var work = BudgetedWork(.6).GetEnumerator())
{
    Check(!FrameBudget.Advance(work, () => frameTime) && operations == 2, "Capture yields after consuming one frame's budget");
    frameTime = 0;
    Check(!FrameBudget.Advance(work, () => frameTime) && operations == 4, "Deferred work resumes without repeating operations");
    while (true) { frameTime = 0; if (FrameBudget.Advance(work, () => frameTime)) break; }
    Check(operations == 7 && disposed, "Budgeted capture eventually completes all operations");
}
frameTime = 0; operations = 0; disposed = false;
using (var work = BudgetedWork(40).GetEnumerator())
    Check(!FrameBudget.Advance(work, () => frameTime) && operations == 1, "A slow native call never starts another operation in the same frame");
Check(disposed && operations == 1, "Cancelling stale capture disposes pending work");
var physicalPair=Domain.ResolveCableEnds(new[]{new Domain.CableEnd("server",0),new Domain.CableEnd("switch",5)},null,null);
Check(Domain.SfpMedium(0)=="UTP", "An inserted RJ45 SFP adapter identifies a copper cable even when the cage remains marked SFP");
Check(Domain.SfpMedium(3)=="QFibre" && Domain.SfpMedium(2)=="Fibre", "Native module types 3 and 2 retain their distinct QSFP and optical media mapping");
Check(Domain.SfpMedium(-1)==null && Domain.SfpMedium(1)==null && Domain.SfpMedium(99)==null, "Empty, cage capability or unsupported module data never invents a cable type");
Check(Domain.NeedsPowerChange(false,false,true) && Domain.NeedsPowerChange(true,false,false),"Power commands support both requested state changes");
Check(!Domain.NeedsPowerChange(true,false,true) && !Domain.NeedsPowerChange(false,false,false),"Repeated power commands cannot toggle a server back accidentally");
var brokenPowerRejected=false;try { Domain.NeedsPowerChange(false,true,true); } catch (InvalidOperationException) { brokenPowerRejected=true; }
Check(brokenPowerRejected && Domain.NeedsPowerChange(true,true,false),"Broken servers cannot start but may still be shut down");
Check(!Domain.HasAssignment(-1,-1,"") && !Domain.HasAssignment(-1,-1,"0.0.0.0"),"Native empty assignment sentinels are recognized");
Check(Domain.HasAssignment(0,-1,"") && Domain.HasAssignment(-1,0,"") && Domain.HasAssignment(-1,-1,"10.0.0.2"),"Partial assignments can be cleared without overlooking customer zero");
Check(Domain.CanonicalIp("010.002.003.004")=="10.2.3.4","Manual IPv4 input is normalized before native validation");
var occupied=Domain.OccupiedAddresses(new string?[]{"10.0.0.2","010.000.000.002","10.0.0.3",null,"","0.0.0.0","invalid"});
Check(occupied.SetEquals(new[]{Guard.Ip("10.0.0.2"),Guard.Ip("10.0.0.3")}),"All assigned addresses are reserved independently of server power and registration");
Check(physicalPair is { Physical:true } && physicalPair.Source.DeviceId=="server" && physicalPair.Target.DeviceId=="switch", "Unpowered auto-cabled endpoints do not require an active network entry");
Check(Domain.ResolveCableEnds(new[]{new Domain.CableEnd("server",0),new Domain.CableEnd("switch",5)},"customer","switch")==physicalPair,"Physical ports take precedence over a logical network endpoint");
Check(Domain.ResolveCableEnds(new[]{new Domain.CableEnd("switch",5)},"customer","switch") is { Physical:false,Source.Port:null,Target.Port:5 },"External network endpoints retain their known physical port");
Check(Domain.ResolveCableEnds(new[]{new Domain.CableEnd("switch",5)},null,null)==null,"An unfinished cable never invents a second endpoint");
Check(Domain.ResolveCableEnds(new[]{new Domain.CableEnd("a",0),new Domain.CableEnd("b",0),new Domain.CableEnd("c",0)},"a","b")==null,"Ambiguous physical endpoints never create a false pair");
Check(Domain.ResolveCableEnds(new[]{new Domain.CableEnd("a",0),new Domain.CableEnd("a",0),new Domain.CableEnd("b",1)},null,null) is {Physical:true},"Repeated native references do not duplicate physical cables");
Check(!Domain.IncludeNetworkFallback("switch",false) && !Domain.IncludeNetworkFallback("switch",true),"A stale logical switch cannot recreate removed physical equipment");
Check(!Domain.IncludeNetworkFallback("server",true) && !Domain.IncludeNetworkFallback("router",true) && !Domain.IncludeNetworkFallback("firewall",true),"Physical equipment requires native inventory independent of logical cable references");
Check(Domain.IncludeNetworkFallback("customer",true) && Domain.IncludeNetworkFallback("internet",true) && Domain.IncludeNetworkFallback("patchpanel",true),"Referenced virtual and external endpoints retain their fallback records");
Check(!Domain.IncludeNetworkFallback("customer",false) && !Domain.IncludeNetworkFallback("patchpanel",false),"Unreferenced logical endpoints do not create phantom nodes");
Check(Domain.NetworkFallbackKind(false,false,true,"Switch")=="patchpanel" && Domain.IncludeNetworkFallback(Domain.NetworkFallbackKind(false,false,true,"Switch"),true),"Static wall patch-panel ports classified as Switch in native map retain patchpanel fallback");
Check(Domain.NetworkFallbackKind(false,false,false,"Switch")=="switch" && !Domain.IncludeNetworkFallback(Domain.NetworkFallbackKind(false,false,false,"Switch"),true),"Non-patch-panel Switch entries still do not create phantom fallbacks");
Func<System.Net.HttpListenerContext,Task> firstModule=_=>Task.CompletedTask;
Func<System.Net.HttpListenerContext,Task> secondModule=_=>Task.CompletedTask;
Check(!CablingModule.Available,"Console works with no Cabling module installed");
CablingModule.Register(firstModule);Check(CablingModule.Available&&CablingModule.Handle(null!)!=null,"Cabling routes through the registered Console module");
CablingModule.Register(secondModule);CablingModule.Unregister(firstModule);Check(CablingModule.Available,"An old Cabling module cannot unregister its replacement");
CablingModule.Unregister(secondModule);Check(!CablingModule.Available&&CablingModule.Handle(null!)==null,"Unloading CableFlow leaves Console available without a stale handler");
var opened=0;CablingModule.OpenConsole=()=>opened++;CablingModule.Open();Check(opened==1,"CableFlow hotkey requests the existing Console host");CablingModule.OpenConsole=null;
var notices = new List<string>(); var rolledBack = 0; var attempts = 0;
var feature = new RackTide.Runtime.FeatureSafety("Native API", notices.Add);
Check(!feature.Run(() => { attempts++; throw new MissingMethodException("Game API changed"); }, () => rolledBack++), "Incompatible native API is isolated");
Check(!feature.Run(() => attempts++) && attempts == 1 && rolledBack == 1 && notices.Count == 1, "A broken feature rolls back and reports once, with no per-frame retry");
var sibling = new RackTide.Runtime.FeatureSafety("Sibling", notices.Add);
Check(sibling.Run(() => attempts++) && attempts == 2, "Unaffected features keep working");
var brokenCleanup = new RackTide.Runtime.FeatureSafety("Cleanup", _ => throw new Exception("logger"));
Check(!brokenCleanup.Run(() => throw new MissingMethodException("Original failure"), () => throw new Exception("cleanup")) && brokenCleanup.Error == "Original failure", "Cleanup and logger failures do not mask the compatibility failure");
MemoryStream Metadata(int version, uint magic = 0xFAB11BAF) { var bytes = new MemoryStream(); using var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true); writer.Write(magic); writer.Write(version); writer.Flush(); bytes.Position = 0; return bytes; }
using (var metadata = Metadata(108)) Check(RackTide.Runtime.MetadataPreflight.Check(metadata, out _), "Current game metadata 108 is supported");
using (var metadata = Metadata(106)) Check(RackTide.Runtime.MetadataPreflight.Check(metadata, out _), "Previous game metadata remains supported");
using (var metadata = Metadata(109)) Check(!RackTide.Runtime.MetadataPreflight.Check(metadata, out var diagnostic) && diagnostic.Contains("109"), "Unknown future metadata is rejected before the generator runs");
using (var metadata = Metadata(22)) Check(!RackTide.Runtime.MetadataPreflight.Check(metadata, out _), "Unsupported old metadata is rejected");
using (var metadata = Metadata(108, 0)) Check(!RackTide.Runtime.MetadataPreflight.Check(metadata, out _), "Corrupt metadata is rejected without loading stale interop");
using (var metadata = new MemoryStream(new byte[3])) Check(!RackTide.Runtime.MetadataPreflight.Check(metadata, out _), "Truncated metadata fails safely");
Check(RackTide.Runtime.MetadataPreflight.EngineSupported(6000,6), "Current Unity native layout is supported");
Check(!RackTide.Runtime.MetadataPreflight.EngineSupported(6000,7) && !RackTide.Runtime.MetadataPreflight.EngineSupported(7000,0), "Unknown future engine layouts stop mod loading before native injection");
Check(RackTide.Runtime.MetadataPreflight.EngineSupported(2022,3) && !RackTide.Runtime.MetadataPreflight.EngineSupported(0,0), "Known older and missing engine versions are distinguished");
RouterTransactionChecks.Run(Check);
SanTransactionChecks.Run(Check);
// SAN storage assignment planning & validation
{
    var before = new Dictionary<string, long> { ["srv1"] = 4000, ["stale"] = 2000 };
    var reachable = new HashSet<string> { "srv1", "srv2" };
    var plan = Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("srv2", 6000), new Domain.SanAssignment("srv1", 0) }, reachable);
    Check(plan.Length == 2 && plan[0].ServerId == "srv1" && plan[0].Gb == 0 && plan[1].ServerId == "srv2" && plan[1].Gb == 6000, "SAN assignments shrink before growing so capacity is freed first");
    var releaseStale = Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("stale", 0) }, reachable);
    Check(releaseStale.Single().ServerId == "stale" && releaseStale.Single().Gb == 0, "SAN storage can be released from an unreachable server");
    Check(Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("stale", 1000) }, reachable).Single().Gb == 1000, "Unreachable server allocations may shrink without releasing everything");
    Reject(() => Domain.PlanSanAssignments(8000, before, Array.Empty<Domain.SanAssignment>(), reachable), "Empty SAN assignment rejected");
    Reject(() => Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("srv1", -1) }, reachable), "Negative SAN assignment rejected");
    Reject(() => Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("srv1", 1000), new Domain.SanAssignment("srv1", 2000) }, reachable), "Duplicate SAN server assignment rejected");
    var overCap = false; try { Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("srv2", 3000) }, reachable); } catch (InvalidOperationException) { overCap = true; }
    Check(overCap, "SAN assignments exceeding box capacity are rejected");
    var unreachableGrow = false; try { Domain.PlanSanAssignments(8000, before, new[] { new Domain.SanAssignment("stale", 3000) }, reachable); } catch (InvalidOperationException) { unreachableGrow = true; }
    Check(unreachableGrow, "Growing SAN storage on an unreachable server is rejected");
    var shrinkOverCap = Domain.PlanSanAssignments(5000, before, new[] { new Domain.SanAssignment("srv1", 3500) }, reachable);
    Check(shrinkOverCap.Single().ServerId == "srv1" && shrinkOverCap.Single().Gb == 3500, "Shrinking storage on an over-capacity box is allowed one server at a time");
    var growOverCap = false; try { Domain.PlanSanAssignments(5000, before, new[] { new Domain.SanAssignment("srv2", 500), new Domain.SanAssignment("srv1", 3000) }, reachable); } catch (InvalidOperationException) { growOverCap = true; }
    Check(growOverCap, "Growing another server while a box remains over capacity is still rejected");
}
Console.WriteLine($"PASS: {checks} input, IP, origin, placement, lifetime, capacity, VLAN, physical cable, module-host, compatibility, ASN transaction and frame-budget checks.");
