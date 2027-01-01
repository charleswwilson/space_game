using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>
/// Plays the game with made-up mouse and key presses and checks what happens.
/// Run with: godot --path . -- --selftest [--shots=folder]
/// </summary>
public partial class SelfTest : Node
{
    public Main Game = null!;
    private string? _shots;
    private int _failed;

    public override async void _Ready()
    {
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?[8..];
        try { await Run(); }
        catch (Exception e) { GD.Print("FAIL crashed: " + e); _failed++; }
        GD.Print(_failed == 0 ? "SELFTEST PASSED" : $"SELFTEST FAILED {_failed}");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void Check(string name, bool ok, string detail = "") { GD.Print($"{(ok ? "ok  " : "FAIL")} {name} {detail}"); if (!ok) _failed++; }
    private async Task Frames(int n = 2) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Until(Func<bool> done, int most = 4000)
    {
        GetViewport().Scaling3DScale = .25f; // nobody is looking, so draw less
        for (int i = 0; i < most && !done(); i++) await Frames(1);
        GetViewport().Scaling3DScale = 1;
    }

    private async Task Shot(string name)
    {
        if (_shots == null) return;
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_shots}/{name}.png");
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

    private Vector2 OnScreen(int id) => Game.Cam.UnprojectPosition(FleetView.PositionOf(Game.Battle[id], Game.Alpha));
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
        var next = Find("Choose upgrades").GetGlobalRect().GetCenter();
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
        Game.Cam.JumpTo(new Vector3(b[best].Pos.X, 0, b[best].Pos.Y), distance, true);
        await Frames(6);
    }
}
