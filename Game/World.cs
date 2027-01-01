using System;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>The planet, sky, light and the marks on the battle plane.</summary>
public partial class World : Node3D
{
    private MeshInstance3D _planet = null!;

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

        _planet = Ball(Battle.PlanetRadius - 12, "res://Shaders/planet.gdshader");
        Ball(Battle.PlanetRadius + 6, "res://Shaders/air.gdshader");

        Ring(Vector3.Zero, Battle.SpaceRadius, 5, new Color(.4f, .6f, .85f, .5f), 180, 1);
        Ring(Vector3.Zero, Battle.SpaceRadius * .5f, 2.5f, new Color(.4f, .6f, .85f, .13f), 120, 1);
        for (int i = 0; i < 2; i++)
        {
            var g = Battle.Gates[i];
            Ring(new(g.X, 0, g.Y), Battle.GateRadius, 5, new Color(Palette.Team(i), .55f), 48, 2);
            Ring(new(g.X, 0, g.Y), 60, 4, new Color(Palette.Team(i), .4f), 24, 1);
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
