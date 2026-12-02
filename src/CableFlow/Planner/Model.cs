using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RackAutoCableFix.Wiring;

public enum Medium { UTP, Fibre, QFibre }
public sealed record V3(double X, double Y, double Z)
{
    public double Distance(V3 b) => Math.Sqrt(Math.Pow(X-b.X,2)+Math.Pow(Y-b.Y,2)+Math.Pow(Z-b.Z,2));
}
public sealed record RackInfo(string Id, string Name, V3 Position, double Yaw = 0);
public sealed record DeviceInfo(string Id, string Name, string Kind, string Model, string? RackId, V3 Position, int ServerType = -1);
public sealed record PortInfo(string Id, string DeviceId, int Index, Medium Medium, int Family, int ModuleId, double Speed, int CableId, V3 Position);
public sealed record HolderInfo(string Id, string? RackId, string SectionId, V3 Position);
public sealed record SectionInfo(string Id, string Name, V3 Position, bool Overhead);
public sealed record EdgeInfo(string A, string B);
public sealed record ExistingWire(int Id, string A, string B, Medium Medium, string Color, double Speed, string[] Holders, bool Direct = false);
public sealed record ModuleChoice(int Id, int Family, Medium Medium, double Speed, double Price);
public sealed record WorldInfo(string Scene, RackInfo[] Racks, DeviceInfo[] Devices, PortInfo[] Ports, HolderInfo[] Holders,
    SectionInfo[] Sections, EdgeInfo[] Edges, ExistingWire[] Wires, ModuleChoice[] Modules, Dictionary<Medium,double> CablePrices)
{
    public string Fingerprint() => Hash(JsonSerializer.Serialize(this));
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
public sealed record SectionRule(Medium[] Media, bool Customer, bool Internal)
{
    public static SectionRule All => new(Enum.GetValues<Medium>(),true,true);
    public bool Allows(Medium medium,bool customer) => Media.Contains(medium) && (customer ? Customer : Internal);
}
public sealed record WireRequest(string A, string B, int? ReferenceCable = null, string? Color = null, string[]? Via = null, Medium? Medium = null,bool ExactRoute=false);
public sealed record TemplateRequest(string ReferenceRack, string TargetRack, Dictionary<string,string> PeerOverrides);
public sealed record InsertModule(string PortId, int Type, double Price);
public sealed record PlannedWire(string A, string B, string Color, Medium Medium, bool Customer, string[] Holders,
    InsertModule[] Modules, double Length, double CableCost, double Speed, int? ReferenceCable = null, string[]? Via = null,bool ExactRoute=false);
public sealed record WiringPlan(string WorldHash, string RulesHash, PlannedWire[] Wires, string[] Skipped, string[] Errors,WireRequest[]? Requests=null)
{
    public double Cost => Wires.Sum(w => w.CableCost+w.Modules.Sum(m=>m.Price));
    public bool CanApply => Wires.Length>0 && Errors.Length==0;
}
