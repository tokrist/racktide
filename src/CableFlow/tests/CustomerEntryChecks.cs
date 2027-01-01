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
        var shortBar = OverheadLanes.Build(world).Single(l => l.SectionId == "bar");
        var extra = world with {
            Sections = world.Sections.Append(new SectionInfo("spare","Wall hooks",new(5,3.12,0),true)).ToArray(),
            Holders = hooks.Concat(hooks.Where(h => h.SectionId=="bar").Select(h => h with {
                Id = "spare-"+h.Id, SectionId = "spare", Position = h.Position with { X=h.Position.X+5 }
            })).ToArray()
        };
        var layout = HookLayout.Build(extra,OverheadLanes.Build(extra));
        check(layout.BarHolders.Length==12 && layout.Panels[panel.Id].SequenceEqual(shortBar.Holders),
            "An unoccupied matching bar remains editable without becoming a panel endpoint");
        var pinned = request with { StartHook = "wall2" };
        var perHook = new Dictionary<string, SectionRule> {
            [shortBar.Id] = SectionRule.All with { Customer = false },
            ["wall2"] = SectionRule.All with { Internal = false, Role = CableRole.Primary }
        };
        check(Planner.Build(world, perHook, new[] { pinned }).Wires.Single().Holders.First()=="wall2" &&
            Planner.Build(world, perHook, new[] { reverse with { EndHook = "wall2" } }).Wires.Single().Holders.Last()=="wall2",
            "The same panel hook overrides its parent lane in both directions (#69)");
        check(Planner.Build(world, perHook, new[] { pinned with { Role = CableRole.Backup } }).Reviews!.Single().Problem is
            { Kind: "role", Holder: "wall2", RuleId: "wall2" }, "A pinned panel hook reports its own rule");
        perHook.Remove("wall2");
        check(Planner.Build(world, perHook, new[] { pinned }).Reviews!.Single().Problem?.RuleId==shortBar.Id,
            "Removing a hook rule restores the panel lane policy");
        check(!Planner.Build(world, open, new[] { pinned with { StartHook = "frame" } }).CanApply,
            "A customer may only pin a hook on its own bar");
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
        // A shared frame is not itself a lane. A lane override can authorize
        // only the short drop into its own switch rack (#53).
        var exits = new Dictionary<string, SectionRule>(reserved) {
            ["bend"] = SectionRule.All with { Customer = false }
        };
        foreach (var scene in new[] { turn, wired })
        foreach (var lead in new[] { request, secondaryRequest })
        foreach (var backwards in new[] { false, true })
        {
            var cable = backwards ? lead with { A = lead.B, B = lead.A } : lead;
            var path = lead == request ? primary : backup;
            var expected = backwards ? path.Reverse() : path;
            var result = Planner.Build(scene, exits, new[] { cable });
            check(result.CanApply && result.Wires.Single().Holders.SequenceEqual(expected),
                $"Explicit {lead.Role} row reaches the rack via its shared frame, reverse={backwards}, proven={scene == wired}");
        }
        check(Planner.Build(wired, exits, new[] { via }).CanApply,
            "A marked point before the drop preserves the exception on the terminal leg");
        var closedHook = new Dictionary<string, SectionRule>(exits) { ["exit"] = SectionRule.All with { Customer = false } };
        check(!Planner.Build(wired, closedHook, new[] { request }).CanApply,
            "An explicit connector policy cannot be bypassed by the customer terminal drop");
        // #69. A previously built diagonal to the next rack's A7 is
        // shorter than our A4. It must not extend the selectable bank.
        var adjacent = wired with {
            Holders = wired.Holders.Append(new HolderInfo("A7", null, "bend", new(2.79, 3.18, 3.4), true))
                .Append(new HolderInfo("A5", null, "bend", new(2.77, 3.18, 3.4), true)).ToArray(),
            Edges = wired.Edges.Append(new EdgeInfo("guide", "A7")).Append(new EdgeInfo("alt-last", "A7")).ToArray(),
            Hooks = new HookLayout(new(), new() {
                ["rack"] = new[] { new RackDrop("exit","guide",.15), new RackDrop("A5","guide",.03) }
            }, Array.Empty<string>())
        };
        var bankRules = new Dictionary<string, SectionRule>(exits) {
            ["exit"] = SectionRule.All with { Internal = false, Role = CableRole.Backup },
            ["A5"] = SectionRule.All with { Internal = false, Role = CableRole.Primary }
        };
        foreach (var backwards in new[] { false, true })
        {
            var cable = (backwards ? reverse : request) with { Role = CableRole.Backup };
            var preview = Planner.PreviewRoute(adjacent, bankRules, cable, Array.Empty<CablePreset>(),
                () => new HolderGraph(adjacent, bankRules), adjacent.Fingerprint());
            check(preview.Wire?.Holders.SequenceEqual(backwards ? backup.Reverse() : backup) == true,
                $"Automatic Customer Backup uses its own permitted hook despite a learned shortcut, reverse={backwards}");
            var blocked = new Dictionary<string, SectionRule>(bankRules) { ["A7"] = bankRules["exit"] };
            blocked.Remove("exit");
            check(!Planner.Build(adjacent, blocked, new[] { cable }).CanApply,
                $"An inherited Non-customer drop and the next rack's open A7 cannot substitute for A4, reverse={backwards}");
            var foreignPin = backwards ? cable with { StartHook = "A7" } : cable with { EndHook = "A7" };
            check(!Planner.Build(adjacent, blocked, new[] { foreignPin }).CanApply,
                $"The next rack's A7 is not a valid pin even with a compatible rule, reverse={backwards}");
        }
        foreach (var policy in new[] { exits["bend"] with { Internal = false },
            exits["bend"] with { Media = new[] { Medium.Fibre } }, exits["bend"] with { Role = CableRole.Backup } })
        {
            var denied = new Dictionary<string, SectionRule>(exits) { ["bend"] = policy };
            check(Planner.Build(wired, denied, new[] { request }).Reviews!.Single().Problem is { Holder: "exit", RuleId: "bend" },
                "A closed, incompatible or role-restricted frame remains blocked at the effective piece rule");
        }
        var low = wired with { Holders = wired.Holders.Append(
            new HolderInfo("higher", "rack", "rack", new(2.8, 3.08, 3.4))).ToArray() };
        check(!Planner.Build(low, exits, new[] { request }).CanApply,
            "An old link to a lower hook cannot authorize a customer descent");
        var otherKind = wired with { Devices = new[] { panel, target with { Kind = "router" } } };
        check(!Planner.Build(otherKind, exits, new[] { request }).CanApply,
            "An explicit clip cannot open the frame for a different endpoint kind");
        var primaryLane = OverheadLanes.Build(wired).Single(l => l.Holders.Contains("out")).Id;
        foreach (var exact in new[] { false, true })
        {
            var invalid = secondaryRequest with { Via = new[] { "out" }, ExactRoute = exact };
            check(Planner.Build(wired, reserved, new[] { invalid }).Reviews!.Single().Problem is { Kind: "role", Holder: "out" } issue &&
                issue.RuleId == primaryLane,
                "An explicitly selected Primary clip stays forbidden to Backup cables with exact routing " + exact);
            var frame = request with { Via = new[] { "exit" }, ExactRoute = exact };
            check(Planner.Build(wired, exits, new[] { frame }).Reviews!.Single().Problem is { Kind: "class", RuleId: "bend" },
                "An explicit frame waypoint must respect the piece rule with exact routing " + exact);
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
        var wide = Bend(p => p with { X = p.X + .42, Z = p.Z + .33 });
        var wideRules = OverheadLanes.Build(wide).Where(l => l.SectionId is "tray" or "bend")
            .ToDictionary(l => l.Id, l => SectionRule.All with {
                Role = l.Name == "Lane 1" ? CableRole.Primary : CableRole.Backup
            });
        var cornerPlan = Planner.Build(wide, wideRules, new[] { request });
        check(cornerPlan.CanApply && cornerPlan.Wires.Single().Holders.SequenceEqual(primary),
            "Outer clips 1.136 m apart turn directly without detouring through the opposite tray");
        var intervening = wide with { Holders = wide.Holders.Append(
            new HolderInfo("obstruction", null, "other", new(2.435, 3.35, 2.365))).ToArray() };
        check(!Planner.Build(intervening, wideRules, new[] { request }).CanApply,
            "An extended corner cannot jump a physical hook");
        check(!Planner.Build(Bend(p => p with { X = p.X + .6, Z = p.Z + .5 }), open, new[] { request }).CanApply,
            "A distant perpendicular tip is not a corner");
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
        StraightRuns(check, turn, request);
    }

    static void StraightRuns(Action<bool, string> check, WorldInfo turn, WireRequest request)
    {
        // A wall lead must cross two T junctions. Only the side branches are
        // internal. The first run already has two lanes ending at x = 2.
        var hooks = turn.Holders.Where(h => h.SectionId is "bar" or "tray").ToList();
        var sections = turn.Sections.Where(s => s.Id != "bend").ToList();
        void Run(string id, double start)
        {
            sections.Add(new(id, id, new(start + .5, 3.35, 2.05), true));
            for (var row = 1; row <= 2; row++)
            for (var i = 0; i <= 1; i++)
                hooks.Add(new($"{id}-{row}-{i}", null, id, new(start + i, 3.35, 2 + (row - 1) * .1)));
        }
        void Branch(string id, double left, double right)
        {
            sections.Add(new(id, id, new((left + right) / 2, 3.35, 3.1), true));
            foreach (var x in new[] { left, right })
            for (var i = 0; i <= 1; i++)
                hooks.Add(new($"{id}-{(x == left ? "left" : "right")}-{i}", null, id, new(x, 3.35, 2.6 + i)));
        }
        Branch("short", 2.2, 2.7);
        Run("middle", 2.93);
        Branch("wide", 4.5, 5.2);
        Run("end", 5.8);
        hooks.Add(new("drop", null, "end", new(6.8, 3.18, 2), true));
        hooks.Add(new("guide", "rack", "rack", new(6.8, 2.98, 2)));
        var world = turn with {
            Holders = hooks.ToArray(), Sections = sections.ToArray(),
            Ports = new[] { turn.Ports[0], turn.Ports[1] with { Position = new(6.8, 2.9, 2) } }
        };
        var rules = OverheadLanes.Build(world).Where(l => l.SectionId != "bar").ToDictionary(l => l.Id, l =>
            l.SectionId is "short" or "wide" ? SectionRule.All with { Customer = false } :
            SectionRule.All with { Role = l.Name == "Lane 1" ? CableRole.Primary : CableRole.Backup });
        var primary = new[] { "wall0", "frame", "in", "mid", "out", "middle-1-0", "middle-1-1", "end-1-0", "end-1-1", "drop", "guide" };
        var backup = new[] { "wall0", "frame", "other-in", "other-mid", "other-out", "middle-2-0", "middle-2-1", "end-2-0", "end-2-1", "drop", "guide" };
        var wired = world with { Edges = primary.Zip(primary.Skip(1), (a, b) => new EdgeInfo(a, b)).ToArray() };
        var secondary = request with { Role = CableRole.Backup };
        foreach (var (network, cable, path) in new[] { (world, request, primary), (wired, secondary, backup) })
        {
            var graph = new HolderGraph(network, rules);
            foreach (var reverse in new[] { false, true })
            {
                var input = reverse ? cable with { A = cable.B, B = cable.A } : cable;
                var expected = reverse ? path.Reverse().ToArray() : path;
                var preview = Planner.PreviewRoute(network, rules, input, Array.Empty<CablePreset>(), () => graph, network.Fingerprint());
                var plan = Planner.Build(network, rules, new[] { input }, graphFactory: () => graph);
                check(preview.Wire != null && preview.Wire.Holders.SequenceEqual(expected) &&
                    plan.CanApply && plan.Wires.Single().Holders.SequenceEqual(expected),
                    $"Customer {cable.Role} passes both internal branches from {input.A} in preview and review (#53, #62)");
            }
        }
        var marked = secondary with { Via = new[] { "middle-2-0" } };
        check(Planner.Build(wired, rules, new[] { marked }).Wires.Single().Holders.SequenceEqual(backup),
            "A Backup waypoint between two straight crossings is retained");
        var forbidden = request with { Via = new[] { "short-left-0" } };
        check(Planner.Build(world, rules, new[] { forbidden }).Reviews!.Single().Problem?.Kind == "class",
            "A straight crossing never grants access to the side branch");
        var denied = new Dictionary<string, SectionRule>(rules) {
            [OverheadLanes.Build(world).Single(l => l.SectionId == "middle" && l.Name == "Lane 2").Id] =
                SectionRule.All with { Role = CableRole.Primary }
        };
        check(!Planner.Build(wired, denied, new[] { secondary }).CanApply, "A reserved middle run cannot be skipped");
        // A previous installation reached the far tray via a now-internal branch.
        // Counting hops backwards names that shortcut instead of the through lane.
        foreach (var (cable, row, tip) in new[] { (request, 1, "out"), (secondary, 2, "other-out") })
        {
            var middle = OverheadLanes.Build(world).Single(l => l.Holders.Contains($"middle-{row}-0"));
            foreach (var oldCable in new[] { false, true })
            {
                var legacy = new[] { new EdgeInfo(tip, "short-left-0"), new EdgeInfo("short-left-0", $"end-{row}-0") };
                var network = world with { Edges = oldCable ? legacy : Array.Empty<EdgeInfo>() };
                foreach (var (kind, rule, reason) in new[] {
                    ("medium", rules[middle.Id] with { Media = new[] { Medium.Fibre } }, "UTP"),
                    ("class", rules[middle.Id] with { Customer = false }, "Customer"),
                    ("role", rules[middle.Id] with { Role = row == 1 ? CableRole.Backup : CableRole.Primary }, "Reserved for") })
                {
                    var limited = new Dictionary<string, SectionRule>(rules) { [middle.Id] = rule };
                    var graph = new HolderGraph(network, limited);
                    foreach (var reverse in new[] { false, true })
                    {
                        var input = reverse ? cable with { A = cable.B, B = cable.A } : cable;
                        var preview = Planner.PreviewRoute(network, limited, input, Array.Empty<CablePreset>(), () => graph, network.Fingerprint());
                        var plan = Planner.Build(network, limited, new[] { input }, graphFactory: () => graph);
                        var issue = plan.Reviews!.Single().Problem;
                        var before = reverse ? $"end-{row}-0" : tip;
                        check(preview.Wire == null && !plan.CanApply && plan.Wires.Length == 0 &&
                            issue?.Kind == kind && issue.Holder == $"middle-{row}-{(reverse ? 1 : 0)}" &&
                            issue.Reached.Last() == before && preview.Problem?.Holder == issue.Holder &&
                            preview.Problem.Reached.SequenceEqual(issue.Reached) && preview.Error!.Contains(reason),
                            $"Report {kind} on the through lane for {cable.Role}, reverse={reverse}, old cable={oldCable}");
                    }
                }
                check(Planner.Build(network, rules, new[] { cable }).CanApply,
                    $"Restoring just the {cable.Role} through rule reconnects the route, old cable={oldCable}");
            }
        }
        var rotated = world with {
            Holders = hooks.AsEnumerable().Reverse().Select(h => h with { Position = Rotate(h.Position) }).ToArray(),
            Ports = world.Ports.Select(p => p with { Position = Rotate(p.Position) }).ToArray()
        };
        static V3 Rotate(V3 p) => new(-p.Z, p.Y, p.X);
        check(Planner.Build(rotated, rules, new[] { request }).Wires.Single().Holders.SequenceEqual(primary),
            "Straight crossings work after rotation and capture reordering");
        foreach (var (reason, changed) in new[] {
            ("missing junction", hooks.Where(h => h.SectionId != "short")),
            ("wrong floor", hooks.Select(h => h.SectionId == "middle" ? h with { Position = h.Position with { Y = 3.5 } } : h)),
            ("offset lanes", hooks.Select(h => h.SectionId == "middle" ? h with { Position = h.Position with { Z = h.Position.Z + .05 } } : h)),
            ("intervening clip", hooks.Append(new HolderInfo("obstacle", null, "stop", new(2.4, 3.35, 2))))
        })
            check(!Planner.Build(world with { Holders = changed.ToArray() }, rules, new[] { request }).CanApply,
                "No automatic straight span across " + reason);
    }
}
