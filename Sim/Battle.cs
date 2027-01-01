using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpaceGame.Sim;

public enum ShipStatus : byte { Fighting, Destroyed, Escaped }

public struct Ship
{
    public int Uid;             // stays with the ship when it moves to another planet
    public bool Guard;          // holds its planet and takes no part in raids
    public int LeftBy;          // lane it escaped through
    public int LeftWith;        // the party it escaped with, or 0
    public int FreeAt;          // tick from which a lost ship's place may be used again
    public byte Owner;
    public ShipType Type;
    public ShipStatus Status;
    public Vector2 Pos, PrevPos;
    public float Heading, PrevHeading;
    public float Speed;
    public ShipStats Stats;     // with this side's upgrades
    public float Hull;
    public float Shield;
    public float SinceHit;      // seconds
    public float Cooldown;
    public float JumpCharge;    // seconds spent charging at the lane
    public Vector2 Anchor;      // where an idle ship belongs
    public float AnchorFacing;
    public int Chasing;         // enemy this ship chose to engage by itself, or -1
    public int Aim;             // enemy its weapon is pointed at, or -1
    public float BreakTime;     // wings: time left flying clear after an attack run
    public float BreakSide;

    public readonly bool Active => Status == ShipStatus.Fighting;
    public readonly Vector2 Forward => Battle.Direction(Heading);
}

public struct Shot
{
    public int From, Target;
    public ShipType Weapon;
    public Vector2 Start;
    public float Damage, Time, Duration;
}

/// <summary>
/// One battle around one planet. It knows nothing about Godot, moves in fixed
/// steps and changes only through <see cref="Command"/>s, so the same code can
/// later run on a server.
/// </summary>
public sealed class Battle
{
    public const int TicksPerSecond = 20;
    public const float Dt = 1f / TicksPerSecond;
    public const float SpaceRadius = 2000;
    public const float PlanetRadius = 260;
    public const float GateRadius = 300;
    public const float JumpSeconds = 5;
    public const int MaxQueue = 16;
    private const float PlanetClearance = PlanetRadius + 70;
    private const float ChaseDistance = 450;  // beyond weapon range
    private const float LeashDistance = 900;

    private static readonly Vector2[] TwoSides = { new(-SpaceRadius + 150, 0), new(SpaceRadius - 150, 0) };

    /// <summary>Where each lane leaves this planet's space.</summary>
    public Vector2[] Gates { get; init; } = TwoSides;
    /// <summary>The lane each side takes when it retreats without naming one.</summary>
    public int[] WayOut { get; init; } = { 0, 1 };
    /// <summary>On the map a planet's space goes on after a fight, and ships come and go.</summary>
    public bool Lasting { get; init; }

    public const float RepairDelay = 8;        // seconds without a hit
    public const float RepairRate = 0.015f;    // of the hull, each second, at a planet of one's own
    public const float PlanetRepairRate = 0.004f;
    /// <summary>-1 when nobody has a colony here.</summary>
    public int PlanetOwner { get; private set; } = -1;
    public float PlanetHull { get; private set; }
    public float PlanetMaxHull { get; private set; }
    public float PlanetSinceHit { get; private set; } = 1000;

    private Ship[] _ships = new Ship[64];
    private List<Order>[] _orders;
    private readonly List<Command> _pending = new();

    public int Count { get; private set; }
    public int Tick { get; private set; }
    public float Time => Tick * Dt;
    /// <summary>-1 while fighting, 0 or 1 for a winner, 2 for a draw.</summary>
    public int Winner { get; private set; } = -1;
    public List<Shot> Shots { get; } = new();
    public List<BattleEvent> Events { get; } = new();
    public ReadOnlySpan<Ship> All => _ships.AsSpan(0, Count);

    private readonly ShipStats[,] _stats = new ShipStats[2, Ships.TypeCount];

    public Battle(Loadout? left = null, Loadout? right = null)
    {
        for (int t = 0; t < Ships.TypeCount; t++)
        {
            _stats[0, t] = (left ?? new Loadout()).Apply((ShipType)t);
            _stats[1, t] = (right ?? new Loadout()).Apply((ShipType)t);
        }
        _orders = new List<Order>[64];
    }

