using System;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>The sky and the light.</summary>
public partial class World : Node3D
{
    public override void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/sky.gdshader") }, ProcessMode = Sky.ProcessModeEnum.Quality, RadianceSize = Sky.RadianceSizeEnum.Size32 },
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.45f, .55f, .75f),
                AmbientLightEnergy = .45f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                GlowEnabled = true, GlowIntensity = .7f, GlowBloom = .04f, GlowHdrThreshold = 1.1f,
            },
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new(-38, -55, 0), LightEnergy = 1.35f, LightColor = new Color(1, .95f, .87f) });
    }
}

/// <summary>One planet, and the marks on the plane around it.</summary>
public partial class PlanetView : Node3D
{
    public Battle Battle = null!;
    public PlanetKind Kind;
    /// <summary>Where each lane leads, or null in a single battle, where each side has its own lane.</summary>
    public int[]? Lanes;
    private MeshInstance3D _planet = null!;

    public override void _Ready()
    {
        _planet = Ball(Battle.PlanetRadius - 12, "res://Shaders/planet.gdshader");
        var look = (ShaderMaterial)_planet.MaterialOverride;
        void Set(string name, string colour) => look.SetShaderParameter(name, new Color(colour));
        var air = new Color(.18f, .45f, .9f);
        if (Kind == PlanetKind.Ore)
        {
            Set("sea_deep", "1c0d09"); Set("sea_shallow", "54281a"); Set("ground_low", "6e5646"); Set("ground_high", "a08a78"); Set("ice", "b09a86");
            look.SetShaderParameter("clouds", .12f);
            Set("rim", "99502a"); air = new Color(.7f, .35f, .18f);
        }
        else if (Kind == PlanetKind.Settled)
        {
            Set("sea_deep", "0a3a3c"); Set("sea_shallow", "1a6660"); Set("ground_low", "5c6b2c"); Set("ground_high", "a89a58");
            look.SetShaderParameter("clouds", .55f);
            Set("rim", "4aa08a"); air = new Color(.25f, .7f, .55f);
        }
        ((ShaderMaterial)Ball(Battle.PlanetRadius + 6, "res://Shaders/air.gdshader").MaterialOverride).SetShaderParameter("tint", air);

        Ring(Vector3.Zero, Battle.SpaceRadius, 5, new Color(.4f, .6f, .85f, .5f), 180, 1);
        Ring(Vector3.Zero, Battle.SpaceRadius * .5f, 2.5f, new Color(.4f, .6f, .85f, .13f), 120, 1);
        for (int i = 0; i < Battle.Gates.Length; i++)
        {
            var g = Battle.Gates[i];
            var col = Lanes == null ? Palette.Team(i) : Lanes[i] < 0 ? Palette.Enemy : Palette.Lane;
            Ring(new(g.X, 0, g.Y), Battle.GateRadius, 5, new Color(col, .55f), 48, 2);
            Ring(new(g.X, 0, g.Y), 60, 4, new Color(col, .4f), 24, 1);
        }
    }

    public override void _Process(double delta) => _planet.RotateY((float)delta * .006f);

    private MeshInstance3D Ball(float radius, string shader)
    {
        var m = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 96, Rings = 48 },
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>(shader) },
        };
        AddChild(m);
        return m;
    }

    private void Ring(Vector3 centre, float radius, float width, Color col, int parts, int every)
    {
        var t = new SurfaceTool();
        t.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < parts; i += every)
        {
            Vector3 P(int k, float r) => centre + new Vector3(MathF.Cos(k * Mathf.Tau / parts), 0, MathF.Sin(k * Mathf.Tau / parts)) * r;
            var a = P(i, radius - width / 2); var b = P(i, radius + width / 2); var c = P(i + 1, radius + width / 2); var d = P(i + 1, radius - width / 2);
            foreach (var v in new[] { a, b, c, a, c, d }) t.AddVertex(v);
        }
        AddChild(new MeshInstance3D
        {
            Mesh = t.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = col,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
        });
    }
}
