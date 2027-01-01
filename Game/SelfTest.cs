using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>
/// Plays the game with made-up mouse and key presses and checks what happens.
/// Run with: godot --path . -- --selftest [--only=battle|map|raid] [--quick] [--shots=folder]
/// </summary>
public partial class SelfTest : Node
{
    public Main Game = null!;
    private string? _shots;
    private int _failed;
    /// <summary>Draws coarsely except in screenshots, for computers without a graphics card.</summary>
    private bool _quick;
    private void Draw(bool well)
    {
        GetViewport().Scaling3DScale = well ? 1 : .1f;
        GetViewport().Disable3D = _quick && !well;
        GetViewport().Msaa3D = well ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Disabled;
    }

    public override async void _Ready()
    {
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?[8..];
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..] ?? "";
        _quick = OS.GetCmdlineUserArgs().Contains("--quick");
        Draw(!_quick);
        try
        {
            if (only is "" or "battle") await Run();
            if (only is "" or "map") await RunMap();
            if (only is "" or "raid") await RunRaid();
        }
        catch (Exception e) { GD.Print("FAIL crashed: " + e); _failed++; }
        GD.Print(_failed == 0 ? "SELFTEST PASSED" : $"SELFTEST FAILED {_failed}");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void Check(string name, bool ok, string detail = "") { GD.Print($"{(ok ? "ok  " : "FAIL")} {name} {detail}"); if (!ok) _failed++; }
    private async Task Frames(int n = 2) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Until(Func<bool> done, int most = 4000)
    {
        Draw(false); // nobody is looking
        for (int i = 0; i < most && !done(); i++) await Frames(1);
        Draw(!_quick);
    }