    public ref readonly Ship this[int id] => ref _ships[id];
    public IReadOnlyList<Order> OrdersOf(int id) => _orders[id];
    public static Vector2 Direction(float a) => new(MathF.Cos(a), MathF.Sin(a));

    public void SetPlanet(int owner, float hull) { PlanetOwner = owner; PlanetHull = PlanetMaxHull = hull; PlanetSinceHit = 1000; }

    /// <summary>Gives a side new upgrades, also on ships already here. New shields start empty.</summary>
    public void Refit(byte owner, Loadout fit)
    {
        for (int t = 0; t < Ships.TypeCount; t++) _stats[owner, t] = fit.Apply((ShipType)t);
        for (int i = 0; i < Count; i++)
        {
            ref var s = ref _ships[i];
            if (!s.Active || s.Owner != owner) continue;
            s.Stats = _stats[owner, (int)s.Type];
            s.Shield = MathF.Min(s.Shield, s.Stats.Shield);
        }
    }

    public void Carry(int id, float hull, float shield) { _ships[id].Hull = hull; _ships[id].Shield = MathF.Min(shield, _ships[id].Stats.Shield); }
    public void MakeGuard(int id) => _ships[id].Guard = true;

    /// <summary>Takes a ship out of space without a fight, as when a colony ship lands.</summary>
    public void Remove(int id) => Gone(ref _ships[id], ShipStatus.Escaped);

    private void Gone(ref Ship s, ShipStatus how) { s.Status = how; s.FreeAt = Tick + TicksPerSecond * 5; }

    /// <summary>A place left by a ship that is gone, once nothing refers to it any more.</summary>
    private int FreePlace()
    {
        if (!Lasting) return -1;
        for (int i = 0; i < Count; i++)
        {
            if (_ships[i].Active || Tick < _ships[i].FreeAt) continue;
            bool used = false;
            foreach (var shot in Shots) used |= shot.From == i || shot.Target == i;
            if (used) continue;
            for (int k = 0; k < Count; k++)
            {
                if (_ships[k].Chasing == i) _ships[k].Chasing = -1;
                if (_ships[k].Aim == i) _ships[k].Aim = -1;
                _orders[k].RemoveAll(o => o.Kind == OrderKind.Attack && o.Target == i);
            }
            _pending.RemoveAll(c => c.Kind == OrderKind.Attack && c.Target == i);
            return i;
        }
        return -1;
    }

    public int Add(byte owner, ShipType type, Vector2 pos, float heading, int uid = -1)
    {
        int id = FreePlace();
        if (id < 0)
        {
            id = Count++;
            if (id == _ships.Length)
            {
                Array.Resize(ref _ships, id * 2);
                Array.Resize(ref _orders, id * 2);
            }
        }
        var stats = _stats[owner, (int)type];
        _ships[id] = new Ship
        {
            Uid = uid < 0 ? id : uid, LeftBy = -1,
            Owner = owner, Type = type, Pos = pos, PrevPos = pos, Heading = heading, PrevHeading = heading,
            Stats = stats, Hull = stats.Hull, Shield = stats.Shield, SinceHit = 1000, Anchor = pos, AnchorFacing = heading, Chasing = -1, Aim = -1,
            BreakSide = id % 2 == 0 ? 1 : -1,
            Cooldown = id % 7 * 0.1f, // so a fleet does not fire as one
        };
        _orders[id] = new List<Order>();
        return id;
    }

    public void Submit(Command c) => _pending.Add(c);

    /// <summary>
    /// Carries out waiting commands without moving time. Step does this too; calling
    /// it early only lets a paused player see their orders, and cannot change the result.
    /// </summary>
    public void ApplyPending()
    {
        foreach (var c in _pending) Apply(c);
        _pending.Clear();
    }

