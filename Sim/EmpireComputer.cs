using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceGame.Sim;

/// <summary>
/// Plays the empire side with the same commands as a person. Tests use it to see
/// whether a match can be won; it is a start for the full match's opponent.
/// </summary>
public sealed class EmpireComputer
{
    private readonly ComputerPlayer?[] _leaders = new ComputerPlayer?[16];
    private int _built;
    private static readonly ShipType[] Plan = { ShipType.Destroyer, ShipType.Flak, ShipType.Bomber, ShipType.Interceptor, ShipType.Destroyer, ShipType.Interceptor };

    public void Think(Galaxy g)
    {
        if (g.Winner >= 0 || g.Tick % Battle.TicksPerSecond != 0) return;
        Spend(g);
        Command(g);
    }

    private static int Colonies(Galaxy g) =>
        g.Planets.Sum(p => Count(p, 0, true) + p.Queue.Count(q => q.Type == ShipType.Colony)) + g.Travelling.Sum(f => f.Ships.Count(s => s.Type == ShipType.Colony));

    private static int Count(Planet p, int owner, bool colony)
    {
        int n = 0;
        foreach (ref readonly var s in p.Battle.All) if (s.Active && s.Owner == owner && s.Type == ShipType.Colony == colony) n++;
        return n;
    }

    private void Spend(Galaxy g)
    {
        int free = g.Planets.Count(p => p.Owner < 0);
        bool open = g.Planets.Any(p => p.Owner < 0 && Count(p, 1, false) == 0);
        if (free > Colonies(g) && (open || g.Time < 1) && Colonies(g) == 0)
        {
            if (g.CanBuild(ShipType.Colony)) g.Submit(new(0, GalaxyOrder.Build, 0, Type: ShipType.Colony));
            return; // save for it
        }
        if (free == 0)
            foreach (var p in g.Planets)
                if (g.CanDevelop(p.Index) && g.Credits > 450) { g.Submit(new(0, GalaxyOrder.Develop, p.Index)); return; }
        if (free == 0 && g.CanUpgrade && g.SupplyUsed() > 45)
        {
            foreach (var t in new[] { ShipType.Destroyer, ShipType.Flak })
            {
                if (g.Fits[0].Defence(t) == DefenceType.Plain) { g.Submit(new(0, GalaxyOrder.Upgrade, 0, Type: t, Defence: DefenceType.Shields)); return; }
                if (g.Fits[0].Gun(t) == GunType.Cannon) { g.Submit(new(0, GalaxyOrder.Upgrade, 0, Type: t, Gun: GunType.Plasma)); return; }
            }
        }
        var next = Plan[_built % Plan.Length];
        if (g.Planets[0].Queue.Count < 2 && g.CanBuild(next)) { _built++; g.Submit(new(0, GalaxyOrder.Build, 0, Type: next)); }
    }

    private void Command(Galaxy g)
    {
        // The next place that needs the fleet: a raid, then an enemy in a colony, then guards.
        var raid = g.Travelling.Where(f => f.Owner == 1).OrderBy(f => f.Left).FirstOrDefault();
        var hurt = g.Planets.FirstOrDefault(p => p.Owner == 0 && Count(p, 1, false) > 0);
        int goal = hurt?.Index ?? raid?.To ?? g.Planets.Where(p => p.Owner < 0 && Count(p, 1, false) > 0).Select(p => p.Index).DefaultIfEmpty(-1).First();
        float need = goal < 0 ? 0 : g.Planets[goal].Battle.Strength(1) + (raid?.Ships.Sum(s => Ships.Of(s.Type).Supply) ?? 0);

        foreach (var p in g.Planets)
        {
            var b = p.Battle;
            bool foes = Count(p, 1, false) > 0;
            if (!foes) _leaders[p.Index] = null;
            else if (b.Strength(0) > 0 && !(p.Owner < 0 && b.Strength(0) < 1)) (_leaders[p.Index] ??= new ComputerPlayer(0, 0)).Think(b);

            var war = new List<int>(); var land = new List<int>();
            for (int i = 0; i < b.Count; i++)
                if (b[i].Active && b[i].Owner == 0 && b.OrdersOf(i).Count == 0) (b[i].Type == ShipType.Colony ? land : war).Add(i);
            var target = g.Planets.FirstOrDefault(q => q.Owner < 0 && Count(q, 1, false) == 0);
            if (land.Count > 0 && target != null && target != p) g.Submit(new(0, GalaxyOrder.Travel, p.Index, target.Index, land.ToArray()));
            if (foes || war.Count == 0 || goal < 0 || goal == p.Index) continue;
            if (b.Strength(0) >= need * 1.1f || g.Planets[goal].Battle.Strength(0) > 0 || g.Planets[goal].Owner == 0 && b.Strength(0) > need * 0.6f)
                g.Submit(new(0, GalaxyOrder.Travel, p.Index, goal, war.ToArray()));
        }
    }
}
