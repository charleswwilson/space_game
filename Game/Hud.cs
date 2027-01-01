using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

public partial class Hud : CanvasLayer
{
    public Main Game = null!;
    private Control _root = null!, _cover = null!;
    private PanelContainer _top = null!, _bottom = null!, _hintBox = null!;
    private Label _clock = null!, _hint = null!, _state = null!, _yourText = null!, _theirText = null!;
    private StrengthBar _yours = null!, _theirs = null!;
    private readonly List<Card> _cards = new();
    private readonly List<Button> _orderButtons = new();
    private readonly Button[] _groupButtons = new Button[10];
    private Label _title = null!, _body = null!;
    private GridContainer _help = null!;
    private VBoxContainer _fit = null!;
    private Label _points = null!;
    private readonly List<(Button b, Func<bool> on, Func<bool> can)> _slots = new();
    private readonly Label[] _enemyFit = new Label[Ships.TypeCount];
    private HBoxContainer _choices = null!;
    private int _hintStep;

    private static StyleBoxFlat Style(Color fill, Color edge, int pad = 12, int radius = 6)
    {
        var s = new StyleBoxFlat { BgColor = fill, BorderColor = edge };
        s.SetBorderWidthAll(1); s.SetCornerRadiusAll(radius); s.SetContentMarginAll(pad);
        return s;
    }

