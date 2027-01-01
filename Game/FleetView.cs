using System;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Draws every ship, one batch per type. It only reads the battle.</summary>
public partial class FleetView : Node3D
{
    public const int CraftPerWing = 5;
    public const float WingHeight = 26;

    private static readonly Vector3[] WingShape = { new(0, 0, -14), new(-15, 2, 2), new(15, -2, 2), new(-30, -1, 18), new(30, 3, 18) };

    private readonly MultiMesh[] _batches = new MultiMesh[Ships.TypeCount];
    private float[] _bank = Array.Empty<float>(), _flash = Array.Empty<float>();

    public override void _Ready()
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/ship.gdshader") };
        for (int t = 0; t < _batches.Length; t++)
        {
            var mesh = ShipMeshes.Build((ShipType)t);
            mesh.SurfaceSetMaterial(0, mat);
            _batches[t] = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh };
            AddChild(new MultiMeshInstance3D { Multimesh = _batches[t], CustomAabb = new Aabb(new(-4000, -500, -4000), new(8000, 1000, 8000)) });
        }
    }

    public void Bind(Battle b)
    {
        _bank = new float[b.Count];
        _flash = new float[b.Count];
        for (int t = 0; t < _batches.Length; t++)
        {
            int n = 0;
            foreach (ref readonly var s in b.All) if ((int)s.Type == t) n += s.Stats.IsWing ? CraftPerWing : 1;
            _batches[t].InstanceCount = n;
        }
    }

    public void Flash(int ship) => _flash[ship] = 1;

    public static Vector2 Position2(in Ship s, float alpha)
    {
        var p = System.Numerics.Vector2.Lerp(s.PrevPos, s.Pos, alpha);
        return new Vector2(p.X, p.Y);
    }

    public static float Height(in Ship s) => s.Stats.IsWing ? WingHeight : 0;

    public static Vector3 PositionOf(in Ship s, float alpha)
    {
        var p = Position2(in s, alpha);
        return new Vector3(p.X, Height(in s), p.Y);
    }

    public static float Heading(in Ship s, float alpha) => s.PrevHeading + Battle.AngleBetween(s.PrevHeading, s.Heading) * alpha;

    public static int CraftLeft(in Ship s) => Mathf.CeilToInt(CraftPerWing * s.Hull / s.Stats.Hull);

    public static Vector3 CraftOffset(int ship, int craft, float time)
    {
        float k = ship * 1.9f + craft * 2.4f;
        return WingShape[craft] + new Vector3(Mathf.Sin(time * 1.1f + k) * 3, Mathf.Sin(time * 1.7f + k) * 2.5f, Mathf.Cos(time * .9f + k) * 3);
    }

    public void Draw(Battle b, float alpha, float time, float delta)
    {
        Span<int> used = stackalloc int[Ships.TypeCount];
        for (int i = 0; i < b.Count; i++)
        {
            ref readonly var s = ref b[i];
            _flash[i] = MathF.Max(0, _flash[i] - delta * 6);
            if (!s.Active) continue;
            float turn = Battle.AngleBetween(s.PrevHeading, s.Heading) / Battle.Dt;
            float bank = Mathf.Clamp(-turn * (s.Stats.IsWing ? 0.35f : 0.25f), -0.9f, 0.9f);
            _bank[i] = Mathf.Lerp(_bank[i], bank, 1 - MathF.Exp(-delta * 5));
            float a = Heading(in s, alpha);
            var basis = Basis.LookingAt(new Vector3(MathF.Cos(a), 0, MathF.Sin(a)), Vector3.Up) * new Basis(Vector3.Back, _bank[i]);
            var at = PositionOf(in s, alpha);
            var c = Palette.Team(s.Owner).SrgbToLinear();
            c.A = _flash[i];
            int t = (int)s.Type;
            int craft = s.Stats.IsWing ? CraftLeft(in s) : 1;
            for (int k = 0; k < craft; k++)
            {
                var pos = s.Stats.IsWing ? at + basis * CraftOffset(i, k, time) : at;
                _batches[t].SetInstanceTransform(used[t], new Transform3D(basis, pos));
                _batches[t].SetInstanceCustomData(used[t]++, c);
            }
        }
        for (int t = 0; t < _batches.Length; t++) _batches[t].VisibleInstanceCount = used[t];
    }
}
