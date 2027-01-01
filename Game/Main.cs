using System;
using System.Linq;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Runs the battle at its fixed rate and hands the results to the parts that draw it.</summary>
public partial class Main : Node3D
{
    private static readonly float[] Speeds = { .25f, .5f, 1, 2, 4 };

    public Battle Battle = null!;
    public CameraRig Cam = null!;
    public Commander Commander = null!;
    public Marks Marks = null!;
    public Sfx Sound = null!;
    public Hud Hud = null!;
    public bool Paused, ShowMarks = true;
    public bool AutoPlay; // the computer also plays the blue side (used by tests)
    /// <summary>How far between two battle steps the picture is, 0 to 1.</summary>
    public float Alpha { get; private set; }
    public float Speed => Speeds[_speed];
    public bool Playing => !Hud.CoverShown;

    /// <summary>The player's upgrades, kept from one battle to the next.</summary>
    public Loadout Fit = Loadout.Suggested();
    public Loadout EnemyFit = null!;

    private int _speed = 2;
    private double _owed;
    private float _time, _endDelay;
    private FleetView _fleets = null!;
    private Effects _effects = null!;
    private ComputerPlayer _enemy = null!, _stand = null!;

    public override void _Ready()
    {
        AddChild(new World());
        AddChild(_fleets = new FleetView());
        AddChild(_effects = new Effects());
        AddChild(Cam = new CameraRig());
        AddChild(Sound = new Sfx());
        AddChild(Commander = new Commander { Game = this });
        var under = new CanvasLayer { Layer = 0 };
        AddChild(under);
        under.AddChild(Marks = new Marks { Game = this });
        AddChild(Hud = new Hud { Game = this, Layer = 1 });
        NewBattle(true);
        var args = OS.GetCmdlineUserArgs();
        if (args.Contains("--selftest")) AddChild(new SelfTest { Game = this });
    }

    /// <summary>Sets the fleets up again and opens the first screen or the upgrade screen.</summary>
    public void NewBattle(bool first)
    {
        EnemyFit = Loadout.Random(new Random());
        Deploy();
        Cam.Locked = true;
        if (first) Hud.ShowStart(); else Hud.ShowFit();
    }

    public void Begin() { Deploy(); Continue(); }

    private void Deploy()
    {
        Battle = Scenario.FirstBattle(Fit.Copy(), EnemyFit);
        _enemy = new ComputerPlayer(1);
        _stand = new ComputerPlayer(0);
        _fleets.Bind(Battle);
        _effects.Clear();
        Commander.Reset();
        _owed = 0; _endDelay = 0; _speed = 2; Alpha = 0; Paused = false;
        Cam.JumpTo(new Vector3(-980, 0, 40), 1000, true);
        Cam.Yaw = 0; Cam.Pitch = Mathf.DegToRad(50);
    }

    public void Continue() { Hud.HideCover(); Cam.Locked = false; }

    private void OpenMenu() { Commander.Cancel(); Cam.Locked = true; Hud.ShowMenu(); }

    public void Send(Command c)
    {
        Battle.Submit(c);
        if (Paused) Battle.ApplyPending(); // so that the order shows at once
    }

    public float PixelsPerUnit(Vector3 at) =>
        GetViewport().GetVisibleRect().Size.Y / (2 * MathF.Tan(Mathf.DegToRad(Cam.Fov) / 2) * MathF.Max(1, Cam.Position.DistanceTo(at)));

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
                else if (Hud.MenuShown) Continue();
                break;
            case Key.F11:
                var w = GetWindow();
                w.Mode = w.Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Maximized : Window.ModeEnum.Fullscreen;
                break;
            case Key.M: Sound.Muted = !Sound.Muted; break;
            case Key.Space when Playing: Paused = !Paused; break;
            case Key.Equal or Key.Plus or Key.KpAdd when Playing: _speed = Math.Min(_speed + 1, Speeds.Length - 1); break;
            case Key.Minus or Key.KpSubtract when Playing: _speed = Math.Max(_speed - 1, 0); break;
        }
    }

    public override void _Process(double delta)
    {
        float dt = Playing && !Paused ? (float)Math.Min(delta, .1) * Speed : 0;
        _owed += dt;
        while (_owed >= Battle.Dt)
        {
            _owed -= Battle.Dt;
            if (Battle.Winner >= 0) { Battle.Step(); continue; }
            _enemy.Think(Battle);
            if (AutoPlay) _stand.Think(Battle);
            Battle.Step();
            foreach (var e in Battle.Events)
            {
                if (e.Kind == BattleEventKind.Hit) _fleets.Flash(e.Ship);
                _effects.On(in e, Battle);
                Sound.On(in e, Battle, Cam);
            }
        }
        Alpha = Battle.Winner >= 0 ? 1 : (float)(_owed / Battle.Dt);
        _time += dt;
        _fleets.Draw(Battle, Alpha, _time, dt);
        _effects.Draw(Battle, Alpha, _time, dt);

        if (Battle.Winner < 0 || Hud.CoverShown) return;
        _endDelay += (float)delta;
        if (_endDelay < 2.5f) return;
        Sound.Play(Battle.Winner == 0 ? "win" : "lose", -8);
        Commander.Cancel();
        Cam.Locked = true;
        Hud.ShowEnd(Battle);
    }
}
