using System;
using System.Collections.Generic;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Basic sounds, made from noise and tones when the game starts.</summary>
public partial class Sfx : Node
{
    private const int Rate = 22050;
    private readonly Dictionary<string, AudioStreamWav> _sounds = new();
    private readonly Dictionary<string, double> _last = new();
    private readonly List<AudioStreamPlayer> _players = new();
    private int _next;
    public bool Muted;

    public override void _Ready()
    {
        var r = new Random(7);
        float low = 0;
        float Noise(float keep) { low = low * keep + (r.NextSingle() * 2 - 1) * (1 - keep); return low; }
        float Sine(float f, float t) => MathF.Sin(t * f * MathF.Tau);
        Make("guns", .07f, t => (Noise(.3f) * 1.2f + Sine(900 - 5000 * t, t) * .3f) * MathF.Exp(-t * 60));
        Make("flak", .16f, t => Noise(.75f) * 2.6f * MathF.Exp(-t * 32));
        Make("cannon", .5f, t => (Sine(190 * MathF.Exp(-t * 7), t) * .8f + Noise(.7f) * 1.2f * MathF.Exp(-t * 20)) * MathF.Exp(-t * 9));
        Make("torpedo", .5f, t => (Noise(.85f) * 2 + Sine(320 + 500 * t, t) * .25f) * MathF.Min(1, t * 20) * MathF.Exp(-t * 7));
        Make("laser", .18f, t => Sine(1500 - 4200 * t, t) * .5f * MathF.Exp(-t * 16));
        Make("plasma", .35f, t => (Sine(240 - 300 * t, t) * .6f + Noise(.8f) * .9f) * MathF.Exp(-t * 11));
        Make("small", .7f, t => Noise(.86f) * 4 * MathF.Exp(-t * 7));
        Make("big", 1.8f, t => (Noise(.95f) * 7 + Sine(52 * MathF.Exp(-t), t) * .6f) * MathF.Exp(-t * 2.6f));
        Make("jump", .9f, t => Sine(180 + 900 * t * t, t) * .5f * MathF.Min(1, t * 6) * MathF.Min(1, (.9f - t) * 8));
        Make("order", .09f, t => Sine(t < .04f ? 660 : 880, t) * .35f * MathF.Exp(-t * 14));
        Make("select", .05f, t => Sine(520, t) * .3f * MathF.Exp(-t * 40));
        Make("win", 1.4f, t => (Sine(440, t) + Sine(554, t) * MathF.Min(1, t * 3) + Sine(659, t) * MathF.Min(1, t * 1.5f)) * .2f * MathF.Exp(-t * 1.8f));
        Make("lose", 1.4f, t => (Sine(220, t) + Sine(262, t) + Sine(165, t)) * .2f * MathF.Exp(-t * 1.8f));
        Make("alert", .7f, t => (Sine(t % .35f < .17f ? 740 : 590, t) * .4f) * MathF.Exp(-t % .35f * 4));
        Make("good", .6f, t => (Sine(t < .15f ? 523 : 784, t)) * .3f * MathF.Exp(-t * 5));
        for (int i = 0; i < 20; i++) { var p = new AudioStreamPlayer(); AddChild(p); _players.Add(p); }
    }

    private void Make(string name, float seconds, Func<float, float> wave)
    {
        int n = (int)(seconds * Rate);
        var data = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            float end = MathF.Min(1, (n - i) / 200f); // no click at the end
            short v = (short)(Math.Clamp(wave(i / (float)Rate) * end, -1, 1) * 32000);
            data[i * 2] = (byte)v; data[i * 2 + 1] = (byte)(v >> 8);
        }
        _sounds[name] = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data };
    }

    public void Play(string name, float db = -10, float gap = .05f)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (Muted || _last.TryGetValue(name, out double t) && now - t < gap) return;
        _last[name] = now;
        var p = _players[_next++ % _players.Count];
        p.Stream = _sounds[name];
        p.VolumeDb = db;
        p.PitchScale = name is "order" or "select" or "win" or "lose" or "alert" or "good" ? 1 : .9f + Random.Shared.NextSingle() * .2f;
        p.Play();
    }

    public void On(in BattleEvent e, Battle b, CameraRig cam, Vector3 offset)
    {
        var type = b[e.Ship].Type;
        float away = cam.Position.DistanceTo(FleetView.PositionOf(b[e.Ship], 1) + offset);
        if (away > 6500) return;
        float db = -Mathf.Clamp(away / 220, 0, 20);
        switch (e.Kind)
        {
            case BattleEventKind.Fired or BattleEventKind.PlanetHit:
                if (b[e.Ship].Stats.Gun == GunType.Laser) Play("laser", db - (type == ShipType.Destroyer ? 9 : 16), .08f);
                else if (b[e.Ship].Stats.Gun == GunType.Plasma) Play("plasma", db - (type == ShipType.Destroyer ? 7 : 14), .09f);
                else if (type == ShipType.Interceptor) Play("guns", db - 16, .07f);
                else if (type == ShipType.Flak) Play("flak", db - 12, .08f);
                else if (type == ShipType.Destroyer) Play("cannon", db - 7, .09f);
                else Play("torpedo", db - 11, .12f);
                break;
            case BattleEventKind.Destroyed: Play(b[e.Ship].Stats.IsWing ? "small" : "big", db - 3, .1f); break;
            case BattleEventKind.Jumped: Play("jump", db - 6, .2f); break;
        }
    }
}
