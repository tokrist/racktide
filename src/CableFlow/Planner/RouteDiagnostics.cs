namespace RackAutoCableFix.Wiring;

public sealed partial class HolderGraph
{
    readonly record struct Restriction((string Id, bool Clip) Before, string Holder, bool More, string? Crossing);

    // Continue from the legal frontier only after all permitted routes have failed.
    // One denied policy can cover an entire row of clips. Prefer a path blocked by
    // just that policy, then a straight continuation over a turn onto another tray.
    // An old cable can shorten a detour without making it the relevant restriction.
    Restriction? FindRestriction(
        Dictionary<(string Id, bool Clip), double> reached, Dictionary<string, double> finish,
        Func<string, List<(string Id, double Cost)>> links, Func<string, bool> permitted,
        Func<string, bool> onGuide, Func<string, bool> regulated, Func<string,string,string?> deniedCrossing, bool requireClip)
    {
        var best = new Dictionary<(string Id, bool Clip), (int Rules, int Turns, double Length)>();
        var queue = new PriorityQueue<((string Id, bool Clip) Key, Restriction First),
            (int Rules, int Turns, double Length)>();
        foreach (var (key, distance) in reached)
            Expand(key, (0, 0, distance), default);

        while (queue.TryDequeue(out var item, out var cost))
        {
            if (best[item.Key] != cost) continue;
            if ((!requireClip || item.Key.Clip) && finish.ContainsKey(item.Key.Id))
                return item.First with { More = cost.Rules > 1 };
            Expand(item.Key, cost, item.First);
        }
        return null;

        string? DeniedPolicy(string id)
        {
            if (permitted(id)) return null;
            return RuleKey(id) ?? holders[id].SectionId;
        }

        void Expand((string Id, bool Clip) key, (int Rules, int Turns, double Length) cost, Restriction first)
        {
            var policy = cost.Rules == 0 ? null : DeniedPolicy(key.Id);
            foreach (var (id, length) in links(key.Id))
            {
                var next = (id, key.Clip || requireClip && regulated(id));
                if (reached.ContainsKey(next) || !onGuide(id)) continue;
                var crossing = deniedCrossing(key.Id,id);
                var denied = DeniedPolicy(id);
                var change = denied != null && denied != policy;
                var turn = denied != policy && ChangesLaneDirection(key.Id, id);
                var score = (cost.Rules + (change ? 1 : 0) + (crossing != null ? 1 : 0), cost.Turns + (turn ? 1 : 0), cost.Length + length);
                if (best.TryGetValue(next, out var previous) && previous.CompareTo(score) <= 0) continue;
                best[next] = score;
                queue.Enqueue((next, cost.Rules == 0 ? new(key, id, false, crossing) : first), score);
            }
        }
    }

    bool ChangesLaneDirection(string a, string b)
    {
        if (!laneByHolder.TryGetValue(a, out var left) || !laneByHolder.TryGetValue(b, out var right) ||
            left == right) return false;
        var p = holders[a].Position;
        var q = holders[b].Position;
        return OffAxis(a, left) || OffAxis(b, right);

        bool OffAxis(string id, string laneId)
        {
            var points = sectionLanes[holders[id].SectionId].First(l => l.Id == laneId).Points;
            var start = points[0];
            var end = points[^1];
            var cross = (q.X - p.X) * (end.Z - start.Z) - (q.Z - p.Z) * (end.X - start.X);
            return Math.Abs(cross) > .015 * start.Distance(end);
        }
    }
}
