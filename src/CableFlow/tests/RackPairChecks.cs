using RackAutoCableFix.Wiring;

static class RackPairChecks
{
    // #49: the two racks on the left are fully wired. On the right only
    // the switch rack is wired, with no known crossing to its neighbour.
    public static void Run(Action<bool, string> check)
    {
        var racks = Enumerable.Range(1, 4).Select(n => new RackInfo("R" + n, "R" + n, new(.70 * n, 0, 0))).ToArray();
        var devices = new List<DeviceInfo>();
        var ports = new List<PortInfo>();
        var hooks = new List<HolderInfo>();
        var wires = new List<ExistingWire>();
        var edges = new List<EdgeInfo>();
        string Hook(int r, int side, int n) => $"R{r}-guide{side}-{n}";
        string Sw(int r, int side) => $"R{r}-SW{side}";
        for (int r = 1; r <= 4; r++)
        {
            var id = "R" + r; var x = racks[r - 1].Position.X;
            for (int s = 0; s < 2; s++)
            {
                for (int n = 0; n < 8; n++) hooks.Add(new(Hook(r, s, n), id, id, new(x - .28 + .032 * s, 2.1 - .25 * n, 0)));
                if (r % 2 == 0) continue;
                var sw = Sw(r, s);
                devices.Add(new(sw, sw, "switch", "16CU", id, new(x, 2.2 - .05 * s, 0)));
                for (int j = 0; j < 16; j++) ports.Add(new($"{sw}:{j}", sw, j, Medium.UTP, -1, -1, 2, -1, new(x - .17 + j * .012, 2.2 - .05 * s, 0)));
            }
            for (int n = 1; n <= 7; n++)
            {
                var name = $"R{r}-server{n}";
                devices.Add(new(name, name, "server", "Yellow", id, new(x, 2.1 - .25 * n, 0), 1));
                for (int s = 0; s < 2; s++)
                {
                    var cid = r == 4 ? -1 : wires.Count + 1; var nic = $"{name}:{s}";
                    ports.Add(new(nic, name, s, Medium.UTP, -1, -1, 2, cid, new(x - .15 + .04 * s, 2.1 - .25 * n, 0)));
                    if (r == 4) continue;
                    var remote = r == 2 ? 1 : r;
                    var target = $"{Sw(remote, s)}:{(r == 2 ? 7 : 0) + n - 1}";
                    var index = ports.FindIndex(p => p.Id == target); ports[index] = ports[index] with { CableId = cid };
                    var path = Enumerable.Range(0, n + 1).Reverse().Select(k => Hook(remote, s, k)).ToList();
                    if (r == 2) path.Insert(0, Hook(2, s, n));
                    for (int i = 1; i < path.Count; i++) edges.Add(new(path[i - 1], path[i]));
                    wires.Add(new(cid, nic, target, Medium.UTP, s == 0 ? "#1450FF" : "#0A0A0A", 2, path.ToArray()));
                }
            }
        }
        var world = new WorldInfo("Demo", racks, devices.ToArray(), ports.ToArray(), hooks.ToArray(), [], edges.ToArray(), wires.ToArray(), [], new() { { Medium.UTP, 2 } });
        var open = new Dictionary<string, SectionRule>();
        var copy = new TemplateRequest("R2", "R4", new());
        var peers = RackPairs.Suggest(world, "R2", "R4");
        check(peers.Count == 2 && peers[Sw(1, 0)] == Sw(3, 0) && peers[Sw(1, 1)] == Sw(3, 1), "Both neighbouring switches match by location");
        var requests = Planner.FromRack(world, copy);
        var plan = Planner.Build(world, open, requests);
        check(plan.CanApply && plan.Wires.Length == 14 && plan.Wires.Select(w => w.B).Distinct().Count() == 14, "14 new server cables on 14 free switch ports without a seeded crossing");
        var expected = wires.Where(w => w.A.StartsWith("R2-")).ToDictionary(w => w.A.Replace("R2-", "R4-"));
        bool Match(PlannedWire w)
        {
            var original = expected[w.A];
            return w.ReferenceCable == original.Id && w.Color == original.Color && w.B == original.B.Replace("R1-", "R3-") &&
                w.Holders.SequenceEqual(original.Holders.Select(id => id.Replace("R1-", "R3-").Replace("R2-", "R4-")));
        }
        check(plan.Wires.All(Match), "All per-row physical guides, colours and free port order match the reference");
        var manual = copy with { PeerOverrides = peers };
        check(Planner.FromRack(world, manual).SequenceEqual(requests), "Selecting the same switches manually retains per-row placement");
        var failed = false;
        try { Planner.FromRack(world, copy with { PeerOverrides = new() { { Sw(1, 0), Sw(1, 0) } } }); }
        catch (InvalidOperationException e) { failed = e.Message.Contains("2 of 7") && e.Message.Contains(Sw(1, 0)); }
        check(failed, "An explicit original switch wins and reports actual available capacity");
        var reverse = world with { Wires = wires.Select(w => w with { A = w.B, B = w.A, Holders = w.Holders.Reverse().ToArray() }).ToArray() };
        var reversed = Planner.Build(reverse, open, Planner.FromRack(reverse, copy));
        check(reversed.CanApply && reversed.Wires.All(w => Match(w with { A = w.B, B = w.A, Holders = w.Holders.Reverse().ToArray() })), "Switch-first traces keep physical direction");
        var oneSide = world with { Wires = wires.Select(w => w.A.StartsWith("R2-") ? w with { Holders = w.Holders.Skip(1).ToArray() } : w).ToArray() };
        check(Planner.Build(oneSide, open, Planner.FromRack(oneSide, copy)).Wires.Count(w => w.Holders.All(h => h.StartsWith("R3-"))) == 14, "Reference may only touch the switch-side guides");
        var partial = world with
        {
            Ports = ports.Select(p => p.Id == plan.Wires[0].A || p.Id == plan.Wires[0].B ? p with { CableId = 99 } : p).ToArray(),
            Wires = wires.Append(new ExistingWire(99, plan.Wires[0].A, plan.Wires[0].B, Medium.UTP, plan.Wires[0].Color, 2, plan.Wires[0].Holders)).ToArray()
        };
        var remaining = Planner.Build(partial, open, Planner.FromRack(partial, copy));
        check(remaining.CanApply && remaining.Wires.Length == 13 && remaining.Wires.All(Match), "Partial copy reserves existing ports and keeps the remaining pattern");
        var missing = world with { Holders = hooks.Where(h => h.Id != Hook(4, 0, 7)).ToArray() };
        check(!Planner.Build(missing, open, Planner.FromRack(missing, copy)).CanApply, "Missing physical anchors cannot invent a crossing");
        var blocked = new Dictionary<string, SectionRule> { { "R3", new([], true, true) } };
        check(!Planner.Build(world, blocked, requests).CanApply, "Copied anchors obey forbidden sections");
        var tray = new HolderInfo("clip", null, "tray", new(2.4, 3.4, .4));
        var overhead = world with
        {
            Holders = hooks.Append(tray).ToArray(),
            Sections = [new("tray", "Tray", tray.Position, true)],
            Lanes = [new("lane", "tray", "Lane", [tray.Id], [tray.Position])]
        };
        var reserved = new Dictionary<string, SectionRule> { ["lane"] = new([Medium.Fibre], false, true) };
        var underTray = Planner.Build(overhead, reserved, requests);
        check(underTray.CanApply && underTray.Wires.Length == 14 && underTray.Wires.All(Match),
            "A nearby fibre-only tray does not force rack-only server crossings up to the ceiling");
        var usesTray = overhead with { Wires = wires.Select(w => w.Id == requests[0].ReferenceCable ? w with { Holders = [tray.Id] } : w).ToArray() };
        check(!Planner.Build(usesTray, reserved, requests).CanApply, "A reference using overhead still obeys its lane rule");
        var wrongFloor = world with { Racks = racks.Select(r => r.Id == "R3" ? r with { Position = r.Position with { Y = 4 } } : r).ToArray() };
        check(RackPairs.Suggest(wrongFloor, "R2", "R4").Count == 0, "A switch on another floor is not the neighbouring pair");
        var ambiguous = world with { Racks = racks.Append(racks[2] with { Id = "R3b" }).ToArray() };
        check(RackPairs.Suggest(ambiguous, "R2", "R4").Count == 0, "Ambiguous neighbouring racks are never selected automatically");
        var intervening = world with { Racks = racks.Append(new RackInfo("middle", "middle", new(2.45, 0, 0))).ToArray() };
        check(RackPairs.Suggest(intervening, "R2", "R4").Count == 0, "Automatic pairing cannot jump over another rack");
        var differentPorts = world with { Ports = ports.Select(p => p.DeviceId == Sw(3, 0) ? p with { Family = 99 } : p).ToArray() };
        check(!RackPairs.Suggest(differentPorts, "R2", "R4").ContainsKey(Sw(1, 0)), "A matching name with incompatible ports cannot be auto-selected");
        V3 Rotate(V3 p) => p.X < 1.6 ? p : new(5 + p.Z, p.Y + 4, 7 - p.X);
        var rotated = world with
        {
            Racks = racks.Select(r => r.Position.X < 1.6 ? r : r with { Position = Rotate(r.Position), Yaw = 90 }).ToArray(),
            Devices = devices.Select(d => d with { Position = Rotate(d.Position) }).ToArray(),
            Ports = ports.Select(p => p with { Position = Rotate(p.Position) }).ToArray(),
            Holders = hooks.Select(h => h with { Position = Rotate(h.Position) }).ToArray()
        };
        var rotatedPlan = Planner.Build(rotated, open, Planner.FromRack(rotated, copy));
        check(rotatedPlan.CanApply && rotatedPlan.Wires.All(Match), "Rotated target pairs on a different floor still match the physical guides");
    }
}
