using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Everything drawn flat over the battle: icons, hull bars, selection rings and order lines.</summary>
public partial class Marks : Control
{
    public Main Game = null!;
    private readonly List<(Vector3 at, int ship, Color col, double born)> _pings = new();
    private double _now;

    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); }
    public override void _Process(double delta) { _now += delta; _pings.RemoveAll(p => _now - p.born > .6); QueueRedraw(); }
    public void Ping(Vector3 at, Color c) => _pings.Add((at, -1, c, _now));
    public void PingShip(int id) => _pings.Add((default, id, Palette.Enemy, _now));

    private bool See(Vector3 p, out Vector2 s)
    {
        s = default;
        if (Game.Cam.IsPositionBehind(p)) return false;
        s = Game.Cam.UnprojectPosition(p);
        return true;
    }

    private void Circle(Vector3 c, float r, Color col, float width, float part = 1)
    {
        int n = r > 1000 ? 96 : 32;
        var pts = new List<Vector2>();
        for (int i = 0; i <= (int)(n * part); i++)
        {
            float a = i * Mathf.Tau / n - Mathf.Pi / 2;
            if (!See(c + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * r, out var s)) return;
            pts.Add(s);
        }
        if (pts.Count > 1) DrawPolyline(pts.ToArray(), col, width, true);
    }

    private void Line(Vector3 a, Vector3 b, Color c, float w = 1)
    {
        if (See(a, out var p) && See(b, out var q)) DrawLine(p, q, c, w, true);
    }

    public static void Icon(CanvasItem on, ShipType type, Vector2 p, float r, Color c)
    {
        var dark = new Color(.01f, .02f, .05f, c.A * .85f);
        Vector2[] shape = type switch
        {
            ShipType.Interceptor => new Vector2[] { new(0, -1), new(.8f, .8f), new(0, .35f), new(-.8f, .8f) },
            ShipType.Bomber => new Vector2[] { new(0, -.8f), new(1.1f, .2f), new(.6f, .75f), new(-.6f, .75f), new(-1.1f, .2f) },
            ShipType.Colony => new Vector2[] { new(0, -1.1f), new(.95f, -.55f), new(.95f, .55f), new(0, 1.1f), new(-.95f, .55f), new(-.95f, -.55f) },
            ShipType.Flak => new Vector2[] { new(-.8f, -.8f), new(.8f, -.8f), new(.8f, .8f), new(-.8f, .8f) },
            _ => new Vector2[] { new(0, -1.35f), new(.8f, -.3f), new(.8f, .8f), new(0, 1.2f), new(-.8f, .8f), new(-.8f, -.3f) },
        };
        var back = new Vector2[shape.Length]; var front = new Vector2[shape.Length];
        for (int i = 0; i < shape.Length; i++) { back[i] = p + shape[i] * (r + 2); front[i] = p + shape[i] * r; }
        on.DrawColoredPolygon(back, dark);
        on.DrawColoredPolygon(front, c);
        if (type == ShipType.Flak) { on.DrawLine(p - new Vector2(r * .5f, 0), p + new Vector2(r * .5f, 0), dark, 2); on.DrawLine(p - new Vector2(0, r * .5f), p + new Vector2(0, r * .5f), dark, 2); }
        if (type == ShipType.Colony) on.DrawCircle(p, r * .42f, dark);
        if (type == ShipType.Destroyer) on.DrawLine(p - new Vector2(0, r * .7f), p + new Vector2(0, r * .6f), dark, 2);
    }

    /// <summary>Order lines, icons and hull bars at one planet.</summary>
    private void Ships(Place place)
    {
        var b = place.Battle;
        var cmd = Game.Commander;
        bool here = place.Index == Game.Here;
        var screen = GetViewportRect().Grow(40);
        if (here)
        foreach (int i in cmd.Selected)
        {
            if (!b[i].Active) continue;
            var from = Game.At(place.Index, b[i]);
            foreach (var o in b.OrdersOf(i))
            {
                Vector3 to;
                if (o.Kind == OrderKind.Attack)
                {
                    if (!b[o.Target].Active) continue;
                    to = Game.At(place.Index, b[o.Target]);
                }
                else to = new Vector3(o.Point.X, 0, o.Point.Y) + place.Offset;
                var c = o.Kind switch { OrderKind.Move => Palette.Good, OrderKind.Retreat => Palette.Warn, _ => Palette.Enemy };
                Line(from, to, new Color(c, .28f));
                from = to;
            }
        }

        for (int i = 0; i < b.Count; i++)
        {
            ref readonly var s = ref b[i];
            if (!s.Active) continue;
            var at = Game.At(place.Index, in s);
            if (!See(at, out var p) || !screen.HasPoint(p)) continue;
            bool mine = s.Owner == Commander.Me, chosen = here && cmd.Selected.Contains(i), hover = cmd.Hover == i && cmd.HoverPlace == place.Index;
            var team = Palette.Team(s.Owner);
            float scale = Game.PixelsPerUnit(at);
            float size = scale * s.Stats.Radius;
            if (chosen) Circle(at, s.Stats.Radius * 1.25f, new Color(Palette.Good, .9f), 1.6f);
            else if (hover) Circle(at, s.Stats.Radius * 1.25f, new Color(team, .8f), 1.4f);

            // Small ships become icons, so that the whole battle reads from far away.
            float icon = Mathf.Clamp((30 - size) / 10, 0, 1);
            float lift = 0;
            if (icon > 0)
            {
                float r = s.Type is ShipType.Destroyer or ShipType.Colony ? 8 : 6.5f;
                lift = size > 11 ? size + 8 : 0; // sits above a ship that is still visible
                Icon(this, s.Type, p - new Vector2(0, lift), r, new Color(chosen ? team.Lerp(Colors.White, .55f) : team, icon));
            }

            float full = s.Hull / s.Stats.Hull;
            bool shielded = s.Stats.Shield > 0;
            if (chosen || hover || full < .995f || shielded && s.Shield < s.Stats.Shield * .995f)
            {
                float w = Mathf.Clamp(size * 1.5f, 20, 70);
                var o = new Vector2(p.X - w / 2, p.Y + MathF.Max(size * .9f, 12));
                DrawRect(new Rect2(o - Vector2.One, new Vector2(w + 2, 5)), new Color(0, 0, 0, .65f));
                DrawRect(new Rect2(o, new Vector2(w * full, 3)), mine ? (full > .5f ? Palette.Good : full > .25f ? Palette.Warn : Palette.Enemy) : team);
            }
            if (shielded && (chosen || hover || full < .995f || s.Shield < s.Stats.Shield * .995f))
            {
                float w = Mathf.Clamp(size * 1.5f, 20, 70);
                var o = new Vector2(p.X - w / 2, p.Y + MathF.Max(size * .9f, 12) - 5);
                DrawRect(new Rect2(o - Vector2.One, new Vector2(w + 2, 4)), new Color(0, 0, 0, .65f));
                DrawRect(new Rect2(o, new Vector2(w * s.Shield / s.Stats.Shield, 2)), Palette.Shield);
            }
            if (s.JumpCharge > 0) Circle(at, s.Stats.Radius * 1.6f, Palette.Warn, 3, s.JumpCharge / Battle.JumpSeconds);
        }
    }

    public override void _Draw()
    {
        if (Game.Places.Count == 0 || !Game.ShowMarks) return;
        var b = Game.Battle;
        var cmd = Game.Commander;
        if (Game.Map != null) Map(Game.Map);
        if (!Game.FarOut) foreach (var place in Game.Places) Ships(place);

        foreach (var ping in _pings)
        {
            float t = (float)((_now - ping.born) / .6);
            if (ping.ship >= 0 && !b[ping.ship].Active) continue;
            var at = ping.ship >= 0 ? Game.At(Game.Here, b[ping.ship]) : ping.at;
            float unit = Game.Cam.Distance / 1000;
            Circle(at, (ping.ship >= 0 ? 45 : 12) * unit + 45 * unit * (1 - t), new Color(ping.col, 1 - t), 2.5f);
        }

        if (cmd.FacingDrag is { } f)
        {
            var d = (f.to - f.from).Normalized();
            var side = new Vector3(-d.Z, 0, d.X);
            float u = Game.Cam.Distance / 1000;
            var tip = f.from + d * 130 * u;
            Circle(f.from, 20 * u, Palette.Good, 2);
            Line(f.from, tip, Palette.Good, 3);
            Line(tip, tip - d * 30 * u + side * 20 * u, Palette.Good, 3);
            Line(tip, tip - d * 30 * u - side * 20 * u, Palette.Good, 3);
        }

        if (cmd.Box is { } box)
        {
            DrawRect(box, new Color(Palette.Good, .1f));
            DrawRect(box, new Color(Palette.Good, .8f), false, 1.5f);
        }
        if (cmd.AimingAttack)
        {
            var m = GetViewport().GetMousePosition();
            DrawArc(m, 15, 0, Mathf.Tau, 32, Palette.Enemy, 2, true);
            foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right }) DrawLine(m + d * 10, m + d * 21, Palette.Enemy, 2);
        }
    }

    // ---------------------------------------------------------------- the map

    private void Write(Vector2 centre, string text, int size, Color c)
    {
        var font = ThemeDB.FallbackFont;
        float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var at = new Vector2(centre.X - w / 2, centre.Y);
        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 5, new Color(.01f, .02f, .05f, .85f * c.A));
        DrawString(font, at, text, HorizontalAlignment.Left, -1, size, c);
    }

    private Vector3 Gate(Galaxy g, int planet, int lane)
    {
        var at = Game.Places[planet].Battle.Gates[lane];
        return Game.Places[planet].Offset + new Vector3(at.X, 0, at.Y);
    }

    /// <summary>The two ends of a lane. From -1 it starts off the map.</summary>
    private (Vector3 from, Vector3 to) Lane(Galaxy g, int from, int to)
    {
        var end = Gate(g, to, Array.IndexOf(g.Planets[to].Lanes, from));
        if (from >= 0) return (Gate(g, from, Array.IndexOf(g.Planets[from].Lanes, to)), end);
        return (end + (end - Game.Places[to].Offset).Normalized() * 3200, end);
    }

    private void Dashes(Vector3 a, Vector3 b, Color c, float w)
    {
        int n = Math.Max(1, (int)(a.DistanceTo(b) / 260));
        for (int i = 0; i < n; i++) Line(a.Lerp(b, (i + .2f) / n), a.Lerp(b, (i + .8f) / n), c, w);
    }

    private void Map(Galaxy g)
    {
        float far = Mathf.Clamp((Game.Cam.Distance - 3100) / 900, 0, 1);
        foreach (var p in g.Planets)
            foreach (int to in p.Lanes)
            {
                if (to > p.Index) { var (a, z) = Lane(g, p.Index, to); Dashes(a, z, new Color(Palette.Lane, .6f), 2); }
                else if (to < 0) { var (a, z) = Lane(g, -1, p.Index); Dashes(a, z, new Color(Palette.Enemy, .5f), 2); }
            }

        foreach (var f in g.Travelling)
        {
            var (a, z) = Lane(g, f.From, f.To);
            float t = 1 - (f.Left - Game.Alpha * Galaxy.Dt) / f.Total;
            if (!See(a.Lerp(z, Mathf.Clamp(t, 0, 1)), out var p)) continue;
            Badge(p, f.Owner, f.Ships.GroupBy(s => s.Type).ToDictionary(s => s.Key, s => s.Count()), false);
            Write(p + new Vector2(0, 33), $"{MathF.Ceiling(f.Left):0} s", 14, Palette.Team(f.Owner));
        }

        foreach (var p in g.Planets)
        {
            var centre = Game.Places[p.Index].Offset;
            if (far <= .05f || !See(centre, out var at)) continue;
            float unit = Game.PixelsPerUnit(centre);
            var col = p.Owner == 0 ? Palette.You : Palette.Dim;
            if (Game.FarOut)
            {
                bool chosen = p.Index == Game.Here && Game.Commander.Selected.Count > 0;
                Circle(centre, Battle.SpaceRadius, new Color(chosen ? Palette.Good : col, chosen ? .9f : .55f), chosen ? 2.5f : 1.5f);
                int mine = 0;
                foreach (int owner in new[] { 0, 1 })
                {
                    var count = new Dictionary<ShipType, int>();
                    foreach (ref readonly var s in p.Battle.All) if (s.Active && s.Owner == owner) count[s.Type] = count.GetValueOrDefault(s.Type) + 1;
                    if (count.Count == 0) continue;
                    Badge(at + new Vector2(0, MathF.Max(unit * 420, 28) + 20 + mine * 30), owner, count, owner == 0 && chosen);
                    mine++;
                }
            }
            float top = MathF.Max(unit * 330, 20);
            Write(at - new Vector2(0, top + 18), p.Name, 20, new Color(p.Owner == 0 ? Palette.You : Palette.Text, far));
            string what = p.Landing > 0 ? "Colony ship landing" : p.Owner == 0 ? p.Stats.Kind : p.Stats.Kind + ", unclaimed";
            Write(at - new Vector2(0, top), what, 13, new Color(Palette.Dim, far));
            if (p.Owner == 0 && p.Battle.PlanetHull < p.Battle.PlanetMaxHull * .995f) HullBar(at + new Vector2(0, MathF.Max(unit * 290, 16)), p.Battle.PlanetHull / p.Battle.PlanetMaxHull);
        }
    }

    private void HullBar(Vector2 at, float full)
    {
        DrawRect(new Rect2(at.X - 41, at.Y - 1, 82, 7), new Color(0, 0, 0, .7f));
        DrawRect(new Rect2(at.X - 40, at.Y, 80 * full, 5), full > .5f ? Palette.Good : full > .25f ? Palette.Warn : Palette.Enemy);
    }

    /// <summary>A whole fleet as one plate: an icon and a number for each type.</summary>
    private void Badge(Vector2 at, int owner, Dictionary<ShipType, int> count, bool chosen)
    {
        if (!GetViewportRect().Grow(200).HasPoint(at)) return;
        var font = ThemeDB.FallbackFont;
        var col = Palette.Team(owner);
        float w = count.Count * 40 + 8;
        var box = new Rect2(at - new Vector2(w / 2, 13), new Vector2(w, 26));
        DrawRect(box, new Color(Palette.Panel, .92f));
        DrawRect(box, chosen ? Palette.Good : new Color(col, .7f), false, chosen ? 2 : 1);
        float x = box.Position.X + 16;
        foreach (var type in Hud.Order)
        {
            if (!count.TryGetValue(type, out int n)) continue;
            Icon(this, type, new(x, at.Y), 6.5f, col);
            DrawString(font, new(x + 9, at.Y + 5), n.ToString(), HorizontalAlignment.Left, -1, 14, Palette.Text);
            x += 40;
        }
    }
}
