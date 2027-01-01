using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>One planet as it is drawn: its battle, and where that sits in the world.</summary>
public sealed class Place
{
    public int Index;
    public Battle Battle = null!;
    public Vector3 Offset;
    public Node3D Root = null!;
    public FleetView Ships = null!;
    public Effects Effects = null!;
}

/// <summary>Runs the game at its fixed rate and hands the results to the parts that draw it.</summary>
public partial class Main : Node3D
{
    private static readonly float[] Speeds = { .25f, .5f, 1, 2, 4 };

    /// <summary>The three-planet match, or null in a single battle.</summary>
    public Galaxy? Map;
    public readonly List<Place> Places = new();
    /// <summary>The planet whose ships the player is commanding.</summary>
    public int Here;
    public Battle Battle => Places[Here].Battle;

    public CameraRig Cam = null!;
    public Commander Commander = null!;
    public Marks Marks = null!;
    public Sfx Sound = null!;
    public Hud Hud = null!;
    public bool Paused, ShowMarks = true;
    public bool AutoPlay; // the computer also plays the blue side (used by tests)
    /// <summary>How far between two steps the picture is, 0 to 1.</summary>
    public float Alpha { get; private set; }
    public float Speed => Speeds[_speed];
    public bool Playing => !Hud.CoverShown;
    /// <summary>Zoomed out so far that planets matter and single ships do not.</summary>
    public bool FarOut => Map != null && Cam.Distance > 5200;

    /// <summary>The player's upgrades. In single battles they are kept from one to the next.</summary>
    public Loadout Fit { get => Map?.Fits[0] ?? _fit; set => _fit = value; }
    public Loadout EnemyFit { get => Map?.Fits[1] ?? _enemyFit; set => _enemyFit = value; }

    private Loadout _fit = Loadout.Suggested(), _enemyFit = new();
    private int _speed = 2;
    private double _owed;
    private float _time, _endDelay;
    private ComputerPlayer _enemy = null!, _stand = null!;
    private EmpireComputer _empire = null!;

    public override void _Ready()
    {
        AddChild(new World());
        AddChild(Cam = new CameraRig());
        AddChild(Sound = new Sfx());
        AddChild(Commander = new Commander { Game = this });
        var under = new CanvasLayer { Layer = 0 };
        AddChild(under);
        under.AddChild(Marks = new Marks { Game = this });
        AddChild(Hud = new Hud { Game = this, Layer = 1 });
        ShowStart();
        if (OS.GetCmdlineUserArgs().Contains("--selftest")) AddChild(new SelfTest { Game = this });
    }

    // --------------------------------------------------------- starting a game

    public void ShowStart() { DeployMap(); Cam.Locked = true; Overview(true); Hud.ShowStart(); }

    /// <summary>Sets up a single battle and opens the screen to choose upgrades.</summary>
    public void NewBattle()
    {
        _enemyFit = Loadout.Random(new Random());
        DeployBattle();
        Cam.Locked = true;
        Hud.ShowFit();
    }

    public void BeginBattle() { DeployBattle(); Continue(); }

    public void BeginMap()
    {
        DeployMap();
        Continue();
        Cam.JumpTo(Places[0].Offset + new Vector3(250, 0, -150), 2300, true);
    }

    private void DeployBattle()
    {
        Map = null;
        Reset(new[] { (Scenario.FirstBattle(_fit.Copy(), _enemyFit), Vector3.Zero, PlanetKind.Home) });
        _enemy = new ComputerPlayer(1);
        _stand = new ComputerPlayer(0);
        Cam.SetLimits(Vector3.Zero, Battle.SpaceRadius, 4600, 14000);
        Cam.JumpTo(new Vector3(-980, 0, 40), 1000, true);
    }

    private void DeployMap()
    {
        Map = Galaxy.ThreePlanets(Random.Shared.Next());
        _empire = new EmpireComputer();
        Reset(Map.Planets.Select(p => (p.Battle, new Vector3(p.Position.X, 0, p.Position.Y), p.Kind)));
        Cam.SetLimits(Vector3.Zero, 9500, 17500, 60000);
    }

    private void Reset(IEnumerable<(Battle battle, Vector3 at, PlanetKind kind)> places)
    {
        foreach (var p in Places) { RemoveChild(p.Root); p.Root.QueueFree(); }
        Places.Clear();
        foreach (var (battle, at, kind) in places)
        {
            var p = new Place { Index = Places.Count, Battle = battle, Offset = at, Root = new Node3D { Position = at }, Ships = new FleetView(), Effects = new Effects() };
            AddChild(p.Root);
            p.Root.AddChild(new PlanetView { Battle = battle, Kind = kind, Lanes = Map?.Planets[p.Index].Lanes });
            p.Root.AddChild(p.Ships);
            p.Root.AddChild(p.Effects);
            Places.Add(p);
        }
        Here = 0;
        Commander.Reset();
        Hud.Clear();
        _owed = 0; _endDelay = 0; _speed = 2; Alpha = 0; Paused = false;
        Cam.Yaw = 0; Cam.Pitch = Mathf.DegToRad(50);
    }

    public void Continue() { Hud.HideCover(); Cam.Locked = false; }

    private void OpenMenu() { Commander.Cancel(); Cam.Locked = true; Hud.ShowMenu(); }
    public void OpenUpgrades() { Commander.Cancel(); Cam.Locked = true; Hud.ShowFit(); }

    // ------------------------------------------------------------------ orders