    public void Step()
    {
        Events.Clear();
        ApplyPending();
        if (Winner >= 0) return;
        for (int i = 0; i < Count; i++)
        {
            ref var s = ref _ships[i];
            s.PrevPos = s.Pos;
            s.PrevHeading = s.Heading;
        }
        for (int i = 0; i < Count; i++)
        {
            ref var s = ref _ships[i];
            if (!s.Active) continue;
            s.SinceHit += Dt;
            if (s.Shield < s.Stats.Shield && s.SinceHit >= Loadout.ShieldDelay)
                s.Shield = MathF.Min(s.Stats.Shield, s.Shield + s.Stats.Shield * Loadout.ShieldRecharge * Dt);
            if (PlanetOwner == s.Owner && s.SinceHit >= RepairDelay && s.Hull < s.Stats.Hull)
                s.Hull = MathF.Min(s.Stats.Hull, s.Hull + s.Stats.Hull * RepairRate * Dt);
            Think(i);
        }
        Jump();
        PlanetSinceHit += Dt;
        if (PlanetOwner >= 0 && PlanetSinceHit >= RepairDelay) PlanetHull = MathF.Min(PlanetMaxHull, PlanetHull + PlanetMaxHull * PlanetRepairRate * Dt);
        Separate();
        for (int i = 0; i < Count; i++)
            if (_ships[i].Active) Fire(i);
        MoveShots();
        Tick++;
        CheckWinner();
    }

    // ---------------------------------------------------------------- commands

    private void Apply(Command c)
    {
        if (c.Player > 1 || c.Ships is null || !Enum.IsDefined(c.Kind)) return;
        if (!float.IsFinite(c.Point.X) || !float.IsFinite(c.Point.Y)) return;
        if (c.Facing is { } given && !float.IsFinite(given)) return;
        if (c.Kind == OrderKind.Attack && (c.Target < 0 || c.Target >= Count
            || !_ships[c.Target].Active || _ships[c.Target].Owner == c.Player)) return;
        if (c.Kind == OrderKind.Bombard && (PlanetOwner < 0 || PlanetOwner == c.Player)) return;
        int gate = c.Target < 0 ? WayOut[c.Player] : c.Target;
        if (c.Kind == OrderKind.Retreat && gate >= Gates.Length) return;

        var ids = new List<int>();
        foreach (int id in c.Ships)
            if (id >= 0 && id < Count && _ships[id].Active && _ships[id].Owner == c.Player && !ids.Contains(id)
                && (_ships[id].Stats.Armed || c.Kind is not (OrderKind.Attack or OrderKind.Bombard)))
                ids.Add(id);
        if (ids.Count == 0) return;

        var order = new Order { Kind = c.Kind, Point = c.Point, Facing = float.NaN, Target = c.Target, Party = Math.Max(0, c.Party), SpeedLimit = float.MaxValue };
        Vector2[]? slots = null;
        if (c.Kind is OrderKind.Move or OrderKind.AttackMove)
        {
            var from = Vector2.Zero;
            foreach (int id in ids)
            {
                from += c.Queue && _orders[id].Count > 0 && _orders[id][^1].Kind is OrderKind.Move or OrderKind.AttackMove
                    ? _orders[id][^1].Point : _ships[id].Pos;
                order.SpeedLimit = MathF.Min(order.SpeedLimit, _ships[id].Stats.MaxSpeed);
            }
            from /= ids.Count;
            var along = c.Point - from;
            order.Facing = c.Facing ?? (along.LengthSquared() > 1 ? MathF.Atan2(along.Y, along.X) : _ships[ids[0]].Heading);
            slots = Formation(ids, c.Point, order.Facing);
        }
        else if (c.Kind == OrderKind.Retreat)
        {
            order.Target = gate;
            order.Point = Gates[gate];
            order.Facing = MathF.Atan2(order.Point.Y, order.Point.X);
            // A party also flies to the lane at one speed.
            if (c.Party > 0) foreach (int id in ids) order.SpeedLimit = MathF.Min(order.SpeedLimit, _ships[id].Stats.MaxSpeed);
            slots = Formation(ids, order.Point, order.Facing);
            // Keep every slot well inside the lane, however large the fleet.
            for (int i = 0; i < slots.Length; i++)
            {
                var off = slots[i] - order.Point;
                float max = GateRadius * 0.7f;
                if (off.Length() > max) slots[i] = order.Point + Vector2.Normalize(off) * max;
            }
        }

        for (int i = 0; i < ids.Count; i++)
        {
            int id = ids[i];
            ref var s = ref _ships[id];
            var queue = _orders[id];
            if (!c.Queue || c.Kind == OrderKind.Stop)
            {
                queue.Clear();
                s.Chasing = -1;
                s.JumpCharge = 0;
            }
            if (c.Kind == OrderKind.Stop)
            {
                s.Anchor = KeepInside(s.Pos);
                s.AnchorFacing = s.Heading;
                continue;
            }
            if (queue.Count >= MaxQueue) continue;
            if (slots != null) order.Point = slots[i];
            queue.Add(order);
        }
    }

