using System.Numerics;
using SpaceGame.Sim;

/// <summary>Checks for the map: lanes, colonies, income, shipbuilding and raids.</summary>
static class MapTests
{
    private static int _failed;
    private static void Check(string name, bool ok, string detail = "")
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} map: {name}{(detail == "" ? "" : "  [" + detail + "]")}");
        if (!ok) _failed++;
    }
    private static void Run(Galaxy g, float seconds, Action<Galaxy>? each = null)
    {
        int end = g.Tick + (int)(seconds * 20);
        while (g.Tick < end && g.Winner < 0) { each?.Invoke(g); g.Step(); }
    }
    private static int[] Mine(Galaxy g, int planet, Func<Ship, bool>? want = null) =>
        Enumerable.Range(0, g.Planets[planet].Battle.Count).Where(i => { var s = g.Planets[planet].Battle[i]; return s.Active && s.Owner == 0 && (want == null || want(s)); }).ToArray();
    private static bool Near(float a, float b, float by = .5f) => MathF.Abs(a - b) < by;

    public static int Run()
    {
        // --- money
        {
            var g = Galaxy.ThreePlanets();
            Run(g, 60);
            Check("a home world earns 5 credits and 2 ore a second", Near(g.Credits, 900) && Near(g.Ore, 420), $"{g.Credits:0.0}, {g.Ore:0.0}");
            g.Submit(new(0, GalaxyOrder.Develop, 0)); g.Submit(new(0, GalaxyOrder.Develop, 0)); g.Submit(new(0, GalaxyOrder.Develop, 1));
            Run(g, 10);
            Check("developing costs 300 once and adds half", Near(g.Credits, 675) && Near(g.Ore, 450), $"{g.Credits:0.0}, {g.Ore:0.0}");
        }
        // --- building
        {
            var g = Galaxy.ThreePlanets();
            int before = Mine(g, 0).Length, supply = g.SupplyUsed();
            g.Submit(new(0, GalaxyOrder.Build, 0, Type: ShipType.Colony));
            g.Submit(new(0, GalaxyOrder.Build, 0, Type: ShipType.Destroyer));
            g.Submit(new(0, GalaxyOrder.Build, 0, Type: ShipType.Destroyer)); // too expensive
            g.Submit(new(0, GalaxyOrder.Build, 1, Type: ShipType.Interceptor)); // no shipyard there
            g.Submit(new(0, GalaxyOrder.Build, 0, Type: (ShipType)77));
            g.Submit(new(1, GalaxyOrder.Build, 0, Type: ShipType.Interceptor));
            g.Step();
            Check("building takes money and supply, and nothing unaffordable starts", g.Planets[0].Queue.Count == 2 && Near(g.Credits, 90.2f) && Near(g.Ore, 60.1f) && g.SupplyUsed() == supply + 15, $"{g.Credits:0.0}, {g.Ore:0.0}");
            g.Submit(new(0, GalaxyOrder.CancelBuild, 0, Slot: 1));
            g.Step();
            Check("cancelling gives the money back", g.Planets[0].Queue.Count == 1 && Near(g.Credits, 300.5f) && Near(g.Ore, 200.2f));
            Run(g, 18);
            Check("the ship appears after its build time", Mine(g, 0).Length == before + 1 && g.SupplyUsed() == supply + 8);
            Run(g, 900, x => { if (x.NextRaid < 1) { } if (x.CanBuild(ShipType.Interceptor)) x.Submit(new(0, GalaxyOrder.Build, 0, Type: ShipType.Interceptor)); });
            Check("the supply cap holds", g.SupplyUsed() <= Rules.SupplyCap);
        }
        // --- lanes
        {
            var g = Galaxy.ThreePlanets();
            var b = g.Planets[0].Battle;
            var ids = Mine(g, 0);
            var uids = ids.Select(i => b[i].Uid).ToHashSet();
            b.Carry(ids[0], 500, 0);
            g.Submit(new(0, GalaxyOrder.Travel, 0, 1, ids));
            g.Submit(new(0, GalaxyOrder.Battle, 0, Battle: new(0, OrderKind.Retreat, ids, Target: 1))); // not a way round Travel
            int groups = 0; float left = 0;
            Run(g, 120, x => { if (groups == 0 && x.Travelling.Count > 0) { groups = x.Travelling.Count; left = x.Time; Check("a fleet jumps together", x.Travelling[0].Ships.Count == ids.Length && Mine(x, 0).Length == 0, $"after {x.Time:0}s"); } if (x.Events.Any(e => e.Kind == GalaxyEventKind.Arrived)) { Check("a jump takes 25 seconds and everyone arrives", Near(x.Time - left, 25, .2f) && Mine(x, 1).Select(i => x.Planets[1].Battle[i].Uid).ToHashSet().SetEquals(uids));
                Check("damage travels along", Mine(x, 1).Any(i => x.Planets[1].Battle[i].Hull <= 515)); } });
            Check("the fleet got there", groups == 1);
            Check("routes follow lanes", g.Route(0, 2).SequenceEqual(new[] { 2 }) && g.Refuge(1) == 0 && g.Refuge(0) == -1);
        }
        // --- colonising
        {
            var g = Galaxy.ThreePlanets();
            g.Submit(new(0, GalaxyOrder.Build, 0, Type: ShipType.Colony));
            Run(g, 20);
            g.Submit(new(0, GalaxyOrder.Travel, 0, 1, Mine(g, 0, s => s.Type == ShipType.Colony)));
            Run(g, 80);
            Check("a colony ship waits while guards are there", g.Planets[1].Owner == -1 && Mine(g, 1, s => s.Type == ShipType.Colony).Length == 1);
            g.Submit(new(0, GalaxyOrder.Travel, 0, 1, Mine(g, 0)));
            Run(g, 62);
            g.Submit(new(0, GalaxyOrder.Battle, 1, Battle: new(0, OrderKind.AttackMove, Mine(g, 1, s => s.Stats.Armed), new(-150, 640))));
            float clear = 0, landed = 0;
            Run(g, 200, x => { foreach (var e in x.Events) { if (e.Kind == GalaxyEventKind.Cleared) clear = x.Time; if (e.Kind == GalaxyEventKind.Colonised) landed = x.Time; } });
            Check("the starting fleet clears the ore world, and the colony ship then lands by itself", clear > 0 && landed > clear && g.Planets[1].Owner == 0, $"clear {clear:0}s, colony {landed:0}s, warships left {Mine(g, 1).Length} of 5");
            Check("the colony pays and its ship is used up", g.Income() == (6, 3.5f) && Mine(g, 1, s => s.Type == ShipType.Colony).Length == 0);
        }
        // --- upgrades
        {
            var g = Galaxy.ThreePlanets();
            g.Submit(new(0, GalaxyOrder.Upgrade, 0, Type: ShipType.Destroyer, Defence: DefenceType.Shields));
            g.Submit(new(0, GalaxyOrder.Upgrade, 0, Type: ShipType.Destroyer, Defence: DefenceType.Shields));
            g.Submit(new(0, GalaxyOrder.Upgrade, 0, Type: ShipType.Colony, Gun: GunType.Laser));
            Run(g, 20);
            var d = g.Planets[0].Battle[Mine(g, 0, s => s.Type == ShipType.Destroyer)[0]];
            Check("an upgrade is paid once and reaches ships already flying", Near(g.Credits, 500) && Near(g.Ore, 240) && d.Shield == d.Stats.Shield && d.Shield > 0, $"{g.Credits:0}, {g.Ore:0}, shield {d.Shield:0}");
        }
        // --- raids
        {
            var g = Galaxy.ThreePlanets();
            float spotted = 0, home = 0;
            Run(g, 3000, x => { foreach (var e in x.Events) { if (e.Kind == GalaxyEventKind.RaidSpotted && spotted == 0) spotted = x.Time; if (e.Kind == GalaxyEventKind.FightStarted && home == 0 && e.Planet == 0) home = x.Time; } });
            Check("raids overrun a player who does nothing", g.Winner == 1 && Near(spotted, 300, 1), $"home attacked {home:0}s, lost {g.Time:0}s, {g.RaidsSent} raids");
        }
        {
            // Ships come and go for a long time: places are used again and no ship is counted twice.
            var g = Galaxy.ThreePlanets();
            var bot = new EmpireComputer();
            bool twice = false;
            Run(g, 900, x => { bot.Think(x); if (x.Tick % 100 != 0) return; var all = x.Planets.SelectMany(p => Enumerable.Range(0, p.Battle.Count).Where(i => p.Battle[i].Active).Select(i => p.Battle[i].Uid)).Concat(x.Travelling.SelectMany(f => f.Ships.Select(s => s.Uid))).ToList(); twice |= all.Count != all.Distinct().Count(); });
            Check("no ship is ever in two places", !twice, $"most places used {g.Planets.Max(p => p.Battle.Count)}");
            var h = Galaxy.ThreePlanets();
            var again = new EmpireComputer();
            Run(h, 900, x => { again.Think(x); if (x.Tick % 7 == 0) x.ApplyPending(); });
            Check("the same orders give exactly the same match", g.Fingerprint() == h.Fingerprint());
        }
        // --- whole matches
        var results = new string[8]; var wins = new bool[8]; var clocks = new float[8]; double slow = 0;
        Parallel.For(0, 8, n =>
        {
            var g = Galaxy.ThreePlanets(n + 1);
            var bot = new EmpireComputer();
            var log = new List<string>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Run(g, 3600, x =>
            {
                bot.Think(x);
                foreach (var e in x.Events)
                    if (e.Kind is GalaxyEventKind.Colonised or GalaxyEventKind.ColonyLost) log.Add($"{(e.Kind == GalaxyEventKind.Colonised ? "+" : "-")}{x.Planets[e.Planet].Name} {x.Time / 60:0.0}");
            });
            lock (results) slow = Math.Max(slow, clock.Elapsed.TotalMilliseconds / g.Tick);
            wins[n] = g.Winner == 0; clocks[n] = g.Time / 60;
            results[n] = $"seed {n + 1}: {(g.Winner == 0 ? "won" : g.Winner == 1 ? "lost" : "unfinished")} at {g.Time / 60:0.0} min, {g.RaidsSent} raids, lost {g.ShipsLost}, killed {g.ShipsKilled}, {string.Join(", ", log)}";
        });
        foreach (var r in results) Console.WriteLine("     " + r);
        Check("a simple computer player wins most matches", wins.Count(w => w) >= 5, $"{wins.Count(w => w)} of 8");
        Check("matches end within 40 minutes", clocks.All(c => c < 40));
        Check("three planets run well inside real time", slow < 10, $"{slow:0.00} ms a step, 50 ms allowed");
        Console.WriteLine(_failed == 0 ? "Map checks passed" : $"{_failed} map checks failed");
        return _failed;
    }
}