    /// <summary>A battle order for the ships at <see cref="Here"/>.</summary>
    public void Send(Command c)
    {
        if (Map != null) { Send(new GalaxyCommand(0, GalaxyOrder.Battle, Here, Battle: c)); return; }
        Battle.Submit(c);
        if (Paused) Battle.ApplyPending(); // so that the order shows at once
    }

    public void Send(GalaxyCommand c)
    {
        Map!.Submit(c);
        if (Paused || !Playing) Map.ApplyPending();
    }

    public void Pick(ShipType t, GunType g) { if (Map == null) _fit.Set(t, g); else Send(new GalaxyCommand(0, GalaxyOrder.Upgrade, 0, Type: t, Gun: g)); }
    public void Pick(ShipType t, DefenceType d) { if (Map == null) _fit.Set(t, d); else Send(new GalaxyCommand(0, GalaxyOrder.Upgrade, 0, Type: t, Defence: d)); }

    // ------------------------------------------------------------------- views

    public Vector3 At(int place, in Ship s) => FleetView.PositionOf(in s, Alpha) + Places[place].Offset;

    public float PixelsPerUnit(Vector3 at) =>
        GetViewport().GetVisibleRect().Size.Y / (2 * MathF.Tan(Mathf.DegToRad(Cam.Fov) / 2) * MathF.Max(1, Cam.Position.DistanceTo(at)));

    public int Nearest(Vector3 at) => Places.MinBy(p => p.Offset.DistanceSquaredTo(at))!.Index;

    public void Visit(int place)
    {
        // Where there is a fight, go to the fight.
        var b = Places[place].Battle;
        var middle = System.Numerics.Vector2.Zero;
        int foes = 0;
        foreach (ref readonly var s in b.All) if (s.Active && s.Owner == 1) { middle += s.Pos; foes++; }
        if (foes > 0 && Map != null && (Map.Planets[place].Owner == 0 || Map.Planets[place].Ships(0) > 0))
            Cam.JumpTo(Places[place].Offset + new Vector3(middle.X, 0, middle.Y) / foes, 1700);
        else Cam.JumpTo(Places[place].Offset, 3000);
        Sound.Play("select", -16);
    }

    public void Overview(bool instant = false) => Cam.JumpTo(new Vector3(0, 0, -450), 16800, instant);

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && Commander != null) Commander.Cancel();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.Keycode)
        {
            case Key.Escape:
                if (Playing && Commander.AimingAttack) Commander.AimingAttack = false;
                else if (Playing) OpenMenu();
                else if (Hud.CanClose) Continue();
                break;
            case Key.F11:
                var w = GetWindow();
                w.Mode = w.Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Maximized : Window.ModeEnum.Fullscreen;
                break;
            case Key.M: Sound.Muted = !Sound.Muted; break;
            case Key.U when Playing && Map != null: OpenUpgrades(); break;
            case Key.Tab when Playing && Map != null: if (FarOut) Visit(Here); else Overview(); break;
            case Key.Space when Playing: Paused = !Paused; break;
            case Key.Equal or Key.Plus or Key.KpAdd when Playing: _speed = Math.Min(_speed + 1, Speeds.Length - 1); break;
            case Key.Minus or Key.KpSubtract when Playing: _speed = Math.Max(_speed - 1, 0); break;
        }
    }

    // -------------------------------------------------------------------- time

    private int Winner => Map?.Winner ?? Battle.Winner;

    private void Step()
    {
        if (Map != null)
        {
            if (AutoPlay) _empire.Think(Map);
            Map.Step();
            foreach (var e in Map.Events) Hud.On(in e);
        }
        else
        {
            if (Battle.Winner < 0)
            {
                _enemy.Think(Battle);
                if (AutoPlay) _stand.Think(Battle);
            }
            Battle.Step();
        }
        foreach (var p in Places)
        {
            p.Ships.Fit(p.Battle);
            foreach (var e in p.Battle.Events)
            {
                if (e.Kind == BattleEventKind.Hit) p.Ships.Flash(e.Ship);
                if (!p.Ships.Visible) continue;
                p.Effects.On(in e, p.Battle);
                Sound.On(in e, p.Battle, Cam, p.Offset);
            }
        }
    }

    public override void _Process(double delta)
    {
        float dt = Playing && !Paused ? (float)Math.Min(delta, .1) * Speed : 0;
        _owed += dt;
        while (_owed >= Battle.Dt) { _owed -= Battle.Dt; Step(); }
        Alpha = Winner >= 0 ? 1 : (float)(_owed / Battle.Dt);
        _time += dt;
        foreach (var p in Places)
        {
            // Planets a long way off keep fighting, but nobody can see their ships.
            bool near = Cam.Position.DistanceTo(p.Offset) < 11000;
            if (p.Ships.Visible != near) { p.Ships.Visible = p.Effects.Visible = near; p.Effects.Clear(); }
            if (!near) continue;
            p.Ships.Draw(p.Battle, Alpha, _time, dt);
            p.Effects.Draw(p.Battle, Alpha, _time, dt);
        }

        if (Winner < 0 || Hud.CoverShown) return;
        _endDelay += (float)delta;
        if (_endDelay < 2.5f) return;
        Sound.Play(Winner == 0 ? "win" : "lose", -8);
        Commander.Cancel();
        Cam.Locked = true;
        if (Map != null) Hud.ShowEnd(Map); else Hud.ShowEnd(Battle);
    }
}
