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
    /// <summary>Saved fleets, by the ships' lasting numbers, because places change when ships travel.</summary>
    public readonly List<int>[] Groups = Enumerable.Range(0, 10).Select(_ => new List<int>()).ToArray();
    public bool AimingAttack;
    /// <summary>The ship under the mouse, and the planet it is at.</summary>
    public int Hover = -1, HoverPlace;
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
        // With nothing selected, the player is in charge of whatever they look at.
        if (Selected.Count == 0 && Box == null) Game.Here = Game.Nearest(Game.Cam.Focus);
        (HoverPlace, Hover) = Box == null ? Pick(GetViewport().GetMousePosition(), -1) : (Game.Here, -1);
    }

    /// <summary>Changes the planet being commanded. A selection never spans two.</summary>
    private void GoTo(int place, ref bool add)
    {
        if (place == Game.Here) return;
        Game.Here = place;
        Selected.Clear();
        add = false;
    }

    /// <summary>The ship under a screen point, or -1. Owner -1 means either side.</summary>
    public (int place, int ship) Pick(Vector2 screen, int owner)
    {
        (int, int) best = (Game.Here, -1);
        float bestGap = 1;
        if (Game.FarOut) return best;
        foreach (var place in Game.Places)
        {
        var B = place.Battle;
        for (int i = 0; i < B.Count; i++)
        {
            if (!B[i].Active || owner >= 0 && B[i].Owner != owner) continue;
            var p = Game.At(place.Index, B[i]);
            if (Game.Cam.IsPositionBehind(p)) continue;
            float reach = MathF.Max(15, Game.PixelsPerUnit(p) * B[i].Stats.Radius * 1.1f);
            float gap = Game.Cam.UnprojectPosition(p).DistanceTo(screen) / reach;
            if (gap < bestGap) { bestGap = gap; best = (place.Index, i); }
        }
        }
        return best;
    }

    /// <summary>The planet whose space a screen point falls in, or -1.</summary>
    public int PickPlanet(Vector2 screen)
    {
        var g = Game.Cam.Ground(screen);
        int near = Game.Nearest(g);
        var centre = Game.Places[near].Offset;
        bool inside = g.DistanceTo(centre) < Battle.SpaceRadius * 1.15f
            || !Game.Cam.IsPositionBehind(centre) && Game.Cam.UnprojectPosition(centre).DistanceTo(screen) < 45;
        return inside ? near : -1;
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
                    if (Elsewhere(m.Position, m.ShiftPressed)) { AimingAttack = false; break; }
                    int enemy = Pick(m.Position, 1).ship;
                    if (enemy >= 0) Attack(enemy, m.ShiftPressed);
                    else Order(new Command(Me, OrderKind.AttackMove, Mine(), Plane(m.Position), Queue: m.ShiftPressed), Palette.Enemy);
                    break;
                }
                if (m.DoubleClick && Game.FarOut) { if (PickPlanet(m.Position) is >= 0 and var p) Game.Visit(p); break; }
                if (m.DoubleClick) { SelectType(Pick(m.Position, Me), m.ShiftPressed); break; }
                _left = true; _leftFrom = m.Position;
                break;
            case MouseButton.Left when _left:
                _left = false;
                if (Box is { } box) { SelectBox(box, m.ShiftPressed); Box = null; }
                else if (Game.FarOut) SelectPlanet(PickPlanet(m.Position));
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
        if (Elsewhere(FacingDrag == null ? m.Position : _rightFrom, m.ShiftPressed)) return;
        if (FacingDrag is { } f)
        {
            f = (f.from - Game.Places[Game.Here].Offset, f.to - Game.Places[Game.Here].Offset);
            var d = f.to - f.from;
            Order(new Command(Me, OrderKind.Move, Mine(), new(f.from.X, f.from.Z), MathF.Atan2(d.Z, d.X), Queue: m.ShiftPressed), Palette.Good);
            return;
        }
        int enemy = Pick(m.Position, 1).ship;
        if (enemy >= 0) Attack(enemy, m.ShiftPressed);
        else Order(new Command(Me, OrderKind.Move, Mine(), Plane(m.Position), Queue: m.ShiftPressed), Palette.Good);
    }

    /// <summary>A click outside this planet's space: sends the fleet along the lanes. False when the click was here.</summary>
    private bool Elsewhere(Vector2 screen, bool queue)
    {
        if (Game.Map == null || Selected.Count == 0) return false;
        int to = PickPlanet(screen);
        if (to == Game.Here) return false;
        if (to < 0) Game.Hud.Say("Ships can only travel along lanes. Right-click a planet to send them there.", Palette.Warn);
        else Travel(to, queue);
        return true;
    }

    public void Travel(int to, bool queue)
    {
        Game.Send(new GalaxyCommand(Me, GalaxyOrder.Travel, Game.Here, to, Mine(), Queue: queue));
        Game.Sound.Play("order", -14);
        Game.Marks.Ping(Game.Places[to].Offset, Palette.Good);
        Game.Hud.Say($"Sending {(Selected.Count == 1 ? "1 ship or wing" : Selected.Count + " ships and wings")} to {Game.Map!.Planets[to].Name}. They jump together from the lane.", Palette.Text);
    }

    private void KeyDown(InputEventKey k)
    {
        var key = k.PhysicalKeycode is >= Key.Key0 and <= Key.Key9 ? k.PhysicalKeycode : k.Keycode;
        if (key is >= Key.Key1 and <= Key.Key9)
        {
            int n = (int)(key - Key.Key0);
            if (k.CtrlPressed) { Groups[n].Clear(); Groups[n].AddRange(Selected.Select(i => B[i].Uid)); Game.Sound.Play("select"); }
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
    private System.Numerics.Vector2 Plane(Vector2 screen) { var g = Game.Cam.Ground(screen); g -= Game.Places[Game.Here].Offset; return new(g.X, g.Z); }

    private void Order(Command c, Color mark)
    {
        if (Selected.Count == 0) return;
        Game.Send(c);
        Game.Sound.Play("order", -14);
        if (c.Kind is OrderKind.Move or OrderKind.AttackMove) Game.Marks.Ping(new Vector3(c.Point.X, 0, c.Point.Y) + Game.Places[Game.Here].Offset, mark);
    }

    public void Attack(int enemy, bool queue)
    {
        Order(new Command(Me, OrderKind.Attack, Mine(), Target: enemy, Queue: queue), Palette.Enemy);
        Game.Marks.PingShip(enemy);
    }

    public void StartAttackMove() { if (Selected.Count > 0) AimingAttack = true; }
    public void Stop() => Order(new Command(Me, OrderKind.Stop, Mine()), Palette.Dim);
    public void Retreat(bool queue = false)
    {
        if (Selected.Count == 0) return;
        if (Game.Map == null) { Order(new Command(Me, OrderKind.Retreat, Mine(), Queue: queue), Palette.Warn); return; }
        int to = Game.Map.Refuge(Game.Here);
        if (to >= 0) Travel(to, queue);
        else Game.Hud.Say("You have no other planet to retreat to.", Palette.Warn);
    }

    // --------------------------------------------------------------- selection

    private void SelectWhere(Func<int, bool> want, bool add)
    {
        if (!add) Selected.Clear();
        for (int i = 0; i < B.Count; i++) if (B[i].Owner == Me && B[i].Active && want(i)) Selected.Add(i);
        AimingAttack = false;
        if (Selected.Count > 0) Game.Sound.Play("select", -16);
    }

    public void SelectAllOf(ShipType type, bool add) => SelectWhere(i => B[i].Type == type, add);

    /// <summary>Takes the warships at a planet, or its colony ships when there is nothing else.</summary>
    public void SelectPlanet(int place)
    {
        bool add = false;
        if (place >= 0) GoTo(place, ref add);
        bool armed = false;
        for (int i = 0; i < B.Count; i++) armed |= B[i].Active && B[i].Owner == Me && B[i].Stats.Armed;
        SelectWhere(i => place >= 0 && B[i].Stats.Armed == armed, false);
    }

    public void SelectOne((int place, int ship) at, bool add)
    {
        if (at.ship >= 0) GoTo(at.place, ref add);
        int id = at.ship;
        if (add && id >= 0 && Selected.Contains(id)) { Selected.Remove(id); return; }
        if (id < 0 && add) return;
        SelectWhere(i => i == id, add);
    }

    private void SelectBox(Rect2 box, bool add)
    {
        bool In(Place place, int i)
        {
            var p = Game.At(place.Index, place.Battle[i]);
            return !Game.Cam.IsPositionBehind(p) && box.Grow(4).HasPoint(Game.Cam.UnprojectPosition(p));
        }
        // Where the box covers more than one planet, it takes the one with most of the player's ships.
        int Inside(Place place) => Enumerable.Range(0, place.Battle.Count).Count(i => place.Battle[i].Active && place.Battle[i].Owner == Me && In(place, i));
        var best = Game.Places.MaxBy(p => Inside(p) * 2 + (p.Index == Game.Here ? 1 : 0))!;
        if (Inside(best) > 0) GoTo(best.Index, ref add);
        SelectWhere(i => In(Game.Places[Game.Here], i), add);
    }

    private void SelectType((int place, int ship) at, bool add)
    {
        if (at.ship < 0) return;
        GoTo(at.place, ref add);
        int id = at.ship;
        var type = B[id].Type;
        var screen = GetViewport().GetVisibleRect();
        SelectWhere(i =>
        {
            var p = Game.At(Game.Here, B[i]);
            return B[i].Type == type && !Game.Cam.IsPositionBehind(p) && screen.HasPoint(Game.Cam.UnprojectPosition(p));
        }, add);
    }

    /// <summary>How many of a saved fleet are left, including those on the way somewhere.</summary>
    public int GroupSize(int n)
    {
        if (Groups[n].Count == 0) return 0;
        int left = Game.Map?.Travelling.Sum(f => f.Ships.Count(s => Groups[n].Contains(s.Uid))) ?? 0;
        foreach (var p in Game.Places)
            foreach (ref readonly var s in p.Battle.All) if (s.Active && s.Owner == Me && Groups[n].Contains(s.Uid)) left++;
        return left;
    }

    public void Recall(int n, bool add = false)
    {
        if (GroupSize(n) == 0) return;
        if (Game.Map != null)
        {
            int place = Game.Map.Where(Groups[n]);
            if (place < 0) { Game.Hud.Say($"Fleet {n} is between planets.", Palette.Text); return; }
            GoTo(place, ref add);
        }
        SelectWhere(i => Groups[n].Contains(B[i].Uid), add);
        double now = Time.GetTicksMsec() / 1000.0;
        if (_lastGroup == n && now - _groupTime < .4) FocusSelection();
        _lastGroup = n; _groupTime = now;
    }

    public void FocusSelection()
    {
        if (Selected.Count == 0) return;
        var mid = Vector3.Zero;
        foreach (int i in Selected) mid += Game.At(Game.Here, B[i]);
        mid /= Selected.Count;
        Game.Cam.JumpTo(new Vector3(mid.X, 0, mid.Z), MathF.Min(Game.Cam.Distance, 1100));
    }
}
