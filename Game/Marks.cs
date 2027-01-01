using System;
using System.Collections.Generic;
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
        const int n = 32;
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
            ShipType.Flak => new Vector2[] { new(-.8f, -.8f), new(.8f, -.8f), new(.8f, .8f), new(-.8f, .8f) },
            _ => new Vector2[] { new(0, -1.35f), new(.8f, -.3f), new(.8f, .8f), new(0, 1.2f), new(-.8f, .8f), new(-.8f, -.3f) },
        };
        var back = new Vector2[shape.Length]; var front = new Vector2[shape.Length];
        for (int i = 0; i < shape.Length; i++) { back[i] = p + shape[i] * (r + 2); front[i] = p + shape[i] * r; }
        on.DrawColoredPolygon(back, dark);
        on.DrawColoredPolygon(front, c);
        if (type == ShipType.Flak) { on.DrawLine(p - new Vector2(r * .5f, 0), p + new Vector2(r * .5f, 0), dark, 2); on.DrawLine(p - new Vector2(0, r * .5f), p + new Vector2(0, r * .5f), dark, 2); }
        if (type == ShipType.Destroyer) on.DrawLine(p - new Vector2(0, r * .7f), p + new Vector2(0, r * .6f), dark, 2);
    }

    public override void _Draw()
    {
        if (Game.Battle == null || !Game.ShowMarks) return;
        var b = Game.Battle;
        var cmd = Game.Commander;

        var screen = GetViewportRect().Grow(40);
        foreach (int i in cmd.Selected)
        {
            if (!b[i].Active) continue;
            var from = FleetView.PositionOf(b[i], Game.Alpha);
            foreach (var o in b.OrdersOf(i))
            {
                Vector3 to;
                if (o.Kind == OrderKind.Attack)
                {
                    if (!b[o.Target].Active) continue;
                    to = FleetView.PositionOf(b[o.Target], Game.Alpha);
                }
                else to = new Vector3(o.Point.X, 0, o.Point.Y);
                var c = o.Kind switch { OrderKind.Move => Palette.Good, OrderKind.Retreat => Palette.Warn, _ => Palette.Enemy };
                Line(from, to, new Color(c, .28f));
                from = to;
            }
        }

        for (int i = 0; i < b.Count; i++)
        {
            ref readonly var s = ref b[i];
            if (!s.Active) continue;
            var at = FleetView.PositionOf(in s, Game.Alpha);
            if (!See(at, out var p) || !screen.HasPoint(p)) continue;
            bool mine = s.Owner == Commander.Me, chosen = cmd.Selected.Contains(i), hover = cmd.Hover == i;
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
                float r = s.Type == ShipType.Destroyer ? 8 : 6.5f;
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

        foreach (var ping in _pings)
        {
            float t = (float)((_now - ping.born) / .6);
            if (ping.ship >= 0 && !b[ping.ship].Active) continue;
            var at = ping.ship >= 0 ? FleetView.PositionOf(b[ping.ship], Game.Alpha) : ping.at;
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
}