    private async Task Shot(string name)
    {
        if (_shots == null) return;
        Draw(true);
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_shots}/{name}.png");
        Draw(!_quick);
    }

    private async Task Key_(Key k, bool ctrl = false, bool shift = false)
    {
        foreach (bool down in new[] { true, false })
            Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = down, CtrlPressed = ctrl, ShiftPressed = shift });
        await Frames();
    }

    private Vector2 ToWindow(Vector2 p) => GetViewport().GetScreenTransform() * p;

    private async Task Mouse(Vector2 from, Vector2 to, MouseButton b, bool shift = false, bool twice = false)
    {
        var mask = b == MouseButton.Left ? MouseButtonMask.Left : b == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Middle;
        from = ToWindow(from); to = ToWindow(to);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = from, GlobalPosition = from });
        Input.ParseInputEvent(new InputEventMouseButton { Position = from, GlobalPosition = from, ButtonIndex = b, Pressed = true, ShiftPressed = shift, DoubleClick = twice });
        await Frames(1);
        if (from != to)
            for (int i = 1; i <= 4; i++)
            {
                var p = from.Lerp(to, i / 4f);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = (to - from) / 4, ButtonMask = mask });
                await Frames(1);
            }
        Input.ParseInputEvent(new InputEventMouseButton { Position = to, GlobalPosition = to, ButtonIndex = b, Pressed = false, ShiftPressed = shift });
        await Frames();
    }

    private Vector2 OnScreen(int id) => Game.Cam.UnprojectPosition(Game.At(Game.Here, Game.Battle[id]));
    private static IEnumerable<Node> Everything(Node n) { yield return n; foreach (var c in n.GetChildren()) foreach (var d in Everything(c)) yield return d; }
    private Button Find(string text) => Everything(Game.Hud).OfType<Button>().First(b => b.Text.StartsWith(text) && b.IsVisibleInTree());

    private async Task Run()
    {
        var c = Game.Commander;
        Game.Cam.EdgePan = false;
        await Frames(5);
        await Shot("1-start");
        int before = Game.Battle.Tick;
        await Frames(10);
        Check("nothing moves before the battle", Game.Battle.Tick == before);
        var next = Find("Single battle").GetGlobalRect().GetCenter();
        await Mouse(next, next, MouseButton.Left);
        // The first "Armor" button belongs to the first row, destroyers; "Laser" likewise.
        Game.Fit.Set(ShipType.Bomber, DefenceType.Plain);
        Game.Hud.ShowFit();
        await Frames();
        var laser = Find("Laser").GetGlobalRect().GetCenter();
        await Mouse(laser, laser, MouseButton.Left);
        Check("clicking an upgrade fits it", Game.Fit.Gun(ShipType.Destroyer) == GunType.Laser && Game.Fit.Spent == 4);
        await Shot("1b-upgrades");
        Game.Fit = Loadout.Suggested();
        Game.EnemyFit = new Loadout();
        Game.EnemyFit.Set(ShipType.Destroyer, GunType.Laser); Game.EnemyFit.Set(ShipType.Flak, GunType.Plasma); Game.EnemyFit.Set(ShipType.Destroyer, DefenceType.Shields);
        Game.Hud.ShowFit();
        await Frames();
        var go = Find("Begin battle").GetGlobalRect().GetCenter();
        await Mouse(go, go, MouseButton.Left);
        Check("Begin starts the battle with the upgrades", Game.Playing && Game.Battle[0].Stats.Defence == DefenceType.Armor && Game.Battle[0].Stats.Gun == GunType.Plasma);
        await Key_(Key.Space);
        Check("Space pauses", Game.Paused);

        var screen = GetViewport().GetVisibleRect().Size;
        await Mouse(new(20, 90), screen - new Vector2(20, 130), MouseButton.Left);
        Check("a drag box selects the fleet", c.Selected.Count == 26, $"{c.Selected.Count}");
        await Shot("2-selected");
        await Mouse(OnScreen(0), OnScreen(0), MouseButton.Left);
        Check("a click selects one ship", c.Selected.SetEquals(new[] { 0 }));
        await Mouse(OnScreen(0), OnScreen(0), MouseButton.Left, twice: true);
        Check("a double-click selects that type", c.Selected.Count == 6 && c.Selected.All(i => Game.Battle[i].Type == ShipType.Destroyer));
        await Key_(Key.Key1, ctrl: true);
        await Mouse(OnScreen(6), OnScreen(6), MouseButton.Left);
        await Mouse(OnScreen(7), OnScreen(7), MouseButton.Left, shift: true);
        Check("Shift-click adds a ship", c.Selected.SetEquals(new[] { 6, 7 }));
        await Key_(Key.Key1);
        Check("a saved fleet comes back", c.Selected.Count == 6);

        var spot = new Vector2(screen.X * .62f, screen.Y * .4f);
        var want = Game.Cam.Ground(spot);
        await Mouse(spot, spot, MouseButton.Right);
        var o = Game.Battle.OrdersOf(0);
        Check("right-click moves, and shows while paused", o.Count == 1 && o[0].Kind == OrderKind.Move && Math.Abs(o[0].Point.X - want.X) < 400);
        await Mouse(spot, spot + new Vector2(0, 120), MouseButton.Right, shift: true);
        o = Game.Battle.OrdersOf(0);
        Check("Shift with a right-drag queues a move with a facing", o.Count == 2 && Math.Abs(o[1].Facing - Math.PI / 2) < .3, $"{(o.Count > 1 ? o[1].Facing : 0)}");
        await Key_(Key.S);
        Check("S clears orders", Game.Battle.OrdersOf(0).Count == 0);
        await Key_(Key.R);
        Check("R retreats", Game.Battle.OrdersOf(0)[0].Kind == OrderKind.Retreat);
        await Key_(Key.S);

        float far = Game.Cam.Distance;
        for (int i = 0; i < 20; i++)
            Input.ParseInputEvent(new InputEventMouseButton { Position = ToWindow(spot), ButtonIndex = MouseButton.WheelDown, Pressed = true });
        await Frames(60);
        Check("the wheel zooms out", Game.Cam.Distance > far * 2, $"{Game.Cam.Distance:0}");
        float yaw = Game.Cam.Yaw;
        await Mouse(spot, spot + new Vector2(80, 0), MouseButton.Middle);
        Check("middle-drag turns the camera", Game.Cam.Yaw != yaw);
        Game.Cam.Yaw = 0;
        Game.Cam.JumpTo(Vector3.Zero, 3600, true);
        await Frames();

        int foe = Enumerable.Range(0, Game.Battle.Count).First(i => Game.Battle[i].Owner == 1);
        await Mouse(OnScreen(foe), OnScreen(foe), MouseButton.Right);
        o = Game.Battle.OrdersOf(0);
        Check("right-click on an enemy attacks it", o.Count == 1 && o[0].Kind == OrderKind.Attack && Game.Battle[o[0].Target].Owner == 1);
        await Key_(Key.A, ctrl: true);
        Check("Ctrl + A selects everything", c.Selected.Count == 26);
        await Key_(Key.A);
        Check("A waits for a click", c.AimingAttack);
        var at = Game.Cam.UnprojectPosition(new Vector3(700, 0, 500));
        await Mouse(at, at, MouseButton.Left);
        Check("A then click attack-moves", Game.Battle.OrdersOf(0)[0].Kind == OrderKind.AttackMove && !c.AimingAttack);
        await Shot("3-map");
        await Key_(Key.Escape);
        Check("Esc opens the menu", !Game.Playing);
        await Shot("4-menu");
        await Key_(Key.Escape);
        await Key_(Key.Space);
        Check("Space resumes", !Game.Paused && Game.Playing);
        await Key_(Key.Equal); await Key_(Key.Equal);
        Check("+ speeds up", Game.Speed == 4);

        bool Fighting() => Game.Battle.Strength(0) + Game.Battle.Strength(1) < 185;
        await Until(Fighting);
        Check("the fleets meet and fight", Fighting(), $"at {Game.Battle.Time:0}s");
        await Key_(Key.Minus); await Key_(Key.Minus); await Key_(Key.Minus);
        await Look(700);
        await Shot("5-fight");
        await Look(330);
        await Shot("6-close");
        await Look(1700);
        await Shot("7-wide");
        for (int i = 0; i < 4; i++) await Key_(Key.Equal);
        await Until(() => Game.Hud.CoverShown, 9000);
        Check("the battle ends with a result", Game.Battle.Winner >= 0 && Game.Hud.CoverShown, $"winner {Game.Battle.Winner} at {Game.Battle.Time:0}s");
        await Shot("8-end");
        var again = Find("Fight again").GetGlobalRect().GetCenter();
        await Mouse(again, again, MouseButton.Left);
        Check("Fight again returns to the upgrades", !Game.Playing && Game.Battle.Winner < 0 && Game.EnemyFit.Spent == Loadout.Points);
        await Key_(Key.Escape);
        Check("Esc does not skip the upgrade screen", !Game.Playing);
        go = Find("Begin battle").GetGlobalRect().GetCenter();
        await Mouse(go, go, MouseButton.Left);
        Check("and a new battle begins", Game.Playing && Game.Battle.Time < 5);
    }

    private async Task Click(string text) { var at = Find(text).GetGlobalRect().GetCenter(); await Mouse(at, at, MouseButton.Left); }
    private async Task ClickAt(Vector2 at, MouseButton b = MouseButton.Left) => await Mouse(at, at, b);
    private Vector2 PlanetOnScreen(int i) => Game.Cam.UnprojectPosition(Game.Places[i].Offset);
    private async Task SpeedUp() { for (int i = 0; i < 4; i++) await Key_(Key.Equal); }

    private async Task RunMap()
    {
        var c = Game.Commander;
        Game.Cam.EdgePan = false;
        Game.ShowStart();
        await Frames(4);
        await Shot("m1-start");
        await Click("Three planets");
        var g = Game.Map!;
        await Frames(40);
        Check("the map begins at the home world", Game.Playing && Game.Here == 0 && g.Winner < 0);
        await Shot("m2-home");

        float money = g.Credits;
        var yard = Everything(Game.Hud).OfType<Button>().Where(b => b.IsVisibleInTree() && b.CustomMinimumSize.Y == 46).ToList();
        await ClickAt(yard[0].GetGlobalRect().GetCenter());
        await Frames(6);
        Check("a click in the shipyard orders a colony ship", g.Planets[0].Queue.Count == 1 && g.Planets[0].Queue[0].Type == ShipType.Colony && g.Credits < money - 250);

        await Key_(Key.Tab);
        await Frames(50);
        Check("Tab shows the whole map", Game.FarOut);
        await ClickAt(PlanetOnScreen(0));
        Check("there, a click on a planet takes its fleet", c.Selected.Count == 5, $"{c.Selected.Count}");
        await Key_(Key.Key1, ctrl: true);
        await Shot("m3-map");
        await ClickAt(PlanetOnScreen(1), MouseButton.Right);
        await Frames(6);
        Check("right-click on another planet sends the fleet by its lane", Enumerable.Range(0, 5).All(i => Game.Battle.OrdersOf(i).Count == 1 && Game.Battle.OrdersOf(i)[0].Kind == OrderKind.Retreat));
        await ClickAt(Game.Cam.UnprojectPosition(new Vector3(400, 0, 3800)), MouseButton.Right);
        await Shot("m4-nolane");
        await SpeedUp();
        await Until(() => g.Travelling.Count > 0);
        Check("the fleet leaves together", g.Travelling.Count == 1 && g.Travelling[0].Ships.Count == 5 && c.GroupSize(1) == 5, $"{g.Travelling.Count} groups");
        await Frames(20);
        await Shot("m5-lane");
        await Until(() => g.Planets[1].Ships(0) > 0);
        await Key_(Key.Key1);
        Check("a saved fleet is found again after its jump", Game.Here == 1 && c.Selected.Count == 5);
        await Key_(Key.Tab);
        await Frames(60);
        Check("Tab goes back to the fleet's planet", !Game.FarOut && Game.Nearest(Game.Cam.Focus) == 1);
        await Shot("m6-cinder");

        // Zooming with the wheel goes from one planet to the whole map without a break.
        int guard = Enumerable.Range(0, Game.Battle.Count).First(i => Game.Battle[i].Active && Game.Battle[i].Owner == 1);
        await ClickAt(OnScreen(guard), MouseButton.Right);
        await Frames(4);
        Check("orders work at another planet", c.Selected.All(i => Game.Battle.OrdersOf(i).Count == 1 && Game.Battle.OrdersOf(i)[0].Kind == OrderKind.Attack));
        await Until(() => g.Planets[1].Battle.Shots.Count > 3);
        await Look(900);
        await Shot("m7-fight");
        await Until(() => g.Planets[1].Ships(1) == 0 || g.Planets[1].Ships(0) == 0);
        Check("the guards are beaten", g.Planets[1].Ships(0) > 0, $"{g.Planets[1].Ships(0)} of 5 left");

        int ship = Enumerable.Range(0, g.Planets[0].Battle.Count).First(i => g.Planets[0].Battle[i] is { Active: true, Type: ShipType.Colony });
        await ClickAt(new Vector2(150, 190)); // Haven in the empire list
        await Frames(60);
        Check("the empire list takes the camera to a planet", Game.Nearest(Game.Cam.Focus) == 0 && Game.Cam.Distance < 3200);
        await ClickAt(Game.Cam.UnprojectPosition(Game.At(0, g.Planets[0].Battle[ship])));
        Check("a click takes a ship at another planet than the last", Game.Here == 0 && c.Selected.SetEquals(new[] { ship }));
        Game.Cam.JumpTo(Game.Places[0].Offset, 300, true);
        Game.Cam.JumpTo(Game.At(0, g.Planets[0].Battle[ship]), 260, true);
        await Frames(3);
        await Shot("m8-colony-ship");
        await Key_(Key.Tab);
        await Frames(50);
        await ClickAt(PlanetOnScreen(1), MouseButton.Right);
        await Until(() => g.Planets[1].Owner == 0, 6000);
        Check("the colony ship lands and the planet is taken", g.Planets[1].Owner == 0, $"at {g.Time:0}s");

        await Key_(Key.U);
        Check("U opens the upgrades and stops time", !Game.Playing);
        if (!g.CanUpgrade) { await Key_(Key.Escape); await Until(() => g.CanUpgrade); await Key_(Key.U); }
        await Click("Laser");
        Check("an upgrade is bought", g.Fits[0].Gun(ShipType.Destroyer) == GunType.Laser);
        await Shot("m9-upgrades");
        await Click("Back to the map");
        Check("and the map goes on", Game.Playing);
        await Until(() => g.Credits > 320);
        await Click("Develop");
        await Frames(6);
        Check("Develop improves a planet", g.Planets[0].Developed);

        await Key_(Key.Escape);
        await Shot("m13-menu");
        await Click("Main menu");
        await Click("Single battle");
        Check("the single battle is still there", Game.Map == null && !Game.Playing);
    }

    /// <summary>The computer plays both sides, to see a raid and the end of a match.</summary>
    private async Task RunRaid()
    {
        var c = Game.Commander;
        Game.Cam.EdgePan = false;
        Game.BeginMap();
        var g = Game.Map!;
        await Frames(4);
        await SpeedUp();
        Game.AutoPlay = true;
        c.SelectPlanet(-1);
        await Until(() => g.Travelling.Any(f => f.From < 0), 9000);
        Game.Overview(true);
        await Frames(20);
        await Shot("m10-raid");
        int hit = g.Travelling.FirstOrDefault(f => f.From < 0)?.To ?? 1;
        await Until(() => g.Planets[hit].Battle.PlanetHull < g.Planets[hit].Battle.PlanetMaxHull * .97f || g.Planets[hit].Ships(0) > 2 && g.Planets[hit].Ships(1) > 2, 4000);
        Game.Visit(hit);
        await Frames(40);
        await Shot("m11-defence");
        if (_quick) { Game.Hud.ShowEnd(g); await Shot("m12-end"); return; } // the rest takes long to draw
        await Until(() => Game.Hud.CoverShown, 30000);
        Check("the match ends with a result", g.Winner >= 0 && Game.Hud.CoverShown, $"winner {g.Winner} at {g.Time / 60:0.0} min");
        Game.AutoPlay = false;
        await Click("Play again");
        Check("Play again starts a new match", Game.Playing && Game.Map!.Time < 5 && Game.Map != g);
    }

    private async Task Look(float distance)
    {
        // Aim at whichever destroyer has most ships around it.
        var b = Game.Battle;
        int best = 0, most = -1;
        for (int i = 0; i < b.Count; i++)
        {
            if (!b[i].Active || b[i].Stats.IsWing) continue;
            int near = Enumerable.Range(0, b.Count).Count(j => b[j].Active && (b[j].Pos - b[i].Pos).Length() < 400);
            if (near > most) { most = near; best = i; }
        }
        Game.Cam.JumpTo(Game.At(Game.Here, b[best]) * new Vector3(1, 0, 1), distance, true);
        await Frames(6);
    }
}
