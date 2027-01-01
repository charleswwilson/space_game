using System;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Builds the placeholder ship models out of simple solid shapes. Forward is -Z.</summary>
public static class ShipMeshes
{
    private static readonly Color Hull = new Color("5f6c7c").SrgbToLinear();
    private static readonly Color Dark = new Color("333c48").SrgbToLinear();
    private static readonly Color Light = new Color("8794a4").SrgbToLinear();

    private static Color Solid(Color c) => new(c.R, c.G, c.B, 0);
    private static readonly Color TeamPanel = new(0, 0, 0, 1);

    private sealed class Builder
    {
        private readonly SurfaceTool _t = new();
        public Builder() { _t.Begin(Mesh.PrimitiveType.Triangles); }

        private void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, float glow)
        {
            var n = (c - a).Cross(b - a).Normalized();
            foreach (var v in new[] { a, b, c })
            {
                _t.SetNormal(n); _t.SetColor(col); _t.SetUV(new Vector2(glow, 0)); _t.AddVertex(v);
            }
        }

        /// <summary>An eight-sided body through a list of sections (z, half width, half height, centre y).</summary>
        public Builder Body(float x, Color col, float glow, params (float z, float w, float h, float y)[] s)
        {
            Vector3 P(int i, int k)
            {
                k %= 8;
                float[] px = { 1, 1, .55f, -.55f, -1, -1, -.55f, .55f };
                float[] py = { -.4f, .4f, 1, 1, .4f, -.4f, -1, -1 };
                return new Vector3(x + px[k] * s[i].w, s[i].y + py[k] * s[i].h, s[i].z);
            }
            for (int i = 0; i < s.Length - 1; i++)
                for (int k = 0; k < 8; k++)
                {
                    Tri(P(i, k), P(i, k + 1), P(i + 1, k + 1), col, glow);
                    Tri(P(i, k), P(i + 1, k + 1), P(i + 1, k), col, glow);
                }
            for (int k = 1; k < 7; k++)
            {
                Tri(P(0, 0), P(0, k + 1), P(0, k), col, glow);
                int e = s.Length - 1;
                Tri(P(e, 0), P(e, k), P(e, k + 1), col, glow);
            }
            return this;
        }

        public Builder Box(Vector3 c, Vector3 size, Color col, float glow = 0) =>
            Body(c.X, col, glow, (c.Z - size.Z / 2, size.X / 2, size.Y / 2, c.Y), (c.Z + size.Z / 2, size.X / 2, size.Y / 2, c.Y));

