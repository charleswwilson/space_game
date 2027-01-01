using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace SpaceGame.Sim;

public enum PlanetKind : byte { Home, Ore, Settled }

public sealed record PlanetStats(string Kind, float Credits, float Ore, float Hull);

/// <summary>Every number that balances the map. Income, prices and planet hulls come from the design document; lines marked guess do not.</summary>
public static class Rules
{
    public const float StartCredits = 600, StartOre = 300;
    public const int SupplyCap = 100;
    public const float JumpSeconds = 25;
    public const float DevelopCost = 300, DevelopGain = 0.5f;
    public const float UpgradeCredits = 200, UpgradeOre = 100;    // guess
    public const float LandSeconds = 3;                           // guess
    public const float HoldSeconds = 480;                         // guess: hold every planet this long to win
    public const float FirstRaid = 300, RaidEvery = 120;          // guess, seconds
    public const float RaidApproach = 45;                         // guess: warning time
    public const int QueueLength = 12;

    /// <summary>Guess: the supply of each raid, from the first one (0) on.</summary>
    public static int RaidSupply(int n) => 12 + 7 * n + n * n / 2;

    public static PlanetStats Of(PlanetKind k) => k switch
    {
        PlanetKind.Home => new("Home world", 5, 2, 30000),
        PlanetKind.Ore => new("Ore world", 1, 1.5f, 12000),
        _ => new("Settled world", 2.5f, 0, 12000),
    };

    // Guesses: what you start with, and who guards the other two planets.
    public static readonly (ShipType, int)[] StartFleet = { (ShipType.Destroyer, 1), (ShipType.Flak, 2), (ShipType.Interceptor, 2) };
    public static readonly (ShipType, int)[] OreGuards = { (ShipType.Flak, 2), (ShipType.Interceptor, 2) };
    public static readonly (ShipType, int)[] SettledGuards = { (ShipType.Destroyer, 1), (ShipType.Flak, 1), (ShipType.Bomber, 3) };
}

public struct BuildItem { public ShipType Type; public float Left; }

/// <summary>One planet and the space around it.</summary>
public sealed class Planet
{
    public int Index { get; init; }
    public string Name { get; init; } = "";
    public PlanetKind Kind { get; init; }
    public Vector2 Position { get; init; }
    /// <summary>Where each lane leads: a planet, or -1 for off the map. Same order as the battle's gates.</summary>
    public int[] Lanes { get; init; } = Array.Empty<int>();
    public Battle Battle { get; init; } = null!;
    public bool Developed { get; internal set; }
    public List<BuildItem> Queue { get; } = new();
    /// <summary>Seconds a colony ship has spent landing here.</summary>
    public float Landing { get; internal set; }

    internal ComputerPlayer? Raid;
    internal float Quiet;
    internal bool WasFighting;

    public int Owner => Battle.PlanetOwner;
    public PlanetStats Stats => Rules.Of(Kind);
    public float Output => Developed ? 1 + Rules.DevelopGain : 1;

    public int Ships(int owner) { int n = 0; foreach (ref readonly var s in Battle.All) if (s.Active && s.Owner == owner) n++; return n; }
}

public readonly record struct Traveller(int Uid, ShipType Type, float Hull, float Shield);

/// <summary>Ships on their way along a lane.</summary>
public sealed class Fleet
{
    public byte Owner { get; init; }
    public int From { get; init; }   // -1 when it comes from off the map
    public int To { get; init; }
    public int Final { get; init; }
    public float Total { get; init; }
    public float Left { get; internal set; }
    public List<Traveller> Ships { get; } = new();
}

public enum GalaxyOrder : byte { Battle, Travel, Build, CancelBuild, Develop, Upgrade }

/// <summary>The only way a player changes the map. Battle orders travel inside one of these.</summary>
public sealed record GalaxyCommand(
    byte Player, GalaxyOrder Kind, int Planet, int To = -1, int[]? Ships = null, Command? Battle = null,
    ShipType Type = default, GunType? Gun = null, DefenceType? Defence = null, int Slot = -1, bool Queue = false);

public enum GalaxyEventKind : byte { RaidSpotted, Arrived, FightStarted, Cleared, Colonised, ColonyLost, Built, Won, Lost }
public readonly record struct GalaxyEvent(GalaxyEventKind Kind, int Planet, int Owner, int Number);

