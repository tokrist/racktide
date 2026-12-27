using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RackAutoCableFix.Wiring;

public enum Medium { UTP, Fibre, QFibre, FC }
public static class CableCatalog
{
    // Native SAN mode uses the ordinary type-1 fibre reel. FC is a distinct
    // endpoint/route medium in our planner, not a fourth native reel prefab.
    public static void RecordReel(Dictionary<Medium,double> prices,int nativeType,double length,double price)
    {
        if(nativeType is <0 or >2||length<=0||price<0||!double.IsFinite(length)||!double.IsFinite(price))return;
        void Record(Medium medium)=>prices[medium]=Math.Min(prices.GetValueOrDefault(medium,double.PositiveInfinity),price/length);
        Record((Medium)nativeType);
        if(nativeType==1)Record(Medium.FC);
    }
}
public enum CableRole { Any, Primary, Backup }
public sealed record V3(double X, double Y, double Z)
{
    public double Distance(V3 b) => Math.Sqrt(Math.Pow(X-b.X,2)+Math.Pow(Y-b.Y,2)+Math.Pow(Z-b.Z,2));
}
public sealed record RackInfo(string Id, string Name, V3 Position, double Yaw = 0);
public sealed record DeviceInfo(string Id, string Name, string Kind, string Model, string? RackId, V3 Position, int ServerType = -1);
public sealed record PortInfo(string Id, string DeviceId, int Index, Medium Medium, int Family, int ModuleId, double Speed, int CableId, V3 Position,V3? PanelPosition=null,string Label="");
public sealed record HolderInfo(string Id, string? RackId, string SectionId, V3 Position,bool Connector=false,V3? LocalPosition=null);
public sealed record SectionInfo(string Id, string Name, V3 Position, bool Overhead,double Yaw=0);
public sealed record LaneInfo(string Id,string SectionId,string Name,string[] Holders,V3[] Points);
public sealed record EdgeInfo(string A, string B);
public sealed record ExistingWire(int Id, string A, string B, Medium Medium, string Color, double Speed, string[] Holders, bool Direct = false);
public sealed record ModuleChoice(int Id, int Family, Medium Medium, double Speed, double Price);
public sealed record WorldInfo(string Scene, RackInfo[] Racks, DeviceInfo[] Devices, PortInfo[] Ports, HolderInfo[] Holders,
    SectionInfo[] Sections, EdgeInfo[] Edges, ExistingWire[] Wires, ModuleChoice[] Modules, Dictionary<Medium,double> CablePrices,LaneInfo[]? Lanes=null,bool Designer=false,HookLayout? Hooks=null)
{
    public string Fingerprint() => Hash(JsonSerializer.Serialize(this));
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
public static class OverheadLanes
{
    // Native prefabs also expose dense ConnectorLine anchor chains along the
    // support frame. They are valid routing joins, not parallel clip lanes.
    public static bool IsConnectorName(string name) =>
        name.StartsWith("ConnectorLine",StringComparison.OrdinalIgnoreCase)||name.StartsWith("LowerConnectorLine",StringComparison.OrdinalIgnoreCase);
    // One lane is a longitudinal row of real anchors in one physical piece.
    // Transverse position and height distinguish its parallel rows. Stable
    // anchor IDs retain policies on reload; changing geometry invalidates them.
    public static LaneInfo[] Build(WorldInfo world)
    {
        var result=new List<LaneInfo>();
        var sections=world.Sections.Where(s=>s.Overhead).ToDictionary(s=>s.Id);
        foreach(var group in world.Holders.Where(h=>h.RackId==null&&!h.Connector&&sections.ContainsKey(h.SectionId)).GroupBy(h=>h.SectionId))
        {
            // Use the physical piece's coordinate system, independent of its
            // placement/rotation. Legacy portable snapshots retain world axes.
            double At(HolderInfo h,int axis){var p=h.LocalPosition??h.Position;return axis==0?p.X:axis==1?p.Y:p.Z;}
            var all=group.ToArray();var axis=Enumerable.Range(0,3).OrderByDescending(a=>all.Max(h=>At(h,a))-all.Min(h=>At(h,a))).First();
            var rows=all.GroupBy(h=>(Math.Round(At(h,(axis+1)%3)/.015),Math.Round(At(h,(axis+2)%3)/.015)))
                .OrderBy(g=>g.Key.Item1).ThenBy(g=>g.Key.Item2).ToArray();
            var number=0;
            foreach(var row in rows)
            {
                var sorted=row.OrderBy(h=>At(h,axis)).ThenBy(h=>h.Id,StringComparer.Ordinal).ToArray();var start=0;
                for(var i=1;i<=sorted.Length;i++)
                {
                    if(i<sorted.Length&&sorted[i-1].Position.Distance(sorted[i].Position)<=1.25)continue;
                    var anchors=sorted[start..i];start=i;
                    var ids=anchors.Select(h=>h.Id).ToArray();
                    var id="lane:"+WorldInfo.Hash(group.Key+"|"+string.Join("|",ids.OrderBy(x=>x,StringComparer.Ordinal)));
                    result.Add(new(id,group.Key,"Lane "+(++number),ids,anchors.Select(h=>h.Position).ToArray()));
                }
            }
        }
        return result.OrderBy(l=>l.Id,StringComparer.Ordinal).ToArray();
    }
}
public sealed record SectionRule(Medium[] Media, bool Customer, bool Internal,CableRole Role=CableRole.Any,bool SameSide=false)
{
    public static SectionRule All => new(Enum.GetValues<Medium>(),true,true);
    public bool Allows(Medium medium,bool customer,CableRole role=CableRole.Any) => Media.Contains(medium) && (customer ? Customer : Internal) && (Role==CableRole.Any||Role==role);
}
public sealed record WireRequest(string A, string B, int? ReferenceCable = null, string? Color = null, string[]? Via = null, Medium? Medium = null,bool ExactRoute=false,CableRole? Role=null,
    string? StartHook=null,string? EndHook=null);
public sealed record TemplateRequest(string ReferenceRack, string TargetRack, Dictionary<string,string> PeerOverrides);
public sealed record InsertModule(string PortId, int Type, double Price);
public sealed record PlannedWire(string A, string B, string Color, Medium Medium, bool Customer, string[] Holders,
    InsertModule[] Modules, double Length, double CableCost, double Speed, int? ReferenceCable = null, string[]? Via = null,bool ExactRoute=false,CableRole Role=CableRole.Any);
// A diagnostic contains only existing anchor IDs. Never feed its partial trace into a build.
public sealed record RouteProblem(string Kind,string[] Reached,string? Holder=null,string? Port=null,string? RuleId=null);
public sealed record WireReview(int RequestIndex,int? WireIndex=null,string? Error=null,bool Skipped=false,RouteProblem? Problem=null);
public sealed record WiringPlan(string WorldHash, string RulesHash, PlannedWire[] Wires, string[] Skipped, string[] Errors,WireRequest[]? Requests=null,WireReview[]? Reviews=null)
{
    public string? RackScope {get;init;}
    public string? CapacityNote {get;init;}
    public double Cost => Wires.Sum(w => w.CableCost+w.Modules.Sum(m=>m.Price));
    public bool CanApply => Wires.Length>0 && Errors.Length==0;
    public WiringPlan Remove(int index)
    {
        if(index<0||index>=Wires.Length)throw new ArgumentException("The selected connection no longer exists.");
        var wire=Wires[index];
        return this with{Wires=Wires.Where((_,i)=>i!=index).ToArray(),Requests=Requests?.Where(r=>r.A!=wire.A||r.B!=wire.B).ToArray(),Reviews=null};
    }
}
