namespace RackPilot;

public static class Domain
{
    public const int MinVlan = 1;
    public const int MaxVlan = 4094;
    // Data Center's native 10G copper port speed is 2.0 (stock and NextGenHardware).
    public static double Gbps(double nativeSpeed) => Math.Round(nativeSpeed * 5, 6);
    public static string? CableMedium(int cableType) => cableType switch { 0 => "UTP", 1 => "Fibre", 2 => "QFibre", 3 => "FC", _ => null };
    public static string? SfpMedium(int family) => family switch { 0 => "UTP", 2 => "Fibre", 3 => "QFibre", _ => null };
    public static bool NeedsPowerChange(bool current, bool broken, bool requested)
    {
        if (broken && requested) throw new InvalidOperationException("Repair this device before turning it on.");
        return current != requested;
    }
    public static bool HasAssignment(int customerId, int appId, string? ip) => customerId >= 0 || appId >= 0 || !string.IsNullOrWhiteSpace(ip) && ip != "0.0.0.0";
    public static string CanonicalIp(string value) { var ip = Guard.Ip(value.Trim()); return $"{ip >> 24}.{(ip >> 16) & 255}.{(ip >> 8) & 255}.{ip & 255}"; }
    public static HashSet<uint> OccupiedAddresses(IEnumerable<string?> addresses)
    {
        var result = new HashSet<uint>();
        foreach (var address in addresses) { if (string.IsNullOrWhiteSpace(address)) continue; try { var ip = Guard.Ip(address); if (ip != 0) result.Add(ip); } catch (ArgumentException) { } }
        return result;
    }
    public static string CableIdentity(int id, string source, int? sourcePort, string target, int? targetPort) => id + "|" + string.Join("|", new[] { source + ":" + sourcePort, target + ":" + targetPort }.OrderBy(x => x, StringComparer.Ordinal));
    public sealed record CableEnd(string DeviceId, int? Port);
    public sealed record CablePair(CableEnd Source, CableEnd Target, bool Physical);
    // Logical network registries may retain removed or replaced equipment.
    // Only virtual endpoints need a fallback when no physical object exists.
    public static string NetworkFallbackKind(bool isInternet, bool isCustomer, bool isPatchPanel, string fallbackType) =>
        isInternet ? "internet" : isCustomer ? "customer" : isPatchPanel ? "patchpanel" : (fallbackType ?? "").ToLowerInvariant();
    public static bool IncludeNetworkFallback(string kind, bool referenced) => referenced && kind is "customer" or "internet" or "patchpanel";
    public static CablePair? ResolveCableEnds(IEnumerable<CableEnd> ends, string? activeSource, string? activeTarget)
    {
        var physical = ends.Where(e => !string.IsNullOrWhiteSpace(e.DeviceId)).Distinct().OrderBy(e => e.DeviceId, StringComparer.Ordinal).ThenBy(e => e.Port).ToArray();
        if (physical.Length == 2) return new(physical[0], physical[1], true);
        if (physical.Length > 2 || string.IsNullOrWhiteSpace(activeSource) || string.IsNullOrWhiteSpace(activeTarget)) return null;
        return new(physical.FirstOrDefault(e => e.DeviceId == activeSource) ?? new(activeSource, null), physical.FirstOrDefault(e => e.DeviceId == activeTarget) ?? new(activeTarget, null), false);
    }

    public static string Lifetime(int remaining, int rated, bool broken)
    {
        if (broken) return "broken";
        if (remaining <= 0) return "critical";
        if (rated <= 0) return "unknown";
        var fraction = (double)remaining / rated;
        return fraction <= .15 ? "warning" : "healthy";
    }

    public static int[] ValidateVlans(IEnumerable<int> vlans)
    {
        var result = vlans.Distinct().OrderBy(x => x).ToArray();
        if (result.Any(x => x < MinVlan || x > MaxVlan)) throw new ArgumentException("VLAN IDs must be between 1 and 4094.");
        return result;
    }