/// <summary>
/// Planets joined by lanes, with income, shipbuilding and colonies. Like the
/// battles inside it, it moves in fixed steps and changes only through commands.
/// Player 0 is the empire. Player 1 holds the other worlds and sends raids.
/// </summary>
public sealed class Galaxy
{
    public const float Dt = Battle.Dt;
    private const float GateDistance = Battle.SpaceRadius - 150;

    public IReadOnlyList<Planet> Planets { get; private set; } = Array.Empty<Planet>();
    public List<Fleet> Travelling { get; } = new();
    public List<GalaxyEvent> Events { get; } = new();
    public float Credits { get; private set; } = Rules.StartCredits;
    public float Ore { get; private set; } = Rules.StartOre;
    public int Tick { get; private set; }
    public float Time => Tick * Dt;
    public float HeldFor { get; private set; }
    public int Winner { get; private set; } = -1;
    public int RaidsSent { get; private set; }
    public float NextRaid { get; private set; } = Rules.FirstRaid;
    public int ShipsLost { get; private set; }
    public int ShipsKilled { get; private set; }

    /// <summary>The upgrades each side has.</summary>
    public Loadout[] Fits { get; } = { new() { Limit = 99 }, new() { Limit = 99 } };

    private readonly Random _random;
    private readonly List<GalaxyCommand> _pending = new();
    private readonly Dictionary<int, int> _finals = new();  // party, and the planet it is heading for
    private int _nextUid = 1, _nextParty = 1;

    private Galaxy(int seed) { _random = new Random(seed); }

    // ------------------------------------------------------------------- setup

    /// <summary>The corner of the full map that the design gives one side: a home, an ore world and a settled world.</summary>
    public static Galaxy ThreePlanets(int seed = 1)
    {
        var g = new Galaxy(seed);
        var at = new[] { new Vector2(-6400, 3400), new Vector2(-900, -5600), new Vector2(6400, 3000) };
        var names = new[] { "Haven", "Cinder", "Verity" };
        var kinds = new[] { PlanetKind.Home, PlanetKind.Ore, PlanetKind.Settled };
        var lanes = new[] { new[] { 1, 2 }, new[] { 0, 2, -1 }, new[] { 0, 1, -1 } };
        var outward = new[] { Vector2.Zero, new Vector2(-.35f, -1), new Vector2(1, .15f) };
        var planets = new List<Planet>();
        for (int i = 0; i < 3; i++)
        {
            var gates = lanes[i].Select(to => Vector2.Normalize(to < 0 ? outward[i] : at[to] - at[i]) * GateDistance).ToArray();
            planets.Add(new Planet
            {
                Index = i, Name = names[i], Kind = kinds[i], Position = at[i], Lanes = lanes[i],
                Battle = new Battle { Lasting = true, Gates = gates, WayOut = new[] { 0, gates.Length - 1 } },
            });
        }
        g.Planets = planets;
        planets[0].Battle.SetPlanet(0, planets[0].Stats.Hull);
        g.Station(planets[0], 0, Rules.StartFleet, new Vector2(700, -500), false);
        g.Station(planets[1], 1, Rules.OreGuards, new Vector2(-150, 640), true);
        g.Station(planets[2], 1, Rules.SettledGuards, new Vector2(-640, -150), true);
        return g;
    }

    private void Station(Planet p, byte owner, (ShipType type, int count)[] fleet, Vector2 centre, bool guard)
    {
        var list = new List<Traveller>();
        foreach (var (type, count) in fleet) for (int i = 0; i < count; i++) list.Add(Fresh(type));
        Deploy(p.Battle, owner, list, centre, MathF.Atan2(centre.Y, centre.X), guard);
    }

    private Traveller Fresh(ShipType t) => new(_nextUid++, t, float.MaxValue, float.MaxValue);

