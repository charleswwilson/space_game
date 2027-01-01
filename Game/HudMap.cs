using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>The parts of the screen that only the map has: money, the empire list, the shipyard and news.</summary>
public partial class Hud
{
    private VBoxContainer _left = null!, _news = null!, _moving = null!, _hereBox = null!;
    private PanelContainer _yard = null!;
    private Label _money = null!, _supply = null!, _time = null!, _goal = null!, _hereText = null!, _hereNote = null!, _queueText = null!;
    private StrengthBar _progress = null!;
    private readonly List<PlanetRow> _rows = new();
    private readonly List<(ShipType type, Button b)> _builds = new();
    private readonly List<Button> _queue = new();
    private Button _upgrades = null!;
    private readonly List<(Label l, double until)> _said = new();
    private double _now;

    private void MapPanels()
    {
        _left = Gap(new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }, 8);
        _left.Position = new(12, 12);
        _root.AddChild(_left);

        var bank = Panel(12);
        bank.CustomMinimumSize = new(290, 0);
        _left.AddChild(bank);
        var v = Gap(new VBoxContainer(), 3);
        bank.AddChild(v);
        v.AddChild(_money = Text("", 17, Palette.Text));
        v.AddChild(_supply = Text("", 14, Palette.Dim));
        v.AddChild(_time = Text("", 14, Palette.Dim));
        v.AddChild(_goal = Text("", 14, Palette.Warn));

