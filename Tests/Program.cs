using System.Numerics;
using SpaceGame.Sim;

// Plain checks for the battle rules. Run with: dotnet run --project Tests
int failed = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(detail == "" ? "" : "  [" + detail + "]")}");
    if (!ok) failed++;
}
void Run(Battle b, float seconds, params ComputerPlayer[] players)
{
    int end = b.Tick + (int)(seconds * Battle.TicksPerSecond);
    while (b.Tick < end && b.Winner < 0) { foreach (var p in players) p.Think(b); b.Step(); }
}
int[] Of(Battle b, int owner) => Enumerable.Range(0, b.Count).Where(i => b[i].Owner == owner && b[i].Active).ToArray();

// --- counters from the design, at equal supply, starting clear of the planet
foreach (var (win, lose) in new[] {
    (ShipType.Interceptor, ShipType.Bomber), (ShipType.Flak, ShipType.Interceptor), (ShipType.Flak, ShipType.Bomber),
    (ShipType.Bomber, ShipType.Destroyer), (ShipType.Destroyer, ShipType.Flak) })
{
    var b = new Battle();
    Scenario.Place(b, 0, new[] { (win, 84 / Ships.Of(win).Supply) }, new(-500, 1000), 0);
    Scenario.Place(b, 1, new[] { (lose, 84 / Ships.Of(lose).Supply) }, new(500, 1000), MathF.PI);
    foreach (byte p in new byte[] { 0, 1 }) b.Submit(new(p, OrderKind.AttackMove, Of(b, p), new(0, 1000)));
    Run(b, 300);
    Check($"{win} beats {lose}", b.Winner == 0, $"winner {b.Winner}, {b.Time:0}s, {b.Strength(0) / 84:P0} left");
}

// --- movement
{
    var b = new Battle();
    int d = b.Add(0, ShipType.Destroyer, new(-900, 10), 0);
    int w = b.Add(0, ShipType.Interceptor, new(-900, 200), 0);
    b.Add(1, ShipType.Destroyer, new(0, -1900), 0);
    b.Submit(new(0, OrderKind.Move, new[] { d }, new(900, 0), MathF.PI / 2));
    b.Submit(new(0, OrderKind.Move, new[] { w }, new(900, 0)));
    float closest = 9999;
    for (int i = 0; i < 20 * 50; i++) { b.Step(); closest = MathF.Min(closest, MathF.Min(b[d].Pos.Length(), b[w].Pos.Length())); }
    Check("ships go round the planet", closest > Battle.PlanetRadius && Vector2.Distance(b[d].Pos, new(900, 0)) < 20, $"closest {closest:0}, destroyer at {b[d].Pos}");
    Check("a ship ends facing the way it was told", MathF.Abs(Battle.AngleBetween(b[d].Heading, MathF.PI / 2)) < 0.1f);
    Check("a wing waits near its post", Vector2.Distance(b[w].Pos, new(900, 0)) < 180);
    b.Submit(new(0, OrderKind.Move, new[] { d }, new(900, 300)));
    b.Submit(new(0, OrderKind.Move, new[] { d }, new(600, 600), Queue: true));
    Run(b, 30);
    Check("queued moves run in turn", Vector2.Distance(b[d].Pos, new(600, 600)) < 20, $"{b[d].Pos}");
}
{
    var b = new Battle();
    Scenario.Place(b, 0, Scenario.StandardFleet, new(-900, 900), 0);
    b.Add(1, ShipType.Destroyer, new(0, -1900), 0);
    b.Submit(new(0, OrderKind.Move, Of(b, 0), new(200, 1000)));
    Run(b, 40);
    var big = Of(b, 0).Where(i => !b[i].Stats.IsWing).ToArray();
    float tightest = big.SelectMany(i => big.Where(j => j > i).Select(j => Vector2.Distance(b[i].Pos, b[j].Pos) - b[i].Stats.Radius - b[j].Stats.Radius)).Min();
    Check("a fleet arrives in formation without overlaps", tightest > 0 && big.All(i => b[i].Speed < 1), $"smallest gap {tightest:0}");
}