    /// <summary>Puts ships into space in rows, big ones in front. Returns their places.</summary>
    private static int[] Deploy(Battle b, byte owner, List<Traveller> ships, Vector2 centre, float facing, bool guard = false)
    {
        var fwd = Battle.Direction(facing);
        var side = new Vector2(-fwd.Y, fwd.X);
        var ids = new List<int>();
        float back = -60;
        foreach (var type in new[] { ShipType.Destroyer, ShipType.Flak, ShipType.Colony, ShipType.Bomber, ShipType.Interceptor })
        {
            var row = ships.Where(s => s.Type == type).ToList();
            float gap = Ships.Of(type).Radius * 2 + 32;
            for (int start = 0; start < row.Count; start += 8, back += gap)
                for (int k = 0, n = Math.Min(8, row.Count - start); k < n; k++)
                {
                    var s = row[start + k];
                    int id = b.Add(owner, type, centre - fwd * back + side * ((k - (n - 1) / 2f) * gap), facing, s.Uid);
                    if (s.Hull < b[id].Stats.Hull || s.Shield < b[id].Stats.Shield) b.Carry(id, MathF.Min(s.Hull, b[id].Stats.Hull), s.Shield);
                    if (guard) b.MakeGuard(id);
                    ids.Add(id);
                }
        }
        return ids.ToArray();
    }

    // ---------------------------------------------------------------- questions

    public (float credits, float ore) Income()
    {
        float c = 0, o = 0;
        foreach (var p in Planets) if (p.Owner == 0) { c += p.Stats.Credits * p.Output; o += p.Stats.Ore * p.Output; }
        return (c, o);
    }

    /// <summary>Supply in use, including ships on the way and ships being built.</summary>
    public int SupplyUsed()
    {
        int n = 0;
        foreach (var p in Planets)
        {
            foreach (ref readonly var s in p.Battle.All) if (s.Active && s.Owner == 0) n += s.Stats.Supply;
            foreach (var q in p.Queue) n += Ships.Of(q.Type).Supply;
        }
        foreach (var f in Travelling) if (f.Owner == 0) foreach (var s in f.Ships) n += Ships.Of(s.Type).Supply;
        return n;
    }

    public bool CanBuild(ShipType t) => WhyNot(t) == "";
    public string WhyNot(ShipType t)
    {
        var s = Ships.Of(t);
        if (Planets[0].Queue.Count >= Rules.QueueLength) return "The queue is full";
        if (SupplyUsed() + s.Supply > Rules.SupplyCap) return "Not enough supply";
        if (Credits < s.Credits) return "Not enough credits";
        return Ore < s.Ore ? "Not enough ore" : "";
    }

    public bool CanDevelop(int planet) => Planets[planet].Owner == 0 && !Planets[planet].Developed && Credits >= Rules.DevelopCost;
    public bool CanUpgrade => Credits >= Rules.UpgradeCredits && Ore >= Rules.UpgradeOre;

    /// <summary>The planets on the way, without the first. Empty when there is no route.</summary>
    public List<int> Route(int from, int to)
    {
        var came = new Dictionary<int, int> { [from] = -1 };
        var open = new Queue<int>();
        open.Enqueue(from);
        while (open.Count > 0)
        {
            int at = open.Dequeue();
            foreach (int next in Planets[at].Lanes)
                if (next >= 0 && came.TryAdd(next, at)) open.Enqueue(next);
        }
        var route = new List<int>();
        if (!came.ContainsKey(to)) return route;
        for (int at = to; at != from; at = came[at]) route.Insert(0, at);
        return route;
    }

    /// <summary>Where a retreating fleet goes: the nearest planet of its own, other than this one.</summary>
    public int Refuge(int from)
    {
        int best = -1, hops = 99;
        foreach (var p in Planets)
        {
            if (p.Index == from || p.Owner != 0) continue;
            int n = Route(from, p.Index).Count;
            if (n > 0 && n < hops) { hops = n; best = p.Index; }
        }
        return best;
    }

    /// <summary>The planet whose space holds most of these ships, or -1.</summary>
    public int Where(ICollection<int> uids)
    {
        int best = -1, most = 0;
        foreach (var p in Planets)
        {
            int n = 0;
            foreach (ref readonly var s in p.Battle.All) if (s.Active && uids.Contains(s.Uid)) n++;
            if (n > most) { most = n; best = p.Index; }
        }
        return best;
    }

    // ---------------------------------------------------------------- commands

    public void Submit(GalaxyCommand c) => _pending.Add(c);

    /// <summary>Carries out waiting commands without moving time, so that a paused player sees them.</summary>
    public void ApplyPending()
    {
        foreach (var c in _pending) Apply(c);
        _pending.Clear();
        foreach (var p in Planets) p.Battle.ApplyPending();
    }