        for (int i = 0; i < 3; i++)
        {
            var row = new PlanetRow(this, i);
            _rows.Add(row);
            _left.AddChild(row.Box);
        }
        _left.AddChild(_moving = Gap(new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }, 2));

        _yard = Panel(12);
        _root.AddChild(_yard);
        _yard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 12);
        _yard.GrowHorizontal = Control.GrowDirection.Begin;
        var y = Gap(new VBoxContainer(), 6);
        y.CustomMinimumSize = new(236, 0);
        _yard.AddChild(y);
        y.AddChild(Text("Shipyard at Haven", 17, Palette.Text));
        foreach (var type in Order)
        {
            var t = type;
            var s = Ships.Of(t);
            var b = Press("", () =>
            {
                int n = Input.IsKeyPressed(Key.Shift) ? 5 : 1;
                for (int i = 0; i < n; i++) Game.Send(new GalaxyCommand(0, GalaxyOrder.Build, 0, Type: t));
                Game.Sound.Play("order", -14);
            });
            b.CustomMinimumSize = new(0, 46);
            b.Draw += () =>
            {
                var font = ThemeDB.FallbackFont;
                float dim = b.Disabled ? .45f : 1;
                Marks.Icon(b, t, new(20, 23), 8, new Color(Palette.You, dim));
                b.DrawString(font, new(38, 20), s.Name, HorizontalAlignment.Left, -1, 15, new Color(Palette.Text, dim));
                b.DrawString(font, new(38, 37), $"{s.Credits} credits, {s.Ore} ore, {s.Supply} supply", HorizontalAlignment.Left, -1, 12, new Color(Palette.Dim, dim));
            };
            _builds.Add((t, b));
            y.AddChild(b);
        }
        y.AddChild(_queueText = Text("", 13, Palette.Dim));
        y.AddChild(_progress = new StrengthBar { Team = 0, CustomMinimumSize = new(0, 6) });
        var q = new HFlowContainer();
        q.AddThemeConstantOverride("h_separation", 4); q.AddThemeConstantOverride("v_separation", 4);
        y.AddChild(q);
        for (int i = 0; i < Rules.QueueLength; i++)
        {
            int slot = i;
            var b = Press("", () => Game.Send(new GalaxyCommand(0, GalaxyOrder.CancelBuild, 0, Slot: slot)));
            b.CustomMinimumSize = new(35, 30);
            b.TooltipText = "Click to cancel and get the money back";
            b.Draw += () => { if (Game.Map is { } m && slot < m.Planets[0].Queue.Count) Marks.Icon(b, m.Planets[0].Queue[slot].Type, b.Size / 2, 7, Palette.You); };
            _queue.Add(b);
            q.AddChild(b);
        }
        y.AddChild(new HSeparator());
        y.AddChild(_upgrades = Press("Upgrades  U", () => Game.OpenUpgrades(), 15));
        _upgrades.TooltipText = "Better guns, armor and shields for all ships of a type";
    }

    /// <summary>One planet in the empire list. A click takes the camera there.</summary>
    private sealed class PlanetRow
    {
        public readonly PanelContainer Box;
        private readonly Hud _hud;
        private readonly int _index;
        private readonly Label _name, _what, _state;
        private readonly Button _develop;

        public PlanetRow(Hud hud, int index)
        {
            _hud = hud; _index = index;
            Box = Panel(10);
            Box.CustomMinimumSize = new(290, 0);
            Box.TooltipText = "Click to go there";
            Box.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                hud.Game.Visit(index);
                Box.AcceptEvent();
            };
            var row = Gap(new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass }, 8);
            Box.AddChild(row);
            var v = Gap(new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }, 1);
            row.AddChild(v);
            v.AddChild(_name = Text("", 16, Palette.Text)); v.AddChild(_what = Text("", 13, Palette.Dim)); v.AddChild(_state = Text("", 13, Palette.Dim));
            _develop = Press("Develop", () => { hud.Game.Send(new GalaxyCommand(0, GalaxyOrder.Develop, index)); hud.Game.Sound.Play("order", -14); }, 13);
            _develop.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _develop.TooltipText = $"{Rules.DevelopCost:0} credits for {Rules.DevelopGain * 100:0}% more output from this planet";
            row.AddChild(_develop);
        }

        public void Update(Galaxy g)
        {
            var p = g.Planets[_index];
            int us = p.Ships(0), them = p.Ships(1);
            bool mine = p.Owner == 0;
            _name.Text = p.Name + (p.Developed ? "  developed" : "");
            _name.AddThemeColorOverride("font_color", mine ? Palette.You : Palette.Text);
            string pay = $"{p.Stats.Credits * p.Output:0.##} {(p.Stats.Credits * p.Output == 1 ? "credit" : "credits")}" + (p.Stats.Ore > 0 ? $", {p.Stats.Ore * p.Output:0.##} ore" : "");
            _what.Text = mine ? pay + " a second" : $"{p.Stats.Kind}. Would pay {pay}";
            var (text, col) =
                mine && them > 0 && p.Battle.PlanetSinceHit < 5 ? ($"Bombarded, {p.Battle.PlanetHull / p.Battle.PlanetMaxHull * 100:0}% left", Palette.Enemy)
                : them > 0 && us > 0 ? ($"Fighting: your {us} against {them}", Palette.Enemy)
                : them > 0 ? (mine ? $"{them} enemies here" : $"Guarded by {them}", Palette.Enemy)
                : p.Landing > 0 ? ("Colony ship landing", Palette.Good)
                : !mine ? ("Free. Send a colony ship", Palette.Good)
                : us > 0 ? ($"{us} of your ships and wings here", Palette.Dim) : ("No ships here", Palette.Dim);
            _state.Text = text;
            _state.AddThemeColorOverride("font_color", col);
            _develop.Visible = mine && !p.Developed;
            _develop.Disabled = !g.CanDevelop(_index);
        }
    }

    private void MapUpdate(bool shown)
    {
        _now += GetProcessDeltaTime();
        var g = Game.Map;
        _left.Visible = _yard.Visible = shown && g != null;
        _hereBox.Visible = g != null;
        for (int i = _said.Count - 1; i >= 0; i--)
            if (_now > _said[i].until) { _said[i].l.QueueFree(); _said.RemoveAt(i); }
        _news.Visible = shown;
        if (g == null) return;

        var (credits, ore) = g.Income();
        _money.Text = $"{g.Credits:0} credits  +{credits:0.#}     {g.Ore:0} ore  +{ore:0.#}";
        int used = g.SupplyUsed();
        _supply.Text = $"Supply {used} of {Rules.SupplyCap}";
        _time.Text = $"{Clock(g.Time)}   {(Game.Paused ? "Paused" : Game.Speed == 1 ? "Normal speed" : $"Speed x{Game.Speed:0.##}")}";
        _time.AddThemeColorOverride("font_color", Game.Paused ? Palette.Warn : Palette.Dim);
        int held = g.Planets.Count(p => p.Owner == 0);
        _goal.Text = held < 3 ? $"Goal: hold all three planets ({held} of 3)" : $"Hold all three: {Clock(g.HeldFor)} of {Clock(Rules.HoldSeconds)}";
        foreach (var r in _rows) r.Update(g);

        int k = 0;
        foreach (var f in g.Travelling.OrderBy(f => f.Left))
        {
            if (k == _moving.GetChildCount()) _moving.AddChild(Text("", 14, Palette.Text));
            var l = _moving.GetChild<Label>(k++);
            l.Text = $"{(f.Owner == 0 ? "Your fleet of" : "Raid of")} {f.Ships.Count} reaches {g.Planets[f.To].Name} in {MathF.Ceiling(f.Left):0} s";
            l.AddThemeColorOverride("font_color", Palette.Team(f.Owner));
            l.Visible = true;
        }
        for (; k < _moving.GetChildCount(); k++) _moving.GetChild<Label>(k).Visible = false;

        foreach (var (type, b) in _builds)
        {
            string why = g.WhyNot(type);
            if (b.Disabled != (why != "")) { b.Disabled = why != ""; b.QueueRedraw(); }
            b.TooltipText = why != "" ? why : $"Takes {Ships.Of(type).BuildSeconds:0} seconds. Hold Shift to order five";
        }
        var home = g.Planets[0];
        _queueText.Text = home.Queue.Count == 0 ? "Nothing is being built" : $"Building: {Ships.Of(home.Queue[0].Type).Name}, {MathF.Ceiling(home.Queue[0].Left):0} s";
        _progress.Set(home.Queue.Count == 0 ? 0 : 1 - home.Queue[0].Left / Ships.Of(home.Queue[0].Type).BuildSeconds);
        for (int i = 0; i < _queue.Count; i++) { _queue[i].Visible = i < home.Queue.Count; if (_queue[i].Visible) _queue[i].QueueRedraw(); }

        var here = g.Planets[Game.Here];
        _hereText.Text = here.Name;
        _hereNote.Text = Game.Commander.Selected.Count > 0 ? $"{Game.Commander.Selected.Count} selected" : here.Ships(0) == 0 ? "No ships" : "Your ships";
    }

    /// <summary>One line on what to do next, read from the state of the match.</summary>
    private string MapHint(Galaxy g)
    {
        var raid = g.Travelling.FirstOrDefault(f => f.Owner == 1);
        if (raid != null) return $"Enemies reach {g.Planets[raid.To].Name} in {MathF.Ceiling(raid.Left):0} seconds. Send your fleet there.";
        bool Has(int p, bool colony) { foreach (ref readonly var s in g.Planets[p].Battle.All) if (s.Active && s.Owner == 0 && s.Type == ShipType.Colony == colony) return true; return false; }
        var free = g.Planets.Where(p => p.Owner < 0).ToList();
        if (free.Count == 0) return g.HeldFor < 20 ? "You hold all three planets. Raids will come, so keep building and keep the fleet together." : "";
        bool colony = g.Planets.Any(p => Has(p.Index, true)) || g.Travelling.Any(f => f.Ships.Any(s => s.Type == ShipType.Colony)) || g.Planets[0].Queue.Any(q => q.Type == ShipType.Colony);
        var clear = free.FirstOrDefault(p => p.Ships(1) == 0);
        if (g.Travelling.Count > 0) return "";
        if (clear != null)
        {
            if (!colony) return $"{clear.Name} is free. Build a colony ship in the shipyard.";
            return Has(0, true) ? $"Click Colony ships at the bottom, then right-click {clear.Name} on the map (Tab). It lands by itself." : "";
        }
        if (free.Any(p => p.Ships(0) > 0)) return "";
        if (!colony && g.Time < 60) return "Order a colony ship in the shipyard on the right.";
        string names = string.Join(" or ", free.Select(p => p.Name));
        return Game.Commander.Selected.Count == 0 ? "Press Tab to see the map, then click Haven to take your fleet." : $"Right-click {names} to send the fleet there and clear the guards.";
    }

    // -------------------------------------------------------------------- news

    public void Clear() { foreach (var s in _said) s.l.QueueFree(); _said.Clear(); }

    public void Say(string text, Color c)
    {
        if (_said.Count > 0 && _said[^1].l.Text == text) { _said[^1] = (_said[^1].l, _now + 6); return; }
        if (_said.Count >= 4) { _said[0].l.QueueFree(); _said.RemoveAt(0); }
        var l = Text(text, 16, c);
        l.AddThemeConstantOverride("outline_size", 6);
        l.AddThemeColorOverride("font_outline_color", new Color(.01f, .02f, .05f, .9f));
        l.HorizontalAlignment = HorizontalAlignment.Center;
        _news.AddChild(l);
        _said.Add((l, _now + 6));
    }

    public void On(in GalaxyEvent e)
    {
        string at = Game.Map!.Planets[e.Planet].Name;
        void Tell(string text, Color c, string sound) { Say(text, c); Game.Sound.Play(sound, -10, 1); }
        switch (e.Kind)
        {
            case GalaxyEventKind.RaidSpotted: Tell($"Raid spotted: {e.Number} enemy ships and wings are heading for {at}.", Palette.Enemy, "alert"); break;
            case GalaxyEventKind.Arrived when e.Owner == 0: Say($"Your fleet has reached {at}.", Palette.Text); break;
            case GalaxyEventKind.FightStarted: Tell($"Fighting at {at}.", Palette.Enemy, "alert"); break;
            case GalaxyEventKind.Cleared: Tell($"{at} is clear of enemies.", Palette.Good, "good"); break;
            case GalaxyEventKind.Colonised: Tell($"{at} is yours.", Palette.Good, "good"); break;
            case GalaxyEventKind.ColonyLost: Tell($"The colony on {at} is lost.", Palette.Enemy, "alert"); break;
        }
    }

    public void ShowEnd(Galaxy g) => Open(g.Winner == 0 ? "Victory" : "Defeat",
        (g.Winner == 0 ? $"You held all three planets for {Clock(Rules.HoldSeconds)}." : "Your home world has fallen.")
        + $"\nThe match lasted {Clock(g.Time)}, with {g.RaidsSent} {(g.RaidsSent == 1 ? "raid" : "raids")}.\nYou lost {g.ShipsLost} ships and wings and destroyed {g.ShipsKilled}.",
        false, false, false, ("Play again", Game.BeginMap), ("Main menu", Game.ShowStart), ("Quit", Quit));
}