// --- orders
{
    var b = Scenario.FirstBattle();
    int enemy = Of(b, 1)[0], own = Of(b, 0)[0];
    b.Submit(new(0, OrderKind.Move, new[] { enemy }, new(0, 900)));
    b.Submit(new(0, OrderKind.Attack, new[] { own }, Target: own));
    b.Submit(new(0, OrderKind.Attack, new[] { own }, Target: 9999));
    b.Submit(new(0, OrderKind.Move, new[] { own, -4, 9999 }, new(float.NaN, 0)));
    b.Submit(new(7, OrderKind.Stop, new[] { own }));
    b.Submit(new(0, (OrderKind)99, new[] { own }));
    b.Step();
    Check("bad or cheating commands are ignored", b.OrdersOf(enemy).Count == 0 && b.OrdersOf(own).Count == 0);
}
{
    var b = new Battle();
    int a = b.Add(0, ShipType.Destroyer, new(-1000, 800), 0);
    b.Add(1, ShipType.Destroyer, new(1500, -800), 0);
    b.Submit(new(0, OrderKind.Retreat, new[] { a }));
    float charge = 0;
    while (b.Winner < 0 && b.Time < 60) { b.Step(); charge = MathF.Max(charge, b[a].JumpCharge); }
    Check("retreat leaves by the lane after 5 seconds", b[a].Status == ShipStatus.Escaped && b.Winner == 1 && MathF.Abs(charge - 5) < 0.1f, $"{b.Time:0}s");
}
{
    float Damage(float facing)
    {
        var b = new Battle();
        b.Add(0, ShipType.Flak, new(-200, 1000), 0);
        int t = b.Add(1, ShipType.Destroyer, new(0, 1000), facing);
        while (b[t].Hull == b[t].Stats.Hull) b.Step();
        return b[t].Stats.Hull - b[t].Hull;
    }
    Check("destroyers take 50% more from behind", MathF.Abs(Damage(0) / Damage(MathF.PI) - 1.5f) < 0.01f);
}

// --- whole battles
{
    var sent = new List<(int tick, Command c)>();
    var b = Scenario.FirstBattle();
    var p0 = new ComputerPlayer(0); var p1 = new ComputerPlayer(1);
    float firstHit = 0, half = 0;
    while (b.Winner < 0 && b.Time < 600)
    {
        p0.Think(b); p1.Think(b); b.Step();
        if (firstHit == 0 && b.Events.Any(e => e.Kind == BattleEventKind.Hit)) firstHit = b.Time;
        if (half == 0 && b.Strength(0) + b.Strength(1) < 100) half = b.Time;
    }
    Check("computer against computer finishes", b.Winner >= 0, $"winner {b.Winner} at {b.Time:0}s, first hit {firstHit:0}s, half gone {half:0}s, left {b.Strength(0):0} v {b.Strength(1):0}");
    var c = Scenario.FirstBattle();
    var q0 = new ComputerPlayer(0); var q1 = new ComputerPlayer(1);
    while (c.Winner < 0 && c.Time < 600) { q0.Think(c); q1.Think(c); c.ApplyPending(); c.Step(); }
    Check("the same orders give exactly the same battle", b.Fingerprint() == c.Fingerprint());
}
{
    var b = Scenario.FirstBattle();
    Run(b, 600, new ComputerPlayer(1));
    Check("the computer attacks a player who does nothing, and wins", b.Winner == 1, $"winner {b.Winner} at {b.Time:0}s, left {b.Strength(0):0} v {b.Strength(1):0}");
}
{
    var b = Scenario.FirstBattle();
    b.Submit(new(0, OrderKind.AttackMove, Of(b, 0), new(1350, 0)));
    Run(b, 600, new ComputerPlayer(1));
    Check("one attack-move order gives a real fight", b.Winner >= 0, $"winner {b.Winner} at {b.Time:0}s, left {b.Strength(0):0} v {b.Strength(1):0}");
}
{
    var b = Scenario.Create(Scenario.StandardFleet.Select(f => (f.type, f.count * 4)).ToArray(), Scenario.StandardFleet.Select(f => (f.type, f.count * 4)).ToArray(), 1300);
    var players = new[] { new ComputerPlayer(0), new ComputerPlayer(1) };
    var clock = System.Diagnostics.Stopwatch.StartNew();
    Run(b, 40, players);
    double ms = clock.Elapsed.TotalMilliseconds / b.Tick;
    Check("208 ships run well inside real time", ms < 10, $"{ms:0.00} ms a step, 50 ms allowed");
}
Console.WriteLine(failed == 0 ? "All checks passed" : $"{failed} checks failed");
return failed;