    private void Apply(GalaxyCommand c)
    {
        if (c.Player != 0 || c.Planet < 0 || c.Planet >= Planets.Count || Winner >= 0) return;
        var p = Planets[c.Planet];
        switch (c.Kind)
        {
            case GalaxyOrder.Battle:
                // Leaving goes through Travel, which knows where the ships are heading.
                if (c.Battle is { } b && b.Player == c.Player && b.Kind != OrderKind.Retreat) p.Battle.Submit(b);
                break;
            case GalaxyOrder.Travel:
                if (c.Ships != null) Send(p, c.Player, c.Ships, c.To, c.Queue);
                break;
            case GalaxyOrder.Build:
                if (p.Kind != PlanetKind.Home || p.Owner != 0 || !Enum.IsDefined(c.Type) || !CanBuild(c.Type)) break;
                var s = Ships.Of(c.Type);
                Credits -= s.Credits; Ore -= s.Ore;
                p.Queue.Add(new BuildItem { Type = c.Type, Left = s.BuildSeconds });
                break;
            case GalaxyOrder.CancelBuild:
                if (c.Slot < 0 || c.Slot >= p.Queue.Count) break;
                var back = Ships.Of(p.Queue[c.Slot].Type);
                Credits += back.Credits; Ore += back.Ore;
                p.Queue.RemoveAt(c.Slot);
                break;
            case GalaxyOrder.Develop:
                if (!CanDevelop(c.Planet)) break;
                Credits -= Rules.DevelopCost;
                p.Developed = true;
                break;
            case GalaxyOrder.Upgrade:
                Upgrade(c);
                break;
        }
    }

    private void Upgrade(GalaxyCommand c)
    {
        if (!Enum.IsDefined(c.Type)) return;
        var fit = Fits[0];
        bool free;
        if (c.Gun is { } g && Enum.IsDefined(g))
        {
            free = g == GunType.Cannon;
            if (fit.Gun(c.Type) == g || !free && !CanUpgrade || !fit.Set(c.Type, g)) return;
        }
        else if (c.Defence is { } d && Enum.IsDefined(d))
        {
            free = d == DefenceType.Plain;
            if (fit.Defence(c.Type) == d || !free && !CanUpgrade || !fit.Set(c.Type, d)) return;
        }
        else return;
        if (!free) { Credits -= Rules.UpgradeCredits; Ore -= Rules.UpgradeOre; }
        foreach (var p in Planets) p.Battle.Refit(0, fit);
    }

    private void Send(Planet from, byte owner, int[] ships, int to, bool queue)
    {
        if (to < 0 || to >= Planets.Count || to == from.Index) return;
        var route = Route(from.Index, to);
        if (route.Count == 0) return;
        int party = _nextParty++;
        _finals[party] = to;
        from.Battle.Submit(new Command(owner, OrderKind.Retreat, ships, Target: Array.IndexOf(from.Lanes, route[0]), Queue: queue, Party: party));
    }

    // -------------------------------------------------------------------- time

    public void Step()
    {
        Events.Clear();
        ApplyPending();
        if (Winner >= 0) { foreach (var p in Planets) p.Battle.Events.Clear(); return; }

        var (c, o) = Income();
        Credits += c * Dt; Ore += o * Dt;
        foreach (var p in Planets)
        {
            Build(p);
            Raiders(p);
            p.Battle.Step();
            Leave(p);
            Colony(p);
            Watch(p);
        }
        Travel();
        Raids();
        Tick++;
        CheckEnd();
    }

    private void Build(Planet p)
    {
        if (p.Queue.Count == 0 || p.Owner != 0) return;
        var q = p.Queue[0];
        q.Left -= Dt;
        p.Queue[0] = q;
        if (q.Left > 0) return;
        p.Queue.RemoveAt(0);
        // It rises from the planet and takes the first free spot where the fleet gathers.
        var fwd = Vector2.Normalize(p.Battle.Gates[0] + p.Battle.Gates[1]);
        var side = new Vector2(-fwd.Y, fwd.X);
        float facing = MathF.Atan2(fwd.Y, fwd.X);
        var spot = fwd * 900;
        for (int i = 0; i < 48; i++)
        {
            var at = fwd * (900 - i / 8 * 125) + side * ((i % 8 + 1) / 2 * (i % 2 == 0 ? 1 : -1) * 120);
            if (at.Length() < 420) continue;
            bool taken = false;
            foreach (ref readonly var s in p.Battle.All) taken |= s.Active && (Vector2.Distance(s.Anchor, at) < 100 || Vector2.Distance(s.Pos, at) < 90);
            if (!taken) { spot = at; break; }
        }
        int id = p.Battle.Add(0, q.Type, Vector2.Normalize(spot) * (Battle.PlanetRadius + 70), facing, _nextUid++);
        p.Battle.Submit(new Command(0, OrderKind.Move, new[] { id }, spot, facing));
        Events.Add(new(GalaxyEventKind.Built, p.Index, 0, (int)q.Type));
    }