    /// <summary>Destroyers in front, flak behind them, wings at the back; returns a place for each ship.</summary>
    private Vector2[] Formation(List<int> ids, Vector2 centre, float facing)
    {
        var result = new Vector2[ids.Count];
        if (ids.Count == 1) { result[0] = KeepInside(centre); return result; }
        var fwd = Direction(facing);
        var side = new Vector2(-fwd.Y, fwd.X);
        var places = new List<(int index, float across, float back)>();
        float back = 0;
        foreach (var type in new[] { ShipType.Destroyer, ShipType.Flak, ShipType.Colony, ShipType.Bomber, ShipType.Interceptor })
        {
            var members = new List<int>();
            for (int i = 0; i < ids.Count; i++) if (_ships[ids[i]].Type == type) members.Add(i);
            // Ships keep their left-to-right order so that they do not cross.
            members.Sort((a, b) =>
            {
                int byside = Vector2.Dot(_ships[ids[a]].Pos, side).CompareTo(Vector2.Dot(_ships[ids[b]].Pos, side));
                return byside != 0 ? byside : ids[a].CompareTo(ids[b]);
            });
            float gap = Ships.Of(type).Radius * 2 + 32;
            for (int start = 0; start < members.Count; start += 8)
            {
                int n = Math.Min(8, members.Count - start);
                for (int k = 0; k < n; k++) places.Add((members[start + k], (k - (n - 1) / 2f) * gap, back));
                back += gap;
            }
        }
        float middle = 0;
        foreach (var p in places) middle += p.back;
        middle /= places.Count;
        foreach (var p in places) result[p.index] = KeepInside(centre + side * p.across - fwd * (p.back - middle));
        return result;
    }

    private static Vector2 KeepInside(Vector2 p)
    {
        float d = p.Length();
        if (d > SpaceRadius - 40) return p / d * (SpaceRadius - 40);
        if (d < PlanetClearance + 20) return d < 1 ? new Vector2(-PlanetClearance - 20, 0) : p / d * (PlanetClearance + 20);
        return p;
    }

    // ---------------------------------------------------------------- behaviour

    private void Think(int id)
    {
        ref var s = ref _ships[id];
        var queue = _orders[id];
        var st = s.Stats;

        while (queue.Count > 0 && (queue[0].Kind == OrderKind.Attack && !_ships[queue[0].Target].Active
            || queue[0].Kind == OrderKind.Bombard && (PlanetOwner < 0 || PlanetOwner == s.Owner)))
            FinishOrder(ref s, queue);

        if (queue.Count == 0)
        {
            Retarget(id, ref s, st, s.Anchor);
            if (s.Chasing >= 0) Engage(ref s, st, s.Chasing);
            else Travel(ref s, st, s.Anchor, s.AnchorFacing, st.MaxSpeed);
            return;
        }

        var o = queue[0];
        switch (o.Kind)
        {
            case OrderKind.Attack:
                Engage(ref s, st, o.Target);
                break;
            case OrderKind.AttackMove:
                Retarget(id, ref s, st, null);
                if (s.Chasing >= 0) Engage(ref s, st, s.Chasing);
                else if (Travel(ref s, st, o.Point, o.Facing, o.SpeedLimit)) FinishOrder(ref s, queue);
                break;
            case OrderKind.Move:
                if (Travel(ref s, st, o.Point, o.Facing, o.SpeedLimit)) FinishOrder(ref s, queue);
                break;
            case OrderKind.Bombard:
                Bombard(ref s, st);
                break;
            case OrderKind.Retreat:
                Travel(ref s, st, o.Point, o.Facing, o.SpeedLimit);
                if (Vector2.Distance(s.Pos, Gates[o.Target]) < GateRadius)
                {
                    if (s.JumpCharge == 0) Events.Add(new(BattleEventKind.JumpStarted, id, -1, s.Pos, s.Pos, 0));
                    s.JumpCharge = MathF.Min(JumpSeconds, s.JumpCharge + Dt);
                }
                else s.JumpCharge = 0;
                break;
        }
    }