    public sealed record Point(double X, double Y, double Z);
    public sealed record Mount(int RackId, int Index, int Uid, Point Position);
    public sealed record Placement(Mount? Mount, string Source, double Distance, string? Issue);
    static double Distance(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    public static Placement ResolvePlacement(Point position, int savedUid, int? referenceUid, IReadOnlyList<Mount> mounts)
    {
        var saved = mounts.FirstOrDefault(x => savedUid > 0 && x.Uid == savedUid);
        var reference = mounts.FirstOrDefault(x => x.Uid == referenceUid);
        var nearest = mounts.OrderBy(x => Distance(position, x.Position)).FirstOrDefault();
        // The game aliases a UID across all U positions occupied by a device. Object pivots
        // align with the physical top U; a UID alone cannot identify that row.
        if (nearest != null && Distance(position, nearest.Position) < .012)
            return new(nearest, "physical mount", Distance(position, nearest.Position), null);
        // A persistent UID identifies the mount; the currentRackPosition pointer can be stale after modded placement.
        if (saved != null)
        {
            var distance = Distance(position, saved.Position);
            if (nearest != null && nearest.Uid != saved.Uid && Distance(position, nearest.Position) < .012 && distance > .025)
                return new(nearest, "physical", Distance(position, nearest.Position), null);
            var ambiguous = mounts.Count(x => x.Uid == savedUid) > 1;
            return new(saved, "saved UID", distance, ambiguous ? "Mount UID refers to multiple physical positions." : distance > .20 ? "Saved mount and physical position disagree." : null);
        }
        if (nearest != null && Distance(position, nearest.Position) < .012)
            return new(nearest, "physical", Distance(position, nearest.Position), null);
        if (reference != null)
            return new(reference, "mount reference", Distance(position, reference.Position), "Saved mount identifier is unavailable.");
        return new(null, "unmounted", double.NaN, null);
    }

    public static bool Overlap(int rowA, int sizeA, int rowB, int sizeB) => rowA < rowB + sizeB && rowB < rowA + sizeA;

    public sealed record Policy(string Mode, int[] Vlans)
    {
        public bool Allows(int vlan) => Mode == "allow" ? Array.IndexOf(Vlans, vlan) >= 0 : Array.IndexOf(Vlans, vlan) < 0;
        public int DeniedCount => Mode == "allow" ? MaxVlan - Vlans.Length : Vlans.Length;
    }

    public static Policy Compact(IEnumerable<int> denied)
    {
        var blocked = ValidateVlans(denied).ToHashSet();
        return blocked.Count > MaxVlan / 2
            ? new("allow", Enumerable.Range(MinVlan, MaxVlan).Where(x => !blocked.Contains(x)).ToArray())
            : new("deny", blocked.OrderBy(x => x).ToArray());
    }

    public static Policy MakePolicy(string mode, IEnumerable<int> values)
    {
        if (mode is not ("allow" or "deny")) throw new ArgumentException("Select an allow-list or deny-list policy.");
        return new(mode, ValidateVlans(values));
    }

    public sealed record SanAssignment(string ServerId, long Gb);
    public static SanAssignment[] PlanSanAssignments(long capacityGB, IReadOnlyDictionary<string, long> before, IEnumerable<SanAssignment> requested, IReadOnlySet<string> reachable)
    {
        var planned = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var item in requested)
        {
            if (string.IsNullOrWhiteSpace(item.ServerId)) throw new ArgumentException("Server ID is required.");
            if (item.Gb < 0) throw new ArgumentException("Storage size must be a whole number of GB, zero or more.");
            var current = before.TryGetValue(item.ServerId, out var existing) ? existing : 0;
            if (item.Gb > current && !reachable.Contains(item.ServerId)) throw new InvalidOperationException(item.ServerId + " has no SAN path to this storage box.");
            if (item.Gb == 0 && current == 0 && !reachable.Contains(item.ServerId)) throw new InvalidOperationException(item.ServerId + " has no storage on this box.");
            if (!planned.TryAdd(item.ServerId, item.Gb)) throw new ArgumentException(item.ServerId + " is listed twice.");
        }
        if (planned.Count == 0) throw new ArgumentException("At least one storage assignment is required.");
        var after = new Dictionary<string, long>(before, StringComparer.Ordinal);
        foreach (var (id, gb) in planned) { if (gb == 0) after.Remove(id); else after[id] = gb; }
        var beforeTotal = before.Values.Sum();
        var total = after.Values.Sum();
        // When a box is already over capacity (e.g. after disk removal), allow pure shrinks/releases
        // so servers can be freed one by one, while rejecting any growth or non-reducing change.
        if (total > capacityGB && (total >= beforeTotal || planned.Any(x => x.Value > (before.TryGetValue(x.Key, out var b) ? b : 0))))
            throw new InvalidOperationException($"Requested {total} GB exceeds the box capacity of {capacityGB} GB.");
        // Shrink first so that growing another server never hits the capacity limit midway.
        return planned.OrderBy(x => x.Value - (before.TryGetValue(x.Key, out var b) ? b : 0))
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new SanAssignment(x.Key, x.Value)).ToArray();
    }
}