    private void Leave(Planet p)
    {
        Dictionary<(int, int, byte), Fleet>? groups = null;
        var b = p.Battle;
        foreach (var e in b.Events)
        {
            if (e.Kind == BattleEventKind.Destroyed) { if (b[e.Ship].Owner == 0) ShipsLost++; else ShipsKilled++; }
            if (e.Kind != BattleEventKind.Jumped) continue;
            var s = b[e.Ship];
            int to = p.Lanes[s.LeftBy];
            if (to < 0 || s.Owner == 1 && s.LeftWith == 0) continue; // fled for good
            groups ??= new();
            var key = (s.LeftBy, s.LeftWith, s.Owner);
            if (!groups.TryGetValue(key, out var f))
            {
                int final = _finals.TryGetValue(s.LeftWith, out int there) ? there : to;
                groups[key] = f = new Fleet { Owner = s.Owner, From = p.Index, To = to, Final = final, Total = Rules.JumpSeconds, Left = Rules.JumpSeconds };
                Travelling.Add(f);
            }
            f.Ships.Add(new(s.Uid, s.Type, s.Hull, s.Shield));
        }
    }

    private void Travel()
    {
        for (int i = 0; i < Travelling.Count; i++)
        {
            var f = Travelling[i];
            f.Left -= Dt;
            if (f.Left > 0) continue;
            Travelling.RemoveAt(i--);
            var p = Planets[f.To];
            int lane = Array.IndexOf(p.Lanes, f.From);
            var gate = p.Battle.Gates[lane];
            var inward = -Vector2.Normalize(gate);
            var ids = Deploy(p.Battle, f.Owner, f.Ships, gate + inward * 230, MathF.Atan2(inward.Y, inward.X));
            if (f.Owner == 1) p.Raid = null; // fresh raiders do not follow a beaten leader
            Events.Add(new(GalaxyEventKind.Arrived, p.Index, f.Owner, ids.Length));
            if (f.Final != f.To) Send(p, f.Owner, ids, f.Final, false);
        }
    }

    private static bool AnyEnemy(Planet p, int owner)
    {
        foreach (ref readonly var s in p.Battle.All) if (s.Active && s.Owner != owner) return true;
        return false;
    }

    /// <summary>A colony ship lands by itself on a free planet once no enemy is left.</summary>
    private void Colony(Planet p)
    {
        var b = p.Battle;
        if (p.Owner == 0 && b.PlanetHull <= 0)
        {
            b.SetPlanet(-1, 0);
            p.Developed = false;
            p.Queue.Clear();
            Events.Add(new(GalaxyEventKind.ColonyLost, p.Index, 0, 0));
        }
        if (p.Owner >= 0 || AnyEnemy(p, 0)) { p.Landing = 0; return; }
        for (int i = 0; i < b.Count; i++)
        {
            if (!b[i].Active || b[i].Type != ShipType.Colony) continue;
            if (b[i].Pos.Length() > Battle.PlanetRadius + 130)
            {
                p.Landing = 0;
                if (b.OrdersOf(i).Count == 0) b.Submit(new Command(0, OrderKind.Move, new[] { i }, b[i].Pos / b[i].Pos.Length() * (Battle.PlanetRadius + 90)));
                return;
            }
            p.Landing += Dt;
            if (p.Landing < Rules.LandSeconds) return;
            p.Landing = 0;
            b.Remove(i);
            b.SetPlanet(0, p.Stats.Hull);
            Events.Add(new(GalaxyEventKind.Colonised, p.Index, 0, 0));
            return;
        }
        p.Landing = 0;
    }

    private void Watch(Planet p)
    {
        bool us = false, them = false;
        foreach (ref readonly var s in p.Battle.All) if (s.Active) { if (s.Owner == 0) us = true; else them = true; }
        bool fighting = them && (us || p.Owner == 0);
        if (fighting && !p.WasFighting) Events.Add(new(GalaxyEventKind.FightStarted, p.Index, 0, 0));
        if (p.WasFighting && !them) Events.Add(new(GalaxyEventKind.Cleared, p.Index, 0, 0));
        p.WasFighting = fighting;
    }