    private static Label Text(string t, int size, Color c)
    {
        var l = new Label { Text = t, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", c);
        return l;
    }

    private static Button Press(string t, Action act, int size = 16, bool main = false)
    {
        var b = new Button { Text = t, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", size);
        var fill = main ? new Color("1f6fb0") : new Color(.1f, .16f, .25f, .95f);
        b.AddThemeStyleboxOverride("normal", Style(fill, Palette.Edge, 9));
        b.AddThemeStyleboxOverride("hover", Style(fill.Lightened(.15f), Palette.You, 9));
        b.AddThemeStyleboxOverride("pressed", Style(fill.Darkened(.2f), Palette.You, 9));
        b.AddThemeStyleboxOverride("disabled", Style(new Color(.07f, .1f, .15f, .7f), new Color(Palette.Edge, .15f), 9));
        b.AddThemeColorOverride("font_color", Palette.Text);
        b.AddThemeColorOverride("font_disabled_color", new Color(Palette.Dim, .45f));
        b.Pressed += act;
        return b;
    }

    private static PanelContainer Panel(int pad = 12)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        p.AddThemeStyleboxOverride("panel", Style(Palette.Panel, Palette.Edge, pad));
        return p;
    }

    private static T Gap<T>(T box, int gap) where T : BoxContainer { box.AddThemeConstantOverride("separation", gap); return box; }

    public override void _Ready()
    {
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        MapPanels(); Top(); Bottom(); Cover();
    }

    private void Top()
    {
        var hold = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        Gap(hold, 8);
        hold.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, Control.LayoutPresetMode.Minsize, 12);
        hold.GrowHorizontal = Control.GrowDirection.Both;
        _root.AddChild(hold);

        _top = Panel(10);
        _top.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        hold.AddChild(_top);
        var row = Gap(new HBoxContainer(), 18);
        _top.AddChild(row);

        VBoxContainer Side(out StrengthBar bar, out Label text, int owner)
        {
            var v = Gap(new VBoxContainer(), 4);
            text = Text("", 15, Palette.Team(owner));
            text.HorizontalAlignment = owner == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            bar = new StrengthBar { Team = owner, CustomMinimumSize = new(250, 8) };
            v.AddChild(text); v.AddChild(bar);
            return v;
        }
        row.AddChild(Side(out _yours, out _yourText, 0));
        var mid = Gap(new VBoxContainer(), 0);
        _clock = Text("0:00", 20, Palette.Text); _clock.HorizontalAlignment = HorizontalAlignment.Center;
        _state = Text("", 13, Palette.Dim); _state.HorizontalAlignment = HorizontalAlignment.Center; _state.CustomMinimumSize = new(110, 0);
        mid.AddChild(_clock); mid.AddChild(_state);
        row.AddChild(mid);
        row.AddChild(Side(out _theirs, out _theirText, 1));

        _hintBox = Panel(8);
        _hintBox.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hintBox.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _hint = Text("", 16, Palette.Warn);
        _hintBox.AddChild(_hint);
        hold.AddChild(_hintBox);
        hold.AddChild(_news = Gap(new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }, 2));
    }

    private void Bottom()
    {
        _bottom = Panel(10);
        _root.AddChild(_bottom);
        _bottom.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize, 12);
        _bottom.GrowHorizontal = Control.GrowDirection.Both;
        _bottom.GrowVertical = Control.GrowDirection.Begin;
        var row = Gap(new HBoxContainer(), 10);
        _bottom.AddChild(row);
        var where = Gap(new VBoxContainer(), 2);
        where.AddChild(_hereText = Text("", 15, Palette.You)); where.AddChild(_hereNote = Text("", 13, Palette.Dim));
        where.CustomMinimumSize = new(104, 0);
        row.AddChild(_hereBox = where);
        foreach (var t in Order)
        {
            var c = new Card { Game = Game, Type = t, CustomMinimumSize = new(128, 66) };
            _cards.Add(c); row.AddChild(c);
        }
        row.AddChild(new VSeparator());
        var right = Gap(new VBoxContainer(), 6);
        row.AddChild(right);
        var orders = Gap(new HBoxContainer(), 6);
        right.AddChild(orders);
        void AddOrder(string t, string tip, Action a) { var b = Press(t, a, 14); b.TooltipText = tip; _orderButtons.Add(b); orders.AddChild(b); }
        AddOrder("Attack-move  A", "Travel to a place and fight anything on the way", () => Game.Commander.StartAttackMove());
        AddOrder("Stop  S", "Forget all orders and hold here", () => Game.Commander.Stop());
        AddOrder("Retreat  R", "Leave by a lane, after 5 seconds there. On the map, ships go to your nearest other planet", () => Game.Commander.Retreat());
        var groups = Gap(new HBoxContainer(), 4);
        right.AddChild(groups);
        for (int i = 1; i <= 9; i++)
        {
            int n = i;
            _groupButtons[i] = Press("", () => Game.Commander.Recall(n), 12);
            groups.AddChild(_groupButtons[i]);
        }
        var none = Text("Ctrl + 1 to 9 saves a fleet", 13, Palette.Dim);
        _groupButtons[0] = null!;
        groups.AddChild(none);
        none.Name = "none";
    }

    private void Cover()
    {
        _cover = new ColorRect { Color = new Color(0, .01f, .03f, .55f), MouseFilter = Control.MouseFilterEnum.Stop };
        _cover.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_cover);
        var centre = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _cover.AddChild(centre);
        var p = Panel(30);
        centre.AddChild(p);
        var v = Gap(new VBoxContainer(), 14);
        p.AddChild(v);
        _title = Text("", 34, Palette.Text);
        _body = Text("", 17, Palette.Dim);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.CustomMinimumSize = new(660, 0);
        v.AddChild(_title); v.AddChild(_body);
        _help = new GridContainer { Columns = 2 }; // filled by ShowHelp
        _help.AddThemeConstantOverride("h_separation", 26); _help.AddThemeConstantOverride("v_separation", 5);
        v.AddChild(_help);
        v.AddChild(_fit = Fitting());
        v.AddChild(_choices = Gap(new HBoxContainer(), 12));
    }

    private void ShowHelp(bool map)
    {
        foreach (var c in _help.GetChildren()) { _help.RemoveChild(c); c.QueueFree(); }
        var rows = new List<(string, string)>
        {
            ("Select", "Click, or drag a box. Double-click takes all of one type"),
            ("Move, or attack an enemy", "Right-click. Drag while holding it to choose a facing"),
            ("Attack-move", "A, then left-click. Your ships fight anything on the way"),
            ("Retreat", map ? "R. Ships leave by a lane for your nearest other planet" : "R. Ships jump away after 5 seconds at your lane"),
            ("Queue orders", "Hold Shift"),
            ("Save and recall a fleet", "Ctrl + 1 to 9, then 1 to 9"),
            ("Camera", "Screen edge or arrow keys, middle-drag to turn, wheel to zoom"),
            ("Pause, slower, faster", "Space, - and +. You can give orders while paused"),
            ("Menu, full screen, sound", "Esc, F11 and M"),
        };
        if (map)
        {
            rows.Insert(2, ("Send to another planet", "Right-click the planet"));
            rows.Insert(3, ("See the whole map, and back", "Tab, or the wheel. There, a click on a planet takes its warships"));
            rows.Insert(4, ("Upgrades", "U"));
        }
        foreach (var (what, how) in rows) { _help.AddChild(Text(what, 15, Palette.Text)); _help.AddChild(Text(how, 15, Palette.Dim)); }
    }

    /// <summary>Opens a screen over the game. Esc closes it only if closing makes sense.</summary>
    private void Open(string title, string body, bool help, bool fit, bool canClose, params (string text, Action act)[] choices)
    {
        _title.Text = title; _body.Text = body; _body.Visible = body != "";
        _help.Visible = help; _fit.Visible = fit; CanClose = canClose; _cover.Visible = true;
        if (help) ShowHelp(Game.Map != null);
        foreach (var c in _choices.GetChildren()) { _choices.RemoveChild(c); c.QueueFree(); }
        for (int i = 0; i < choices.Length; i++) _choices.AddChild(Press(choices[i].text, choices[i].act, 18, i == 0));
    }

    public bool CanClose { get; private set; }

    private void Quit() => GetTree().Quit();

    public void ShowStart()
    {
        Open("Space Game",
            "Three planets: start from one home world. Clear the guards from two more planets, colonise them, and build a fleet that can hold all three against raids.\n\nSingle battle: two equal fleets around one planet, with no economy.\n\nFlak frigates shred wings, destroyers break flak frigates, bombers break destroyers, and interceptors hunt bombers. Destroyers take 50% more damage from behind.",
            true, false, false, ("Three planets", Game.BeginMap), ("Single battle", Game.NewBattle), ("Quit", Quit));
        _hintStep = 0;
    }

    public static readonly ShipType[] Order = { ShipType.Colony, ShipType.Destroyer, ShipType.Flak, ShipType.Bomber, ShipType.Interceptor };

    private VBoxContainer Fitting()
    {
        var v = Gap(new VBoxContainer(), 12);
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 24); grid.AddThemeConstantOverride("v_separation", 8);
        v.AddChild(grid);
        foreach (var h in new[] { "Your ships", "Guns", "Protection", "Enemy has" }) grid.AddChild(Text(h, 14, Palette.Dim));
        foreach (var type in Order)
        {
            var t = type;
            if (t == ShipType.Colony) continue;
            grid.AddChild(Text(Ships.Of(t).Plural, 17, Palette.Text));
            var guns = Gap(new HBoxContainer(), 4);
            foreach (var g in Enum.GetValues<GunType>())
                Slot(guns, g == GunType.Cannon ? "Standard" : g.ToString(), () => Game.Fit.Gun(t) == g, () => Can(Game.Fit.Gun(t) == g || g == GunType.Cannon, l => l.Set(t, g)), () => Game.Pick(t, g));
            grid.AddChild(guns);
            var defences = Gap(new HBoxContainer(), 4);
            foreach (var d in Enum.GetValues<DefenceType>())
                Slot(defences, d == DefenceType.Plain ? "Standard" : d.ToString(), () => Game.Fit.Defence(t) == d, () => Can(Game.Fit.Defence(t) == d || d == DefenceType.Plain, l => l.Set(t, d)), () => Game.Pick(t, d));
            grid.AddChild(defences);
            grid.AddChild(_enemyFit[(int)t] = Text("", 15, Palette.Enemy));
        }
        v.AddChild(_points = Text("", 17, Palette.Warn));
        var notes = new GridContainer { Columns = 2 };
        notes.AddThemeConstantOverride("h_separation", 20); notes.AddThemeConstantOverride("v_separation", 3);
        v.AddChild(notes);
        string P(float x) => $"{MathF.Round(MathF.Abs(x - 1) * 100)}%";
        foreach (var (name, what) in new[]
        {
            ("Laser", $"Reaches {P(Loadout.LaserRange)} further and hits at once. {P(Loadout.LaserVsShield)} more damage to shields, {P(Loadout.LaserVsArmor)} less to armor"),
            ("Plasma", $"{P(Loadout.PlasmaDamage)} more damage. A further {P(Loadout.PlasmaVsArmor)} more to armor, {P(Loadout.PlasmaVsShield)} less to shields"),
            ("Armor", $"The hull takes {P(Loadout.ArmorTakes)} less damage. The ship is {P(Loadout.ArmorSpeed)} slower"),
            ("Shields", $"Absorb damage worth {Loadout.ShieldShare * 100:0}% of the hull. They recharge after {Loadout.ShieldDelay:0} seconds without a hit"),
        })
        {
            notes.AddChild(Text(name, 15, Palette.Text)); notes.AddChild(Text(what, 15, Palette.Dim));
        }
        return v;
    }

    private bool Can(bool free, Func<Loadout, bool> change) => Game.Map != null ? free || Game.Map.CanUpgrade : change(Game.Fit.Copy());

    private void Slot(Container into, string text, Func<bool> on, Func<bool> can, Action pick)
    {
        var b = Press(text, () => { pick(); RefreshFit(); }, 14);
        _slots.Add((b, on, can));
        into.AddChild(b);
    }

    private void RefreshFit()
    {
        foreach (var (b, on, can) in _slots)
        {
            b.Disabled = !can();
            var fill = on() ? new Color("1f6fb0") : new Color(.1f, .16f, .25f, .95f);
            b.AddThemeStyleboxOverride("normal", Style(fill, on() ? Palette.You : Palette.Edge, 7));
            b.AddThemeStyleboxOverride("hover", Style(fill.Lightened(.15f), Palette.You, 7));
            b.AddThemeStyleboxOverride("pressed", Style(fill.Darkened(.2f), Palette.You, 7));
            b.AddThemeStyleboxOverride("disabled", Style(new Color(.07f, .1f, .15f, .7f), new Color(Palette.Edge, .15f), 7));
        }
        int left = Loadout.Points - Game.Fit.Spent;
        _points.Text = Game.Map != null ? $"You have {Game.Map.Credits:0} credits and {Game.Map.Ore:0} ore." : left == 0 ? "All upgrade points used. Set a slot back to Standard to free one." : left == 1 ? "1 upgrade point left" : $"{left} upgrade points left";
        foreach (var t in Order)
        {
            if (t == ShipType.Colony) continue;
            var parts = new List<string>();
            if (Game.EnemyFit.Gun(t) != GunType.Cannon) parts.Add(Game.EnemyFit.Gun(t).ToString());
            if (Game.EnemyFit.Defence(t) != DefenceType.Plain) parts.Add(Game.EnemyFit.Defence(t).ToString());
            _enemyFit[(int)t].Text = parts.Count == 0 ? "Standard" : string.Join(" + ", parts);
        }
    }

    public void ShowFit()
    {
        if (Game.Map != null)
            Open("Upgrades", $"Each upgrade costs {Rules.UpgradeCredits:0} credits and {Rules.UpgradeOre:0} ore. It reaches every ship of that type at once, also those already flying. Going back to Standard is free, but nothing is refunded.",
                false, true, true, ("Back to the map", Game.Continue));
        else
            Open("Choose your upgrades", $"Each side has {Loadout.Points} upgrade points, and each upgrade costs one. Your scouts report what the enemy has chosen.",
                false, true, false, ("Begin battle", Game.BeginBattle), ("Main menu", Game.ShowStart));
        RefreshFit();
    }

    public void ShowMenu() => Open("Paused", "", true, false, true, ("Resume", Game.Continue),
        Game.Map != null ? ("Start again", Game.BeginMap) : ("Restart battle", Game.NewBattle), ("Main menu", Game.ShowStart), ("Quit", Quit));

    public void ShowEnd(Battle b)
    {
        int Count(int owner, ShipStatus st) { int n = 0; foreach (ref readonly var s in b.All) if (s.Owner == owner && s.Status == st) n++; return n; }
        int Total(int owner) { int n = 0; foreach (ref readonly var s in b.All) if (s.Owner == owner) n++; return n; }
        string Line(string who, int o) => $"{who}: {Count(o, ShipStatus.Destroyed)} of {Total(o)} lost, {Count(o, ShipStatus.Escaped)} retreated, {Count(o, ShipStatus.Fighting)} still here.";
        Open(b.Winner == 0 ? "Victory" : b.Winner == 1 ? "Defeat" : "Nobody is left",
            $"The battle lasted {Clock(b.Time)}.\n{Line("Your ships and wings", 0)}\n{Line("Enemy ships and wings", 1)}",
            false, false, false, ("Fight again", Game.NewBattle), ("Main menu", Game.ShowStart), ("Quit", Quit));
    }

    public void HideCover() { _cover.Visible = false; CanClose = false; }
    public bool CoverShown => _cover.Visible;

    private static string Clock(float t) => $"{(int)t / 60}:{(int)t % 60:00}";

    public override void _Process(double delta)
    {
        if (Game.Places.Count == 0) return;
        var b = Game.Battle;
        bool shown = !_cover.Visible && Game.ShowMarks;
        _bottom.Visible = shown;
        // On the map, the two strengths only matter where both sides have ships.
        _top.Visible = shown && (Game.Map == null || b.Strength(0) > 0 && b.Strength(1) > 0);
        foreach (var c in _cards) if (c.Type == ShipType.Colony) c.Visible = Game.Map != null;
        MapUpdate(shown);
        _clock.Text = Clock(Game.Map?.Time ?? b.Time);
        _state.Text = Game.Paused ? "Paused" : Game.Speed == 1 ? "Normal speed" : $"Speed x{Game.Speed:0.##}";
        _state.AddThemeColorOverride("font_color", Game.Paused ? Palette.Warn : Palette.Dim);
        float you = b.Strength(0), them = b.Strength(1);
        _yourText.Text = $"Your fleet  {you:0}"; _theirText.Text = $"{them:0}  Enemy fleet";
        float most = Game.Map == null ? 100 : MathF.Max(40, MathF.Max(you, them));
        _yours.Set(you / most); _theirs.Set(them / most);

        bool any = Game.Commander.Selected.Count > 0;
        foreach (var o in _orderButtons) o.Disabled = !any;
        bool saved = false;
        for (int i = 1; i <= 9; i++)
        {
            int n = Game.Commander.GroupSize(i);
            _groupButtons[i].Visible = n > 0;
            _groupButtons[i].Text = $"{i}: {n}";
            saved |= n > 0;
        }
        _groupButtons[1].GetParent().GetNode<Label>("none").Visible = !saved;

        bool ordered = false;
        for (int i = 0; i < b.Count && !ordered; i++) ordered = b[i].Owner == 0 && b.OrdersOf(i).Count > 0;
        if (_hintStep == 0 && any) _hintStep = 1;
        if (_hintStep == 1 && ordered) _hintStep = 2;
        _hint.Text = Game.Commander.AimingAttack ? "Left-click where to attack. Right-click cancels."
            : Game.Map != null ? MapHint(Game.Map)
            : _hintStep == 0 ? "Drag a box around your blue ships to select them. Ctrl + A takes them all."
            : _hintStep == 1 ? "Press A, then left-click near the enemy to advance and fight." : "";
        _hintBox.Visible = _hint.Text != "" && !_cover.Visible && Game.ShowMarks;
    }

    private sealed partial class StrengthBar : Control
    {
        public int Team;
        private float _v;
        public void Set(float v) { _v = Mathf.Clamp(v, 0, 1); QueueRedraw(); }
        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, .09f));
            float w = Size.X * _v;
            DrawRect(new Rect2(Team == 0 ? 0 : Size.X - w, 0, w, Size.Y), Palette.Team(Team));
        }
    }

    /// <summary>One ship type: how many are selected and alive, and their hull. Click to select them all.</summary>
    private sealed partial class Card : Control
    {
        public Main Game = null!;
        public ShipType Type;
        private bool _over;
        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            MouseEntered += () => _over = true; MouseExited += () => _over = false;
            TooltipText = "Select all of these. Hold Shift to add them.";
        }
        public override void _Process(double delta) => QueueRedraw();
        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } m) { Game.Commander.SelectAllOf(Type, m.ShiftPressed); AcceptEvent(); }
        }
        public override void _Draw()
        {
            var b = Game.Battle;
            int alive = 0, chosen = 0, total = 0;
            float hull = 0;
            for (int i = 0; i < b.Count; i++)
            {
                if (b[i].Owner != Commander.Me || b[i].Type != Type) continue;
                total++;
                if (!b[i].Active) continue;
                alive++;
                hull += b[i].Hull / b[i].Stats.Hull;
                if (Game.Commander.Selected.Contains(i)) chosen++;
            }
            var box = new Rect2(Vector2.Zero, Size);
            DrawRect(box, chosen > 0 ? new Color(.1f, .24f, .38f, .95f) : new Color(.08f, .12f, .19f, _over ? 1 : .8f));
            DrawRect(box, chosen > 0 ? Palette.You : new Color(Palette.Edge, _over ? .8f : .3f), false, 1);
            var font = ThemeDB.FallbackFont;
            var col = alive > 0 ? Palette.Text : new Color(Palette.Dim, .5f);
            Marks.Icon(this, Type, new(20, 24), 9, new Color(Palette.You, alive > 0 ? 1 : .3f));
            DrawString(font, new(38, 31), chosen > 0 ? $"{chosen} / {alive}" : $"{alive}", HorizontalAlignment.Left, -1, 20, col);
            DrawString(font, new(9, 51), Ships.Of(Type).Plural, HorizontalAlignment.Left, Size.X - 12, 13, Palette.Dim);
            // The fitted upgrades, as L or P for the gun and A or S for the defence.
            string fit = Type == ShipType.Colony ? "" : (Game.Fit.Gun(Type) == GunType.Cannon ? "" : Game.Fit.Gun(Type).ToString()[..1]) + (Game.Fit.Defence(Type) == DefenceType.Plain ? "" : " " + Game.Fit.Defence(Type).ToString()[..1]);
            DrawString(font, new(Size.X - 42, 31), fit, HorizontalAlignment.Right, 34, 14, Palette.Warn);
            float w = Size.X - 18;
            DrawRect(new Rect2(9, 57, w, 3), new Color(1, 1, 1, .1f));
            DrawRect(new Rect2(9, 57, w * hull / Math.Max(1, total), 3), Palette.Good);
        }
    }
}
