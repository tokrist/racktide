using RackAutoCableFix.Wiring;

static class CustomerEntryChecks
{
    public static void Run(Action<bool, string> check)
    {
        // #53: six hooks over a wall panel face a separate tray across the aisle.
        // There is no starter cable. The far end of the lane touches the rack guide.
        var panel = new DeviceInfo("customer", "Panel", "customer", "Wall", null, new(0, 2.52, -.41));
        var target = new DeviceInfo("switch", "Switch", "switch", "SW", "rack", new(2, 2.9, 2));
        PortInfo Port(DeviceInfo d) => new(d.Id, d.Id, 0, Medium.UTP, -1, -1, 1, -1, d.Position);
        var hooks = Enumerable.Range(0, 6).Select(i => new HolderInfo("wall" + i, null, "bar", new(i * .1, 3.12, 0)))
            .Concat(new[] {
                new HolderInfo("frame", null, "tray", new(.05, 3.18, 1.59), true),
                new HolderInfo("in", null, "tray", new(0, 3.35, 2)),
                new HolderInfo("mid", null, "tray", new(1, 3.35, 2)),
                new HolderInfo("out", null, "tray", new(2, 3.35, 2)),
                new HolderInfo("guide", "rack", "rack", new(2, 3.32, 2))
            }).ToArray();
        var world = new WorldInfo("Demo", new[] { new RackInfo("rack", "Rack", new(2, 0, 2)) },
            new[] { panel, target }, new[] { Port(panel), Port(target) }, hooks,
            new[] { new SectionInfo("bar", "Wall hooks", new(0, 3.12, 0), true),
                new SectionInfo("tray", "Overhead", new(1, 3.35, 2), true) },
            Array.Empty<EdgeInfo>(), Array.Empty<ExistingWire>(), Array.Empty<ModuleChoice>(), new() { [Medium.UTP] = 2 });
        var request = new WireRequest(panel.Id, target.Id, Color: "#1450FF", Role: CableRole.Primary);
        var open = new Dictionary<string, SectionRule>();
        var graph = new HolderGraph(world, open);
        var route = new[] { "wall0", "frame", "in", "mid", "out", "guide" };
        var plan = Planner.Build(world, open, new[] { request }, graphFactory: () => graph);
        check(plan.CanApply && plan.Wires.Single().Holders.SequenceEqual(route) && plan.Cost > 8,
            "Customer UTP uses and prices the real wall bar, overhead frame, lane and rack guide without a starter cable (#53)");
        var reverse = request with { A = target.Id, B = panel.Id };
        check(Planner.Build(world, open, new[] { reverse }).Wires.Single().Holders.SequenceEqual(route.Reverse()),
            "Switch-to-customer finds the same overhead entry in reverse");
        // The closest frame leads to a clip behind the panel. Another anchor
        // on the same front edge enters the very same lane towards the rack.
        var staggered = world with {
            Holders = hooks.Select(h => h.Id switch {
                "in" => h with { Position = new(-.24, 3.35, 2) },
                "mid" => h with { Position = new(.42, 3.35, 2) },
                "out" => h with { Position = new(1.45, 3.35, 2) },
                "guide" => h with { Position = new(1.45, 3.32, 2) },
                _ => h
            }).Append(new HolderInfo("ahead", null, "tray", new(.29, 3.18, 1.59), true)).ToArray()
        };
        var shorter = new[] { "wall0", "ahead", "mid", "out", "guide" };
        foreach (var direction in new[] { request, reverse })
        {
            var result = Planner.Build(staggered, open, new[] { direction });
            check(result.CanApply && result.Wires.Single().Holders.SequenceEqual(direction == request ? shorter : shorter.Reverse()),
                "Compare full routes to avoid turning back at the first customer clip from " + direction.A);
        }
        var neighbor = world with {
            Holders = hooks.Concat(new[] {
                new HolderInfo("other0", null, "neighbor", new(-.6, 3.12, 0)),
                new HolderInfo("other1", null, "neighbor", new(-.5, 3.12, 0))
            }).ToArray(),
            Sections = world.Sections.Append(new SectionInfo("neighbor", "Next panel", new(-.55, 3.12, 0), true)).ToArray(),
            Edges = new[] { new EdgeInfo("other1", "frame") }
        };
        var primaryOnly = new Dictionary<string, SectionRule> { ["bar"] = SectionRule.All with { Role = CableRole.Primary } };
        foreach (var direction in new[] { request, reverse })
        {
            var blocked = Planner.Build(neighbor, primaryOnly, new[] { direction with { Role = CableRole.Backup } });
            check(!blocked.CanApply && blocked.Reviews!.Single().Problem is { Kind: "role", Holder: "wall0" },
                "A blocked wall bar reports its rule instead of borrowing another panel's proven lead from " + direction.A);
        }
        check(Planner.Build(neighbor, open, new[] { request }).Wires.Single().Holders.SequenceEqual(route),
            "A neighboring panel cannot hijack a new wall lead through a proven cable");
        var via = request with { Via = new[] { "mid" } };
        check(Planner.Build(world, open, new[] { via }).Wires.Single().Holders.SequenceEqual(route),
            "Automatic waypoints keep the wall entry and visit the marked clip once");
        var manual = via with { ExactRoute = true };
        check(Planner.Build(world, open, new[] { manual }).Wires.Single().Holders.SequenceEqual(manual.Via!),
            "Exact routes do not acquire extra wall or overhead hooks");
        var isp = world with { Devices = new[] { panel with { Kind = "internet" }, target } };
        check(!Planner.Build(isp, open, new[] { request }, graphFactory: () => graph).CanApply,
            "A cached customer entry never connects an Internet panel or unrelated traffic");
        var lane = OverheadLanes.Build(world).Single(l => l.SectionId == "tray");
        foreach (var (kind, rule) in new[] {
            ("class", SectionRule.All with { Customer = false }),
            ("medium", SectionRule.All with { Media = new[] { Medium.Fibre } }),
            ("role", SectionRule.All with { Role = CableRole.Backup }) })
        {
            var rules = new Dictionary<string, SectionRule> { [lane.Id] = rule };
            var denied = Planner.Build(world, rules, new[] { request });
            check(!denied.CanApply && denied.Reviews!.Single().Problem is { Holder: "in" } problem &&
                problem.Kind == kind && problem.Reached.Last() == "frame",
                "The first forbidden lane after customer entry still reports its " + kind + " restriction");
        }
        WorldInfo Move(Func<V3, V3> move) => world with {
            Holders = hooks.Select(h => h.SectionId == "bar" ? h : h with { Position = move(h.Position) }).ToArray()
        };
        foreach (var (reason, invalid) in new[] { ("behind the wall", Move(p => p with { Z = -p.Z })),
            ("on another floor", Move(p => p with { Y = p.Y + 3 })), ("beyond reach", Move(p => p with { Z = p.Z + 2 })),
            ("beside the panel", Move(p => p with { X = p.X + 2 })) })
            check(Planner.Build(invalid, open, new[] { request }).Reviews!.Single().Problem?.Kind == "gap",
                "The panel cannot bridge to a tray " + reason);
        V3 Turn(V3 point) => new(-point.Z, point.Y, point.X);
        var rotated = world with {
            Holders = hooks.Reverse().Select(h => h with { Position = Turn(h.Position) }).ToArray(),
            Ports = world.Ports.Select(p => p with { Position = Turn(p.Position) }).ToArray()
        };
        check(Planner.Build(rotated, open, new[] { request }).Wires.Single().Holders.SequenceEqual(route),
            "Rotating the panel and shuffling capture order preserve the entry");

        var known = world with { Edges = new[] { new EdgeInfo("wall1", "mid") } };
        check(!Planner.Build(known, open, new[] { request }).Wires.Single().Holders.Contains("frame"),
            "A proven customer route takes precedence over an inferred entry");
        var nearer = world with {
            Holders = hooks.Append(new HolderInfo("blocked", null, "near", new(0, 3.2, 1.4))).ToArray(),
            Sections = world.Sections.Append(new SectionInfo("near", "First tray", new(0, 3.2, 1.4), true)).ToArray()
        };
        var deniedFirst = new Dictionary<string, SectionRule> { ["near"] = SectionRule.All with { Customer = false } };
        check(!Planner.Build(nearer, deniedFirst, new[] { request }).CanApply,
            "A blocked first tray cannot be skipped by reaching farther across the aisle");

        // Two independent multi-lane pieces meet at a corner. The switch
        // has never been cabled and its top guide sits just below the frame.
        var turn = world with {
            Sections = world.Sections.Append(new SectionInfo("bend", "Return", new(2.5, 3.35, 3), true)).ToArray(),
            Holders = hooks.Where(h => h.RackId == null).Concat(new[] {
                new HolderInfo("other-in", null, "tray", new(0, 3.35, 2.1)),
                new HolderInfo("other-mid", null, "tray", new(1, 3.35, 2.1)),
                new HolderInfo("other-out", null, "tray", new(2, 3.35, 2.1)),
                new HolderInfo("corner", null, "bend", new(2.45, 3.35, 2.4)),
                new HolderInfo("last", null, "bend", new(2.45, 3.35, 3.4)),
                new HolderInfo("alt", null, "bend", new(2.55, 3.35, 2.4)),
                new HolderInfo("alt-last", null, "bend", new(2.55, 3.35, 3.4)),
                new HolderInfo("exit", null, "bend", new(2.65, 3.18, 3.4), true),
                new HolderInfo("guide", "rack", "rack", new(2.8, 2.98, 3.4))
            }).ToArray(),
            Ports = new[] { Port(panel), Port(target) with { Position = new(2.8, 2.9, 3.4) } }
        };
        var turned = Planner.Build(turn, open, new[] { via });
        check(turned.CanApply && turned.Wires.Single().Holders.SequenceEqual(
            new[] { "wall0", "frame", "in", "mid", "out", "corner", "last", "exit", "guide" }),
            "A waypoint before a facing overhead corner still reaches the empty switch rack's top guide");
        // #53 follow-up: a primary cable already proves a continuous path.
        // The second row reaches the corner, but its turn hasn't been wired yet.
        var primary = turned.Wires.Single().Holders;
        var wired = turn with {
            Edges = primary.Zip(primary.Skip(1), (a, b) => new EdgeInfo(a, b)).ToArray()
        };
        var reserved = OverheadLanes.Build(wired).Where(l => l.SectionId is "tray" or "bend")
            .ToDictionary(l => l.Id, l => SectionRule.All with {
                Internal = false, Role = l.Name == "Lane 1" ? CableRole.Primary : CableRole.Backup
            });
        var sharedGraph = new HolderGraph(wired, reserved);
        var backup = new[] { "wall0", "frame", "other-in", "other-mid", "other-out", "alt", "alt-last", "exit", "guide" };
        foreach (var direction in new[] { request, reverse })
        {
            var secondary = direction with { Role = CableRole.Backup };
            var expected = direction == request ? backup : backup.Reverse().ToArray();
            var preview = Planner.PreviewRoute(wired, reserved, secondary, Array.Empty<CablePreset>(), () => sharedGraph, wired.Fingerprint());
            check(preview.Problem == null && preview.Wire != null && preview.Wire.Holders.SequenceEqual(expected),
                "A proven Primary turn does not strand a Backup preview on lane 2 from " + direction.A);
            var marked = secondary with { Via = new[] { "other-mid" } };
            var review = Planner.Build(wired, reserved, new[] { marked }, graphFactory: () => sharedGraph);
            check(review.CanApply && review.Wires.Single().Holders.SequenceEqual(expected),
                "A marked Backup lane still reaches the compatible corner from " + direction.A);
        }
        check(Planner.Build(wired, reserved, new[] { request }, graphFactory: () => sharedGraph)
                .Wires.Single().Holders.SequenceEqual(primary),
            "Retrying a Backup path leaves the proven Primary route unchanged");
        var secondaryRequest = request with { Role = CableRole.Backup };
        foreach (var exact in new[] { false, true })
        {
            var invalid = secondaryRequest with { Via = new[] { "out" }, ExactRoute = exact };
            check(Planner.Build(wired, reserved, new[] { invalid }).Reviews!.Single().Problem is { Kind: "role", Holder: "out" },
                "An explicitly selected Primary clip stays forbidden to Backup cables with exact routing " + exact);
        }
        var closed = reserved.ToDictionary(pair => pair.Key, pair => pair.Value with { Role = CableRole.Primary });
        check(Planner.Build(wired, closed, new[] { secondaryRequest }).Reviews!.Single().Problem is { Kind: "role" },
            "An entirely Primary bank still reports a role restriction after trying the corner");
        foreach (var restriction in new[] { SectionRule.All with { Customer = false },
            SectionRule.All with { Media = new[] { Medium.Fibre } } })
        {
            var limited = reserved.ToDictionary(pair => pair.Key,
                pair => pair.Value.Role == CableRole.Primary ? restriction : pair.Value);
            var alternative = Planner.Build(wired, limited, new[] { secondaryRequest });
            check(alternative.CanApply && alternative.Wires.Single().Holders.SequenceEqual(backup),
                "The permitted row can turn when the proven row excludes this " + (restriction.Customer ? "medium" : "class"));
        }
        var right = wired with { Racks = new[] { new RackInfo("rack", "Rack", new(2.8, 0, 3.4)) } };
        var sameSide = reserved.ToDictionary(pair => pair.Key, _ => SectionRule.All with { SameSide = true });
        var rightTurn = Planner.Build(right, sameSide, new[] { secondaryRequest });
        check(rightTurn.CanApply && rightTurn.Wires.Single().Holders.SequenceEqual(backup),
            "The turn respects the endpoint rack side when the proven path runs on the opposite side");
        var noCustomer = new Dictionary<string, SectionRule> { ["bend"] = SectionRule.All with { Customer = false } };
        check(Planner.Build(turn, noCustomer, new[] { reverse }).Reviews!.Single().Problem?.Kind == "class",
            "A reverse customer route obeys the switch-side overhead policy");
        WorldInfo Bend(Func<V3, V3> move) => turn with {
            Holders = turn.Holders.Select(h => h.SectionId is "bend" or "rack" ? h with { Position = move(h.Position) } : h).ToArray()
        };
        check(!Planner.Build(Bend(p => new(p.Z, p.Y, p.X)), open, new[] { request }).CanApply,
            "Customer routes never join parallel trays at neighboring tips");
        check(!Planner.Build(Bend(p => p with { X = p.X - 1 }), open, new[] { request }).CanApply,
            "A perpendicular lane behind the tip does not form a corner");
        check(!Planner.Build(Bend(p => p with { Y = p.Y + .25 }), open, new[] { request }).CanApply,
            "Offset overhead levels cannot form a corner");
        var tooLow = turn with { Holders = turn.Holders.Select(h => h.Id == "guide" ?
            h with { Position = h.Position with { Y = 1.5 } } : h).ToArray() };
        check(!Planner.Build(tooLow, open, new[] { request }).CanApply,
            "Customer routing cannot descend to a distant rack guide");
    }
}