    // ------------------------------------------------------------------- raids

    private void Raids()
    {
        NextRaid -= Dt;
        if (NextRaid > 0) return;
        NextRaid = Rules.RaidEvery;
        var doors = Planets.Where(p => p.Lanes.Contains(-1)).ToList();
        var held = doors.Where(p => p.Owner == 0).ToList();
        if (held.Count > 0) doors = held;
        var to = doors[_random.Next(doors.Count)];
        var f = new Fleet { Owner = 1, From = -1, To = to.Index, Final = to.Index, Total = Rules.RaidApproach, Left = Rules.RaidApproach };
        int supply = Rules.RaidSupply(RaidsSent);
        var mix = new[] { ShipType.Destroyer, ShipType.Flak, ShipType.Interceptor, ShipType.Bomber, ShipType.Destroyer };
        while (supply >= 2)
        {
            var t = mix[_random.Next(mix.Length)];
            if (Ships.Of(t).Supply > supply) t = ShipType.Interceptor;
            supply -= Ships.Of(t).Supply;
            f.Ships.Add(Fresh(t));
        }
        Travelling.Add(f);
        RaidsSent++;
        if (RaidsSent >= 3) // guess: from the third raid on, each brings one more upgrade
        {
            Fits[1].AddRandom(_random);
            foreach (var p in Planets) p.Battle.Refit(1, Fits[1]);
        }
        Events.Add(new(GalaxyEventKind.RaidSpotted, to.Index, 1, f.Ships.Count));
    }

    /// <summary>Raiders fight the ships they meet, then bombard the colony, then move on.</summary>
    private void Raiders(Planet p)
    {
        if (Tick % Battle.TicksPerSecond != 0) return;
        var b = p.Battle;
        var raiders = new List<int>();
        bool prey = false, leaving = false;
        for (int i = 0; i < b.Count; i++)
        {
            if (!b[i].Active) continue;
            if (b[i].Owner == 0) { prey = true; continue; }
            if (b[i].Guard) continue;
            bool going = b.OrdersOf(i).Count > 0 && b.OrdersOf(i)[0].Kind == OrderKind.Retreat;
            leaving |= going;
            if (!going) raiders.Add(i);
        }
        if (raiders.Count == 0) { if (!leaving) p.Raid = null; p.Quiet = 0; return; }
        if (prey)
        {
            p.Quiet = 0;
            (p.Raid ??= new ComputerPlayer(1, 0)).Think(b);
            return;
        }
        p.Raid = null;
        if (p.Owner == 0)
        {
            p.Quiet = 0;
            var idle = raiders.Where(i => b.OrdersOf(i).Count == 0 || b.OrdersOf(i)[0].Kind != OrderKind.Bombard).ToArray();
            if (idle.Length > 0) b.Submit(new Command(1, OrderKind.Bombard, idle));
            return;
        }
        if (++p.Quiet < 5) return;
        p.Quiet = 0;
        int next = Refuge(p.Index);
        if (next >= 0) Send(p, 1, raiders.ToArray(), next, false);
    }

    private void CheckEnd()
    {
        bool all = true;
        foreach (var p in Planets) all &= p.Owner == 0;
        HeldFor = all ? HeldFor + Dt : 0;
        if (Planets[0].Owner != 0) Winner = 1;
        else if (HeldFor >= Rules.HoldSeconds) Winner = 0;
        if (Winner >= 0) Events.Add(new(Winner == 0 ? GalaxyEventKind.Won : GalaxyEventKind.Lost, 0, 0, 0));
    }

    /// <summary>A fingerprint of the whole state, to check that two runs match exactly.</summary>
    public ulong Fingerprint()
    {
        ulong h = 14695981039346656037;
        void Mix(ulong v) { h = (h ^ v) * 1099511628211; }
        foreach (var p in Planets) { Mix(p.Battle.Fingerprint()); Mix((ulong)p.Queue.Count); Mix(p.Developed ? 1u : 0u); }
        Mix(BitConverter.SingleToUInt32Bits(Credits)); Mix(BitConverter.SingleToUInt32Bits(Ore));
        foreach (var f in Travelling) { Mix((ulong)f.To); Mix(BitConverter.SingleToUInt32Bits(f.Left)); foreach (var s in f.Ships) Mix((ulong)s.Uid); }
        return h;
    }
}
