using System;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Shots, engine trails and explosions. Pictures only: nothing here changes the battle.</summary>
public partial class Effects : Node3D
{
    private struct Particle { public Vector3 Pos, Vel; public Color Col; public float Life, Full, Size, Grow; }

    private const int MaxParticles = 7000, MaxBolts = 800;
    private readonly Particle[] _p = new Particle[MaxParticles];
    private int _count;
    private readonly float[] _buffer = new float[MaxParticles * 16];
    private readonly float[] _boltBuffer = new float[MaxBolts * 16];
    private MultiMesh _sprites = null!, _bolts = null!;
    private readonly Random _r = new();
    private float _trailClock;
    private readonly System.Collections.Generic.List<(int from, int to, float life)> _beams = new();
    private readonly System.Collections.Generic.List<(int from, Vector3 to, float life)> _salvos = new(); // at the planet
    private const float BeamLife = .16f;

    public override void _Ready()
    {
        _sprites = Batch(new QuadMesh { Size = Vector2.One }, "res://Shaders/glow.gdshader", MaxParticles);
        _bolts = Batch(new BoxMesh { Size = Vector3.One }, "res://Shaders/bolt.gdshader", MaxBolts);
    }

    private MultiMesh Batch(PrimitiveMesh mesh, string shader, int count)
    {
        mesh.Material = new ShaderMaterial { Shader = GD.Load<Shader>(shader) };
        var m = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = count, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D { Multimesh = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new(-4000, -900, -4000), new(8000, 1800, 8000)) });
        return m;
    }

    public void Clear() { _count = 0; _beams.Clear(); _salvos.Clear(); }

    private float Rand(float a, float b) => a + (b - a) * _r.NextSingle();
    private Vector3 RandDir() => new Vector3(Rand(-1, 1), Rand(-1, 1), Rand(-1, 1)).Normalized();

    private void Emit(Vector3 pos, Vector3 vel, Color col, float life, float size, float grow = 0)
    {
        if (_count == MaxParticles) return;
        _p[_count++] = new Particle { Pos = pos, Vel = vel, Col = col, Life = life, Full = life, Size = size, Grow = grow };
    }

    public void On(in BattleEvent e, Battle b)
    {
        var ship = b[e.Ship];
        var at = FleetView.PositionOf(in ship, 1);
        switch (e.Kind)
        {
            case BattleEventKind.Fired:
                var f = new Vector3(ship.Forward.X, 0, ship.Forward.Y);
                if (ship.Stats.Gun == GunType.Laser) _beams.Add((e.Ship, e.Other, BeamLife));
                if (ship.Type == ShipType.Destroyer) Emit(at + f * 40 + Vector3.Up * 6, f * 20, new Color(1, .8f, .5f), .18f, 34);
                break;
            case BattleEventKind.ShieldHit:
                // A soft bubble around the ship, brightest when the shield is full.
                Emit(at, Vector3.Zero, new Color(Palette.Shield, .18f + .3f * ship.Shield / ship.Stats.Shield), .25f, ship.Stats.Radius * 3.4f);
                break;
            case BattleEventKind.Hit:
                var weapon = b[e.Other].Type;
                if (b[e.Other].Stats.Gun == GunType.Plasma) Emit(at, Vector3.Zero, new Color(Palette.Plasma, .6f), .3f, ship.Stats.Radius, 40);
                var spot = at + RandDir() * ship.Stats.Radius * .45f;
                if (weapon == ShipType.Flak)
                    for (int i = 0; i < 4; i++) Emit(at + RandDir() * Rand(8, 34), Vector3.Zero, new Color(1, .75f, .4f), Rand(.15f, .35f), Rand(10, 18), 20);
                else if (weapon == ShipType.Bomber)
                {
                    Emit(spot, Vector3.Zero, new Color(.7f, .9f, 1), .3f, 30, 80);
                    for (int i = 0; i < 6; i++) Emit(spot, RandDir() * Rand(30, 90), new Color(.6f, .85f, 1), Rand(.25f, .5f), 6);
                }
                else if (weapon == ShipType.Destroyer)
                {
                    Emit(spot, Vector3.Zero, new Color(1, .7f, .35f), .25f, 26, 50);
                    for (int i = 0; i < 5; i++) Emit(spot, RandDir() * Rand(30, 80), new Color(1, .65f, .3f), Rand(.25f, .5f), 5);
                }
                else Emit(spot, Vector3.Zero, new Color(1, .9f, .6f), .12f, 8);
                break;
            case BattleEventKind.Destroyed:
                float k = ship.Type switch { ShipType.Destroyer => 1.5f, ShipType.Flak or ShipType.Colony => 1, _ => .55f };
                Emit(at, Vector3.Zero, new Color(1, .95f, .85f), .35f, 130 * k, 160 * k);
                Emit(at, Vector3.Zero, new Color(1, .5f, .2f, .7f), 1.3f, 70 * k, 120 * k);
                for (int i = 0; i < 46 * k; i++)
                    Emit(at + RandDir() * 14 * k, RandDir() * Rand(20, 150) * k, new Color(1, Rand(.45f, .85f), .25f), Rand(.5f, 1.7f), Rand(6, 16) * k);
                for (int i = 0; i < 36 * k; i++) // shock ring on the battle plane
                {
                    float a = i / (36 * k) * Mathf.Tau;
                    Emit(at, new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * 190 * k, new Color(.6f, .75f, 1, .5f), .6f, 14 * k);
                }
                break;
            case BattleEventKind.PlanetHit:
                var ground = new Vector3(e.To.X, Rand(-40, 60), e.To.Y).Normalized() * Battle.PlanetRadius;
                _salvos.Add((e.Ship, ground, BeamLife));
                Emit(ground, Vector3.Zero, new Color(1, .6f, .3f, .8f), .5f, 24, 70);
                for (int i = 0; i < 4; i++) Emit(ground, ground.Normalized() * Rand(20, 60) + RandDir() * 30, new Color(1, .55f, .25f), Rand(.3f, .8f), 7);
                break;
            case BattleEventKind.Jumped:
                var d = new Vector3(ship.Forward.X, 0, ship.Forward.Y);
                Emit(at, Vector3.Zero, new Color(.7f, .9f, 1), .5f, 90, 120);
                for (int i = 0; i < 24; i++) Emit(at + d * i * 14, d * 300, new Color(.5f, .8f, 1), Rand(.3f, .7f), 14);
                break;
        }
    }

    public void Draw(Battle b, float alpha, float time, float delta)
    {
        Trails(b, alpha, time, delta);
        for (int i = 0; i < _count;)
        {
            ref var p = ref _p[i];
            p.Life -= delta;
            if (p.Life <= 0) { _p[i] = _p[--_count]; continue; }
            p.Pos += p.Vel * delta;
            p.Vel *= MathF.Exp(-delta * 1.6f);
            p.Size += p.Grow * delta;
            float fade = p.Life / p.Full;
            Write(_buffer, i, new Basis(Vector3.Right, Vector3.Up, Vector3.Back).Scaled(Vector3.One * p.Size), p.Pos, new Color(p.Col, p.Col.A * fade));
            i++;
        }

        int n = 0;
        for (int i = _beams.Count - 1; i >= 0; i--)
        {
            var (shooter, hit, life) = _beams[i];
            if (n < MaxBolts)
            {
                var a = FleetView.PositionOf(in b[shooter], alpha) + Vector3.Up * 4;
                var z = FleetView.PositionOf(in b[hit], alpha);
                float thick = b[shooter].Type switch { ShipType.Destroyer => 1.5f, ShipType.Interceptor => .6f, _ => 1f };
                float length = a.DistanceTo(z);
                if (length > 1)
                    Write(_boltBuffer, n++, Basis.LookingAt((z - a) / length, Vector3.Up).ScaledLocal(new(thick, thick, length)), (a + z) / 2,
                        new Color(Palette.Team(b[shooter].Owner).Lerp(Colors.White, .25f), life / BeamLife));
            }
            life -= delta;
            if (life <= 0) _beams.RemoveAt(i); else _beams[i] = (shooter, hit, life);
        }
        for (int i = _salvos.Count - 1; i >= 0; i--)
        {
            var (shooter, z, life) = _salvos[i];
            var a = FleetView.PositionOf(in b[shooter], alpha) + Vector3.Up * 4;
            float length = a.DistanceTo(z);
            if (n < MaxBolts && length > 1)
                Write(_boltBuffer, n++, Basis.LookingAt((z - a) / length, Vector3.Up).ScaledLocal(new(1.6f, 1.6f, length)), (a + z) / 2,
                    new Color(Palette.Team(b[shooter].Owner).Lerp(Colors.White, .25f), life / BeamLife));
            life -= delta;
            if (life <= 0) _salvos.RemoveAt(i); else _salvos[i] = (shooter, z, life);
        }
        foreach (var s in b.Shots)
        {
            if (b[s.From].Stats.Gun == GunType.Laser) continue; // drawn as a beam
            if (n + 2 > MaxBolts) break;
            ref readonly var target = ref b[s.Target];
            float t = Mathf.Clamp((s.Time + alpha * Battle.Dt) / s.Duration, 0, 1);
            var from = new Vector3(s.Start.X, b[s.From].Stats.IsWing ? FleetView.WingHeight : 5, s.Start.Y);
            var to = FleetView.PositionOf(in target, alpha);
            var dir = (to - from).Normalized();
            if (dir.LengthSquared() < .5f) continue;
            var look = Basis.LookingAt(dir, MathF.Abs(dir.Y) > .9f ? Vector3.Right : Vector3.Up);
            var at = from.Lerp(to, t);
            var side = look.X * 2.2f;
            var team = Palette.Team(b[s.From].Owner).Lerp(Colors.White, .35f);
            if (b[s.From].Stats.Gun == GunType.Plasma)
            {
                float w = s.Weapon switch { ShipType.Destroyer => 5, ShipType.Interceptor => 1.6f, _ => 3 };
                var green = Palette.Plasma.Lerp(Palette.Team(b[s.From].Owner), .35f);
                Write(_boltBuffer, n++, look.ScaledLocal(new(w, w, w * 2.2f)), at, green);
                if (delta > 0) Emit(at, Vector3.Zero, new Color(green, .4f), .2f, w * 3);
                continue;
            }
            switch (s.Weapon)
            {
                case ShipType.Destroyer:
                    Write(_boltBuffer, n++, look.ScaledLocal(new(1.8f, 1.8f, 34)), at + side, team);
                    Write(_boltBuffer, n++, look.ScaledLocal(new(1.8f, 1.8f, 34)), at - side, team);
                    break;
                case ShipType.Bomber:
                    Write(_boltBuffer, n++, look.ScaledLocal(new(3, 3, 9)), at, team);
                    if (delta > 0) Emit(at, Vector3.Zero, new Color(team, .5f), .3f, 9);
                    break;
                case ShipType.Flak:
                    Write(_boltBuffer, n++, look.ScaledLocal(new(1.1f, 1.1f, 15)), at, new Color(1, .85f, .5f));
                    break;
                default:
                    Write(_boltBuffer, n++, look.ScaledLocal(new(.7f, .7f, 13)), at + side * 2, team);
                    Write(_boltBuffer, n++, look.ScaledLocal(new(.7f, .7f, 13)), at - side * 2, team);
                    break;
            }
        }
        _sprites.Buffer = _buffer;
        _sprites.VisibleInstanceCount = _count;
        _bolts.Buffer = _boltBuffer;
        _bolts.VisibleInstanceCount = n;
    }

    private void Trails(Battle b, float alpha, float time, float delta)
    {
        _trailClock += delta;
        if (_trailClock < .025f) return;
        _trailClock = 0;
        for (int i = 0; i < b.Count; i++)
        {
            ref readonly var s = ref b[i];
            if (!s.Active) continue;
            float a = FleetView.Heading(in s, alpha);
            var basis = Basis.LookingAt(new Vector3(MathF.Cos(a), 0, MathF.Sin(a)), Vector3.Up);
            var at = FleetView.PositionOf(in s, alpha);
            var c = Palette.Team(s.Owner);
            if (s.Stats.IsWing)
            {
                int craft = FleetView.CraftLeft(in s);
                for (int k = 0; k < craft; k++)
                    Emit(at + basis * (FleetView.CraftOffset(i, k, time) + new Vector3(0, 0, 8)), Vector3.Zero, new Color(c, .35f), .4f, 5f, -6);
            }
            else if (s.Speed > 8)
                Emit(at + basis * new Vector3(0, 0, s.Type == ShipType.Destroyer ? 42 : 26), Vector3.Zero, new Color(c, .35f), .7f, s.Type == ShipType.Destroyer ? 15 : 12, -10);
            if (s.JumpCharge > 0) Emit(at + RandDir() * 40, Vector3.Zero, new Color(.6f, .85f, 1, .8f), .3f, 7);
            if (!s.Stats.IsWing && s.Hull < s.Stats.Hull * .4f && _r.Next(3) == 0)
                Emit(at + RandDir() * 12, Vector3.Up * 12, new Color(1, .45f, .15f, .7f), .7f, 11, 8);
        }
    }

    private static void Write(float[] buf, int i, Basis m, Vector3 o, Color c)
    {
        int k = i * 16;
        buf[k] = m.X.X; buf[k + 1] = m.Y.X; buf[k + 2] = m.Z.X; buf[k + 3] = o.X;
        buf[k + 4] = m.X.Y; buf[k + 5] = m.Y.Y; buf[k + 6] = m.Z.Y; buf[k + 7] = o.Y;
        buf[k + 8] = m.X.Z; buf[k + 9] = m.Y.Z; buf[k + 10] = m.Z.Z; buf[k + 11] = o.Z;
        buf[k + 12] = c.R; buf[k + 13] = c.G; buf[k + 14] = c.B; buf[k + 15] = c.A;
    }
}