    /// <summary>Runs after every ship has moved, so that a whole party leaves in the same step.</summary>
    private void Jump()
    {
        for (int i = 0; i < Count; i++)
        {
            ref var s = ref _ships[i];
            if (!s.Active || s.JumpCharge < JumpSeconds || _orders[i].Count == 0 || _orders[i][0].Kind != OrderKind.Retreat) continue;
            var o = _orders[i][0];
            if (o.Party > 0 && !PartyReady(o.Party, s.Owner)) continue;
            Gone(ref s, ShipStatus.Escaped);
            s.LeftBy = o.Target;
            s.LeftWith = o.Party;
            Events.Add(new(BattleEventKind.Jumped, i, -1, s.Pos, s.Pos, 0));
        }
    }

    /// <summary>True when every ship of the party is charged, or has already gone.</summary>
    private bool PartyReady(int party, byte owner)
    {
        for (int i = 0; i < Count; i++)
        {
            if (!_ships[i].Active || _ships[i].Owner != owner || _ships[i].JumpCharge >= JumpSeconds) continue;
            foreach (var o in _orders[i]) if (o.Party == party) return false;
        }
        return true;
    }

    private static void FinishOrder(ref Ship s, List<Order> queue)
    {
        var done = queue[0];
        queue.RemoveAt(0);
        s.Chasing = -1;
        bool moved = done.Kind is OrderKind.Move or OrderKind.AttackMove;
        s.Anchor = moved ? done.Point : KeepInside(s.Pos);
        s.AnchorFacing = moved ? done.Facing : s.Heading;
    }

    /// <summary>Picks an enemy worth leaving position for. With a leash, ships do not wander off.</summary>
    private void Retarget(int id, ref Ship s, ShipStats st, Vector2? leash)
    {
        if (s.Chasing >= 0 && (!_ships[s.Chasing].Active
            || leash is { } a && Vector2.Distance(_ships[s.Chasing].Pos, a) > LeashDistance)) s.Chasing = -1;
        if ((Tick + id) % 10 != 0) return;
        float best = s.Chasing >= 0 ? Worth(in s, st, s.Chasing) * 1.3f : 0;
        for (int i = 0; i < Count; i++)
        {
            ref var e = ref _ships[i];
            if (!e.Active || e.Owner == s.Owner) continue;
            if (Vector2.Distance(e.Pos, s.Pos) > st.Range + ChaseDistance) continue;
            if (leash is { } from && Vector2.Distance(e.Pos, from) > LeashDistance) continue;
            float w = Worth(in s, st, i);
            if (w > best) { best = w; s.Chasing = i; }
        }
    }

    /// <summary>How good a target is: mostly how well the weapon works on it, then closeness and damage.</summary>
    private float Worth(in Ship s, ShipStats st, int target)
    {
        ref var e = ref _ships[target];
        float near = 1 / (1 + Vector2.Distance(e.Pos, s.Pos) / (st.Range + 150));
        return st.Against(e.Stats.Class) * near * (1.3f - 0.3f * e.Hull / e.Stats.Hull);
    }

    private static void Bombard(ref Ship s, ShipStats st)
    {
        float dist = s.Pos.Length();
        if (!st.IsWing) { Steer(ref s, st, Vector2.Zero, dist > PlanetRadius + st.Range * 0.8f ? st.MaxSpeed : 0); return; }
        if (s.BreakTime > 0)
        {
            s.BreakTime -= Dt;
            Steer(ref s, st, KeepInside(s.Pos + Direction(s.Heading + s.BreakSide * 0.8f) * 200), st.MaxSpeed);
            return;
        }
        if (dist < PlanetRadius + 100) { s.BreakTime = 1.8f; s.BreakSide = -s.BreakSide; }
        Steer(ref s, st, Vector2.Zero, st.MaxSpeed);
    }

