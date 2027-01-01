using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpaceGame.Sim;

/// <summary>
/// A simple opponent. It sees the same battle as the player and can only send the
/// same commands. Once a second it gives each kind of ship the job it is good at.
/// </summary>
public sealed class ComputerPlayer
{
    private readonly byte _me;
    private readonly float _patience;
    private Vector2 _sentTo = new(float.MaxValue, 0);
    private bool _withdrawing;

    /// <param name="patience">Seconds it waits before it sets off.</param>
    public ComputerPlayer(byte me, float patience = 6) { _me = me; _patience = patience; }

    public void Think(Battle b)
    {
        if (b.Winner >= 0 || _withdrawing || b.Tick % Battle.TicksPerSecond != 0) return;

        var mine = new List<int>();
        var theirs = new List<int>();
        for (int i = 0; i < b.Count; i++)
            if (b[i].Active) (b[i].Owner == _me ? mine : theirs).Add(i);
        if (mine.Count == 0 || theirs.Count == 0) return;

        float gap = float.MaxValue;
        foreach (int i in mine) foreach (int e in theirs) gap = MathF.Min(gap, Vector2.Distance(b[i].Pos, b[e].Pos));

        if (b.Time < _patience && gap > 900) return;

        if (b.Strength(_me) < b.Strength(1 - _me) * 0.3f && mine.Count > 1)
        {
            b.Submit(new Command(_me, OrderKind.Retreat, mine.ToArray()));
            _withdrawing = true;
            return;
        }

        if (gap > 800)
        {
            var middle = Vector2.Zero;
            foreach (int e in theirs) middle += b[e].Pos;
            middle /= theirs.Count;
            if (Vector2.Distance(middle, _sentTo) < 250) return;
            _sentTo = middle;
            mine.RemoveAll(i => Retreating(b, i));
            if (mine.Count > 0) b.Submit(new Command(_me, OrderKind.AttackMove, mine.ToArray(), middle));
            return;
        }

        // Warships press the nearest part of the enemy fleet together. Wings stay with
        // them until the gun line is in range, so flak does not meet them alone.
        bool gunsInRange = false, haveWarships = false;
        foreach (int i in mine)
        {
            if (b[i].Stats.IsWing || Retreating(b, i)) continue;
            haveWarships = true;
            foreach (int e in theirs)
                if (Vector2.Distance(b[i].Pos, b[e].Pos) < b[i].Stats.Range * 1.1f) gunsInRange = true;
        }

        var line = new List<int>();
        foreach (int i in mine)
        {
            if (Retreating(b, i)) continue;
            var s = b[i];
            if (s.Type == ShipType.Destroyer && s.Hull < s.Stats.Hull * 0.2f && mine.Count > 4)
            {
                b.Submit(new Command(_me, OrderKind.Retreat, new[] { i }));
                continue;
            }
            bool free = s.Stats.IsWing && (gunsInRange || !haveWarships);
            if (!free) { line.Add(i); continue; }

            int current = b.OrdersOf(i).Count > 0 && b.OrdersOf(i)[0].Kind == OrderKind.Attack ? b.OrdersOf(i)[0].Target : -1;
            int best = -1;
            float bestScore = 0;
            foreach (int e in theirs)
            {
                float score = Score(b, in s, e, theirs) * (e == current ? 1.35f : 1);
                if (score > bestScore) { bestScore = score; best = e; }
            }
            if (best >= 0 && best != current)
                b.Submit(new Command(_me, OrderKind.Attack, new[] { i }, Target: best));
        }

        if (line.Count == 0) return;
        var centre = Vector2.Zero;
        foreach (int i in line) centre += b[i].Pos;
        centre /= line.Count;
        int closest = theirs[0];
        foreach (int e in theirs)
            if (Vector2.Distance(b[e].Pos, centre) < Vector2.Distance(b[closest].Pos, centre)) closest = e;
        bool idle = line.Exists(i => b.OrdersOf(i).Count == 0 && b[i].Chasing < 0);
        if (!idle && Vector2.Distance(b[closest].Pos, _sentTo) < 400) return;
        _sentTo = b[closest].Pos;
        b.Submit(new Command(_me, OrderKind.AttackMove, line.ToArray(), _sentTo));
    }

    private static bool Retreating(Battle b, int i) =>
        b.OrdersOf(i).Count > 0 && b.OrdersOf(i)[0].Kind == OrderKind.Retreat;

    private static float Score(Battle b, in Ship s, int target, List<int> theirs)
    {
        var e = b[target];
        float liking = s.Stats.Against(e.Stats.Class);
        if (s.Type == ShipType.Interceptor && e.Type == ShipType.Bomber) liking *= 2;
        if (s.Type == ShipType.Destroyer && e.Type == ShipType.Flak) liking *= 1.4f;
        if (s.Type == ShipType.Bomber && e.Type == ShipType.Destroyer) liking *= 1.5f;
        if (s.Stats.IsWing)
        {
            // Wings prefer targets that flak does not cover.
            int cover = 0;
            foreach (int f in theirs)
                if (f != target && b[f].Type == ShipType.Flak && Vector2.Distance(b[f].Pos, e.Pos) < 320) cover++;
            liking /= 1 + cover * 0.35f;
        }
        float near = 1 / (1 + Vector2.Distance(e.Pos, s.Pos) / 500);
        return liking * near * (1.25f - 0.25f * e.Hull / e.Stats.Hull);
    }
}