        /// <summary>A thin flat fin given by four corners, mirrored left and right.</summary>
        public Builder Fins(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thick, Color col)
        {
            foreach (int m in new[] { 1, -1 })
            {
                Vector3 M(Vector3 v, float y) => new(v.X * m, v.Y + y, v.Z);
                var t = new[] { M(a, thick), M(b, thick), M(c, thick), M(d, thick) };
                var u = new[] { M(a, -thick), M(b, -thick), M(c, -thick), M(d, -thick) };
                void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
                {
                    if (m < 0) (q, s) = (s, q);
                    Tri(p, q, r, col, 0); Tri(p, r, s, col, 0);
                }
                Quad(t[0], t[1], t[2], t[3]);
                Quad(u[3], u[2], u[1], u[0]);
                for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; Quad(t[i], u[i], u[j], t[j]); }
            }
            return this;
        }

        public ArrayMesh Done() => _t.Commit();
    }

    public static ArrayMesh Build(ShipType type)
    {
        var b = new Builder();
        switch (type)
        {
            case ShipType.Destroyer:
                b.Body(0, Solid(Hull), 0, (-44, 1.5f, 1.2f, 0), (-34, 5, 3.2f, 0), (-8, 8, 5, 0), (14, 10, 6, 0), (32, 9, 5, 0), (36, 6, 3.5f, 0));
                b.Body(13.5f, Solid(Dark), 0, (-16, 1.5f, 1.5f, -1), (-8, 3.5f, 3, -1), (24, 3.8f, 3.4f, -1), (30, 2.5f, 2.2f, -1));
                b.Body(-13.5f, Solid(Dark), 0, (-16, 1.5f, 1.5f, -1), (-8, 3.5f, 3, -1), (24, 3.8f, 3.4f, -1), (30, 2.5f, 2.2f, -1));
                b.Body(0, Solid(Light), 0, (8, 2.5f, 2, 6.5f), (12, 3.6f, 4, 8), (22, 3.6f, 4, 8), (26, 2.4f, 2.5f, 7));
                b.Box(new(0, 5.4f, -14), new(5, 2.6f, 9), Solid(Dark)).Box(new(0, 5.6f, -23), new(1.2f, 1.1f, 13), Solid(Light));
                b.Box(new(0, 6.2f, -1), new(5.5f, 2.6f, 8), Solid(Dark)).Box(new(1.3f, 6.6f, -9), new(1, 1, 12), Solid(Light)).Box(new(-1.3f, 6.6f, -9), new(1, 1, 12), Solid(Light));
                b.Box(new(13.5f, 2.6f, 8), new(3.4f, 1, 26), TeamPanel).Box(new(-13.5f, 2.6f, 8), new(3.4f, 1, 26), TeamPanel);
                b.Box(new(0, 3.6f, -31), new(5, 1.2f, 6), TeamPanel);
                b.Box(new(0, 0, 37.5f), new(8, 4.5f, 2.5f), Solid(Dark), 1).Box(new(13.5f, -1, 31), new(4, 3.4f, 2), Solid(Dark), 1).Box(new(-13.5f, -1, 31), new(4, 3.4f, 2), Solid(Dark), 1);
                break;
            case ShipType.Flak:
                b.Body(0, Solid(Hull), 0, (-25, 2.5f, 1.8f, 0), (-17, 6, 3.6f, 0), (2, 8.5f, 4.6f, 0), (18, 7.5f, 4.2f, 0), (22, 5, 3, 0));
                b.Fins(new(7, 0, -6), new(18, 0, 1), new(18, 0, 11), new(7, 0, 14), 1.3f, Solid(Dark));
                foreach (int m in new[] { 1, -1 })
                {
                    b.Box(new(17 * m, 1.5f, 6), new(5, 4.5f, 9), Solid(Light)).Box(new(17 * m, 2.8f, -2), new(.9f, .9f, 9), Solid(Dark));
                    b.Box(new(4.2f * m, 5, -4), new(3.6f, 2.4f, 5), Solid(Light)).Box(new(4.2f * m, 5.6f, -9), new(.8f, .8f, 7), Solid(Dark));
                    b.Box(new(11.5f * m, 1.6f, 5), new(5, .7f, 8), TeamPanel);
                }
                b.Box(new(0, 5.2f, 9), new(5, 3.4f, 8), TeamPanel);
                b.Box(new(3.4f, 0, 22.5f), new(4, 3.6f, 2), Solid(Dark), 1).Box(new(-3.4f, 0, 22.5f), new(4, 3.6f, 2), Solid(Dark), 1);
                break;
            case ShipType.Colony:
                b.Body(0, Solid(Light), 0, (-34, 3, 3, 0), (-28, 8, 7, 0), (-10, 9, 8, 0), (-6, 5, 4, 0));
                b.Body(0, Solid(Hull), 0, (-6, 4, 3.5f, 0), (24, 4, 3.5f, 0), (30, 7, 5, 0), (36, 6, 4, 0));
                foreach (int m in new[] { 1, -1 })
                {
                    b.Body(13 * m, Solid(Light), 0, (-4, 2, 2, 0), (0, 5.5f, 5.5f, 0), (16, 5.5f, 5.5f, 0), (20, 2, 2, 0));
                    b.Box(new(7 * m, 0, 8), new(6, 1.6f, 3), Solid(Dark)).Box(new(13 * m, 5.6f, 8), new(5, 1, 12), TeamPanel);
                }
                b.Box(new(0, 7.6f, -19), new(7, 1.4f, 12), TeamPanel).Box(new(0, 0, 37.5f), new(8, 5, 2.5f), Solid(Dark), 1);
                break;
            case ShipType.Bomber:
                b.Body(0, Solid(Hull), 0, (-9, .8f, .7f, 0), (-5, 2, 1.5f, 0), (5, 2.3f, 1.7f, 0), (8, 1.4f, 1, 0));
                b.Fins(new(2, 0, -3), new(9.5f, -.6f, 1), new(9.5f, -.6f, 5), new(2, 0, 6), .45f, TeamPanel);
                b.Body(5.5f, Solid(Dark), 0, (-5, .5f, .5f, -1.3f), (-3, 1, 1, -1.3f), (4, 1, 1, -1.3f)).Body(-5.5f, Solid(Dark), 0, (-5, .5f, .5f, -1.3f), (-3, 1, 1, -1.3f), (4, 1, 1, -1.3f));
                b.Box(new(0, 0, 8.3f), new(3, 2, 1), Solid(Dark), 1);
                break;
            default:
                b.Body(0, Solid(Light), 0, (-8.5f, .4f, .4f, 0), (-3, 1.3f, 1.1f, 0), (4, 1.5f, 1.2f, 0), (6, 1, .8f, 0));
                b.Fins(new(1.2f, 0, -1), new(6.5f, 0, 5), new(6, 0, 7), new(1.2f, 0, 4.5f), .35f, TeamPanel);
                b.Box(new(0, 0, 6.3f), new(2, 1.5f, .9f), Solid(Dark), 1);
                break;
        }
        return b.Done();
    }
}