    private void Engage(ref Ship s, ShipStats st, int target)
    {
        ref var e = ref _ships[target];
        var to = e.Pos - s.Pos;
        float dist = to.Length();
        if (!st.IsWing)
        {
            float want = st.Range * 0.85f;
            bool blocked = PlanetBetween(s.Pos, e.Pos);
            Steer(ref s, st, e.Pos, dist > want || blocked ? st.MaxSpeed : 0);
            return;
        }

        // Wings make attack runs: close in, fly past, come round again.
        if (s.BreakTime > 0)
        {
            s.BreakTime -= Dt;
            var away = Direction(s.Heading + s.BreakSide * 0.5f);
            Steer(ref s, st, KeepInside(s.Pos + away * 200), st.MaxSpeed);
            return;
        }
        float closest = e.Stats.Radius + (s.Type == ShipType.Bomber ? 90 : 35);
        if (dist < closest)
        {
            s.BreakTime = e.Stats.IsWing ? 0.35f : s.Type == ShipType.Bomber ? 1.1f : 0.7f;
            s.BreakSide = -s.BreakSide;
        }
        var lead = e.Pos + e.Forward * e.Speed * MathF.Min(dist / st.MaxSpeed, 1) * 0.6f;
        Steer(ref s, st, lead, st.MaxSpeed);
    }

    /// <summary>Goes to a place and faces the given way. True once there.</summary>
    private static bool Travel(ref Ship s, ShipStats st, Vector2 dest, float facing, float limit)
    {
        float dist = Vector2.Distance(s.Pos, dest);
        float top = MathF.Min(st.MaxSpeed, limit);
        if (st.IsWing)
        {
            // Wings never stop. At their post they circle it.
            if (dist > 130) { Steer(ref s, st, dest, top); return false; }
            var outward = dist > 1 ? (s.Pos - dest) / dist : s.Forward;
            var around = new Vector2(-outward.Y, outward.X);
            Steer(ref s, st, dest + outward * 55 + around * 60, MathF.Min(top, st.MaxSpeed * 0.45f));
            return true;
        }
        if (dist > 12)
        {
            float stopping = MathF.Sqrt(2 * st.Acceleration * 0.7f * dist);
            Steer(ref s, st, dest, MathF.Min(top, stopping));
            return false;
        }
        s.Speed = MathF.Max(0, s.Speed - st.Acceleration * 2 * Dt);
        if (float.IsNaN(facing)) return true;
        return Turn(ref s, st, facing) < 0.05f;
    }

    private static float Turn(ref Ship s, ShipStats st, float wanted)
    {
        float diff = AngleBetween(s.Heading, wanted);
        float step = st.TurnDegrees * MathF.PI / 180 * Dt;
        s.Heading = WrapAngle(s.Heading + Math.Clamp(diff, -step, step));
        return MathF.Abs(diff);
    }

    private static void Steer(ref Ship s, ShipStats st, Vector2 dest, float speed)
    {
        var dir = AroundPlanet(s.Pos, dest);
        float off = MathF.Abs(AngleBetween(s.Heading, MathF.Atan2(dir.Y, dir.X)));
        Turn(ref s, st, MathF.Atan2(dir.Y, dir.X));
        // Big ships slow down to turn; wings keep their speed and swing wide.
        float ease = st.IsWing ? MathF.Max(0.6f, MathF.Cos(off)) : MathF.Max(0.1f, MathF.Cos(off));
        float wanted = speed * ease;
        float change = st.Acceleration * Dt * (wanted < s.Speed ? 2 : 1);
        s.Speed += Math.Clamp(wanted - s.Speed, -change, change);
        s.Pos += s.Forward * s.Speed * Dt;
        KeepClear(ref s.Pos, st.Radius);
    }

    private static void KeepClear(ref Vector2 p, float radius)
    {
        float d = p.Length();
        float min = PlanetRadius + radius;
        if (d < min) p = d < 1 ? new Vector2(min, 0) : p / d * min;
        else if (d > SpaceRadius) p = p / d * SpaceRadius;
    }

    private static bool PlanetBetween(Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float len2 = ab.LengthSquared();
        if (len2 < 1) return false;
        float t = Math.Clamp(-Vector2.Dot(a, ab) / len2, 0, 1);
        return (a + ab * t).Length() < PlanetRadius;
    }

