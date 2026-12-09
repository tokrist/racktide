namespace RackPilot;

// Game-independent transaction/verification logic. Native identities, not labels
// or registry keys, define participants. Nothing edits the native registry.
internal static class RouterTransactions
{
    internal sealed record Route(int Id, int SourceVlan, string? SourceIp, int TargetVlan, string? TargetIp)
    {
        public bool SameContent(Route other) => SourceVlan == other.SourceVlan && SourceIp == other.SourceIp
            && TargetVlan == other.TargetVlan && TargetIp == other.TargetIp;
    }
    internal sealed record Subnet(int Vlan, string? Cidr);
    internal sealed record State(int Asn, int NextId, Subnet[] Subnets, Route[] Routes)
    {
        public bool Same(State other) => Asn == other.Asn && NextId == other.NextId
            && Subnets.SequenceEqual(other.Subnets) && Routes.SequenceEqual(other.Routes);
    }
    internal sealed record Edit(string Operation, int RouteId, Route? Value);
    internal sealed record Member<T>(long Key, T Node, State Before, State After);

    public static List<T> Unique<T>(IEnumerable<T> nodes, Func<T, long> identity)
    {
        var seen = new HashSet<long>(); var result = new List<T>();
        foreach (var node in nodes)
        {
            var key = identity(node);
            if (key == 0) throw new InvalidOperationException("Router identity is unavailable. Review again.");
            if (seen.Add(key)) result.Add(node);
        }
        return result;
    }

    public static Prepared<T> Review<T>(IEnumerable<T> routers, T target, Func<T, long> identity,
        Func<T, int> asn, Func<T, State> capture, Edit edit)
    {
        if (edit.Operation is not ("router.route.add" or "router.route.edit" or "router.route.delete"))
            throw new ArgumentException("Unknown translation operation.");
        var targetKey = identity(target); var targetState = capture(target);
        var nodes = Unique(routers.Append(target), identity)
            .Where(n => identity(n) == targetKey || targetState.Asn > 0 && asn(n) == targetState.Asn).ToList();
        var before = nodes.Select(n => (key: identity(n), node: n, state: capture(n))).ToList();
        var old = edit.Operation == "router.route.add" ? null
            : targetState.Routes.SingleOrDefault(r => r.Id == edit.RouteId)
                ?? throw new ArgumentException("Route no longer exists.");
        var members = new List<Member<T>>();
        foreach (var entry in before)
        {
            // ApplyConfigSnapshot clamps this allocator to >= 1. Reject corrupt
            // legacy state before a write rather than promise an inexact rollback.
            if (entry.state.NextId < 1)
                throw new InvalidOperationException("Router route-ID allocator is inconsistent. No changes applied.");
            var routes = entry.state.Routes.ToList(); var next = entry.state.NextId;
            if (old != null)
            {
                var index = routes.FindIndex(r => entry.key == targetKey ? r.Id == edit.RouteId : r.SameContent(old));
                if (index >= 0) routes.RemoveAt(index); // Native peers remove the first content match only.
            }
            if (edit.Operation != "router.route.delete")
            {
                if (next == int.MaxValue || routes.Any(r => r.Id == next))
                    throw new InvalidOperationException("Router route-ID allocator is inconsistent. No changes applied.");
                routes.Add((edit.Value ?? throw new ArgumentException("Translation is missing.")) with { Id = next++ });
            }
            members.Add(new(entry.key, entry.node, entry.state,
                new(entry.state.Asn, next, entry.state.Subnets, routes.ToArray())));
        }
        return new(targetKey, targetState.Asn, members);
    }

    internal sealed class Prepared<T>
    {
        public long Target { get; }
        public int Asn { get; }
        public IReadOnlyList<Member<T>> Members { get; }
        internal Prepared(long target, int asn, IReadOnlyList<Member<T>> members)
        { Target = target; Asn = asn; Members = members; }

        public void Apply(IEnumerable<T> routers, T target, Func<T, long> identity, Func<T, int> asn,
            Func<T, State> capture, Func<IReadOnlyList<T>, IDisposable> enterScope, Action<T> mutate,
            Action<T, State> restore, Action afterRollback)
        {
            // Validate before entering the mutation try/catch: a stale preview must
            // never restore old data over a newer game-window change.
            var all = Unique(routers.Append(target), identity);
            var current = all.Where(n => identity(n) == Target || Asn > 0 && asn(n) == Asn).ToDictionary(identity);
            if (identity(target) != Target || current.Count != Members.Count || Members.Any(m =>
                !current.TryGetValue(m.Key, out var node) || !m.Before.Same(capture(node))))
                throw new InvalidOperationException("ASN router membership or configuration changed. Review again.");
            using var scope = enterScope(all); // Includes other ASNs used by native route calculations.
            try
            {
                mutate(target);
                foreach (var member in Members)
                    if (!member.After.Same(capture(current[member.Key])))
                        throw new InvalidOperationException("The game did not apply exactly the reviewed ASN translation change.");
            }
            catch (Exception original)
            {
                var failures = new List<Exception>();
                foreach (var member in Members.Reverse())
                    try { restore(current[member.Key], member.Before); }
                    catch (Exception ex) { failures.Add(new InvalidOperationException("Router rollback failed for native identity " + member.Key, ex)); }
                // Attempt every restore, even when one peer fails. Verify raw
                // null/empty fields, order, subnets, ASN and allocator afterward.
                foreach (var member in Members)
                    try
                    {
                        if (!member.Before.Same(capture(current[member.Key])))
                            failures.Add(new InvalidOperationException("Router rollback verification failed for native identity " + member.Key));
                    }
                    catch (Exception ex) { failures.Add(ex); }
                try { afterRollback(); } catch (Exception ex) { failures.Add(ex); }
                if (failures.Count != 0)
                    throw new AggregateException("Translation failed and ASN rollback was incomplete. Inspect the router group before saving.", new[] { original }.Concat(failures));
                throw;
            }
        }
    }
}
