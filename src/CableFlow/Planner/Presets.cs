using System.Text.RegularExpressions;

namespace RackAutoCableFix.Wiring;

public sealed record CablePreset(string Id,string Name,Medium Medium,string Color);
public static class PresetCatalog
{
    public static CablePreset[] Defaults()=>new[]{
        new CablePreset("cat6e-primary","CAT6E Primary",Medium.UTP,"#FF0000"),
        new CablePreset("cat6e-backup","CAT6E Backup",Medium.UTP,"#0000FF"),
        new CablePreset("fiber-primary","FIBER Primary",Medium.Fibre,"#00FF00"),
        new CablePreset("fiber-backup","FIBER Backup",Medium.Fibre,"#00C2FF"),
        new CablePreset("qsfp-primary","QSFP Primary",Medium.QFibre,"#FF00D4"),
        new CablePreset("qsfp-backup","QSFP Backup",Medium.QFibre,"#FFC300")};
    public static CablePreset[] Save(CablePreset[] current,CablePreset value)
    {
        var id=string.IsNullOrEmpty(value.Id)?Guid.NewGuid().ToString("N"):value.Id;
        var name=value.Name?.Trim()??"";var color=value.Color?.ToUpperInvariant()??"";
        if(!Regex.IsMatch(id,"^[a-zA-Z0-9-]{1,64}$")||name.Length is <1 or >80||name.Any(char.IsControl)||!Regex.IsMatch(color,"^#[0-9A-F]{6}$")||!Enum.IsDefined(typeof(Medium),value.Medium))
            throw new ArgumentException("Choose a preset name, valid medium and six-digit hex color.");
        if(current.Any(p=>p.Id!=id&&p.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("A preset with this name already exists.");
        var next=current.Where(p=>p.Id!=id).Append(new CablePreset(id,name,value.Medium,color)).ToArray();
        if(next.Length>64)throw new ArgumentException("Keep at most 64 cable presets.");
        return next;
    }
}