    /// <summary>Direction to fly to reach a place, going round the planet when it is in the way.</summary>
    private static Vector2 AroundPlanet(Vector2 from, Vector2 dest)
    {
        var to = dest - from;
        float len = to.Length();
        if (len < 0.01f) return new Vector2(1, 0);
        to /= len;
        float along = -Vector2.Dot(from, to);
        if (along <= 0 || along >= len) return to;
        if ((from + to * along).Length() >= PlanetClearance) return to;
        float d = from.Length();
        var inward = -from / d;
        float cross = inward.X * to.Y - inward.Y * to.X;
        float angle = d <= PlanetClearance ? MathF.PI / 2 : MathF.Asin(PlanetClearance / d);
        if (cross < 0) angle = -angle;
        float a = MathF.Atan2(inward.Y, inward.X) + angle;
        return Direction(a);
    }

    private void Separate()
    {
        for (int i = 0; i < Count; i++)
        {
            ref var a = ref _ships[i];
            if (!a.Active) continue;
            for (int j = i + 1; j < Count; j++)
            {
                ref var b = ref _ships[j];
                if (!b.Active || a.Stats.IsWing != b.Stats.IsWing) continue;
                float min = a.Stats.Radius + b.Stats.Radius;
                var d = b.Pos - a.Pos;
                float len2 = d.LengthSquared();
                if (len2 >= min * min) continue;
                float len = MathF.Sqrt(len2);
                var n = len > 0.01f ? d / len : Direction(i * 1.7f + j);
                var push = n * MathF.Min((min - len) * 0.15f, 2.0f);
                a.Pos -= push;
                b.Pos += push;
                KeepClear(ref a.Pos, a.Stats.Radius);
                KeepClear(ref b.Pos, b.Stats.Radius);
            }
        }
    }

    // ---------------------------------------------------------------- weapons

    private bool CanHit(in Ship s, ShipStats st, int target)
    {
        ref var e = ref _ships[target];
        if (!e.Active) return false;
        var to = e.Pos - s.Pos;
        if (to.LengthSquared() > st.Range * st.Range) return false;
        if (st.HalfArcDegrees < 180 &&
            MathF.Abs(AngleBetween(s.Heading, MathF.Atan2(to.Y, to.X))) > st.HalfArcDegrees * MathF.PI / 180) return false;
        return !PlanetBetween(s.Pos, e.Pos);
    }

    private void Fire(int id)
    {
        ref var s = ref _ships[id];
        var st = s.Stats;
        s.Cooldown -= Dt;
        if (s.Cooldown > 0) return;

        int preferred = _orders[id].Count > 0 && _orders[id][0].Kind == OrderKind.Attack ? _orders[id][0].Target : s.Chasing;
        int aim = -1;
        if (preferred >= 0 && CanHit(in s, st, preferred)) aim = preferred;
        else
        {
            float best = 0;
            for (int i = 0; i < Count; i++)
            {
                if (_ships[i].Owner == s.Owner || !CanHit(in s, st, i)) continue;
                float w = Worth(in s, st, i);
                if (w > best) { best = w; aim = i; }
            }
        }
        s.Aim = aim;
        if (aim < 0)
        {
            s.Cooldown = 0;
            if (_orders[id].Count > 0 && _orders[id][0].Kind == OrderKind.Bombard && PlanetOwner >= 0) FireOnPlanet(id, ref s, st);
            return;
        }

        s.Cooldown += st.Cooldown;
        var at = _ships[aim].Pos;
        float time = MathF.Max(Dt, Vector2.Distance(s.Pos, at) / st.ShotSpeed);
        Shots.Add(new Shot { From = id, Target = aim, Weapon = s.Type, Start = s.Pos, Damage = st.ShotDamage, Duration = time });
        Events.Add(new(BattleEventKind.Fired, id, aim, s.Pos, at, 0));
    }

    private void FireOnPlanet(int id, ref Ship s, ShipStats st)
    {
        float dist = s.Pos.Length();
        if (dist - PlanetRadius > st.Range) return;
        if (MathF.Abs(AngleBetween(s.Heading, MathF.Atan2(-s.Pos.Y, -s.Pos.X))) > st.HalfArcDegrees * MathF.PI / 180) return;
        s.Cooldown += st.Cooldown;
        float damage = st.ShotDamage * st.VsPlanet;
        PlanetHull = MathF.Max(0, PlanetHull - damage);
        PlanetSinceHit = 0;
        Events.Add(new(BattleEventKind.PlanetHit, id, -1, s.Pos, s.Pos / dist * PlanetRadius, damage));
    }

