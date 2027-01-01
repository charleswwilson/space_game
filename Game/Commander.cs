using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Turns the mouse and keyboard into a selection and into commands for player 0.</summary>
public partial class Commander : Node
{
    public const int Me = 0;
    private const float DragStart = 7;

    public Main Game = null!;
    public readonly HashSet<int> Selected = new();
    public readonly List<int>[] Groups = Enumerable.Range(0, 10).Select(_ => new List<int>()).ToArray();
    public bool AimingAttack;
    public int Hover = -1;
    public Rect2? Box;
    public (Vector3 from, Vector3 to)? FacingDrag;

    private Vector2 _leftFrom, _rightFrom;
    private bool _left, _right;
    private double _groupTime;
    private int _lastGroup = -1;

    private Battle B => Game.Battle;

    public void Reset()
    {
        Selected.Clear();
        foreach (var g in Groups) g.Clear();
        Cancel();
    }

    public void Cancel() { AimingAttack = false; Box = null; FacingDrag = null; _left = _right = false; }

    public override void _Process(double delta)
    {
        if (!Game.Playing) { Hover = -1; return; }
        Selected.RemoveWhere(i => !B[i].Active);
        Hover = Box == null ? Pick(GetViewport().GetMousePosition(), -1) : -1;
    }

    /// <summary>The ship under a screen point, or -1. Owner -1 means either side.</summary>
    public int Pick(Vector2 screen, int owner)
    {
        int best = -1;
        float bestGap = 1;
        for (int i = 0; i < B.Count; i++)
        {
            if (!B[i].Active || owner >= 0 && B[i].Owner != owner) continue;
            var p = FleetView.PositionOf(B[i], Game.Alpha);
            if (Game.Cam.IsPositionBehind(p)) continue;
            float reach = MathF.Max(15, Game.PixelsPerUnit(p) * B[i].Stats.Radius * 1.1f);
            float gap = Game.Cam.UnprojectPosition(p).DistanceTo(screen) / reach;
            if (gap < bestGap) { bestGap = gap; best = i; }
        }
        return best;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Game.Playing) return;
        switch (e)
        {
            case InputEventMouseButton m: Button(m); break;
            case InputEventMouseMotion m: Motion(m); break;
            case InputEventKey { Pressed: true, Echo: false } k: KeyDown(k); break;
        }
    }

    private void Button(InputEventMouseButton m)
    {
        switch (m.ButtonIndex)
        {
            case MouseButton.WheelUp when m.Pressed: Game.Cam.Zoom(-1, m.Position); break;
            case MouseButton.WheelDown when m.Pressed: Game.Cam.Zoom(1, m.Position); break;
            case MouseButton.Left when m.Pressed:
                if (AimingAttack)
                {
                    AimingAttack = m.ShiftPressed;
                    int enemy = Pick(m.Position, 1);
                    if (enemy >= 0) Attack(enemy, m.ShiftPressed);
                    else Order(new Command(Me, OrderKind.AttackMove, Mine(), Plane(m.Position), Queue: m.ShiftPressed), Palette.Enemy);
                    break;
                }
                if (m.DoubleClick) { SelectType(Pick(m.Position, Me), m.ShiftPressed); break; }
                _left = true; _leftFrom = m.Position;
                break;
            case MouseButton.Left when _left:
                _left = false;
                if (Box is { } box) { SelectBox(box, m.ShiftPressed); Box = null; }
                else SelectOne(Pick(m.Position, Me), m.ShiftPressed);
                break;
            case MouseButton.Right when m.Pressed:
                if (AimingAttack) { AimingAttack = false; break; }
                _right = true; _rightFrom = m.Position;
                break;
            case MouseButton.Right when _right:
                _right = false;
                RightUp(m);
                FacingDrag = null;
                break;
        }
    }

    private void Motion(InputEventMouseMotion m)
    {
        if ((m.ButtonMask & MouseButtonMask.Middle) != 0) Game.Cam.Turn(m.Relative);
        if (_left && (Box != null || m.Position.DistanceTo(_leftFrom) > DragStart))
            Box = new Rect2(_leftFrom, m.Position - _leftFrom).Abs();
        if (_right && Selected.Count > 0 && (FacingDrag != null || m.Position.DistanceTo(_rightFrom) > DragStart * 2))
            FacingDrag = (Game.Cam.Ground(_rightFrom), Game.Cam.Ground(m.Position));
    }

    private void RightUp(InputEventMouseButton m)
    {
        if (Selected.Count == 0) return;
        if (FacingDrag is { } f)
        {
            var d = f.to - f.from;
            Order(new Command(Me, OrderKind.Move, Mine(), new(f.from.X, f.from.Z), MathF.Atan2(d.Z, d.X), Queue: m.ShiftPressed), Palette.Good);
            return;
        }
        int enemy = Pick(m.Position, 1);
        if (enemy >= 0) Attack(enemy, m.ShiftPressed);
        else Order(new Command(Me, OrderKind.Move, Mine(), Plane(m.Position), Queue: m.ShiftPressed), Palette.Good);
    }

    private void KeyDown(InputEventKey k)
    {
        var key = k.PhysicalKeycode is >= Key.Key0 and <= Key.Key9 ? k.PhysicalKeycode : k.Keycode;
        if (key is >= Key.Key1 and <= Key.Key9)
        {
            int n = (int)(key - Key.Key0);
            if (k.CtrlPressed) { Groups[n].Clear(); Groups[n].AddRange(Selected); Game.Sound.Play("select"); }
            else Recall(n, k.ShiftPressed);
            return;
        }
        switch (key)
        {
            case Key.A when k.CtrlPressed:
                SelectWhere(_ => true, false);
                break;
            case Key.A: StartAttackMove(); break;
            case Key.S: Stop(); break;
            case Key.R: Retreat(k.ShiftPressed); break;
            case Key.F: FocusSelection(); break;
        }
    }

    // ------------------------------------------------------------------ orders

    private int[] Mine() => Selected.OrderBy(i => i).ToArray();
    private System.Numerics.Vector2 Plane(Vector2 screen) { var g = Game.Cam.Ground(screen); return new(g.X, g.Z); }

    private void Order(Command c, Color mark)
    {
        if (Selected.Count == 0) return;
        Game.Send(c);
        Game.Sound.Play("order", -14);
        if (c.Kind is OrderKind.Move or OrderKind.AttackMove) Game.Marks.Ping(new Vector3(c.Point.X, 0, c.Point.Y), mark);
    }

    public void Attack(int enemy, bool queue)
    {
        Order(new Command(Me, OrderKind.Attack, Mine(), Target: enemy, Queue: queue), Palette.Enemy);
        Game.Marks.PingShip(enemy);
    }

    public void StartAttackMove() { if (Selected.Count > 0) AimingAttack = true; }
    public void Stop() => Order(new Command(Me, OrderKind.Stop, Mine()), Palette.Dim);
    public void Retreat(bool queue = false) => Order(new Command(Me, OrderKind.Retreat, Mine(), Queue: queue), Palette.Warn);

    // --------------------------------------------------------------- selection

    private void SelectWhere(Func<int, bool> want, bool add)
    {
        if (!add) Selected.Clear();
        for (int i = 0; i < B.Count; i++) if (B[i].Owner == Me && B[i].Active && want(i)) Selected.Add(i);
        AimingAttack = false;
        if (Selected.Count > 0) Game.Sound.Play("select", -16);
    }

    public void SelectAllOf(ShipType type, bool add) => SelectWhere(i => B[i].Type == type, add);

    public void SelectOne(int id, bool add)
    {
        if (add && id >= 0 && Selected.Contains(id)) { Selected.Remove(id); return; }
        if (id < 0 && add) return;
        SelectWhere(i => i == id, add);
    }

    private void SelectBox(Rect2 box, bool add) => SelectWhere(i =>
    {
        var p = FleetView.PositionOf(B[i], Game.Alpha);
        return !Game.Cam.IsPositionBehind(p) && box.Grow(4).HasPoint(Game.Cam.UnprojectPosition(p));
    }, add);

    private void SelectType(int id, bool add)
    {
        if (id < 0) return;
        var type = B[id].Type;
        var screen = GetViewport().GetVisibleRect();
        SelectWhere(i =>
        {
            var p = FleetView.PositionOf(B[i], Game.Alpha);
            return B[i].Type == type && !Game.Cam.IsPositionBehind(p) && screen.HasPoint(Game.Cam.UnprojectPosition(p));
        }, add);
    }

    public void Recall(int n, bool add = false)
    {
        Groups[n].RemoveAll(i => !B[i].Active);
        if (Groups[n].Count == 0) return;
        SelectWhere(i => Groups[n].Contains(i), add);
        double now = Time.GetTicksMsec() / 1000.0;
        if (_lastGroup == n && now - _groupTime < .4) FocusSelection();
        _lastGroup = n; _groupTime = now;
    }

    public void FocusSelection()
    {
        if (Selected.Count == 0) return;
        var mid = Vector3.Zero;
        foreach (int i in Selected) mid += FleetView.PositionOf(B[i], 1);
        mid /= Selected.Count;
        Game.Cam.JumpTo(new Vector3(mid.X, 0, mid.Z), MathF.Min(Game.Cam.Distance, 1100));
    }
}