    private void MoveShots()
    {
        for (int i = Shots.Count - 1; i >= 0; i--)
        {
            var shot = Shots[i];
            shot.Time += Dt;
            Shots[i] = shot;
            if (shot.Time < shot.Duration && _ships[shot.Target].Active) continue;
            Shots.RemoveAt(i);
            if (_ships[shot.Target].Active) Hit(shot);
        }
    }

    private void Hit(Shot shot)
    {
        ref var e = ref _ships[shot.Target];
        var gun = _ships[shot.From].Stats;
        float damage = shot.Damage * gun.Against(e.Stats.Class);
        if (e.Type == ShipType.Destroyer)
        {
            var from = shot.Start - e.Pos;
            if (MathF.Abs(AngleBetween(e.Heading, MathF.Atan2(from.Y, from.X))) > MathF.PI * 2 / 3) damage *= Ships.RearDamage;
        }
        e.SinceHit = 0;
        if (e.Shield > 0)
        {
            // The shield takes what it can; the rest goes through to the hull.
            float vs = gun.Gun switch { GunType.Laser => Loadout.LaserVsShield, GunType.Plasma => Loadout.PlasmaVsShield, _ => 1 };
            float taken = MathF.Min(e.Shield, damage * vs);
            e.Shield -= taken;
            damage -= taken / vs;
            Events.Add(new(BattleEventKind.ShieldHit, shot.Target, shot.From, shot.Start, e.Pos, taken));
            if (damage <= 0.001f) return;
        }
        if (e.Stats.Defence == DefenceType.Armor)
            damage *= Loadout.ArmorTakes * gun.Gun switch { GunType.Laser => Loadout.LaserVsArmor, GunType.Plasma => Loadout.PlasmaVsArmor, _ => 1 };
        e.Hull -= damage;
        Events.Add(new(BattleEventKind.Hit, shot.Target, shot.From, shot.Start, e.Pos, damage));
        if (e.Hull > 0) return;
        e.Hull = 0;
        Gone(ref e, ShipStatus.Destroyed);
        Events.Add(new(BattleEventKind.Destroyed, shot.Target, shot.From, shot.Start, e.Pos, 0));
    }

    private void CheckWinner()
    {
        if (Lasting) return;
        bool a = false, b = false;
        for (int i = 0; i < Count; i++)
            if (_ships[i].Active) { if (_ships[i].Owner == 0) a = true; else b = true; }
        if (a && b) return;
        Winner = a ? 0 : b ? 1 : 2;
    }

    // ---------------------------------------------------------------- helpers

    public static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    public static float AngleBetween(float from, float to) => WrapAngle(to - from);

    /// <summary>Supply still fighting, counting a damaged ship as part of one.</summary>
    public float Strength(int owner)
    {
        float sum = 0;
        for (int i = 0; i < Count; i++)
            if (_ships[i].Owner == owner && _ships[i].Active && _ships[i].Stats.Armed)
                sum += _ships[i].Stats.Supply * _ships[i].Hull / _ships[i].Stats.Hull;
        return sum;
    }

    /// <summary>A fingerprint of the whole state, to check that two runs match exactly.</summary>
    public ulong Fingerprint()
    {
        ulong h = 14695981039346656037;
        void Mix(int v) { h = (h ^ (uint)v) * 1099511628211; }
        Mix(Tick); Mix(PlanetOwner); Mix(BitConverter.SingleToInt32Bits(PlanetHull));
        for (int i = 0; i < Count; i++)
        {
            ref var s = ref _ships[i];
            Mix(BitConverter.SingleToInt32Bits(s.Pos.X)); Mix(BitConverter.SingleToInt32Bits(s.Pos.Y));
            Mix(BitConverter.SingleToInt32Bits(s.Heading)); Mix(BitConverter.SingleToInt32Bits(s.Hull)); Mix(BitConverter.SingleToInt32Bits(s.Shield));
            Mix((int)s.Status);
        }
        return h;
    }
}
